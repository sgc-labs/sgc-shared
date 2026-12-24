// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>MALP's calendar view in History: the month grid, shades, outages and words.</summary>
public sealed class CalendarTests : IDisposable
{
    private static readonly TimeZoneInfo PlusTen = TimeZoneInfo.CreateCustomTimeZone("Test +10",
        TimeSpan.FromHours(10), "Test +10", "Test +10");
    private static readonly DateOnly Today = new(2026, 11, 30);
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public CalendarTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    private static long Utc(int month, int day, int hour, int minute = 0) =>
        new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Utc).Ticks;

    // a local time in the +10 test zone, in UTC ticks
    private static long Local(int month, int day, int hour, int minute = 0) =>
        new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-10).Ticks;

    private static CalendarMonth Build(Dictionary<string, double[]> days, List<Outage>? outages = null, int month = 11,
        CultureInfo? culture = null) =>
        // never the PC's own setting
        CalendarMonth.Build(days, outages ?? [], 2026, month, Today, culture ?? CultureInfo.GetCultureInfo("en-AU"), PlusTen);

    [Fact]
    public void WeeksStartOnMondayForEnAu()
    {
        CalendarMonth m = Build([]);
        Assert.Equal("November 2026", m.Title);
        Assert.Equal(DayOfWeek.Monday, m.FirstDayOfWeek);
        Assert.Equal(["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"], m.DayNames);
        Assert.Equal(30, m.Days.Count);
        Assert.Equal(6, m.Weeks.Count);                                  // 1 Nov 2026 is a Sunday
        Assert.All(m.Weeks, w => Assert.Equal(7, w.Count));
        Assert.All(m.Weeks[0].Take(6), Assert.Null);
        Assert.Equal(new DateOnly(2026, 11, 1), m.Weeks[0][6]!.Date);
        Assert.Equal(new DateOnly(2026, 11, 2), m.Weeks[1][0]!.Date);
        Assert.Equal(new DateOnly(2026, 11, 30), m.Weeks[5][0]!.Date);
        Assert.All(m.Weeks[5].Skip(1), Assert.Null);
    }

    [Fact]
    public void OtherCulturesStartTheirOwnWeek()
    {
        CalendarMonth us = Build([], culture: CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal(DayOfWeek.Sunday, us.FirstDayOfWeek);
        Assert.Equal("Sun", us.DayNames[0]);
        Assert.Equal(5, us.Weeks.Count);
        Assert.Equal(1, us.Weeks[0][0]!.Date.Day);
        CalendarMonth feb = CalendarMonth.Build(new Dictionary<string, double[]>(), [], 2027, 2, Today,
            CultureInfo.GetCultureInfo("en-AU"), PlusTen);
        Assert.Equal(4, feb.Weeks.Count);                                // 1 Feb 2027 is a Monday, and 28 days
        Assert.Throws<ArgumentOutOfRangeException>(() => CalendarMonth.Build(new Dictionary<string, double[]>(), [], 2026, 13, Today));
    }

    [Fact]
    public void EachDayIsShadedAgainstTheMonthsBusiestDay()
    {
        var days = new Dictionary<string, double[]>
        {
            ["2026-11-03"] = [3.8e9, 0.4e9, 0, 0, 0, 0, 0],
            ["2026-11-04"] = [1.0e9, 0.05e9, 0, 0, 0, 0, 0],
            ["2026-11-05"] = [0, 0, 0, 0, 0, 0, 0],
            ["2026-11-06"] = [2.0e9, 1.0e9, 0, 0, 0, 0, 0],
            ["2026-10-31"] = [99e9, 99e9, 0, 0, 0, 0, 0],               // another month
        };
        CalendarMonth m = Build(days);
        Assert.Equal(4.2e9, m.Peak, 3);
        CalendarDay d3 = m.Days[2];
        Assert.True(d3.HasData);
        Assert.Equal(3.8e9, d3.In);
        Assert.Equal(0.4e9, d3.Out);
        Assert.Equal(4.2e9, d3.Total, 3);
        Assert.Equal(4, d3.Band);
        Assert.Equal(1, m.Days[3].Band);                                 // 1.05 GB: the first quarter, just
        Assert.Equal(0, m.Days[4].Band);                                 // a row of zeros
        Assert.Equal(3, m.Days[5].Band);                                 // 3 GB
        Assert.False(m.Days[0].HasData);
        Assert.Equal(0, m.Days[0].Band);

        Assert.Equal(0, CalendarMonth.BandOf(5, 0));
        Assert.Equal(0, CalendarMonth.BandOf(0, 5));
        Assert.Equal(1, CalendarMonth.BandOf(0.001, 100));
        Assert.Equal(2, CalendarMonth.BandOf(25.001, 100));
        Assert.Equal(4, CalendarMonth.BandOf(100, 100));

        Assert.Equal(["Nothing used", "Up to 1.05 GB", "1.05 GB to 2.1 GB", "2.1 GB to 3.15 GB", "3.15 GB to 4.2 GB"],
            m.Legend.Select(b => b.Text));
        Assert.Equal([0, 1, 2, 3, 4], m.Legend.Select(b => b.Band));
        Assert.Single(Build([]).Legend);                                 // nothing used: no ranges
    }

    [Fact]
    public void OutagesAreSplitAtLocalMidnightAndOlderDaysAreNotKnown()
    {
        var outages = new List<Outage>
        {
            new(Local(11, 10, 23, 55), Local(11, 11, 0, 10), "internet"),       // 5 min, then 10 min
            new(Local(11, 11, 8, 0), Local(11, 11, 8, 6), "local network"),
            new(Local(11, 12, 9, 0), Local(11, 12, 9, 0), "internet"),          // no length
            new(Local(10, 20, 9, 0), Local(10, 20, 9, 30), "internet"),         // another month
        };
        CalendarMonth m = Build([], outages);
        CalendarDay d10 = m.Days[9], d11 = m.Days[10], d12 = m.Days[11];
        Assert.Equal(1, d10.Outages);
        Assert.Equal(300, d10.OutageSeconds, 6);
        Assert.Equal(2, d11.Outages);
        Assert.Equal(960, d11.OutageSeconds, 6);
        Assert.Equal(1, d12.Outages);
        Assert.Equal(0, d12.OutageSeconds);
        Assert.Equal("poor", d11.Quality);                               // an outage is the worst
        Assert.Equal(0, m.Days[12].Outages);
        Assert.Equal("", m.Days[12].Quality);

        // the log drops outages that ended 30 days before the last was added: only the 29 days before
        // today are whole, as part of the day 30 days back may be gone
        CalendarMonth oct = Build([], outages, month: 10);
        Assert.Equal(-1, oct.Days[19].Outages);                          // 20 Oct is 41 days back
        Assert.Equal(-1, oct.Days[30 - 1].Outages);                      // 30 Oct is 31 days back
        Assert.Equal(-1, oct.Days[30].Outages);                          // 31 Oct is 30 days back
        Assert.Equal(0, m.Days[0].Outages);                              // 1 Nov is 29 days back
        Assert.Equal("Sat 31 Oct: nothing recorded.", oct.Tooltip(oct.Days[30], false));
        CalendarMonth oct31 = Build(new Dictionary<string, double[]> { ["2026-10-31"] = [1e9, 0, 0, 0, 0, 0, 0] },
            [new(Local(10, 31, 20, 0), Local(10, 31, 20, 5), "internet")], month: 10);
        // neither 'no outages' nor a count that may be short
        Assert.Equal("Sat 31 Oct: 1 GB used (1 GB down, 0 KB up).", oct31.Tooltip(oct31.Days[30], false));
    }

    [Fact]
    public void AnOutageStillGoingShowsOnToday()
    {
        // passed with its end set to now, as the build's doc says
        long now = Local(11, 30, 10, 20);
        CalendarMonth m = Build([], [new Outage(Local(11, 30, 10, 0), now, "internet")]);
        Assert.Equal(1, m.Days[29].Outages);
        Assert.Equal(1200, m.Days[29].OutageSeconds, 6);
    }

    [Fact]
    public void AnOutageUtcIsPlacedOnItsLocalDay()
    {
        // 14:30 UTC on 4 Nov is 00:30 on 5 Nov in the +10 zone
        CalendarMonth m = Build([], [new Outage(Utc(11, 4, 14, 30), Utc(11, 4, 14, 36), "internet")]);
        Assert.Equal(0, m.Days[3].Outages);
        Assert.Equal(1, m.Days[4].Outages);
    }

    [Fact]
    public void AMidnightThatTheClockSkipsStillMakesADay()
    {
        // clocks go from 00:00 to 01:00 on 1 Nov
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 11, 1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 3, 1));
        TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("Test skip", TimeSpan.FromHours(-3), "Test skip",
            "Test", "Test summer", [rule]);
        long start = new DateTime(2026, 11, 1, 5, 0, 0, DateTimeKind.Utc).Ticks;     // 02:00 summer time on 1 Nov
        CalendarMonth m = CalendarMonth.Build(new Dictionary<string, double[]>(),
            [new Outage(start, start + TimeSpan.TicksPerMinute, "internet")], 2026, 11, Today, null, zone);
        Assert.Equal(1, m.Days[0].Outages);
        Assert.Equal(0, m.Days[1].Outages);
    }

    [Fact]
    public void AMidnightThatHappensTwiceStartsTheDayAtTheFirst()
    {
        // summer time ends at 01:00 on 15 Nov: clocks go back to 00:00, so 00:00 to 01:00 happens twice
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 3, 1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 1, 0, 0), 11, 15));
        TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("Test repeat", TimeSpan.FromHours(-3), "Test repeat",
            "Test", "Test summer", [rule]);
        Assert.True(zone.IsAmbiguousTime(new DateTime(2026, 11, 15, 0, 30, 0)));
        // the first midnight is 02:00 UTC (summer, -2), the second 03:00 UTC (standard, -3); the day ends 03:00 UTC on 16 Nov
        long firstMidnight = new DateTime(2026, 11, 15, 2, 0, 0, DateTimeKind.Utc).Ticks;
        var outages = new List<Outage>
        {
            // 23:50 on 14 Nov
            new(firstMidnight - 10 * TimeSpan.TicksPerMinute, firstMidnight - 5 * TimeSpan.TicksPerMinute, "internet"),
            // the first 00:30 on 15 Nov
            new(firstMidnight + 30 * TimeSpan.TicksPerMinute, firstMidnight + 35 * TimeSpan.TicksPerMinute, "internet"),
        };
        CalendarMonth m = CalendarMonth.Build(new Dictionary<string, double[]>(), outages, 2026, 11, Today, null, zone);
        Assert.Equal(1, m.Days[13].Outages);
        Assert.Equal(1, m.Days[14].Outages);
        Assert.Equal(0, m.Days[15].Outages);

        // the day runs 25 hours: an outage across all of it counts each of them
        long longStart = firstMidnight - TimeSpan.TicksPerHour, longEnd = new DateTime(2026, 11, 16, 4, 0, 0, DateTimeKind.Utc).Ticks;
        CalendarMonth whole = CalendarMonth.Build(new Dictionary<string, double[]>(),
            [new Outage(longStart, longEnd, "internet")], 2026, 11, Today, null, zone);
        Assert.Equal(25 * 3600, whole.Days[14].OutageSeconds, 6);
        Assert.Equal(3600, whole.Days[13].OutageSeconds, 6);
        Assert.Equal(3600, whole.Days[15].OutageSeconds, 6);
    }

    [Fact]
    public void ADaysQualityComesFromItsProbes()
    {
        Assert.Equal("good", CalendarMonth.ProbeQuality([0, 0, 0, 0, 0, 0, 0, 2000, 100, 100]));      // 20 ms, no loss
        Assert.Equal("fair", CalendarMonth.ProbeQuality([0, 0, 0, 0, 0, 0, 0, 9000, 100, 100]));      // 90 ms
        Assert.Equal("fair", CalendarMonth.ProbeQuality([0, 0, 0, 0, 0, 0, 0, 2000, 98, 100]));       // 2% loss
        Assert.Equal("poor", CalendarMonth.ProbeQuality([0, 0, 0, 0, 0, 0, 0, 2000, 90, 100]));       // 10% loss
        Assert.Equal("poor", CalendarMonth.ProbeQuality([0, 0, 0, 0, 0, 0, 0, 0, 0, 100]));           // nothing answered
        Assert.Equal("", CalendarMonth.ProbeQuality([0, 0, 0, 0, 0, 0, 0]));                          // no probes kept
        Assert.Equal("", CalendarMonth.ProbeQuality([0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));

        CalendarMonth m = Build(new Dictionary<string, double[]> { ["2026-11-02"] = [1e9, 1e8, 0, 0, 0, 0, 0, 9000, 100, 100] });
        Assert.Equal("fair", m.Days[1].Quality);
    }

    [Fact]
    public void TooltipsAndScreenReaderNames()
    {
        var days = new Dictionary<string, double[]>
        {
            ["2026-11-03"] = [3.8e9, 0.4e9, 0, 0, 0, 0, 0],
            ["2026-11-04"] = [1e9, 1e8, 0, 0, 0, 0, 0, 2000, 100, 100],
        };
        var outages = new List<Outage>
        {
            new(Local(11, 3, 8, 0), Local(11, 3, 8, 6), "internet"),
            new(Local(11, 5, 8, 0), Local(11, 5, 8, 5), "internet"),
            new(Local(11, 5, 9, 0), Local(11, 5, 9, 9), "internet"),
        };
        CalendarMonth m = Build(days, outages);
        Assert.Equal("Tue 3 Nov: 4.2 GB used (3.8 GB down, 400 MB up), 1 outage (6 min), connection poor.", m.Tooltip(m.Days[2], false));
        Assert.Equal("Tue 3 Nov: 4.2 GB used (3.8 GB down, 400 MB up), 1 outage (6 min), connection poor. "
            + "Next: click the day for its hours.", m.Tooltip(m.Days[2], true));
        Assert.Equal("Wed 4 Nov: 1.1 GB used (1 GB down, 100 MB up), no outages, connection good.", m.Tooltip(m.Days[3], false));
        Assert.Equal("Thu 5 Nov: no use recorded, 2 outages (14 min in all), connection poor.", m.Tooltip(m.Days[4], false));
        Assert.Equal("Sun 1 Nov: nothing recorded.", m.Tooltip(m.Days[0], false));
        Assert.Equal("Sun 1 Nov: nothing recorded. Next: click the day for its hours.", m.Tooltip(m.Days[0], true));
        CalendarMonth sep = Build(new Dictionary<string, double[]> { ["2026-09-01"] = [1e9, 0, 0, 0, 0, 0, 0] }, month: 9);
        // outages not kept that far back; the month's short name is the culture's own ('Sept' in en-AU under ICU, 'Sep' elsewhere)
        string september = new DateTime(2026, 9, 1).ToString("MMM", CultureInfo.GetCultureInfo("en-AU"));
        Assert.Equal("Tue 1 " + september + ": 1 GB used (1 GB down, 0 KB up).", sep.Tooltip(sep.Days[0], false));

        Assert.Equal("3 November, 4.2 gigabytes, 1 outage, connection poor", m.SpokenName(m.Days[2]));
        Assert.Equal("4 November, 1.1 gigabytes", m.SpokenName(m.Days[3]));
        Assert.Equal("1 November, nothing recorded", m.SpokenName(m.Days[0]));
        CalendarMonth small = Build(new Dictionary<string, double[]> { ["2026-11-07"] = [5e5, 0, 0, 0, 0, 0, 0] });
        Assert.Equal("7 November, 500 kilobytes", small.SpokenName(small.Days[6]));
    }
}
