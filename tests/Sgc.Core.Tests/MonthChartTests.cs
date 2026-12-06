// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>Issue sgc-labs/MALP#8: the 12-month chart's data.</summary>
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
        // en-AU's 'Sept' comes from the ICU data Windows ships; with other data the label is whatever it gives
        string sep = CultureInfo.GetCultureInfo("en-AU").DateTimeFormat.AbbreviatedMonthNames[8];
        Assert.Equal(["Dec", "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", sep, "Oct", "Nov"], c.Bars.Select(b => b.Label));
        if (sep == "Sept") { Assert.Equal("Sept", c.Bars[9].Label); }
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
        Assert.Equal("November 2026 (from 2 Nov) so far: 4.0 MB", s.Bars[11].Tip);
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
    public void TheAllowanceIsNamedAsSetAndANonNumberIsNone()
    {
        MonthChart c = MonthChart.Build(Days(), true, Now, 12.5, 15);
        Assert.Equal("15 Nov to 14 Dec 2026 so far: 12.00 GB (96% of the 12.5 GB allowance)", c.Bars[11].Tip);
        Assert.EndsWith("; allowance 12.5 GB", c.Summary, StringComparison.Ordinal);
        foreach (double v in new[] { double.PositiveInfinity, double.NaN, -1.0 })
        {
            MonthChart none = MonthChart.Build(Days(), true, Now, v, 15);
            Assert.Null(none.LimitGB);
            Assert.Equal(100, none.ScaleGB);
            Assert.Equal("November 2026 so far: 17.00 GB", none.Bars[11].Tip);
        }
    }

    [Fact]
    public void ATinyAllowanceGivesAHugePercentageNotAWrappedOne()
    {
        MonthChart c = MonthChart.Build(Days(), true, Now, 1e-9, 15);
        Assert.Equal("15 Nov to 14 Dec 2026 so far: 12.00 GB (1200000000000% of the 0.000000001 GB allowance)", c.Bars[11].Tip);
        MonthChart least = MonthChart.Build(Days(), true, Now, double.Epsilon, 15);
        Assert.Contains("(" + long.MaxValue.ToString(CultureInfo.InvariantCulture) + "% of the ", least.Bars[11].Tip, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSummaryNamesTheBusiestMonth() =>
        Assert.Equal("Chart, last 12 months: busiest October 2026, 60.00 GB", MonthChart.Build(Days(), true, Now, 0, 1).Summary);

    [Fact]
    public void TheYearTurnsOnTheChart()
    {
        MonthChart c = MonthChart.Build(new Dictionary<string, double[]> { ["2026-01-05"] = [1e9, 0, 0, 0] }, true, new DateTime(2026, 2, 3), 0, 1);
        Assert.Equal(new DateTime(2025, 3, 1), c.Bars[0].Start);
        Assert.Equal("January 2026 (from 5 Jan): 1.00 GB", c.Bars[10].Tip);
        Assert.Equal("February 2026 so far: nothing recorded", c.Bars[11].Tip);
    }

    [Fact]
    public void TheBarTheHistoryBeganInSaysFromWhen()
    {
        var days = new Dictionary<string, double[]> { ["2026-10-28"] = [3e9, 0, 0, 0], ["2026-11-02"] = [1e9, 0, 0, 0] };
        MonthChart c = MonthChart.Build(days, true, Now, 0, 1);
        Assert.Equal(new DateTime(2026, 10, 28), c.Bars[10].FirstDay);
        Assert.False(c.Bars[10].Complete);
        Assert.Equal("October 2026 (from 28 Oct): 3.00 GB", c.Bars[10].Tip);
        Assert.True(c.Bars[11].Complete);                                       // recorded from its start
        Assert.Equal("November 2026 so far: 1.00 GB", c.Bars[11].Tip);
        Assert.True(c.Bars[9].Complete);                                        // before the history: nothing recorded, not part of a month
        Assert.Equal("September 2026: nothing recorded", c.Bars[9].Tip);
        MonthChart p = MonthChart.Build(days, true, Now, 50, 15);               // periods from the 15th
        Assert.Equal("15 Oct to 14 Nov 2026 (from 28 Oct): 4.00 GB (8% of the 50 GB allowance)", p.Bars[10].Tip);
        Assert.Null(MonthChart.Build(days, true, Now, 50, 28).Bars[11].FirstDay);   // a period starting on the day the history did is whole
        Assert.True(MonthChart.Build(Days(), true, Now, 0, 1).Bars.All(b => b.Complete));   // a history older than the chart
    }

    [Fact]
    public void TheCurrentBarIncludesTheCorrectionAndSaysSo()
    {
        Dictionary<string, double[]> days = Days();
        UsageCorrection c = UsageCorrection.Create(days, 20, 15, true, new DateTime(2026, 11, 20, 9, 30, 0));   // 12 GB counted, the provider says 20
        MonthChart chart = MonthChart.Build(days, true, Now, 50, 15, c);
        MonthBar bar = chart.Bars[11];
        Assert.True(bar.Corrected);
        Assert.Equal(20e9, bar.Bytes);                                          // as the allowance reads it
        Assert.Equal(Allowance.Status(days, 50, 15, true, Now, c)!.Used, bar.Bytes);
        Assert.Equal("15 Nov to 14 Dec 2026 so far: 20.00 GB (40% of the 50 GB allowance), corrected to your provider's count on 20 Nov", bar.Tip);
        Assert.False(chart.Bars[10].Corrected);
        Assert.Equal(65e9, chart.Bars[10].Bytes);                               // earlier periods: as measured
        // not when it was made for something else, nor without an allowance
        Assert.False(MonthChart.Build(days, false, Now, 50, 15, c).Bars[11].Corrected);
        Assert.False(MonthChart.Build(days, true, Now, 50, 15, c, "Phone hotspot").Bars[11].Corrected);
        Assert.False(MonthChart.Build(days, true, Now, 50, 1, c).Bars[11].Corrected);
        Assert.False(MonthChart.Build(days, true, Now, 0, 15, c).Bars[11].Corrected);
        Assert.Equal("November 2026 so far: 17.00 GB", MonthChart.Build(days, true, Now, 0, 15, c).Bars[11].Tip);
    }

    [Fact]
    public void ACorrectionInAPeriodWithNoRecordsGivesItsBarAFigure()
    {
        var empty = new Dictionary<string, double[]>();
        UsageCorrection c = UsageCorrection.Create(empty, 5, 1, true, new DateTime(2026, 11, 3, 8, 0, 0));
        MonthBar bar = MonthChart.Build(empty, true, Now, 50, 1, c).Bars[11];
        Assert.True(bar.HasData);
        Assert.True(bar.Complete);
        Assert.Equal(5e9, bar.Bytes);
        Assert.Equal("November 2026 so far: 5.00 GB (10% of the 50 GB allowance), corrected to your provider's count on 3 Nov", bar.Tip);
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
