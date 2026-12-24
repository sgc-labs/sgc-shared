// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>"Check connection": where a problem starts, in words, with a next step.</summary>
public sealed class ConnectionCheckTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public ConnectionCheckTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    private static ProbeRun Same(double ms, int n = 20) => new(Enumerable.Repeat(ms, n));

    private static ProbeRun Good => Same(5);

    private static ProbeRun Silent => Same(-1);

    private static ProbeRun Lossy => new([.. Enumerable.Repeat(5.0, 17), -1, -1, -1]);              // 15% lost: poor

    private static ProbeRun Uneven => new(Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? 5.0 : 120.0));   // jitter 115 ms: poor

    private static ProbeRun Slow => Same(200);                                                       // poor

    private static ProbeRun Sluggish => Same(80);                                                    // fair

    private static CheckInput Home(LinkKind link = LinkKind.WiFi, ProbeRun? router = null, ProbeRun? hop = null, ProbeRun? target = null,
        DnsResult dns = DnsResult.NotTried) => new()
    {
        AdapterUp = true,
        Link = link,
        Router = "192.168.1.1",
        RouterRun = router,
        Hop = hop is null ? null : "203.0.113.1",
        HopRun = hop,
        Target = target is null ? null : "1.1.1.1",
        TargetRun = target,
        Dns = dns,
    };

    [Fact]
    public void AProbeRunCountsWhatCameBack()
    {
        var r = new ProbeRun([10, 12, -1, 11, 30]);
        Assert.Equal(5, r.Sent);
        Assert.Equal(1, r.Lost);
        Assert.Equal(20, r.LossPercent);
        Assert.Equal(11.5, r.Median);
        Assert.Equal(30, r.Slowest);
        Assert.Equal((2 + 1 + 19) / 3.0, r.Jitter, 6);
        Assert.False(r.Silent);
        Assert.Equal("poor", r.Level);
        Assert.Equal(11, new ProbeRun([10, 12, 11]).Median);
        Assert.Equal(0, new ProbeRun([7]).Jitter);
        Assert.Equal("good", Good.Level);
        Assert.Equal("fair", Sluggish.Level);
        Assert.True(Silent.Silent);
        Assert.Equal(-1, Silent.Median);
        Assert.Equal(-1, Silent.Slowest);
        Assert.Equal(-1, Silent.Jitter);
        var none = new ProbeRun([]);
        Assert.Equal(0, none.LossPercent);
        Assert.False(none.Silent);
    }

    [Theory]
    [InlineData(LinkKind.WiFi, "turn Wi-Fi on and join your network.")]
    [InlineData(LinkKind.Wired, "check the network cable is plugged in at both ends.")]
    [InlineData(LinkKind.None, "turn Wi-Fi on, or plug in the network cable.")]
    [InlineData(LinkKind.Mobile, "check flight mode is off, mobile broadband is turned on and there is a signal.")]
    [InlineData(LinkKind.Other, "connect to your network again.")]
    public void AnAdapterThatIsDown(LinkKind link, string next)
    {
        CheckVerdict v = ConnectionCheck.Judge(new CheckInput { AdapterUp = false, Link = link, RouterRun = Good });
        Assert.Equal(new CheckVerdict(ProblemPlace.Adapter, "poor", "This PC is not connected to a network.", next), v);
    }

    [Fact]
    public void NoRouterAddress()
    {
        CheckVerdict w = ConnectionCheck.Judge(Home(router: Good) with { Router = null });
        Assert.Equal(ProblemPlace.Router, w.Place);
        Assert.Equal("This PC is connected, but the router gave it no way to the internet (no router address).", w.Text);
        Assert.Equal("turn Wi-Fi off and on again; if that does not help, restart the router.", w.Next);
        CheckVerdict c = ConnectionCheck.Judge(Home(LinkKind.Wired) with { Router = "" });
        Assert.Equal("unplug the cable and plug it in again; if that does not help, restart the router.", c.Next);
    }

    [Fact]
    public void NoRouterAddressOnALinkNotKnown()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.None) with { Router = null });
        Assert.Equal(new CheckVerdict(ProblemPlace.Router, "poor",
            "This PC is connected, but the router gave it no way to the internet (no router address).",
            "disconnect and connect again; if that does not help, restart the router."), v);
    }

    [Fact]
    public void NoRouterAddressOnAnotherKindOfLink()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.Other) with { Router = null });
        Assert.Equal(new CheckVerdict(ProblemPlace.Router, "poor",
            "This PC is connected, but the far end of this PC's link gave it no way to the internet (no router address).",
            "disconnect and connect again."), v);
    }

    [Fact]
    public void NoRouterAddressOnMobileBroadband()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.Mobile) with { Router = null });
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "This PC is connected, but the mobile network gave it no way to the internet (no router address).", MobileAgain), v);
        Assert.Equal("This PC's connection: mobile broadband, no router address",
            ConnectionCheck.Report(Home(LinkKind.Mobile) with { Router = null }, v)[^1]);
    }

    private const string MobileAgain =
        "disconnect mobile broadband and connect it again; if that does not help, move this PC or its modem to where the signal "
        + "is stronger, or restart them.";

    private const string MobileSteps =
        "disconnect mobile broadband and connect it again; if it keeps happening, contact your mobile carrier and give them this "
        + "check (Copy for your provider).";

    private const string OtherSteps =
        "disconnect and connect again; if it keeps happening, contact your provider and give them this check (Copy for your provider).";

    private const string MobileSignal =
        "check the signal: move this PC or its modem to where it is stronger, or disconnect mobile broadband and connect it again.";

    [Fact]
    public void AMobileOrOtherFirstRouterThatDoesNotAnswer()
    {
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor", "The mobile network's first router is not answering.", MobileAgain),
            ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Silent, hop: Silent)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Router, "poor", "The far end of this PC's link is not answering.",
            "disconnect and connect again."), ConnectionCheck.Judge(Home(LinkKind.Other, router: Silent, hop: Silent)));
    }

    [Fact]
    public void AMobileOrOtherLineThatIsDown()
    {
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The mobile network's first router answers, but nothing past it does: the mobile network's way to the internet is down.",
            "disconnect mobile broadband and connect it again; if it stays down, contact your mobile carrier and give them this "
                + "check (Copy for your provider)."), ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Silent)));
        Assert.Equal("Nothing past the mobile network's first router answers: the mobile network's way to the internet is down.",
            ConnectionCheck.Judge(Home(LinkKind.Mobile, hop: Silent)).Text);
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The far end of this PC's link answers, but nothing past it does: the line to your provider is down.",
            "disconnect and connect again; if it stays down, contact your provider and give them this check (Copy for your provider)."),
                ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: Silent)));
        Assert.Equal("Nothing past the far end of this PC's link answers: the line to your provider is down.",
            ConnectionCheck.Judge(Home(LinkKind.Other, hop: Silent)).Text);
    }

    [Fact]
    public void AMobileOrOtherLineDownWithNoProviderRouterFound()
    {
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The mobile network's first router answers, but nothing past it does: the mobile network's way to the internet, or "
                + "the internet past it, is down.",
            "disconnect mobile broadband and connect it again; if it stays down, contact your mobile carrier and give them this "
                + "check (Copy for your provider)."), ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, target: Silent)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The far end of this PC's link answers, but nothing past it does: the line to your provider, or the internet past it, is down.",
            "disconnect and connect again; if it stays down, contact your provider and give them this check (Copy for your provider)."),
                ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, target: Silent)));
        CheckVerdict named = ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, target: Silent,
            dns: DnsResult.Resolved) with { DnsServer = "8.8.8.8" });
        Assert.Equal(new CheckVerdict(ProblemPlace.Internet, "poor",
            "Website names are found, so the mobile network's way to the internet works, but 1.1.1.1 does not answer: the problem "
                + "is further out on the internet.",
            "nothing to fix on your side. Check again later, or choose another address in Settings > Connection quality > "
                + "Measure the internet side against."), named);
    }

    [Fact]
    public void AMobileOrOtherLinkWithTheInternetPastItSilentOrSlow()
    {
        const string later =
            "nothing to fix on your side. Check again later, or choose another address in Settings > Connection quality > "
            + "Measure the internet side against.";
        Assert.Equal(new CheckVerdict(ProblemPlace.Internet, "poor",
            "The mobile network answers, but 1.1.1.1 does not: the problem is further out on the internet.",
            later), ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Good, target: Silent)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Internet, "poor",
            "The far end of this PC's link and your provider answer, but 1.1.1.1 does not: the problem is further out on the internet.",
            later), ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: Good, target: Silent)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Internet, "fair",
            "The internet past the mobile network (to 1.1.1.1) is a little slow (replies take 80 ms).",
            "nothing to fix on your side; it is often busier in the evening."),
                ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Good, target: Sluggish)));
    }

    [Fact]
    public void LossPastTheFirstRouterOnAMobileOrOtherLink()
    {
        CheckVerdict m = ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Lossy));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The mobile network past its first router is dropping replies (3 of 20 lost).", MobileSteps), m);
        // a mobile network's own private router is no second home router
        Assert.Equal(m, ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Lossy) with { Hop = "10.0.0.1" }));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from the far end of this PC's link to your provider is dropping replies (3 of 20 lost).",
            OtherSteps), ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: Lossy)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from the far end of this PC's link to the next router is dropping replies (3 of 20 lost).",
            OtherSteps), ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: Lossy) with { Hop = "192.168.0.1" }));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The connection past the mobile network's first router (to 1.1.1.1) is dropping replies (3 of 20 lost).",
            MobileSteps), ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, target: Lossy)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The connection past the far end of this PC's link (to 1.1.1.1) is dropping replies (3 of 20 lost).",
            OtherSteps), ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, target: Lossy)));
    }

    [Fact]
    public void NamesNotFoundOnAMobileOrOtherLink()
    {
        const string text = "Your connection answers, but website names are not being found (DNS).";
        Assert.Equal(new CheckVerdict(ProblemPlace.NameLookup, "poor", text, MobileSteps),
            ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Good, dns: DnsResult.Failed)));
        Assert.Equal(new CheckVerdict(ProblemPlace.NameLookup, "poor", text, OtherSteps),
            ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: Good, dns: DnsResult.Failed)));
        Assert.Equal(new CheckVerdict(ProblemPlace.NameLookup, "poor", "Website names are not being found (DNS).", MobileSteps),
            ConnectionCheck.Judge(Home(LinkKind.Mobile, dns: DnsResult.Failed)));
        Assert.Equal(new CheckVerdict(ProblemPlace.NameLookup, "poor", "Website names are not being found (DNS).", OtherSteps),
            ConnectionCheck.Judge(Home(LinkKind.Other, dns: DnsResult.Failed)));
    }

    [Fact]
    public void AMobileOrOtherLinkThatIsALittleSlow()
    {
        Assert.Equal(new CheckVerdict(ProblemPlace.Adapter, "fair",
            "Your mobile broadband connection is a little slow (replies take 80 ms).",
            MobileSignal), ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Sluggish, hop: Sluggish)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Adapter, "fair", "This PC's link to its far end is a little slow (replies take 80 ms).",
            "disconnect and connect again."), ConnectionCheck.Judge(Home(LinkKind.Other, router: Sluggish, hop: Sluggish)));
    }

    [Fact]
    public void AMobileLinkNearerInIsNamedAsTheSmallerProblem()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Sluggish, hop: Lossy));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The mobile network past its first router is dropping replies (3 of 20 lost). Nearer in, your mobile broadband connection is a "
                + "little slow (replies take 80 ms); that is a separate, smaller problem.",
            MobileSteps), v);
    }

    [Fact]
    public void AMobileOrOtherLinkNamesItsRoutersWhenGood()
    {
        Assert.Equal("Your connection is good: the mobile network's first router answered quickly, with no replies lost. The internet side "
            + "was not measured: the mobile network's routers past the first one do not answer.",
            ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good)).Text);
        Assert.Equal("Your connection is good: the far end of this PC's link answered quickly, with no replies lost. The internet side was "
            + "not measured: your provider's routers do not answer.", ConnectionCheck.Judge(Home(LinkKind.Other, router: Good)).Text);
        Assert.Equal("Your connection is good: the mobile network's first router, the mobile network's next router and 1.1.1.1 answered "
            + "quickly, with no replies lost.", ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Good, target: Good)).Text);
        Assert.Equal("Your connection is good: the mobile network's next router answered quickly, with no replies lost. The mobile "
            + "network's first router is uneven (replies vary by 115 ms on average), but replies from further out are fine, so it only "
            + "puts pings to itself last, which is normal.", ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Uneven, hop: Good)).Text);
        Assert.Equal("Your connection is good: your provider answered quickly, with no replies lost. The far end of this PC's link is "
            + "uneven (replies vary by 115 ms on average), but replies from further out are fine, so it only puts pings to "
            + "itself last, which is normal.", ConnectionCheck.Judge(Home(LinkKind.Other, router: Uneven, hop: Good)).Text);
        Assert.Equal("Your mobile broadband connection is a little slow (replies take 140 ms). That makes replies from the mobile "
            + "network's next router slow too (they take 160 ms).",
            ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Same(140), hop: Same(160))).Text);
    }

    [Fact]
    public void AnOtherLinkWithNamesFoundByAPublicDnsServer()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, target: Silent,
            dns: DnsResult.Resolved) with { DnsServer = "1.1.1.1" });
        Assert.Equal(new CheckVerdict(ProblemPlace.Internet, "poor",
            "Website names are found, so the line to your provider works, but 1.1.1.1 does not answer: the problem "
                + "is further out on the internet.",
            "nothing to fix on your side. Check again later, or choose another address in Settings > Connection quality > "
                + "Measure the internet side against."), v);
    }

    [Fact]
    public void AnOtherLinkThatMakesRepliesFurtherOutSlowToo()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.Other, router: Same(140), hop: Same(160)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Adapter, "poor",
            "This PC's link to its far end is a little slow (replies take 140 ms). That makes replies from your "
                + "provider slow too (they take 160 ms).",
            "disconnect and connect again."), v);
    }

    [Fact]
    public void ARouterSetAsideOnAMobileOrOtherLink()
    {
        var tenLost = new ProbeRun(Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? 5.0 : -1));
        const string normal = ", but replies from further out are fine, so it only puts pings to itself last, which is normal.";
        Assert.Equal("Your connection is good: the mobile network's first router and 1.1.1.1 answered quickly, with no replies lost. The "
            + "mobile network's next router is dropping replies (10 of 20 lost)" + normal,
            ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: tenLost, target: Good)).Text);
        Assert.Equal("Your connection is good: the far end of this PC's link and 1.1.1.1 answered quickly, with no replies lost. Your "
            + "provider's first router is dropping replies (10 of 20 lost)" + normal,
            ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: tenLost, target: Good)).Text);
        Assert.Equal("Your connection is good: the mobile network's first router and 1.1.1.1 answered quickly, with no replies lost. The "
            + "mobile network's next router is a little slow (replies take 80 ms)" + normal,
            ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Sluggish, target: Good) with { Hop =
            "10.0.0.1" }).Text);
        Assert.Equal("Your connection is good: the far end of this PC's link and 1.1.1.1 answered quickly, with no replies lost. The next "
            + "router is a little slow (replies take 80 ms)" + normal,
            ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: Sluggish, target: Good) with { Hop =
            "192.168.0.1" }).Text);
    }

    [Fact]
    public void AFairInternetLegOnAMobileOrOtherLink()
    {
        Assert.Equal(new CheckVerdict(ProblemPlace.Internet, "fair",
            "The internet past your provider (to 1.1.1.1) is a little slow (replies take 80 ms).",
            "nothing to fix on your side; it is often busier in the evening."),
                ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: Good, target: Sluggish)));
    }

    [Fact]
    public void StepsThatBothReconnectAreOneSentence()
    {
        // the nearer and the further step both say to reconnect; it is said once, with the rest of the further step
        CheckVerdict other = ConnectionCheck.Judge(Home(LinkKind.Other, router: Sluggish, hop: Lossy));
        Assert.Equal(OtherSteps, other.Next);
        CheckVerdict otherPoor = ConnectionCheck.Judge(Home(LinkKind.Other, router: Same(80), hop: Slow));
        Assert.Equal(OtherSteps + " Then check again.", otherPoor.Next);
        CheckVerdict mobile = ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Sluggish, hop: Slow));
        Assert.Equal("check the signal: move this PC or its modem to where it is stronger, or disconnect mobile broadband and connect it "
            + "again; if it keeps happening, contact your mobile carrier and give them this check (Copy for "
            + "your provider). Then check again.", mobile.Next);
        // a line that is down leads and a poor leg nearer in follows: the same reconnect is not repeated after it
        Assert.Equal("disconnect and connect again; if it stays down, contact your provider and give them this "
            + "check (Copy for your provider).", ConnectionCheck.Judge(Home(LinkKind.Other, router: Lossy, hop: Silent)).Next);
        Assert.Equal("check the signal: move this PC or its modem to where it is stronger, or disconnect mobile broadband and connect it "
            + "again; if it stays down, contact your mobile carrier and give them this check (Copy for your provider).",
            ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Lossy, hop: Silent)).Next);
        foreach (LinkKind link in new[] { LinkKind.Other, LinkKind.Mobile })
        {
            foreach (CheckInput input in new[] { Home(link, router: Lossy, hop: Silent), Home(link, router: Lossy, target: Silent),
                Home(link, router: Sluggish, hop: Lossy), Home(link, router: Same(80), hop: Slow),
                Home(link, router: Slow, hop: Slow, target: Silent) })
            {
                string next = ConnectionCheck.Judge(input).Next;
                // "disconnect ... connect" is one mention
                Assert.True(next.Split("connect", StringSplitOptions.None).Length <= 3, "the reconnect step is said once: " + next);
            }
        }
        // steps that really differ stay separate: a Wi-Fi leg then the router and modem
        Assert.Contains(" Then check again. If the problem nearer in remains, move closer to the router or try a cable.",
            ConnectionCheck.Judge(Home(router: Lossy, hop: Silent)).Next, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReportNamesAMobileOrOtherLinksRouters()
    {
        IReadOnlyList<string> m = ConnectionCheck.Report(Home(LinkKind.Mobile, router: Good, hop: Good),
            ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Good, hop: Good)));
        Assert.Equal("The mobile network's first router (192.168.1.1): sent 20, lost 0, slowest 5 ms, jitter <1 ms", m[1]);
        Assert.Equal("The mobile network's next router (203.0.113.1): sent 20, lost 0, slowest 5 ms, jitter <1 ms", m[2]);
        IReadOnlyList<string> o = ConnectionCheck.Report(Home(LinkKind.Other, router: Good, hop: Good),
            ConnectionCheck.Judge(Home(LinkKind.Other, router: Good, hop: Good)));
        Assert.Equal("The far end of this PC's link (192.168.1.1): sent 20, lost 0, slowest 5 ms, jitter <1 ms", o[1]);
        Assert.Equal("Your provider's first router (203.0.113.1): sent 20, lost 0, slowest 5 ms, jitter <1 ms", o[2]);
    }

    [Fact]
    public void NothingMeasured()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: new ProbeRun([])));
        Assert.Equal(new CheckVerdict(ProblemPlace.None, "", "Nothing could be measured.", "check again in a minute."), v);
    }

    [Fact]
    public void ARouterThatDoesNotAnswer()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Silent, hop: Silent));
        Assert.Equal(ProblemPlace.Router, v.Place);
        Assert.Equal("poor", v.Level);
        Assert.Equal("Your router is not answering.", v.Text);
        Assert.Equal("restart the router: turn it off, wait 30 seconds and turn it on again.", v.Next);
    }

    [Fact]
    public void ARouterThatIgnoresPingsIsLeftOut()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Silent, hop: Good));
        Assert.Equal(ProblemPlace.None, v.Place);
        Assert.Equal("Your connection is good: your provider answered quickly, with no replies lost.", v.Text);
        CheckVerdict t = ConnectionCheck.Judge(Home(router: Silent, target: Good));
        Assert.Equal(ProblemPlace.None, t.Place);
        CheckVerdict d = ConnectionCheck.Judge(Home(router: Silent, hop: Good, dns: DnsResult.Resolved) with { DnsServer = "192.168.1.1" });
        Assert.Equal(ProblemPlace.None, d.Place);
        Assert.Equal("good", d.Level);
    }

    [Fact]
    public void WiFiDroppingReplies()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Lossy, hop: Lossy));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor", "Your Wi-Fi to the router is dropping replies (3 of 20 lost).",
            "move closer to the router or try a cable."), v);
        CheckVerdict b = ConnectionCheck.Judge(Home(router: Lossy) with { WiFiBand = "2.4 GHz" });
        Assert.Equal("move closer to the router, join its 5 GHz network if it has one, or try a cable.", b.Next);
        CheckVerdict f = ConnectionCheck.Judge(Home(router: Lossy) with { WiFiBand = "5 GHz" });
        Assert.Equal("move closer to the router or try a cable.", f.Next);
    }

    [Fact]
    public void ACableThatIsUneven()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.Wired, router: Uneven, hop: Uneven));
        Assert.Equal(new CheckVerdict(ProblemPlace.Cable, "poor", "Your cable to the router is uneven (replies vary by 115 ms on average).",
            "try another cable, or another socket on the router."), v);
    }

    [Fact]
    public void AnUnknownLinkThatIsSlow()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.None, router: Slow, hop: Slow));
        Assert.Equal(new CheckVerdict(ProblemPlace.Adapter, "poor",
            "The link between this PC and the router is slow (replies take 200 ms).",
            "if this PC uses Wi-Fi, move closer to the router; if it uses a cable, try another one."), v);
    }

    [Fact]
    public void AMobileLinkThatIsSlow()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.Mobile, router: Slow, hop: Slow));
        Assert.Equal(new CheckVerdict(ProblemPlace.Adapter, "poor", "Your mobile broadband connection is slow (replies take 200 ms).",
            "check the signal: move this PC or its modem to where it is stronger, or disconnect mobile broadband and connect it again."),
                v);
    }

    [Fact]
    public void AnOtherLinkThatIsSlow()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(LinkKind.Other, router: Slow, hop: Slow));
        Assert.Equal(new CheckVerdict(ProblemPlace.Adapter, "poor", "This PC's link to its far end is slow (replies take 200 ms).",
            "disconnect and connect again."), v);
        Assert.Equal("This PC's connection: another kind of connection (not Wi-Fi or a cable), router 192.168.1.1",
            ConnectionCheck.Report(Home(LinkKind.Other), v)[^1]);
    }

    [Fact]
    public void TheLineToTheProviderIsDown()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Good, hop: Silent));
        Assert.Equal(ProblemPlace.Provider, v.Place);
        Assert.Equal("Your router answers, but nothing past it does: the line to your provider is down.", v.Text);
        Assert.Equal("check the router's internet light and restart the router and modem; if it stays down, contact your provider and give "
            + "them this check (Copy for your provider).", v.Next);
        Assert.Equal(ProblemPlace.Provider, ConnectionCheck.Judge(Home(router: Good, hop: Silent, target: Silent)).Place);
    }

    [Fact]
    public void AProviderRouterThatIgnoresPingsIsLeftOut()
    {
        Assert.Equal(ProblemPlace.None, ConnectionCheck.Judge(Home(router: Good, hop: Silent, target: Good)).Place);
        Assert.Equal(ProblemPlace.None,
            ConnectionCheck.Judge(Home(router: Good, hop: Silent, dns: DnsResult.Resolved) with { DnsServer = "1.1.1.1" }).Place);
    }

    [Fact]
    public void LossAtTheProvider()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Good, hop: Lossy, target: Lossy));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from your router to your provider is dropping replies (3 of 20 lost).",
            "restart the router and modem; if it keeps happening, contact your provider and give them this "
                + "check (Copy for your provider)."), v);
        CheckVerdict cg = ConnectionCheck.Judge(Home(router: Good, hop: Lossy) with { Hop = "100.64.0.1" });
        Assert.Equal(v.Text, cg.Text);                              // the provider's own shared-address router
    }

    [Fact]
    public void LossAtASecondRouter()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Good, hop: Slow) with { Hop = "192.168.0.1" });
        Assert.Equal(ProblemPlace.Provider, v.Place);
        Assert.Equal("The link from your router to the next router (a second router, or your provider's modem) "
            + "is slow (replies take 200 ms).", v.Text);
        Assert.Equal("restart both routers; if it keeps happening, contact your provider and give them this "
            + "check (Copy for your provider).", v.Next);
    }

    [Fact]
    public void TheWiderInternet()
    {
        CheckVerdict silent = ConnectionCheck.Judge(Home(router: Good, hop: Good, target: Silent));
        Assert.Equal(ProblemPlace.Internet, silent.Place);
        Assert.Equal("Your router and your provider answer, but 1.1.1.1 does not: the problem is further out on the internet.",
            silent.Text);
        Assert.Equal("nothing to fix at home. Check again later, or choose another address in Settings > Connection quality > "
            + "Measure the internet side against.", silent.Next);
        CheckVerdict lossy = ConnectionCheck.Judge(Home(router: Good, hop: Good, target: Lossy));
        Assert.Equal(new CheckVerdict(ProblemPlace.Internet, "poor",
            "The internet past your provider (to 1.1.1.1) is dropping replies (3 of 20 lost).", silent.Next), lossy);
        CheckVerdict fair = ConnectionCheck.Judge(Home(router: Good, hop: Good, target: Sluggish));
        Assert.Equal(new CheckVerdict(ProblemPlace.Internet, "fair",
            "The internet past your provider (to 1.1.1.1) is a little slow (replies take 80 ms).",
            "nothing to fix at home; it is often busier in the evening."), fair);
        CheckVerdict unnamed = ConnectionCheck.Judge(Home(router: Good, hop: Good, target: Silent) with { Target = null });
        Assert.Contains("but the address you chose does not", unnamed.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingPastTheRouterWithNoProviderRouterFound()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Good, target: Silent));
        Assert.Equal(ProblemPlace.Provider, v.Place);
        Assert.Equal("Your router answers, but nothing past it does: the line to your provider, or the internet past it, is down.", v.Text);
        Assert.Equal("restart the router and modem; if it stays down, contact your provider and give them this "
            + "check (Copy for your provider).", v.Next);
    }

    [Fact]
    public void NamesNotFound()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Good, hop: Good, dns: DnsResult.Failed));
        Assert.Equal(new CheckVerdict(ProblemPlace.NameLookup, "poor",
            "Your connection answers, but website names are not being found (DNS).",
            "restart the router; if it keeps happening, contact your provider and give them this check (Copy for your provider)."), v);
        CheckVerdict alone = ConnectionCheck.Judge(Home(dns: DnsResult.Failed));
        Assert.Equal("Website names are not being found (DNS).", alone.Text);
        // the nearest problem first
        Assert.Equal(ProblemPlace.WiFi, ConnectionCheck.Judge(Home(router: Lossy, dns: DnsResult.Failed)).Place);
        // a poor lookup before a fair leg
        Assert.Equal(ProblemPlace.NameLookup, ConnectionCheck.Judge(Home(router: Sluggish, dns: DnsResult.Failed)).Place);
    }

    [Fact]
    public void ALittleSlowNearby()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Sluggish, hop: Sluggish));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "fair", "Your Wi-Fi to the router is a little slow (replies take 80 ms).",
            "move closer to the router or try a cable."), v);
        var fairLoss = new ProbeRun([.. Enumerable.Repeat(5.0, 39), -1]);     // 2.5%: fair
        Assert.Equal("Your Wi-Fi to the router is dropping replies (1 of 40 lost).", ConnectionCheck.Judge(Home(router: fairLoss)).Text);
        var fairJitter = new ProbeRun(Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? 5.0 : 30.0));
        Assert.Equal("Your Wi-Fi to the router is uneven (replies vary by 25 ms on average).",
            ConnectionCheck.Judge(Home(router: fairJitter)).Text);
        Assert.Equal(ProblemPlace.Provider, ConnectionCheck.Judge(Home(router: Good, hop: Sluggish)).Place);
    }

    [Fact]
    public void ALineDownFurtherOutLeadsAndAPoorLegNearerInFollows()
    {
        // a Wi-Fi losing 3 of 20 cannot explain 20 of 20 lost further out: the line leads, the Wi-Fi is the smaller problem
        const string wifi = " Nearer in, your Wi-Fi to the router is dropping replies (3 of 20 lost); that is a separate, smaller problem.";
        const string thenWiFi = " Then check again. If the problem nearer in remains, move closer to the router or try a cable.";
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Lossy, hop: Silent));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "Your router answers, but nothing past it does: the line to your provider is down." + wifi,
            "check the router's internet light and restart the router and modem; if it stays down, contact your provider and give them "
                + "this check (Copy for your provider)." + thenWiFi), v);
        Assert.Equal(v, ConnectionCheck.Judge(Home(router: Lossy, hop: Silent, target: Silent)));
        CheckVerdict noHop = ConnectionCheck.Judge(Home(router: Lossy, target: Silent));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "Your router answers, but nothing past it does: the line to your provider, or the internet past it, is down." + wifi,
            "restart the router and modem; if it stays down, contact your provider and give them this check (Copy for your provider)."
                + thenWiFi), noHop);
        CheckVerdict past = ConnectionCheck.Judge(Home(router: Good, hop: Lossy, target: Silent));
        Assert.Equal("The line from your router to your provider is dropping replies (3 of 20 lost). Further out it is "
            + "worse: 1.1.1.1 does not answer.", past.Text);
        // nothing to do at home about the internet past it
        Assert.Equal("restart the router and modem; if it keeps happening, contact your provider and give them this "
            + "check (Copy for your provider).", past.Next);
    }

    [Fact]
    public void AGoodConnection()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Good, hop: Good));
        Assert.Equal(new CheckVerdict(ProblemPlace.None, "good",
            "Your connection is good: the router and your provider answered quickly, with no replies lost.", ""), v);
        CheckVerdict all = ConnectionCheck.Judge(Home(router: Good, hop: Good, target: Good, dns: DnsResult.Resolved));
        Assert.Equal("Your connection is good: the router, your provider and 1.1.1.1 answered quickly, with no replies lost.", all.Text);
        CheckVerdict local = ConnectionCheck.Judge(Home(router: Good));
        Assert.Equal("Your connection is good: the router answered quickly, with no replies lost. The internet side was not measured: your "
            + "provider's routers do not answer.", local.Text);
        Assert.Equal("to measure it, choose a public server in Settings > Connection quality > Measure the internet side "
            + "against (it then sees the pings).", local.Next);
    }

    [Fact]
    public void TheReportForTheProvider()
    {
        CheckInput input = Home(router: Good, hop: Lossy, target: Silent,
            dns: DnsResult.Resolved) with { WiFiBand = "5 GHz", LinkBitsPerSecond = 866_700_000 };
        CheckVerdict v = ConnectionCheck.Judge(input);
        string[] expected =
        [
            "The line from your router to your provider is dropping replies (3 of 20 lost). Further out it is worse: 1.1.1.1 does not "
                + "answer. Next: restart the router and modem; if it keeps happening, contact your provider and give them this "
                + "check (Copy for your provider).",
            "The router (192.168.1.1): sent 20, lost 0, slowest 5 ms, jitter <1 ms",
            "Your provider's first router (203.0.113.1): sent 20, lost 3, slowest 5 ms, jitter <1 ms",
            "The address you chose (1.1.1.1): sent 20, lost 20, no answer",
            "Website names (DNS): found",
            "This PC's connection: Wi-Fi (5 GHz), link speed 867 Mbps, router 192.168.1.1",
        ];
        Assert.Equal(expected, ConnectionCheck.Report(input, v));
        Assert.Equal(string.Join("\r\n", expected), ConnectionCheck.CopyText(input, v));
    }

    [Fact]
    public void TheReportLeavesOutWhatWasNotDone()
    {
        CheckInput cable = Home(LinkKind.Wired, router: Good, dns: DnsResult.Failed);
        IReadOnlyList<string> r = ConnectionCheck.Report(cable, ConnectionCheck.Judge(cable));
        Assert.Equal("Your provider's first router: not measured", r[2]);
        Assert.Equal("Website names (DNS): not found", r[3]);
        Assert.Equal("This PC's connection: cable, router 192.168.1.1", r[4]);
        Assert.Equal(5, r.Count);
        var good = new CheckVerdict(ProblemPlace.None, "good", "Fine.", "");
        Assert.Equal("Fine.", ConnectionCheck.Report(Home(router: Good), good)[0]);
        Assert.Equal("This PC's connection: Wi-Fi, router 192.168.1.1", ConnectionCheck.Report(Home(), good)[^1]);
        Assert.Equal("This PC's connection: connected, no router address",
            ConnectionCheck.Report(Home(LinkKind.None) with { Router = null }, good)[^1]);
        Assert.Equal("This PC's connection: not connected", ConnectionCheck.Report(new CheckInput(), good)[^1]);
        Assert.Equal("The router: not measured", ConnectionCheck.Report(new CheckInput(), good)[1]);
    }

    [Theory]
    [InlineData(0L, "")]
    [InlineData(500_000L, "500 kbps")]
    [InlineData(866_700_000L, "867 Mbps")]
    [InlineData(1_000_000_000L, "1 Gbps")]
    [InlineData(2_500_000_000L, "2.5 Gbps")]
    [InlineData(999_999_999L, "1 Gbps")]
    [InlineData(999_499_999L, "999 Mbps")]
    [InlineData(999_999L, "1 Mbps")]
    [InlineData(999_499L, "999 kbps")]
    public void LinkSpeeds(long bits, string text) => Assert.Equal(text, ConnectionCheck.FormatLinkSpeed(bits));

    [Fact]
    public void OneLostReplyAloneIsFair()
    {
        var one = new ProbeRun([.. Enumerable.Repeat(5.0, 19), -1]);
        Assert.Equal(5, one.LossPercent);
        Assert.Equal(1, one.RatedLoss);
        Assert.Equal("fair", one.Level);
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "fair", "Your Wi-Fi to the router is dropping replies (1 of 20 lost).",
            "nothing to do yet: check again later, and if replies keep being lost, move closer to the router or try a cable."),
                ConnectionCheck.Judge(Home(router: one)));
        Assert.Equal("poor", new ProbeRun([.. Enumerable.Repeat(5.0, 18), -1, -1]).Level);     // two lost
        Assert.Equal("poor", new ProbeRun([5, 5, 5, 5, -1]).Level);                          // one of only five
        Assert.Equal("poor", new ProbeRun([.. Enumerable.Repeat(200.0, 19), -1]).Level);      // still slow
        Assert.Equal("Your Wi-Fi to the router is slow (replies take 200 ms).",
            ConnectionCheck.Judge(Home(router: new ProbeRun([.. Enumerable.Repeat(200.0, 19), -1]))).Text);
    }

    [Fact]
    public void NonNumbersAreLost()
    {
        var r = new ProbeRun([5, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 7]);
        Assert.Equal(5, r.Sent);
        Assert.Equal(3, r.Lost);
        Assert.Equal(6, r.Median);
        Assert.Equal(7, r.Slowest);
        Assert.Equal(2, r.Jitter);
    }

    [Fact]
    public void TheRoutersOwnDnsDoesNotShowTheLineWorks()
    {
        CheckInput atRouter = Home(router: Good, hop: Silent, dns: DnsResult.Resolved) with { DnsServer = "192.168.1.1" };
        CheckVerdict v = ConnectionCheck.Judge(atRouter);
        Assert.Equal(ProblemPlace.Provider, v.Place);
        Assert.Equal("Your router answers, but nothing past it does: the line to your provider is down.", v.Text);
        // a DNS server at home
        Assert.Equal(ProblemPlace.Provider, ConnectionCheck.Judge(atRouter with { DnsServer = "192.168.1.53" }).Place);
        Assert.Equal(ProblemPlace.Provider, ConnectionCheck.Judge(atRouter with { DnsServer = null }).Place);            // not known
        // behind the provider's own NAT
        Assert.Equal(ProblemPlace.Provider, ConnectionCheck.Judge(atRouter with { DnsServer = "100.64.0.53" }).Place);
        Assert.Equal(ProblemPlace.None, ConnectionCheck.Judge(atRouter with { DnsServer = "1.1.1.1" }).Place);
        CheckVerdict quiet = ConnectionCheck.Judge(Home(router: Silent, hop: Silent,
            dns: DnsResult.Resolved) with { DnsServer = "192.168.1.1" });
        // it found the name, so it is up
        Assert.Equal("Your router answers, but nothing past it does: the line to your provider is down.", quiet.Text);
    }

    [Fact]
    public void TroubleTheLegsAfterDoNotShareIsSetAside()
    {
        var sixLost = new ProbeRun([.. Enumerable.Repeat(5.0, 14), -1, -1, -1, -1, -1, -1]);
        CheckVerdict r = ConnectionCheck.Judge(Home(router: sixLost, hop: Good));
        Assert.Equal(new CheckVerdict(ProblemPlace.None, "good",
            "Your connection is good: your provider answered quickly, with no replies lost. The router is dropping replies (6 of 20 lost), "
                + "but replies from further out are fine, so it only puts pings to itself last, which is normal.",
            ""), r);
        var tenLost = new ProbeRun(Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? 5.0 : -1));
        CheckVerdict h = ConnectionCheck.Judge(Home(router: Good, hop: tenLost, target: Good));
        Assert.Equal(ProblemPlace.None, h.Place);
        Assert.Equal("Your connection is good: the router and 1.1.1.1 answered quickly, with no replies lost. Your provider's first router "
            + "is dropping replies (10 of 20 lost), but replies from further out are fine, so it only puts pings to "
            + "itself last, which is normal.", h.Text);
        CheckVerdict second = ConnectionCheck.Judge(Home(router: Good, hop: Sluggish, target: Good) with { Hop = "192.168.0.1" });
        Assert.EndsWith(" The next router (a second router, or your provider's modem) is a little slow (replies take 80 ms), but replies "
            + "from further out are fine, so it only puts pings to itself last, which is normal.", second.Text, StringComparison.Ordinal);
        Assert.Equal(ProblemPlace.None, ConnectionCheck.Judge(Home(router: Slow, hop: Good)).Place);
        Assert.Equal(ProblemPlace.None, ConnectionCheck.Judge(Home(router: Sluggish, hop: Good)).Place);
        CheckVerdict further = ConnectionCheck.Judge(Home(router: sixLost, hop: Good, target: Lossy));
        Assert.Equal(ProblemPlace.Internet, further.Place);
        Assert.Equal("The internet past your provider (to 1.1.1.1) is dropping replies (3 of 20 lost). The router is dropping replies (6 "
            + "of 20 lost), but replies from further out are fine, so it only puts pings to itself last, which is normal.", further.Text);
        // shared further out: it begins at the Wi-Fi
        Assert.Equal(ProblemPlace.WiFi, ConnectionCheck.Judge(Home(router: sixLost, hop: Sluggish)).Place);
    }

    [Fact]
    public void PingsBlockedWhileNamesAreFound()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Silent, hop: Silent, target: Silent,
            dns: DnsResult.Resolved) with { DnsServer = "8.8.8.8" });
        Assert.Equal(new CheckVerdict(ProblemPlace.None, "",
            "Website names are found, so the connection works, but no ping was answered, so its quality could not be measured.",
            "if this PC uses a firewall or VPN, check that it lets pings through."), v);
        CheckVerdict local = ConnectionCheck.Judge(Home(router: Silent, dns: DnsResult.Resolved) with { DnsServer = "192.168.1.1" });
        Assert.Equal(new CheckVerdict(ProblemPlace.None, "",
            "Website names are found, but no ping was answered, so the connection could not be measured.",
            "if this PC uses a firewall or VPN, check that it lets pings through."), local);
        CheckVerdict untimed = ConnectionCheck.Judge(Home(dns: DnsResult.Resolved) with { DnsServer = "8.8.8.8" });
        Assert.Equal(new CheckVerdict(ProblemPlace.None, "", "Website names are found, but nothing was timed.",
            "check again in a minute."), untimed);
        // a lookup that may not have left the router proves nothing
        Assert.Equal("Your router is not answering.", ConnectionCheck.Judge(Home(router: Silent, dns: DnsResult.Resolved)).Text);
    }

    [Fact]
    public void NoClaimThatTheRouterAnswersWhenItWasNotMeasured()
    {
        CheckVerdict hop = ConnectionCheck.Judge(Home(hop: Silent));
        Assert.Equal("Nothing past your router answers: the line to your provider is down.", hop.Text);
        CheckVerdict target = ConnectionCheck.Judge(Home(target: Silent));
        Assert.Equal(ProblemPlace.Provider, target.Place);
        Assert.Equal("Nothing past your router answers: the line to your provider, or the internet past it, is down.", target.Text);
        CheckVerdict past = ConnectionCheck.Judge(Home(router: Silent, hop: Good, target: Silent));
        Assert.Equal("Your provider answers, but 1.1.1.1 does not: the problem is further out on the internet.", past.Text);
    }

    [Fact]
    public void WithNoProviderRouterTheTargetLegIsTheLinePastTheRouter()
    {
        var fiveLost = new ProbeRun([.. Enumerable.Repeat(5.0, 15), -1, -1, -1, -1, -1]);
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Good, target: fiveLost));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The connection past your router (to 1.1.1.1) is dropping replies (5 of 20 lost).",
            "restart the router and modem; if it keeps happening, contact your provider and give them this "
                + "check (Copy for your provider)."), v);
        CheckVerdict fair = ConnectionCheck.Judge(Home(router: Good, target: Sluggish));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "fair",
            "The connection past your router (to 1.1.1.1) is a little slow (replies take 80 ms).", v.Next), fair);
        // a provider router that ignores pings tells nothing
        Assert.Equal(ProblemPlace.Provider, ConnectionCheck.Judge(Home(router: Good, hop: Silent, target: fiveLost)).Place);
        CheckVerdict named = ConnectionCheck.Judge(Home(router: Good, target: Silent,
            dns: DnsResult.Resolved) with { DnsServer = "1.1.1.1" });
        Assert.Equal(ProblemPlace.Internet, named.Place);
        Assert.Equal("Website names are found, so the line to your provider works, but 1.1.1.1 does not answer: the problem "
            + "is further out on the internet.", named.Text);
    }

    [Fact]
    public void TheProblemBeginsWhereLossBegins()
    {
        var one = new ProbeRun([.. Enumerable.Repeat(5.0, 19), -1]);
        var fiveLost = new ProbeRun([.. Enumerable.Repeat(5.0, 15), -1, -1, -1, -1, -1]);
        const string providerNext =
            "restart the router and modem; if it keeps happening, contact your provider and give them this check (Copy for your provider).";
        CheckVerdict v = ConnectionCheck.Judge(Home(router: one, hop: fiveLost));   // one lost reply nearer in is not where loss begins
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from your router to your provider is dropping replies (5 of 20 lost). Nearer in, your Wi-Fi to the router lost one "
                + "reply of 20, which a sound connection can do.",
            providerNext), v);
        // delay nearer in, loss further out: the loss begins at the provider
        CheckVerdict slow = ConnectionCheck.Judge(Home(router: Sluggish, hop: Lossy));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from your router to your provider is dropping replies (3 of 20 lost). Nearer in, your Wi-Fi to the router is a "
                + "little slow (replies take 80 ms); that is a separate, smaller problem.",
            providerNext), slow);
        CheckVerdict down = ConnectionCheck.Judge(Home(router: Sluggish, hop: Silent));
        Assert.Equal(ProblemPlace.Provider, down.Place);                                   // a line that is down outweighs it
        Assert.Equal("Your router answers, but nothing past it does: the line to your provider is down.", down.Text);
        // fair all the way: the failed lookup first
        Assert.Equal(ProblemPlace.NameLookup, ConnectionCheck.Judge(Home(router: Sluggish, hop: Sluggish, dns: DnsResult.Failed)).Place);
        // poor further out: the legs first
        Assert.Equal(ProblemPlace.Provider, ConnectionCheck.Judge(Home(router: one, hop: fiveLost, dns: DnsResult.Failed)).Place);
    }

    // jitter 25 ms: fair, normal for Wi-Fi
    private static ProbeRun FairJitter => new(Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? 5.0 : 30.0));

    [Fact]
    public void AFairLegNearerInWithAnotherTroubleDoesNotTakeTheVerdict()
    {
        var sixLost = new ProbeRun([.. Enumerable.Repeat(5.0, 14), -1, -1, -1, -1, -1, -1]);
        CheckVerdict v = ConnectionCheck.Judge(Home(router: FairJitter, hop: sixLost) with { WiFiBand = "2.4 GHz" });
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from your router to your provider is dropping replies (6 of 20 lost). Nearer in, your Wi-Fi to the router is uneven "
                + "(replies vary by 25 ms on average); that is a separate, smaller problem.",
            "restart the router and modem; if it keeps happening, contact your provider and give them this "
                + "check (Copy for your provider)."), v);
        CheckVerdict second = ConnectionCheck.Judge(Home(router: FairJitter, hop: sixLost) with { Hop = "192.168.0.1" });
        Assert.Equal(ProblemPlace.Provider, second.Place);
        Assert.Equal("restart both routers; if it keeps happening, contact your provider and give them this "
            + "check (Copy for your provider).", second.Next);
        CheckVerdict past = ConnectionCheck.Judge(Home(router: Good, hop: FairJitter, target: sixLost));
        Assert.Equal(ProblemPlace.Internet, past.Place);
        Assert.StartsWith("The internet past your provider (to 1.1.1.1) is dropping replies (6 of 20 lost). Nearer in, the line from your "
            + "router to your provider is uneven", past.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameTroubleNearerInIsWhereItBegins()
    {
        const string farNext =
            " Then check again. If the problem further out remains, restart the router and modem; if it keeps happening, contact your "
            + "provider and give them this check (Copy for your provider).";
        CheckVerdict jitter = ConnectionCheck.Judge(Home(router: FairJitter, hop: Uneven));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is uneven (replies vary by 25 ms on average). Further out it is worse: the line from your router to "
                + "your provider is uneven (replies vary by 115 ms on average).",
            "move closer to the router or try a cable." + farNext), jitter);
        CheckVerdict delay = ConnectionCheck.Judge(Home(router: Sluggish, hop: Slow));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is a little slow (replies take 80 ms). Further out it is worse: the line from your router to your "
                + "provider is slow (replies take 200 ms).",
            "move closer to the router or try a cable." + farNext), delay);
        var lossyAndUneven = new ProbeRun(Enumerable.Range(0, 20).Select(i => i % 5 == 4 ? -1 : i % 2 == 0 ? 5.0 : 120.0));
        // it begins where the shared trouble does, and names that one, then its own loss
        CheckVerdict both = ConnectionCheck.Judge(Home(router: FairJitter, hop: lossyAndUneven));
        Assert.Equal(ProblemPlace.WiFi, both.Place);
        Assert.Contains("Further out it is worse: the line from your router to your provider is uneven (replies vary by 92 ms on average) "
            + "and is dropping replies (4 of 20 lost).", both.Text, StringComparison.Ordinal);
        CheckVerdict beyond = ConnectionCheck.Judge(Home(router: Sluggish, hop: Slow, target: Silent));
        Assert.Equal("Your Wi-Fi to the router is a little slow (replies take 80 ms). Further out it is worse: the line from your router "
            + "to your provider is slow (replies take 200 ms). Beyond that, 1.1.1.1 does not answer.", beyond.Text);
        // the provider's step, but none for the internet past it
        Assert.Equal("move closer to the router or try a cable." + farNext, beyond.Next);
        CheckVerdict internet = ConnectionCheck.Judge(Home(router: Good, hop: Sluggish, target: Slow));
        Assert.Equal(ProblemPlace.Provider, internet.Place);
        Assert.Equal("restart the router and modem; if it keeps happening, contact your provider and give them this check (Copy for "
            + "your provider). Then check again.", internet.Next);
    }

    private static ProbeRun Lost(int n, double ms = 5) => new([.. Enumerable.Repeat(ms, 20 - n), .. Enumerable.Repeat(-1.0, n)]);

    private static ProbeRun Swinging(double high) => new(Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? 5.0 : high));   // jitter high - 5

    private const string WiFiNext = "move closer to the router or try a cable.";

    private const string ThenProvider =
        " Then check again. If the problem further out remains, restart the router and modem; if it keeps happening, contact your provider "
        + "and give them this check (Copy for your provider).";

    [Fact]
    public void APoorLegFurtherOutWithMoreLossOfItsOwnIsNamedWithItsStep()
    {
        const string providerLoses =
            " Further out it is worse: the line from your router to your provider is dropping replies (6 of 20 lost).";
        // a path losing 10% would lose 6 or more of 20 about one time in 90: the provider loses replies of its own
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Lost(2), hop: Lost(6)));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is dropping replies (2 of 20 lost)." + providerLoses, WiFiNext + ThenProvider), v);
        CheckVerdict twice = ConnectionCheck.Judge(Home(router: Lost(6), hop: Lost(12)));   // 12 or more at 30%: about one time in 200
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is dropping replies (6 of 20 lost). Further out it is worse: the line from your router to your "
                + "provider is dropping replies (12 of 20 lost).",
            WiFiNext + ThenProvider), twice);
        CheckVerdict jitter = ConnectionCheck.Judge(Home(router: Swinging(70), hop: Lost(6)));   // another trouble further out
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is uneven (replies vary by 65 ms on average)." + providerLoses, WiFiNext + ThenProvider), jitter);
        CheckVerdict slow = ConnectionCheck.Judge(Home(router: Slow, hop: Lost(10)));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is slow (replies take 200 ms). Further out it is worse: the line from your router to your provider "
                + "is dropping replies (10 of 20 lost).",
            WiFiNext + ThenProvider), slow);
        CheckVerdict band = ConnectionCheck.Judge(Home(router: Lost(2), hop: Lost(6)) with { WiFiBand = "2.4 GHz" });
        Assert.Equal("move closer to the router, join its 5 GHz network if it has one, or try a cable." + ThenProvider, band.Next);
        CheckVerdict second = ConnectionCheck.Judge(Home(router: Lost(2), hop: Lost(6)) with { Hop = "192.168.0.1" });
        Assert.Equal("Your Wi-Fi to the router is dropping replies (2 of 20 lost). Further out it is worse: the link from your router to "
            + "the next router (a second router, or your provider's modem) is dropping replies (6 of 20 lost).", second.Text);
        Assert.Equal(WiFiNext
            + " Then check again. If the problem further out remains, restart both routers; if it keeps happening, contact your provider "
            + "and give them this check (Copy for your provider).", second.Next);
    }

    [Fact]
    public void LossFurtherOutThatTheWiFiAccountsForIsNotPutOnTheProvider()
    {
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor", "Your Wi-Fi to the router is dropping replies (6 of 20 lost).", WiFiNext),
            ConnectionCheck.Judge(Home(router: Lost(6), hop: Lost(6))));
        // 8 or more at 30%: about one time in 4
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor", "Your Wi-Fi to the router is dropping replies (6 of 20 lost).", WiFiNext),
            ConnectionCheck.Judge(Home(router: Lost(6), hop: Lost(8))));
        // 3 or more at 10%: about one time in 3
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor", "Your Wi-Fi to the router is dropping replies (2 of 20 lost).", WiFiNext),
            ConnectionCheck.Judge(Home(router: Lost(2), hop: Lost(3))));
    }

    [Fact]
    public void BeyondTheProvidersOwnLossTheInternetIsNamedToo()
    {
        const string text =
            "Your Wi-Fi to the router is dropping replies (2 of 20 lost). Further out it is worse: the line from your router to your "
            + "provider is dropping replies (6 of 20 lost).";
        CheckVerdict down = ConnectionCheck.Judge(Home(router: Lost(2), hop: Lost(6), target: Silent));
        // no step for the internet past it
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor", text + " Beyond that, 1.1.1.1 does not answer.", WiFiNext + ThenProvider),
            down);
        CheckVerdict lossy = ConnectionCheck.Judge(Home(router: Lost(2), hop: Lost(6), target: Lost(12)));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            text + " Beyond that, the internet past your provider (to 1.1.1.1) is dropping replies (12 of 20 lost).",
            WiFiNext + ThenProvider), lossy);
        // the provider loses no more than the Wi-Fi
        CheckVerdict shared = ConnectionCheck.Judge(Home(router: Lost(6), hop: Lost(6), target: Silent));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is dropping replies (6 of 20 lost). Further out it is worse: 1.1.1.1 does not answer.",
            WiFiNext), shared);
    }

    [Fact]
    public void APoorInternetPastAGoodProviderIsNamed()
    {
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Lost(2), hop: Good, target: Lost(6)));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is dropping replies (2 of 20 lost). Further out it is worse: the internet past your provider (to "
                + "1.1.1.1) is dropping replies (6 of 20 lost).",
            WiFiNext + " Then check again."), v);
        // with no provider router found, that leg is the line past the router
        CheckVerdict noHop = ConnectionCheck.Judge(Home(router: Lost(2), target: Lost(6)));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is dropping replies (2 of 20 lost). Further out it is worse: the connection past your router (to "
                + "1.1.1.1) is dropping replies (6 of 20 lost).",
            WiFiNext + ThenProvider), noHop);
        CheckVerdict fromHop = ConnectionCheck.Judge(Home(router: Good, hop: Lossy, target: Lost(12)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from your router to your provider is dropping replies (3 of 20 lost). Further out it is worse: the internet past "
                + "your provider (to 1.1.1.1) is dropping replies (12 of 20 lost).",
            "restart the router and modem; if it keeps happening, contact your provider and give them this check (Copy for "
                + "your provider). Then check again."), fromHop);
    }

    [Fact]
    public void DelayOrJitterFurtherOutIsTheProvidersOnlyWhenItAddsAtLeastTheFairLimit()
    {
        CheckVerdict slower = ConnectionCheck.Judge(Home(router: Slow, hop: Same(400)));   // 200 ms more
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is slow (replies take 200 ms). Further out it is worse: the line from your router to your provider "
                + "is slow (replies take 400 ms).",
            WiFiNext + ThenProvider), slower);
        // 30 ms more
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor", "Your Wi-Fi to the router is slow (replies take 200 ms).", WiFiNext),
            ConnectionCheck.Judge(Home(router: Slow, hop: Same(230))));
        CheckVerdict uneven = ConnectionCheck.Judge(Home(router: Swinging(70), hop: Swinging(120)));   // 50 ms more
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is uneven (replies vary by 65 ms on average). Further out it is worse: the line from your router to "
                + "your provider is uneven (replies vary by 115 ms on average).",
            WiFiNext + ThenProvider), uneven);
        // 10 ms more
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor", "Your Wi-Fi to the router is uneven (replies vary by 65 ms on average).",
            WiFiNext), ConnectionCheck.Judge(Home(router: Swinging(70), hop: Swinging(80))));
    }

    [Fact]
    public void APoorFigureFurtherOutThatAFairLegNearerInAccountsForIsPutDownToIt()
    {
        CheckVerdict slow = ConnectionCheck.Judge(Home(router: Same(140), hop: Same(160)));   // the provider adds 20 ms
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is a little slow (replies take 140 ms). That makes replies from your "
                + "provider slow too (they take 160 ms).",
            WiFiNext), slow);
        CheckVerdict uneven = ConnectionCheck.Judge(Home(router: Swinging(50), hop: Swinging(60)));   // 45 ms, then 55 ms
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is uneven (replies vary by 45 ms on average). That makes replies from your provider uneven too "
                + "(they vary by 55 ms on average).",
            WiFiNext), uneven);
        CheckVerdict second = ConnectionCheck.Judge(Home(router: Same(140), hop: Same(160)) with { Hop = "192.168.0.1" });
        Assert.Equal("Your Wi-Fi to the router is a little slow (replies take 140 ms). That makes replies from the next "
            + "router slow too (they take 160 ms).", second.Text);
        CheckVerdict down = ConnectionCheck.Judge(Home(router: Same(140), hop: Same(160), target: Silent));
        Assert.Equal("Your Wi-Fi to the router is a little slow (replies take 140 ms). That makes replies from your provider slow too "
            + "(they take 160 ms). Further out it is worse: 1.1.1.1 does not answer.", down.Text);
        Assert.Equal(WiFiNext, down.Next);
    }

    [Fact]
    public void OneLostReplyGetsALightNextStep()
    {
        var one = new ProbeRun([.. Enumerable.Repeat(5.0, 19), -1]);
        CheckVerdict hop = ConnectionCheck.Judge(Home(router: Good, hop: one));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "fair",
            "The line from your router to your provider is dropping replies (1 of 20 lost).",
            "nothing to do yet: check again later, and if replies keep being lost, restart the router and modem; if it keeps happening, "
                + "contact your provider and give them this check (Copy for your provider)."), hop);
        Assert.Equal("nothing to fix at home; it is often busier in the evening.",
            ConnectionCheck.Judge(Home(router: Good, hop: Good, target: one)).Next);
        CheckVerdict real = ConnectionCheck.Judge(Home(router: one, hop: Sluggish));   // a fair leg with real trouble comes first
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "fair",
            "The line from your router to your provider is a little slow (replies take 80 ms). Nearer in, your Wi-Fi to the router lost "
                + "one reply of 20, which a sound connection can do.",
            "restart the router and modem; if it keeps happening, contact your provider and give them this "
                + "check (Copy for your provider)."), real);
        var oneAndSlow = new ProbeRun([.. Enumerable.Repeat(80.0, 19), -1]);
        CheckVerdict both = ConnectionCheck.Judge(Home(router: oneAndSlow));
        Assert.Equal("Your Wi-Fi to the router is a little slow (replies take 80 ms).", both.Text);   // the delay, not the one lost reply
        Assert.Equal("move closer to the router or try a cable.", both.Next);
    }

    [Fact]
    public void LossIsSetAsideOnlyWhenTheLegsAfterClearlyDoNotShareIt()
    {
        var twoLost = new ProbeRun([.. Enumerable.Repeat(5.0, 18), -1, -1]);
        var threeLost = new ProbeRun([.. Enumerable.Repeat(5.0, 17), -1, -1, -1]);
        // a path losing 10% loses nothing of 20 one time in eight
        CheckVerdict v = ConnectionCheck.Judge(Home(router: twoLost, hop: Good));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor", "Your Wi-Fi to the router is dropping replies (2 of 20 lost).",
            "move closer to the router or try a cable."), v);
        // nothing of 40: about one time in 70
        Assert.Equal(ProblemPlace.None, ConnectionCheck.Judge(Home(router: twoLost, hop: Good, target: Good)).Place);
        // 15%: nothing of 20 about one time in 26
        Assert.Equal(ProblemPlace.None, ConnectionCheck.Judge(Home(router: threeLost, hop: Good)).Place);
        // one lost reply: it cannot tell
        Assert.Equal(ProblemPlace.WiFi,
            ConnectionCheck.Judge(Home(router: new ProbeRun([.. Enumerable.Repeat(5.0, 19), -1]), hop: Good)).Place);
        // jitter a later good leg does not share is never the path's
        Assert.Equal(ProblemPlace.None, ConnectionCheck.Judge(Home(router: Uneven, hop: Good)).Place);
    }

    [Fact]
    public void AnIPv6DnsServerProvesNothing()
    {
        CheckInput v6 = Home(router: Good, hop: Silent, dns: DnsResult.Resolved) with { DnsServer = "2001:4860:4860::8888" };
        Assert.Equal(ProblemPlace.Provider, ConnectionCheck.Judge(v6).Place);   // the router may hand out its own global IPv6 address
    }

    [Fact]
    public void OneLostReplyNearerInNeverHidesLossFurtherOut()
    {
        // one lost reply alone is not loss, so the provider's loss is weighed against none nearer in
        const string wifi = "Your Wi-Fi to the router is a little slow (replies take 140 ms).";
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Lost(1, 140), hop: Lost(3, 160)));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            wifi + " Further out it is worse: the line from your router to your provider is dropping replies (3 of 20 lost).",
            WiFiNext + ThenProvider), v);
        Assert.Equal(v, ConnectionCheck.Judge(Home(router: Same(140), hop: Lost(3, 160))));   // the same as with no reply lost nearer in
        CheckVerdict two = ConnectionCheck.Judge(Home(router: Lost(1, 140), hop: Lost(2, 160)));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            wifi + " Further out it is worse: the line from your router to your provider is dropping replies (2 of 20 lost).",
            WiFiNext + ThenProvider), two);
        CheckVerdict beyond = ConnectionCheck.Judge(Home(router: Lost(1, 140), hop: Lost(3, 160), target: Silent));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            wifi
                + " Further out it is worse: the line from your router to your provider is dropping replies (3 of 20 lost). Beyond "
                + "that, 1.1.1.1 does not answer.",
            WiFiNext + ThenProvider), beyond);
        CheckVerdict poor = ConnectionCheck.Judge(Home(router: Lost(1, 200), hop: Lost(3, 210)));   // the same with a poor Wi-Fi
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is slow (replies take 200 ms). Further out it is worse: the line from your router to your provider "
                + "is dropping replies (3 of 20 lost).",
            WiFiNext + ThenProvider), poor);
    }

    [Fact]
    public void LossOfItsOwnFurtherOutIsNamedAfterTheTroubleItShares()
    {
        // the Wi-Fi's delay begins the provider's, which adds 80 ms and loss of its own: both are named
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Sluggish, hop: Lost(6, 160)));
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is a little slow (replies take 80 ms). Further out it is worse: the line from your router to your "
                + "provider is slow (replies take 160 ms) and is dropping replies (6 of 20 lost).",
            WiFiNext + ThenProvider), v);
        // the delay is the Wi-Fi's, the loss is not
        CheckVerdict lossOnly = ConnectionCheck.Judge(Home(router: Same(140), hop: Lost(6, 160)));
        Assert.Equal("Your Wi-Fi to the router is a little slow (replies take 140 ms). Further out it is worse: the line from your router "
            + "to your provider is dropping replies (6 of 20 lost).", lossOnly.Text);
        CheckVerdict slowOnly = ConnectionCheck.Judge(Home(router: Sluggish, hop: Same(160)));   // no loss: only the delay
        Assert.Equal("Your Wi-Fi to the router is a little slow (replies take 80 ms). Further out it is worse: the line from your router "
            + "to your provider is slow (replies take 160 ms).", slowOnly.Text);
    }

    [Fact]
    public void AFairLegNearerInThanWhereItBeginsIsNamed()
    {
        const string providerNext =
            "restart the router and modem; if it keeps happening, contact your provider and give them this check (Copy for your provider).";
        const string unevenWiFi =
            " Nearer in, your Wi-Fi to the router is uneven (replies vary by 25 ms on average); that is a separate, smaller problem.";
        // the delay begins at the provider; the Wi-Fi's jitter is another, smaller problem
        CheckVerdict v = ConnectionCheck.Judge(Home(router: FairJitter, hop: Sluggish, target: Slow));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from your router to your provider is a little slow (replies take 80 ms). Further out it is worse: the internet past "
                + "your provider (to 1.1.1.1) is slow (replies take 200 ms)." + unevenWiFi,
            providerNext + " Then check again."), v);
        // the internet adds only 40 ms
        CheckVerdict accounted = ConnectionCheck.Judge(Home(router: FairJitter, hop: Same(120), target: Same(160)));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            "The line from your router to your provider is a little slow (replies take 120 ms). That makes replies from "
                + "1.1.1.1 slow too (they take 160 ms)." + unevenWiFi,
            providerNext), accounted);
        CheckVerdict one = ConnectionCheck.Judge(Home(router: Lost(1), hop: Sluggish, target: Slow));
        Assert.EndsWith(" Nearer in, your Wi-Fi to the router lost one reply of 20, which a sound connection can do.",
            one.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALineDownLeadsWhateverIsNearerIn()
    {
        const string down = "Your router answers, but nothing past it does: the line to your provider is down.";
        const string downNext =
            "check the router's internet light and restart the router and modem; if it stays down, contact your provider and give them "
            + "this check (Copy for your provider).";
        CheckVerdict v = ConnectionCheck.Judge(Home(router: Lost(2), hop: Silent, target: Silent));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            down + " Nearer in, your Wi-Fi to the router is dropping replies (2 of 20 lost); that is a separate, smaller problem.",
            downNext + " Then check again. If the problem nearer in remains, " + WiFiNext), v);
        // one lost reply nearer in: only the line
        CheckVerdict one = ConnectionCheck.Judge(Home(router: Lost(1), hop: Silent, target: Silent));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor", down, downNext), one);
        CheckVerdict slow = ConnectionCheck.Judge(Home(LinkKind.Wired, router: Slow, hop: Silent));
        Assert.Equal(new CheckVerdict(ProblemPlace.Provider, "poor",
            down + " Nearer in, your cable to the router is slow (replies take 200 ms); that is a separate, smaller problem.",
            downNext + " Then check again. If the problem nearer in remains, try another cable, or another socket on the router."), slow);
        // with a public DNS server finding names, the line works: an address that does not answer is out on the internet
        CheckVerdict named = ConnectionCheck.Judge(Home(router: Lost(2), target: Silent,
            dns: DnsResult.Resolved) with { DnsServer = "8.8.8.8" });
        Assert.Equal(new CheckVerdict(ProblemPlace.WiFi, "poor",
            "Your Wi-Fi to the router is dropping replies (2 of 20 lost). Further out it is worse: 1.1.1.1 does not answer.",
            WiFiNext), named);
    }
}
