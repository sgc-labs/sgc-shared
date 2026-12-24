// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>The one-time correction that matches the provider's count.</summary>
public sealed class UsageCorrectionTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public UsageCorrectionTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    private static Dictionary<string, double[]> Days() => new()
    {
        ["2026-11-01"] = [4e9, 1e9, 0, 0, 0, 0],
        ["2026-11-05"] = [3e9, 0, 2e9, 0, 0, 0],
        ["2026-10-31"] = [99e9, 0, 0, 0, 0, 0],      // the period before
    };

    [Fact]
    public void ItRemembersWhatWasCountedWhenItWasMade()
    {
        var at = new DateTime(2026, 11, 5, 14, 20, 0);
        UsageCorrection c = UsageCorrection.Create(Days(), 12, 1, true, at);
        Assert.Equal(new DateTime(2026, 11, 1), c.PeriodStart);
        Assert.Equal(at, c.SetAt);
        Assert.Equal(12e9, c.ProviderBytes);
        Assert.Equal(8e9, c.CountedBytes);
        Assert.Equal(4e9, c.Offset);
        Assert.Equal(6e9, UsageCorrection.Create(Days(), 12, 1, false, at).CountedBytes);   // the service left out, as the allowance counts
    }

    [Fact]
    public void TheAllowanceIsTheProvidersFigurePlusWhatWasCountedSince()
    {
        Dictionary<string, double[]> days = Days();
        var at = new DateTime(2026, 11, 5, 14, 20, 0);
        UsageCorrection c = UsageCorrection.Create(days, 12, 1, true, at);
        days["2026-11-05"][0] += 1e9;                                   // later the same day
        days["2026-11-06"] = [2.5e9, 0, 0, 0, 0, 0];
        AllowanceStatus s = Allowance.Status(days, 50, 1, true, new DateTime(2026, 11, 6, 9, 0, 0), c)!;
        Assert.Equal(15.5e9, s.Used);
        Assert.Equal(31, s.Percent);
        Assert.Same(c, s.Correction);
        Assert.Equal("Corrected to your provider's 12 GB on 5 Nov 14:20, plus 3.5 GB counted since", s.CorrectionText);
        Assert.StartsWith("Data allowance: 15.5 GB of 50 GB used (31%)", s.Text(50), StringComparison.Ordinal);
        // the pace uses the corrected figure: 15.5 GB in 5.375 days is about 87 in 30
        Assert.Equal("On pace for about 87 of 50 GB  ·  about 1.4 GB a day left", s.Pace(new DateTime(2026, 11, 6, 9, 0, 0)));
    }

    [Fact]
    public void AProviderFigureBelowTheCountTakesOffNeverBelowZero()
    {
        var at = new DateTime(2026, 11, 5, 12, 0, 0);
        UsageCorrection c = UsageCorrection.Create(Days(), 2, 1, true, at);
        Assert.Equal(-6e9, c.Offset);
        Assert.Equal(2e9, Allowance.Status(Days(), 50, 1, true, at, c)!.Used);
        Assert.Equal(0, c.Apply(1e9));                                  // history trimmed under it: zero, not negative
        Assert.Equal("Corrected to your provider's 2 GB on 5 Nov 12:00, plus 0 KB counted since", c.Text(1e9));
    }

    [Theory]
    [InlineData(123.45, "123.45 GB")]
    [InlineData(1234.5, "1,234.5 GB")]
    [InlineData(0.75, "0.75 GB")]
    [InlineData(0, "0 GB")]
    [InlineData(123.456, "123.45 GB")]     // two decimals from 1 GB up, cut
    [InlineData(0.12345, "0.1234 GB")]     // more below 1 GB, cut too
    public void TheProvidersFigureShowsAsItWasTypedCutToWhatFits(double typed, string shown)
    {
        UsageCorrection c = UsageCorrection.Create(Days(), typed, 1, true, new DateTime(2026, 11, 5, 14, 20, 0));
        Assert.Equal("Corrected to your provider's " + shown + " on 5 Nov 14:20, plus 0 KB counted since", c.Text(c.ProviderBytes));
    }

    [Fact]
    public void ItClearsAtTheResetDay()
    {
        UsageCorrection c = UsageCorrection.Create(Days(), 12, 1, true, new DateTime(2026, 11, 5));
        Assert.True(c.AppliesTo(new DateTime(2026, 11, 1)));
        Assert.False(c.AppliesTo(new DateTime(2026, 12, 1)));
        var days = new Dictionary<string, double[]> { ["2026-12-01"] = [1e9, 0, 0, 0, 0, 0] };
        AllowanceStatus s = Allowance.Status(days, 50, 1, true, new DateTime(2026, 12, 1, 8, 0, 0), c)!;
        Assert.Equal(1e9, s.Used);
        Assert.Null(s.Correction);
        Assert.Equal("", s.CorrectionText);
        Assert.Null(Allowance.Status(Days(), 50, 15, true, new DateTime(2026, 11, 20), c)!.Correction);   // a new reset day drops it too
    }

    [Fact]
    public void WithoutOneNothingChanges()
    {
        AllowanceStatus s = Allowance.Status(Days(), 50, 1, true, new DateTime(2026, 11, 6))!;
        Assert.Equal(8e9, s.Used);
        Assert.Null(s.Correction);
        Assert.Equal("", s.CorrectionText);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AFigureThatCannotBeRightIsRefused(double gb) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => UsageCorrection.Create(Days(), gb, 1, true, new DateTime(2026, 11, 5)));

    [Fact]
    public void ZeroIsAFigure() => Assert.Equal(0, UsageCorrection.Create(Days(), 0, 1, true, new DateTime(2026, 11, 5)).ProviderBytes);

    [Fact]
    public void CountedRunsFromTheStartDayToTodayBothIncluded()
    {
        Dictionary<string, double[]> days = Days();
        days["2026-11-06"] = [1, 1];                                     // too short to be a day record
        Assert.Equal(8e9, Allowance.Counted(days, new DateTime(2026, 11, 1, 18, 0, 0), new DateTime(2026, 11, 6), true));
        Assert.Equal(3e9, Allowance.Counted(days, new DateTime(2026, 11, 5), new DateTime(2026, 11, 5), true));
        Assert.Equal(0, Allowance.Counted(days, new DateTime(2026, 11, 7), new DateTime(2026, 11, 6), true));
    }

    [Fact]
    public void ItIsKeptAsJsonAndReadBack()
    {
        var c = new UsageCorrection(new DateTime(2026, 11, 1), new DateTime(2026, 11, 5, 14, 20, 7), 12.5e9, 8e9, "", true);
        string json = c.ToJson();
        Assert.Equal("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":12500000000,"
            + "\"countedBytes\":8000000000,\"networkKey\":\"\",\"countService\":true}", json);
        Assert.Equal(c, UsageCorrection.FromJson(json));
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");      // a comma for the decimal point changes nothing
        Assert.Equal(json, c.ToJson());
        // a network's name may hold anything: it is escaped, and read back the same
        var n = new UsageCorrection(new DateTime(2026, 11, 15), new DateTime(2026, 12, 14, 23, 59, 59), 1e9, 0, " Café \"5G\" \\ ", false);
        Assert.Equal("Café \"5G\" \\", n.NetworkKey);
        Assert.Contains(",\"countService\":false}", n.ToJson(), StringComparison.Ordinal);
        Assert.Equal(n, UsageCorrection.FromJson(n.ToJson()));
    }

    [Fact]
    public void ItAppliesOnlyToWhatItWasMeasuredAgainst()
    {
        var at = new DateTime(2026, 11, 5, 14, 20, 0);
        UsageCorrection c = UsageCorrection.Create(Days(), 12, 1, true, at);
        Assert.Equal("", c.NetworkKey);
        Assert.True(c.CountService);
        Assert.True(c.AppliesTo(new DateTime(2026, 11, 1), null, true));
        Assert.True(c.AppliesTo(new DateTime(2026, 11, 1), " ", true));
        Assert.False(c.AppliesTo(new DateTime(2026, 11, 1), "Phone hotspot", true));
        Assert.False(c.AppliesTo(new DateTime(2026, 11, 1), "", false));
        // the service setting changed after it was made: the count it remembers is for the other rule, so it is dropped
        AllowanceStatus s = Allowance.Status(Days(), 50, 1, false, new DateTime(2026, 11, 6), c)!;
        Assert.Equal(6e9, s.Used);
        Assert.Null(s.Correction);
        Assert.Equal("", s.CorrectionText);
        UsageCorrection one = UsageCorrection.Create(Days(), 12, 1, true, at, "Phone hotspot");
        Assert.True(one.AppliesTo(new DateTime(2026, 11, 1), "PHONE HOTSPOT", true));     // networks match without regard to case
        // a network's correction is not for all networks
        Assert.Null(Allowance.Status(Days(), 50, 1, true, new DateTime(2026, 11, 6), one)!.Correction);
    }

    [Fact]
    public void ACorrectionInAPeriodWithNoRecordsIsTheProvidersFigure()
    {
        var empty = new Dictionary<string, double[]>();
        var at = new DateTime(2026, 11, 5, 14, 20, 0);
        UsageCorrection c = UsageCorrection.Create(empty, 7, 1, true, at);
        Assert.Equal(0, c.CountedBytes);
        Assert.Equal(7e9, c.Offset);
        AllowanceStatus s = Allowance.Status(empty, 50, 1, true, new DateTime(2026, 11, 6), c)!;
        Assert.Equal(7e9, s.Used);
        Assert.Equal(14, s.Percent);
        Assert.Equal("Corrected to your provider's 7 GB on 5 Nov 14:20, plus 0 KB counted since", s.CorrectionText);
        empty["2026-11-06"] = [1e9, 0, 0, 0];
        Assert.Equal(8e9, Allowance.Status(empty, 50, 1, true, new DateTime(2026, 11, 6), c)!.Used);
    }

    [Theory]
    [InlineData("2026-10-31T23:59:59")]                                  // before its period began
    [InlineData("2026-12-01T00:00:00")]                                  // its period had ended
    [InlineData("2027-11-05T14:20:07")]                                  // a year on
    public void ACorrectionMadeOutsideItsOwnPeriodReadsAsNone(string setAt) =>
        Assert.Null(UsageCorrection.FromJson("{\"periodStart\":\"2026-11-01\",\"setAt\":\"" + setAt
            + "\",\"providerBytes\":5,\"countedBytes\":8,\"networkKey\":\"\",\"countService\":true}"));

    [Fact]
    public void TheEdgesOfItsPeriodAreInsideIt()
    {
        Assert.NotNull(UsageCorrection.FromJson("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-01T00:00:00\",\"providerBytes\":5,"
            + "\"countedBytes\":8,\"networkKey\":\"\",\"countService\":true}"));
        Assert.NotNull(UsageCorrection.FromJson("{\"periodStart\":\"2026-11-15\",\"setAt\":\"2026-12-14T23:59:59\",\"providerBytes\":5,"
            + "\"countedBytes\":8,\"networkKey\":\"\",\"countService\":true}"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":-5,\"countedBytes\":8}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":\"5\",\"countedBytes\":8}")]
    [InlineData("{\"periodStart\":\"1 Nov\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5,\"countedBytes\":8}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"5 Nov\",\"providerBytes\":5,\"countedBytes\":8}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5,\"countedBytes\":-8}")]
    // which network and rule unknown
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5,\"countedBytes\":8}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5,"
        + "\"countedBytes\":8,\"countService\":true}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5,"
        + "\"countedBytes\":8,\"networkKey\":\"\"}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5,\"countedBytes\":8,"
        + "\"networkKey\":null,\"countService\":true}")]
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5,\"countedBytes\":8,"
        + "\"networkKey\":\"\",\"countService\":\"true\"}")]
    // no period starts on the 29th
    [InlineData("{\"periodStart\":\"2026-11-29\",\"setAt\":\"2026-12-05T14:20:07\",\"providerBytes\":5,\"countedBytes\":8,"
        + "\"networkKey\":\"\",\"countService\":true}")]
    // no month comes after it
    [InlineData("{\"periodStart\":\"9999-12-01\",\"setAt\":\"9999-12-05T14:20:07\",\"providerBytes\":5,\"countedBytes\":8,"
        + "\"networkKey\":\"\",\"countService\":true}")]
    // half a character
    [InlineData("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":5,\"countedBytes\":8,"
        + "\"networkKey\":\"\\ude00\",\"countService\":true}")]
    public void DamagedCorrectionsReadAsNone(string? text) => Assert.Null(UsageCorrection.FromJson(text));

    [Fact]
    public void TheNetworkKeyIsTrimmedWhenChangedWithWith()
    {
        UsageCorrection c = UsageCorrection.Create(Days(), 12, 1, true, new DateTime(2026, 11, 5, 14, 20, 0), "Phone hotspot");
        UsageCorrection moved = c with { NetworkKey = "  Office 	" };
        Assert.Equal("Office", moved.NetworkKey);
        Assert.True(moved.AppliesTo(new DateTime(2026, 11, 1), "office", true));
        Assert.Equal("", (c with { NetworkKey = null! }).NetworkKey);
    }

    [Fact]
    public void OneMadeNowIsReadBackExactlyAsMade()
    {
        var at = new DateTime(2026, 11, 5, 14, 20, 7, 654).AddTicks(3210);
        Dictionary<string, double[]> days = Days();
        days["2026-11-05"][0] += 0.6;                                      // a part of a byte
        UsageCorrection c = UsageCorrection.Create(days, 12.3456789012345, 1, true, at, "Phone hotspot");
        Assert.Equal(new DateTime(2026, 11, 5, 14, 20, 7), c.SetAt);        // to the whole second
        Assert.Equal(12345678901, c.ProviderBytes);                         // to the whole byte
        Assert.Equal(8e9 + 1, c.CountedBytes);
        Assert.Equal(c, UsageCorrection.FromJson(c.ToJson()));
        // half a character
        Assert.Null(UsageCorrection.FromJson(c.ToJson().Replace("\"networkKey\":\"", "\"networkKey\":\"\ud83d", StringComparison.Ordinal)));
    }
}
