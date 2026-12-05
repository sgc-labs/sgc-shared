// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>The History window's Statistics sheet (issue sgc-labs/MALP#5).</summary>
public sealed class StatisticsTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public StatisticsTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    private static string Ms(double v) => Quality.FormatMs(v);

    [Fact]
    public void LowestAveragePeak()
    {
        Assert.Null(Statistics.Of([]));
        Assert.Null(Statistics.Of([-1, double.NaN]));
        PeriodStats s = Statistics.Of([4, -1, 2, 9, double.PositiveInfinity])!;
        Assert.Equal(3, s.Count);
        Assert.Equal(2, s.Min);
        Assert.Equal(5, s.Average);
        Assert.Equal(9, s.Peak);
        Assert.Null(s.P50);                                         // too few readings for any percentile
        Assert.Null(s.P95);
        Assert.Null(s.P99);
    }

    [Fact]
    public void PercentilesOnlyWithEnoughReadingsAbove()
    {
        PeriodStats s200 = Statistics.Of(Enumerable.Range(1, 200).Select(i => (double)i))!;
        Assert.Equal(100, s200.P50);
        Assert.Equal(190, s200.P95);
        Assert.Null(s200.P99);                                      // only 2 readings above it
        Assert.Null(Statistics.Of(Enumerable.Range(1, 199).Select(i => (double)i))!.P95);
        PeriodStats s1000 = Statistics.Of(Enumerable.Range(1, 1000).Select(i => (double)i))!;
        Assert.Equal(990, s1000.P99);
        double[] sorted = [1, 2, 3];
        Assert.Null(Statistics.Percentile(sorted, 0));
        Assert.Null(Statistics.Percentile(sorted, 100));
        Assert.Null(Statistics.Percentile([], 50));
        Assert.Equal(10, Statistics.Percentile(Enumerable.Range(1, 20).Select(i => (double)i).ToList(), 50));
    }

    [Fact]
    public void TheFiguresInWords()
    {
        Assert.Equal("lowest 2 ms, average 5 ms, peak 9 ms", Statistics.Describe(Statistics.Of([2, 4, 9])!, Ms));
        PeriodStats s = Statistics.Of(Enumerable.Range(1, 1000).Select(i => (double)i))!;
        Assert.Equal("lowest 1 ms, average 501 ms, peak 1,000 ms; 95% at or below 950 ms, 99% at or below 990 ms", Statistics.Describe(s, Ms));
        PeriodStats only95 = Statistics.Of(Enumerable.Range(1, 200).Select(i => (double)i))!;
        Assert.EndsWith("; 95% at or below 190 ms", Statistics.Describe(only95, Ms), StringComparison.Ordinal);
    }

    [Fact]
    public void BusyHoursAgainstTheRest()
    {
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Local);
        Assert.False(Statistics.IsBusyHour(day.AddHours(18).AddMinutes(59)));
        Assert.True(Statistics.IsBusyHour(day.AddHours(19)));
        Assert.True(Statistics.IsBusyHour(day.AddHours(22).AddMinutes(59)));
        Assert.False(Statistics.IsBusyHour(day.AddHours(23)));
        TimedReading[] r = [new(day.AddHours(20), 40), new(day.AddHours(21), 60), new(day.AddHours(9), 10), new(day.AddHours(23), 20)];
        (PeriodStats? busy, PeriodStats? other) = Statistics.BusyHours(r);
        Assert.Equal(50, busy!.Average);
        Assert.Equal(15, other!.Average);
        Assert.Equal("Busy hours (7 to 11 pm): average 50 ms; other hours: average 15 ms", Statistics.BusyHoursText(busy, other, Ms));
        (PeriodStats? none, PeriodStats? rest) = Statistics.BusyHours([new(day.AddHours(9), 10)]);
        Assert.Null(none);
        Assert.Equal("", Statistics.BusyHoursText(none, rest, Ms));
        Assert.Equal("", Statistics.BusyHoursText(busy, null, Ms));
    }

    [Fact]
    public void ConnectionDrops()
    {
        var from = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime to = from.AddDays(1);
        Outage[] list =
        [
            new(from.AddMinutes(-10).Ticks, from.AddMinutes(5).Ticks, "internet"),             // 5 min of it inside
            new(from.AddHours(3).Ticks, from.AddHours(3).AddMinutes(2).Ticks, "local network"),
            new(to.AddMinutes(-1).Ticks, to.AddMinutes(9).Ticks, "internet"),                   // 1 min inside
            new(from.AddDays(-2).Ticks, from.AddDays(-2).AddMinutes(30).Ticks, "internet"),     // before
            new(to.AddHours(1).Ticks, to.AddHours(2).Ticks, "internet"),                        // after
        ];
        DropStats d = Statistics.Drops(list, from, to);
        Assert.Equal(3, d.Count);
        Assert.Equal(8, d.Minutes, 6);
        Assert.Equal(5, d.LongestMinutes, 6);
        Assert.Equal(2, d.Internet);
        Assert.Equal(1, d.LocalNetwork);
        Assert.Equal("3 drops (2 internet, 1 local network), 8 min in all, the longest 5 min", Statistics.DropsText(d));
        Assert.Equal(new DropStats(0, 0, 0, 0, 0), Statistics.Drops([], from, to));
        Assert.Equal("No connection drops", Statistics.DropsText(new DropStats(0, 0, 0, 0, 0)));
        Assert.Equal("1 drop (1 local network), 2 min", Statistics.DropsText(Statistics.Drops([list[1]], from, to)));
        Assert.Equal("2 drops (2 internet), 2 h in all, the longest 1 h", Statistics.DropsText(new DropStats(2, 120, 60, 2, 0)));
    }

    [Fact]
    public void LatencyAndLossByTheTooltipsRules()
    {
        LatencyStats none = Statistics.Latency([new(0, 0, 0, 0)]);
        Assert.Equal(new LatencyStats(0, 0, -1, -1, 0, ""), none);
        Assert.Equal("", Statistics.LatencyText(none));
        LatencyStats dead = Statistics.Latency([new(0, 0, 20, 0)]);
        Assert.Equal(new LatencyStats(20, 0, -1, -1, 100, "poor"), dead);
        Assert.Equal("Internet: no answer to any probe (100% loss)", Statistics.LatencyText(dead));
        LatencyStats good = Statistics.Latency([new(100, 10, 10, 15), new(300, 10, 10, 40)]);
        Assert.Equal(new LatencyStats(20, 20, 20, 40, 0, "good"), good);
        Assert.Equal("Internet: latency 20 ms on average (slowest 40 ms), loss 0.0%: good", Statistics.LatencyText(good));
        LatencyStats fair = Statistics.Latency([new(490, 49, 50, 12), new(500, 49, 50, 14)]);  // 2% lost
        Assert.Equal("fair", fair.Level);
        Assert.Equal("Internet: latency 10 ms on average (slowest 14 ms), loss 2.0%: fair", Statistics.LatencyText(fair));
        LatencyStats slow = Statistics.Latency([new(2000, 10, 10, 300), new(0, 0, 10, 0), new(1000, 10, 10, 150)]);
        Assert.Equal(150, slow.Average);                            // the silent minute adds loss, not latency
        Assert.Equal(300, slow.Worst);
        Assert.Equal("poor", slow.Level);
    }

    [Fact]
    public void DaySlotsKeepNoSlowest()
    {
        LatencyStats days = Statistics.Latency([new ProbeSlot(28_800, 1440, 1440), new ProbeSlot(43_200, 1430, 1440)]);
        Assert.Equal(-1, days.Worst);
        Assert.Equal("Internet: latency 25 ms on average, loss 0.3%: good", Statistics.LatencyText(days));
        LatencyStats mixed = Statistics.Latency([new ProbeSlot(100, 10, 10), new ProbeSlot(300, 10, 10, 40)]);
        Assert.Equal(40, mixed.Worst);                              // the slowest of the slots that kept one
    }

    [Fact]
    public void AnOutageEndingAsThePeriodStartsBelongsToTheOneBefore()
    {
        var from = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime to = from.AddDays(1);
        Outage before = new(from.AddMinutes(-5).Ticks, from.Ticks, "internet");
        Assert.Equal(new DropStats(0, 0, 0, 0, 0), Statistics.Drops([before], from, to));
        Assert.Equal(1, Statistics.Drops([before], from.AddDays(-1), from).Count);     // counted once, in the period before
        Assert.Equal(1, Statistics.Drops([before with { EndTicks = from.Ticks + 1 }], from, to).Count);
        Outage after = new(to.Ticks, to.AddMinutes(5).Ticks, "internet");
        Assert.Equal(0, Statistics.Drops([after], from, to).Count);
    }
}
