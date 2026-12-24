// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Core.Tests;

/// <summary>"Check connection" on mobile broadband and on a link of another kind.</summary>
public sealed class ConnectionCheckLinkTests : ConnectionCheckTestBase
{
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
}
