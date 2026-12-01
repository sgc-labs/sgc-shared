// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;
using Midway.Core;

namespace Midway.Core.Tests;

/// <summary>Issue #106: the 12-month chart's data.</summary>
public sealed class MonthChartTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 20, 15, 0, 0);
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public MonthChartTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    private static Dictionary<string, double[]> Days() => new()
    {
        ["2026-11-20"] = [10e9, 2e9, 0, 0, 0, 0],
        ["2026-11-14"] = [5e9, 0, 0, 0, 0, 0],
        ["2026-10-31"] = [40e9, 0, 30e9, 0, 0, 0],
        ["2026-10-15"] = [20e9, 0, 0, 0, 0, 0],
        ["2026-03-01"] = [1e9, 0, 0, 0, 0, 0],
        ["2025-11-30"] = [99e9, 0, 0, 0, 0, 0],      // 13 months back: not on the chart
    };

    [Fact]
    public void WithoutAnAllowanceTheBarsAreTheLast12CalendarMonths()
    {
        MonthChart c = MonthChart.Build(Days(), true, Now, 0, 15);
        Assert.Equal(12, c.Bars.Count);
        Assert.Equal(new DateTime(2025, 12, 1), c.Bars[0].Start);
        Assert.Equal(new DateTime(2026, 11, 1), c.Bars[11].Start);
        Assert.Equal(new DateTime(2026, 12, 1), c.Bars[11].End);
        Assert.Equal(["Dec", "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sept", "Oct", "Nov"], c.Bars.Select(b => b.Label));
        Assert.Equal(17e9, c.Bars[11].Bytes);
        Assert.Equal(60e9, c.Bars[10].Bytes);
        Assert.Equal(1e9, c.Bars[3].Bytes);
        Assert.True(c.Bars[11].Partial);
        Assert.False(c.Bars[10].Partial);
        Assert.False(c.Bars[0].HasData);
        Assert.True(c.Bars[3].HasData);
        Assert.Null(c.LimitGB);
        Assert.Null(c.LimitFraction);
    }

    [Fact]
    public void HoveringABarGivesItsTotal()
    {
        MonthChart c = MonthChart.Build(Days(), true, Now, 0, 1);
        Assert.Equal("November 2026 so far: 17.00 GB", c.Bars[11].Tip);
        Assert.Equal("October 2026: 60.00 GB", c.Bars[10].Tip);
        Assert.Equal("December 2025: nothing recorded", c.Bars[0].Tip);
        Assert.Equal("April 2026: nothing recorded", c.Bars[4].Tip);
    }

    [Fact]
    public void TheServicesOwnBytesAreLeftOutUnlessCounted()
    {
        Assert.Equal(30e9, MonthChart.Build(Days(), false, Now, 0, 1).Bars[10].Bytes);
        Assert.Equal(60e9, MonthChart.Build(Days(), true, Now, 0, 1).Bars[10].Bytes);
    }

    [Fact]
    public void WithAnAllowanceTheBarsAreItsPeriodsAndItIsALine()
    {
        MonthChart c = MonthChart.Build(Days(), true, Now, 50, 15);
        Assert.Equal(new DateTime(2026, 11, 15), c.Bars[11].Start);
        Assert.Equal(new DateTime(2025, 12, 15), c.Bars[0].Start);
        Assert.Equal("15 Nov", c.Bars[11].Label);
        Assert.Equal(12e9, c.Bars[11].Bytes);                                   // 20 Nov only: 14 Nov is the period before
        Assert.Equal(65e9, c.Bars[10].Bytes);                                   // 15 Oct to 14 Nov
        Assert.Equal("15 Nov to 14 Dec 2026 so far: 12.00 GB (24% of the 50 GB allowance)", c.Bars[11].Tip);
        Assert.Equal("15 Oct to 14 Nov 2026: 65.00 GB (130% of the 50 GB allowance)", c.Bars[10].Tip);
        Assert.Equal(50, c.LimitGB);
        Assert.Equal(100, c.ScaleGB);                                           // 65 GB and the 50 GB line: 100
        Assert.Equal(0.5, c.LimitFraction);
        Assert.Equal(0.65, c.Fraction(c.Bars[10]), 9);
        Assert.Equal("Chart, last 12 months: busiest the period from 15 Oct 2026, 65.00 GB; allowance 50 GB", c.Summary);
    }

    [Fact]
    public void TheScaleIsARoundNumberAboveTheTallestBarOrTheLine()
    {
        Assert.Equal(100, MonthChart.Build(Days(), true, Now, 0, 1).ScaleGB);   // 60 GB
        Assert.Equal("100 GB", MonthChart.Build(Days(), true, Now, 0, 1).ScaleText);
        MonthChart high = MonthChart.Build(Days(), true, Now, 500, 1);          // the line above every bar
        Assert.Equal(1000, high.ScaleGB);
        Assert.Equal("1,000 GB", high.ScaleText);
        var small = new Dictionary<string, double[]> { ["2026-11-02"] = [3e6, 1e6, 0, 0] };
        MonthChart s = MonthChart.Build(small, true, Now, 0, 1);
        Assert.Equal(0.005, s.ScaleGB, 12);
        Assert.Equal("0.005 GB", s.ScaleText);
        Assert.Equal(0.8, s.Fraction(s.Bars[11]), 9);
        Assert.Equal("November 2026 so far: 4.0 MB", s.Bars[11].Tip);
    }

    [Fact]
    public void NothingRecorded()
    {
        MonthChart c = MonthChart.Build(new Dictionary<string, double[]>(), true, Now, 0, 1);
        Assert.Equal(1, c.ScaleGB);
        Assert.Equal("1.0 GB", c.ScaleText);
        Assert.All(c.Bars, b => Assert.False(b.HasData));
        Assert.Equal(0, c.Fraction(c.Bars[11]));
        Assert.Equal("Chart, last 12 months: nothing recorded yet", c.Summary);
        Assert.Equal("Chart, last 12 months: nothing recorded yet; allowance 20 GB", MonthChart.Build(new Dictionary<string, double[]>(), true, Now, 20, 1).Summary);
    }

    [Fact]
    public void TheSummaryNamesTheBusiestMonth() =>
        Assert.Equal("Chart, last 12 months: busiest October 2026, 60.00 GB", MonthChart.Build(Days(), true, Now, 0, 1).Summary);

    [Fact]
    public void TheYearTurnsOnTheChart()
    {
        MonthChart c = MonthChart.Build(new Dictionary<string, double[]> { ["2026-01-05"] = [1e9, 0, 0, 0] }, true, new DateTime(2026, 2, 3), 0, 1);
        Assert.Equal(new DateTime(2025, 3, 1), c.Bars[0].Start);
        Assert.Equal("January 2026: 1.00 GB", c.Bars[10].Tip);
        Assert.Equal("February 2026 so far: nothing recorded", c.Bars[11].Tip);
    }

    [Fact]
    public void FractionsStayInsideTheChart()
    {
        var c = new MonthChart([], 10, "10 GB", 40, "");
        var bar = new MonthBar(DateTime.MinValue, DateTime.MinValue, 25e9, true, false, "", "");
        Assert.Equal(1, c.Fraction(bar));
        Assert.Equal(1, c.LimitFraction);
    }
}
