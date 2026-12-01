// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;
using Midway.Core;

namespace Midway.Core.Tests;

/// <summary>Issue #103: the one-time correction that matches the provider's count.</summary>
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
        Assert.Equal("Corrected to your provider's 12.00 GB on 5 Nov 14:20, plus 3.50 GB counted since", s.CorrectionText);
        Assert.StartsWith("Data allowance: 15.50 GB of 50 GB used (31%)", s.Text(50), StringComparison.Ordinal);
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
        Assert.Equal("Corrected to your provider's 2.00 GB on 5 Nov 12:00, plus 0 KB counted since", c.Text(1e9));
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
        var c = new UsageCorrection(new DateTime(2026, 11, 1), new DateTime(2026, 11, 5, 14, 20, 7), 12.5e9, 8e9);
        string json = c.ToJson();
        Assert.Equal("{\"periodStart\":\"2026-11-01\",\"setAt\":\"2026-11-05T14:20:07\",\"providerBytes\":12500000000,\"countedBytes\":8000000000}", json);
        Assert.Equal(c, UsageCorrection.FromJson(json));
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");      // a comma for the decimal point changes nothing
        Assert.Equal(json, c.ToJson());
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
    public void DamagedCorrectionsReadAsNone(string? text) => Assert.Null(UsageCorrection.FromJson(text));
}
