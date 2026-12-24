// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>An allowance for one network only.</summary>
public sealed class NetworkUsageTests : IDisposable
{
    private static readonly NetworkIdentity Hotspot = new("Phone hotspot", "aa:bb:cc:dd:ee:01");
    private static readonly NetworkIdentity Home = new("Home", "aa:bb:cc:dd:ee:02");
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public NetworkUsageTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    [Fact]
    public void ANetworkIsKnownByItsProfileNameThenItsGateway()
    {
        Assert.Equal("Phone hotspot", Hotspot.Key);
        Assert.Equal("Phone hotspot", new NetworkIdentity("  Phone hotspot ", null).Key);
        Assert.True(Hotspot.Matches("PHONE HOTSPOT"));                      // the name, without regard to case
        Assert.True(new NetworkIdentity("Phone hotspot", "11-22-33-44-55-66").Matches(Hotspot.Key));   // another gateway, the same profile
        var unnamed = new NetworkIdentity(" ", "aabb.ccdd.ee03");
        Assert.Equal("gateway AA-BB-CC-DD-EE-03", unnamed.Key);
        Assert.Equal("Unnamed network (AA-BB-CC-DD-EE-03)", unnamed.Name);
        Assert.True(unnamed.Matches(new NetworkIdentity(null, "AA:BB:CC:DD:EE:03").Key));
        var none = new NetworkIdentity(null, null);
        Assert.False(none.IsKnown);
        Assert.Equal("", none.Key);
        Assert.Equal("Unknown network", none.Name);
        Assert.False(none.Matches(""));                                     // an unknown network is never the chosen one
    }

    [Theory]
    [InlineData("aa:bb:cc:dd:ee:ff", "AA-BB-CC-DD-EE-FF")]
    [InlineData("AA-BB-CC-DD-EE-FF", "AA-BB-CC-DD-EE-FF")]
    [InlineData("aabbccddeeff", "AA-BB-CC-DD-EE-FF")]
    [InlineData(" fe80::1 ", "FE80::1")]                                    // not a hardware address: kept as given
    [InlineData("", "")]
    [InlineData(null, "")]
    public void GatewayAddresses(string? given, string normal) => Assert.Equal(normal, NetworkIdentity.NormalGateway(given));

    [Fact]
    public void EachNetworkCountsOnlyItsOwnBytesPerDay()
    {
        var u = new NetworkUsage();
        u.Add(Hotspot, 2e9, 1e9, 0, 0, new DateTime(2026, 11, 5, 9, 0, 0));
        u.Add(Hotspot, 1e9, 0, 0, 0, new DateTime(2026, 11, 5, 23, 59, 0));
        u.Add(Home, 50e9, 5e9, 0, 0, new DateTime(2026, 11, 5, 12, 0, 0));
        u.Add(new NetworkIdentity(null, null), 9e9, 9e9, 0, 0, new DateTime(2026, 11, 5));   // not known: left out
        u.Add(Hotspot, 4e9, 0, 1e9, 0, new DateTime(2026, 11, 6, 0, 0, 1));
        Assert.Equal([3e9, 1e9, 0, 0], u.Days("phone hotspot")["2026-11-05"]);
        Assert.Equal([4e9, 0, 1e9, 0], u.Days(Hotspot.Key)["2026-11-06"]);
        Assert.Equal([50e9, 5e9, 0, 0], u.Days("Home")["2026-11-05"]);
        Assert.Empty(u.Days("Office"));
        Assert.Empty(u.Days(null));
        Assert.Equal(2, u.Networks.Count);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-5e9)]
    public void AReadingThatIsNotAFigureCountsAsNothingAndTheFileStillSaves(double bad)
    {
        var u = new NetworkUsage();
        var day = new DateTime(2026, 11, 5);
        u.Add(Hotspot, 1e9, 2e9, 3e9, 4e9, day);
        u.Add(Hotspot, bad, 1, 0, 0, day);
        u.Add(Hotspot, 0, bad, 1, 0, day);
        u.Add(Hotspot, 0, 0, bad, 1, day);
        u.Add(Hotspot, 1, 0, 0, bad, day);
        Assert.Equal([1e9 + 1, 2e9 + 1, 3e9 + 1, 4e9 + 1], u.Days(Hotspot.Key)["2026-11-05"]);
        var back = new NetworkUsage();
        back.Import(u.ToJson());
        Assert.Equal(u.Days(Hotspot.Key), back.Days(Hotspot.Key));
    }

    [Fact]
    public void ATotalPastTheLargestNumberStillSaves()
    {
        var u = new NetworkUsage();
        u.Import("{\"v\":1,\"networks\":{\"A\":{\"days\":{\"2026-11-01\":[1e308,2,3,4],\"2026-11-01\":[1e308,2,3,4]}}}}");
        Assert.Equal([double.MaxValue, 4, 6, 8], u.Days("A")["2026-11-01"]);
        var back = new NetworkUsage();
        back.Import(u.ToJson());
        Assert.Equal(u.Days("A"), back.Days("A"));
    }

    [Fact]
    public void ANameWithHalfACharacterIsKeptInAFormAFileCanHold()
    {
        var cut = new NetworkIdentity("Phone \ud83d", null);       // an emoji cut in two
        Assert.Equal("Phone \ufffd", cut.Key);
        Assert.Equal("Phone \ufffd", cut.Name);
        Assert.Equal("Phone \ud83d\ude00", new NetworkIdentity("Phone \ud83d\ude00", null).Name);    // a whole one is left alone
        var u = new NetworkUsage();
        u.Add(cut, 1e9, 0, 0, 0, new DateTime(2026, 11, 5));
        var back = new NetworkUsage();
        back.Import(u.ToJson());
        Assert.Equal(u.Days(cut.Key), back.Days(cut.Key));
        // the half itself in the text
        Assert.Throws<InvalidDataException>(() => back.Import(u.ToJson().Replace("\\uFFFD", "\ud83d", StringComparison.Ordinal)));
        UsageCorrection c = u.Correction(cut.Key, 12, 1, true, new DateTime(2026, 11, 10));
        Assert.Equal(c, UsageCorrection.FromJson(c.ToJson()));
    }

    [Fact]
    public void TheAllowanceOnOneNetworkCountsItAloneAndSaysSo()
    {
        var u = new NetworkUsage();
        u.Add(Hotspot, 10e9, 2e9, 0, 0, new DateTime(2026, 11, 3));
        u.Add(Home, 300e9, 30e9, 0, 0, new DateTime(2026, 11, 3));
        u.Add(Hotspot, 1e9, 0, 0, 0, new DateTime(2026, 10, 31));             // the period before
        AllowanceStatus s = u.Status("Phone hotspot", 20, 1, true, new DateTime(2026, 11, 10))!;
        Assert.Equal(12e9, s.Used);
        Assert.Equal(60, s.Percent);
        Assert.Equal("Phone hotspot", s.Network);
        Assert.Equal("Data allowance on Phone hotspot: 12 GB of 20 GB used (60%), starts again 1 Dec", s.Text(20));
        Assert.Null(u.Status("Phone hotspot", 0, 1, true, new DateTime(2026, 11, 10)));   // off until a limit is set
        Assert.Equal(0, u.Status("Office", 20, 1, true, new DateTime(2026, 11, 10))!.Used);
        Assert.Equal("Data allowance: 0 KB of 20 GB used (0%), starts again 1 Dec",
            // all networks: no name
            Allowance.Status(new Dictionary<string, double[]>(), 20, 1, true, new DateTime(2026, 11, 10))!.Text(20));
    }

    [Fact]
    public void TheServiceRuleAndTheCorrectionWorkOnOneNetworkToo()
    {
        var u = new NetworkUsage();
        u.Add(Hotspot, 10e9, 0, 4e9, 0, new DateTime(2026, 11, 3));
        Assert.Equal(6e9, u.Status(Hotspot.Key, 20, 1, false, new DateTime(2026, 11, 10))!.Used);
        UsageCorrection c = UsageCorrection.Create(u.Days(Hotspot.Key), 15, 1, true, new DateTime(2026, 11, 10), Hotspot.Key);
        u.Add(Hotspot, 1e9, 0, 0, 0, new DateTime(2026, 11, 11));
        AllowanceStatus s = u.Status(Hotspot.Key, 20, 1, true, new DateTime(2026, 11, 11), c)!;
        Assert.Equal(16e9, s.Used);
        Assert.Equal("Phone hotspot", s.Network);
        Assert.Same(c, s.Correction);
    }

    [Fact]
    public void ACorrectionCountsOnlyOnTheNetworkAndRuleItWasMadeFor()
    {
        var u = new NetworkUsage();
        u.Add(Hotspot, 10e9, 0, 4e9, 0, new DateTime(2026, 11, 3));
        u.Add(Home, 100e9, 0, 0, 0, new DateTime(2026, 11, 3));
        var now = new DateTime(2026, 11, 10);
        // made for all networks: not for the hotspot's own allowance
        UsageCorrection all = UsageCorrection.Create(new Dictionary<string, double[]> { ["2026-11-03"] = [110e9, 0, 4e9, 0] },
            120, 1, true, now);
        AllowanceStatus s = u.Status(Hotspot.Key, 20, 1, true, now, all)!;
        Assert.Equal(10e9, s.Used);
        Assert.Null(s.Correction);
        // made for the hotspot: for it, not for Home, and not once the service is left out
        UsageCorrection mine = u.Correction("phone hotspot", 15, 1, true, now);
        Assert.Equal("phone hotspot", mine.NetworkKey);
        Assert.Equal(10e9, mine.CountedBytes);
        Assert.Equal(15e9, u.Status(Hotspot.Key, 20, 1, true, now, mine)!.Used);
        Assert.Null(u.Status(Home.Key, 200, 1, true, now, mine)!.Correction);
        Assert.Null(u.Status(Hotspot.Key, 20, 1, false, now, mine)!.Correction);
        Assert.Equal(6e9, u.Status(Hotspot.Key, 20, 1, false, now, mine)!.Used);
        Assert.Null(Allowance.Status(u.Days(Hotspot.Key), 20, 1, true, now, mine)!.Correction);   // as all networks: not it
    }

    [Fact]
    public void DaysHandsOutACopy()
    {
        var u = new NetworkUsage();
        u.Add(Hotspot, 1e9, 0, 0, 0, new DateTime(2026, 11, 3));
        IReadOnlyDictionary<string, double[]> days = u.Days(Hotspot.Key);
        days["2026-11-03"][0] = 99e9;
        Assert.IsNotType<Dictionary<string, double[]>>(days);                     // cannot be cast back and changed
        Assert.Equal(1e9, u.Days(Hotspot.Key)["2026-11-03"][0]);
        Assert.Equal(1e9, u.Status(Hotspot.Key, 20, 1, true, new DateTime(2026, 11, 3))!.Used);
    }

    [Fact]
    public void KeysThatAreOneNetworkAreMergedNotReplaced()
    {
        var u = new NetworkUsage();
        u.Import("{\"v\":1,\"networks\":{" +
                 "\"Cafe\":{\"name\":\"Cafe\",\"days\":{\"2026-11-01\":[1,2,3,4]}}," +
                 "\"CAFE\":{\"name\":\"CAFE\",\"days\":{\"2026-11-01\":[10,20,30,40],\"2026-11-02\":[5,0,0,0]}}," +
                 "\" cafe \":{\"name\":\"cafe\",\"days\":{\"2026-11-02\":[1,0,0,0]}}}}");
        Assert.Single(u.Networks);
        Assert.Equal("Cafe", u.NameOf("cafe"));                                  // the first one's name
        Assert.Equal([11, 22, 33, 44], u.Days("cafe")["2026-11-01"]);
        Assert.Equal([6, 0, 0, 0], u.Days("cafe")["2026-11-02"]);
    }

    [Fact]
    public void OnlyRealDaysInAsciiDigitsAreRead()
    {
        var u = new NetworkUsage();
        u.Import("{\"v\":1,\"networks\":{\"A\":{\"name\":\"A\",\"days\":{" +
                 "\"2026-11-01\":[1,0,0,0],\"2026-02-30\":[1,0,0,0],\"2026-11-02\\n\":[1,0,0,0],"
                     + "\"\\u0662\\u0660\\u0662\\u0666-\\u0661\\u0661-\\u0660\\u0663\":[1,0,0,0]}}}}");
        Assert.Equal(["2026-11-01"], u.Days("A").Keys);
    }

    [Fact]
    public void TheNameKeptIsTheLatestSpelling()
    {
        var u = new NetworkUsage();
        u.Add(new NetworkIdentity("phone hotspot", null), 1, 0, 0, 0, new DateTime(2026, 11, 3));
        u.Add(Hotspot, 1, 0, 0, 0, new DateTime(2026, 11, 4));
        Assert.Equal("Phone hotspot", u.NameOf("PHONE HOTSPOT"));
        Assert.Equal("Office", u.NameOf("Office"));                              // never seen: the key itself
        Assert.Single(u.Networks);
    }

    [Fact]
    public void TheChoiceListsTheMostRecentlyUsedFirst()
    {
        var u = new NetworkUsage();
        u.Add(Home, 1, 0, 0, 0, new DateTime(2026, 11, 1));
        u.Add(Hotspot, 1, 0, 0, 0, new DateTime(2026, 11, 9));
        u.Add(new NetworkIdentity("Cafe", null), 1, 0, 0, 0, new DateTime(2026, 11, 1));
        Assert.Equal(["Phone hotspot", "Cafe", "Home"], u.Networks.Select(n => n.Name));
        Assert.Equal(new KnownNetwork("Phone hotspot", "Phone hotspot", "2026-11-09"), u.Networks[0]);
        Assert.Equal("All networks", NetworkAllowance.AppliesTo("", u));
        Assert.Equal("All networks", NetworkAllowance.AppliesTo(null, u));
        Assert.Equal("Phone hotspot", NetworkAllowance.AppliesTo("phone hotspot", u));
    }

    [Fact]
    public void WhetherItIsCountingNow()
    {
        Assert.Equal("Counting now: this PC is on Phone hotspot", NetworkAllowance.NowLine("Phone hotspot", "Phone hotspot", Hotspot));
        Assert.Equal("Not counting now: this PC is on Home, not Phone hotspot",
            NetworkAllowance.NowLine("Phone hotspot", "Phone hotspot", Home));
        Assert.Equal("Not counting now: this PC's network is not known",
            NetworkAllowance.NowLine("Phone hotspot", "Phone hotspot", new NetworkIdentity("", "")));
        Assert.Equal("Not counting now: this PC's network is not known", NetworkAllowance.NowLine("Phone hotspot", "Phone hotspot", null));
        Assert.Equal("", NetworkAllowance.NowLine("", "All networks", Home));     // all networks: nothing to say
    }

    [Fact]
    public void DaysOlderThan400GoAndEmptyNetworksWithThem()
    {
        var u = new NetworkUsage();
        u.Add(Home, 1, 0, 0, 0, new DateTime(2025, 1, 1));
        u.Add(Hotspot, 1, 0, 0, 0, new DateTime(2025, 1, 1));
        u.Add(Hotspot, 1, 0, 0, 0, new DateTime(2026, 11, 1));
        u.Limit(new DateTime(2026, 11, 10));
        Assert.Single(u.Networks);
        Assert.Equal(["2026-11-01"], u.Days(Hotspot.Key).Keys);
    }

    [Fact]
    public void ItIsKeptAsJsonAndReadBack()
    {
        var u = new NetworkUsage();
        u.Add(Hotspot, 1.4, 2, 3, 4, new DateTime(2026, 11, 2));
        u.Add(Hotspot, 1e12, 0, 0, 0, new DateTime(2026, 11, 1));
        u.Add(new NetworkIdentity(null, "aabbccddee03"), 5, 6, 7, 8, new DateTime(2026, 11, 1));
        string json = u.ToJson();
        Assert.Equal("{\"v\":1,\"networks\":{\"Phone hotspot\":{\"name\":\"Phone "
            + "hotspot\",\"days\":{\"2026-11-01\":[1000000000000,0,0,0],\"2026-11-02\":[1,2,3,4]}}," +
                     "\"gateway AA-BB-CC-DD-EE-03\":{\"name\":\"Unnamed network "
                         + "(AA-BB-CC-DD-EE-03)\",\"days\":{\"2026-11-01\":[5,6,7,8]}}}}", json);
        var back = new NetworkUsage();
        back.Import(json);
        Assert.Equal(json, back.ToJson());
        Assert.Equal("Unnamed network (AA-BB-CC-DD-EE-03)", back.NameOf("gateway aa-bb-cc-dd-ee-03"));
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal(json, back.ToJson());
    }

    [Fact]
    public void BadEntriesAreSkipped()
    {
        var u = new NetworkUsage();
        u.Import("{\"v\":1,\"networks\":{" +
                 "\"A\":{\"name\":\"\",\"days\":{\"2026-11-01\":[1,2,3,4],\"1 Nov\":[1,2,3,4],\"2026-11-02\":[1,2,3],\"2026-11-03\":[1,-2,"
                     + "3,4],\"2026-11-04\":[1,\"2\",3,4]}}," +
                 "\"B\":{\"name\":\"B\",\"days\":{}},\"C\":[],\" \":{\"days\":{\"2026-11-01\":[1,2,3,4]}}}}");
        Assert.Equal(["A"], u.Networks.Select(n => n.Name));                     // a blank name falls back to the key
        Assert.Equal(["2026-11-01"], u.Days("A").Keys);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"v\":2,\"networks\":{}}")]
    [InlineData("{\"v\":\"1\",\"networks\":{}}")]
    // half a character in the key
    [InlineData("{\"v\":1,\"networks\":{\"\\ude00\":{\"days\":{\"2026-11-01\":[1,2,3,4]}}}}")]
    [InlineData("{\"v\":1,\"networks\":{\"A\":{\"name\":\"\\ude00\",\"days\":{\"2026-11-01\":[1,2,3,4]}}}}")]     // and in the name
    public void TextThatIsNotSuchAFileThrowsAndChangesNothing(string text)
    {
        var u = new NetworkUsage();
        u.Add(Hotspot, 1, 0, 0, 0, new DateTime(2026, 11, 1));
        Assert.Throws<InvalidDataException>(() => u.Import(text));
        Assert.Single(u.Networks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ABlankNetworkKeyIsRefusedNotTakenForAllNetworks(string? key)
    {
        var u = new NetworkUsage();
        u.Add(Hotspot, 10e9, 0, 0, 0, new DateTime(2026, 11, 3));
        var now = new DateTime(2026, 11, 10);
        Assert.ThrowsAny<ArgumentException>(() => u.Status(key!, 20, 1, true, now));
        Assert.ThrowsAny<ArgumentException>(() => u.Correction(key!, 15, 1, true, now));
    }
}
