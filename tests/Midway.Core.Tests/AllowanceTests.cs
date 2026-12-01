// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;
using Midway.Core;

namespace Midway.Core.Tests;

/// <summary>
/// The assertions of tests\Test-Midway.ps1 'Monthly data allowance (issue #49)', and Format-Scale and
/// Get-NiceMax from 'Formatting'.
/// </summary>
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
        Assert.Equal(new DateTime(2026, 11, 15), Allowance.Period(new DateTime(2026, 11, 15), 15).Start);   // the day itself starts a new one
        Assert.Equal(new DateTime(2026, 1, 28), Allowance.Period(new DateTime(2026, 2, 10), 31).Start);     // past 28 is 28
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
        Assert.Matches(@"^Data allowance: 40\.00 GB of 50 GB used \(80%\), starts again 20 Dec$", s.Text(50));

        s = Allowance.Status(days, 50, t0.Day, false, t0)!;
        Assert.Equal(30e9, s.Used);
        Assert.Equal(60, s.Percent);

        days["2026-11-20"] = [1e9, 0, 5e9, 5e9, 0, 0];
        Assert.Equal(0, Allowance.Status(days, 50, t0.Day, false, t0)!.Used);   // a day never counts below zero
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
}
