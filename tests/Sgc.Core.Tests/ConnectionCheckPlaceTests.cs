// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Core.Tests;

/// <summary>"Check connection" with trouble in more than one place: which is named first, and which is put down to another.</summary>
public sealed class ConnectionCheckPlaceTests : ConnectionCheckTestBase
{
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
