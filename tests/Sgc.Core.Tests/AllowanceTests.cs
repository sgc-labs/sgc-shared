// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>The monthly data allowance, and the scale of the graph that shows it.</summary>
public sealed class AllowanceTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public AllowanceTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    [Fact]
    public void ThePeriodRunsFromTheResetDayToTheSameDayNextMonth()
    {
        Assert.Equal((new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)), Allowance.Period(new DateTime(2026, 11, 30, 10, 0, 0), 1));
        Assert.Equal((new DateTime(2026, 10, 15), new DateTime(2026, 11, 15)), Allowance.Period(new DateTime(2026, 11, 3), 15));
        // the day itself starts a new one
        Assert.Equal(new DateTime(2026, 11, 15), Allowance.Period(new DateTime(2026, 11, 15), 15).Start);
    }

    [Theory]
    [InlineData("2026-02-10", 31, "2026-01-31", "2026-02-28")]
    [InlineData("2026-02-28", 31, "2026-02-28", "2026-03-31")]
    [InlineData("2026-03-30", 31, "2026-02-28", "2026-03-31")]
    [InlineData("2026-03-31", 31, "2026-03-31", "2026-04-30")]
    [InlineData("2028-02-29", 30, "2028-02-29", "2028-03-30")]
    [InlineData("2026-01-05", 29, "2025-12-29", "2026-01-29")]
    [InlineData("2026-01-05", 99, "2025-12-31", "2026-01-31")]
    [InlineData("2026-01-05", 0, "2026-01-01", "2026-02-01")]
    public void AMonthWithoutTheResetDayStartsAgainOnItsLastDay(string now, int day, string start, string end)
    {
        static DateTime At(string text) => DateTime.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        Assert.Equal((At(start), At(end)), Allowance.Period(At(now).AddHours(23), day));
    }

    [Fact]
    public void ThePaceCountsFromTheFirstDayThereIsACountFor()
    {
        var days = new Dictionary<string, double[]>
        {
            ["2026-11-19"] = [10e9, 0, 0, 0],
            ["2026-11-20"] = [10e9, 0, 0, 0],
            ["2026-11-21"] = [10e9, 0, 0, 0],
        };
        var now = new DateTime(2026, 11, 22);
        Assert.StartsWith("On pace for about 300 of 100 GB", Allowance.Status(days, 100, 1, true, now)!.Pace(now), StringComparison.Ordinal);
        // two days are not enough to go by
        Assert.StartsWith("About ", Allowance.Status(days, 100, 1, true, now.AddDays(-1.5))!.Pace(now.AddDays(-1.5)), StringComparison.Ordinal);
        // the PC was only off
        days["2026-10-30"] = [1e9, 0, 0, 0];
        Assert.StartsWith("On pace for about 43 of 100 GB", Allowance.Status(days, 100, 1, true, now)!.Pace(now), StringComparison.Ordinal);
        // the provider's count has the days before
        _ = days.Remove("2026-10-30");
        UsageCorrection made = UsageCorrection.Create(days, 70, 1, true, now);
        Assert.StartsWith("On pace for about 100 of 200 GB", Allowance.Status(days, 200, 1, true, now, made)!.Pace(now), StringComparison.Ordinal);
    }

    [Fact]
    public void ItCountsThePcsBytesSinceTheResetDayAndCanLeaveTheServiceOut()
    {
        var t0 = new DateTime(2026, 11, 20, 12, 0, 0);
        var days = new Dictionary<string, double[]>
        {
            ["2026-11-20"] = [30e9, 10e9, 6e9, 4e9, 0, 0],
            ["2026-11-19"] = [99e9, 99e9, 0, 0, 0, 0],                  // before the period
        };
        Assert.Null(Allowance.Status(days, 0, t0.Day, true, t0));     // off until a limit is set

        AllowanceStatus s = Allowance.Status(days, 50, t0.Day, true, t0)!;
        Assert.Equal(40e9, s.Used);
        Assert.Equal(80, s.Percent);
        Assert.Matches(@"^Data allowance: 40 GB of 50 GB used \(80%\), starts again 20 Dec$", s.Text(50));

        s = Allowance.Status(days, 50, t0.Day, false, t0)!;
        Assert.Equal(30e9, s.Used);
        Assert.Equal(60, s.Percent);

        days["2026-11-20"] = [1e9, 0, 5e9, 5e9, 0, 0];
        Assert.Equal(0, Allowance.Status(days, 50, t0.Day, false, t0)!.Used);   // a day never counts below zero

        // a hand-edited limit it cannot use is off, never an error
        Assert.Null(Allowance.Status(days, double.NaN, t0.Day, true, t0));
        Assert.Null(Allowance.Status(days, double.PositiveInfinity, t0.Day, true, t0));
        Assert.Null(Allowance.Status(days, -5, t0.Day, true, t0));

        // A tiny allowance gives its real, huge percentage, not one wrapped below zero
        days["2026-11-20"] = [5e9, 0, 0, 0, 0, 0];
        // 5 GB of about 0.93 bytes, exactly
        Assert.Equal(536_870_912_000L, Allowance.Status(days, 1.0 / (1 << 30), t0.Day, true, t0)!.Percent);
        Assert.Equal(long.MaxValue, Allowance.Status(days, double.Epsilon, t0.Day, true, t0)!.Percent);
    }

    // an amount the person set is cut to two decimals (four below 1 GB), never rounded up past the usage it is compared with
    [Theory]
    [InlineData(12.5, "12.5")]
    [InlineData(10.6, "10.6")]
    [InlineData(50, "50")]
    [InlineData(2.3, "2.3")]
    [InlineData(2.555, "2.55")]
    [InlineData(12.999, "12.99")]
    [InlineData(0.5, "0.5")]
    [InlineData(0.12345, "0.1234")]
    [InlineData(0.00001, "0.00001")]
    [InlineData(1000, "1,000")]
    public void AmountsAreCutNeverRoundedUp(double v, string text) => Assert.Equal(text, Formats.FormatAmount(v));

    [Fact]
    public void TheMonthlyLineAndItsPaceShowTheAmountCut()
    {
        var t0 = new DateTime(2026, 11, 20, 12, 0, 0);
        var days = new Dictionary<string, double[]> { ["2026-11-15"] = [1e9, 0, 0, 0, 0, 0] };
        AllowanceStatus s = Allowance.Status(days, 12.5, 15, true, t0)!;
        Assert.Contains(" of 12.5 GB used ", s.Text(12.5), StringComparison.Ordinal);
        Assert.Contains(" of 12.5 GB ", s.Pace(t0), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0015, "0.0015")]
    [InlineData(0.5, "0.50")]
    [InlineData(25, "25")]
    [InlineData(2.5, "2.5")]
    public void ScaleLabels(double v, string text) => Assert.Equal(text, Formats.FormatScale(v));

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(8.6, 10)]
    [InlineData(40, 50)]
    [InlineData(1.5, 2)]
    public void NiceCeilings(double peak, double max) => Assert.Equal(max, Formats.NiceMax(peak), 9);

    [Fact]
    public void ThePaceAndWhatIsLeftADay()
    {
        DateTime start = new(2026, 11, 1), end = new(2026, 12, 1);
        static AllowanceStatus S(double used) => new(used, 500e9, (int)(used / 5e9), new DateTime(2026, 11, 1), new DateTime(2026, 12, 1));
        Assert.Equal("On pace for about 300 of 500 GB  ·  about 20 GB a day left", S(100e9).Pace(new DateTime(2026, 11, 11)));
        Assert.Equal("About 17 GB a day left", S(10e9).Pace(new DateTime(2026, 11, 2)));
        Assert.Equal("About 20 GB over the allowance", S(520e9).Pace(new DateTime(2026, 11, 25)));
        Assert.EndsWith("about 10 GB a day left", S(490e9).Pace(new DateTime(2026, 11, 30, 12, 0, 0)), StringComparison.Ordinal);
        Assert.Equal((start, end), (S(1).Start, S(1).End));
    }

    [Fact]
    public void ADaysUse()
    {
        var days = new Dictionary<string, double[]> { ["2026-11-20"] = [9e9, 2e9, 3e9, 1e9, 0, 0] };
        Assert.Equal(11e9, Allowance.DayUse(days, true, new DateTime(2026, 11, 20, 15, 0, 0)));
        Assert.Equal(7e9, Allowance.DayUse(days, false, new DateTime(2026, 11, 20)));
        Assert.Equal(0, Allowance.DayUse(days, true, new DateTime(2026, 11, 21)));
    }
}
