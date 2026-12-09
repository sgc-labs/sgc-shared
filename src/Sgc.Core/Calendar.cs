// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Globalization;

namespace Sgc.Core;

/// <summary>
/// One day of the calendar (issue sgc-labs/MALP#4): what the PC used and what went wrong.
/// </summary>
/// <param name="Date">The local day.</param>
/// <param name="HasData">True when the history has a row for the day; a day before the history starts, or still to come, has none.</param>
/// <param name="In">Bytes the PC downloaded (history day slot 0).</param>
/// <param name="Out">Bytes the PC uploaded (history day slot 1).</param>
/// <param name="Outages">Outages that touched the day (one across midnight counts on both days); -1 when the outage log may no longer hold all of the day's.</param>
/// <param name="OutageSeconds">How long those outages lasted within the day.</param>
/// <param name="Quality">
/// The day's overall connection quality: 'poor' with an outage, else 'good', 'fair' or 'poor' from the
/// day's mean latency and total loss (so one bad hour in a good day may not show); '' when not measured.
/// </param>
/// <param name="Band">The day's shade, 0 (nothing used) to <see cref="CalendarMonth.BandCount"/> (near the month's busiest day).</param>
public sealed record CalendarDay(DateOnly Date, bool HasData, double In, double Out, int Outages, double OutageSeconds, string Quality, int Band)
{
    /// <summary>Bytes both ways.</summary>
    public double Total => In + Out;
}

/// <summary>One step of the calendar's legend: the shade, the bytes a day it covers (above From, up to To), and its words.</summary>
public sealed record CalendarBand(int Band, double From, double To, string Text);

/// <summary>
/// The figures behind the calendar view in History (issue sgc-labs/MALP#4): one month of days from the usage
/// history and the outage log, laid out in weeks, each day shaded by its use against the month's
/// busiest day. Dates and week starts follow en-AU unless another culture is given.
/// </summary>
public sealed class CalendarMonth
{
    /// <summary>The shades above zero: a day's use is placed in quarters of the month's busiest day.</summary>
    public const int BandCount = 4;

    /// <summary>
    /// How long the outage log keeps outages (Add-Outage in Chappaai.ps1 drops those that ended more than
    /// this many days before the last one was added). So only the days after today less this many are
    /// whole in the log; the day this many days back may have lost its earlier outages.
    /// </summary>
    public const int OutageDaysKept = 30;

    private CalendarMonth(int year, int month, CultureInfo culture, IReadOnlyList<CalendarDay> days, double peak)
    {
        Year = year;
        Month = month;
        Culture = culture;
        Days = days;
        Peak = peak;
        FirstDayOfWeek = culture.DateTimeFormat.FirstDayOfWeek;
        DayNames = Enumerable.Range(0, 7).Select(i => culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(((int)FirstDayOfWeek + i) % 7))).ToArray();
        var first = new DateOnly(year, month, 1);
        int lead = ((int)first.DayOfWeek - (int)FirstDayOfWeek + 7) % 7;
        int rows = (lead + days.Count + 6) / 7;
        var weeks = new List<IReadOnlyList<CalendarDay?>>(rows);
        for (int r = 0; r < rows; r++)
        {
            var week = new CalendarDay?[7];
            for (int c = 0; c < 7; c++)
            {
                int i = r * 7 + c - lead;
                if (i >= 0 && i < days.Count) { week[c] = days[i]; }
            }
            weeks.Add(week);
        }
        Weeks = weeks;
        var legend = new List<CalendarBand> { new(0, 0, 0, "Nothing used") };
        for (int b = 1; b <= BandCount && peak > 0; b++)
        {
            double from = peak * (b - 1) / BandCount, to = peak * b / BandCount;
            legend.Add(new CalendarBand(b, from, to, b == 1 ? "Up to " + Formats.FormatTotal(to) : Formats.FormatTotal(from) + " to " + Formats.FormatTotal(to)));
        }
        Legend = legend;
    }

    /// <summary>The year.</summary>
    public int Year { get; }

    /// <summary>The month, 1 to 12.</summary>
    public int Month { get; }

    /// <summary>The culture the dates are written in and the weeks start by.</summary>
    public CultureInfo Culture { get; }

    /// <summary>The month's heading, such as 'November 2026'.</summary>
    public string Title => new DateTime(Year, Month, 1).ToString("MMMM yyyy", Culture);

    /// <summary>Every day of the month, the 1st first.</summary>
    public IReadOnlyList<CalendarDay> Days { get; }

    /// <summary>The most bytes (both ways) any day of the month used; 0 when none used any.</summary>
    public double Peak { get; }

    /// <summary>The day each week starts on (Monday for en-AU).</summary>
    public DayOfWeek FirstDayOfWeek { get; }

    /// <summary>The seven column headings in order, such as 'Mon' to 'Sun'.</summary>
    public IReadOnlyList<string> DayNames { get; }

    /// <summary>The grid: 4 to 6 weeks of 7 cells; null for the cells before the 1st and after the last day.</summary>
    public IReadOnlyList<IReadOnlyList<CalendarDay?>> Weeks { get; }

    /// <summary>The legend under the grid: 'Nothing used', then each shade's range; just the first when nothing was used.</summary>
    public IReadOnlyList<CalendarBand> Legend { get; }

    /// <summary>
    /// Builds a month from the history's days ('yyyy-MM-dd' to its figures, as <see cref="HistoryStore.Days"/>)
    /// and the outage log. Outages are split at local midnight; days <see cref="OutageDaysKept"/> or
    /// more days before <paramref name="today"/> show the outages as not known. An outage still going
    /// is passed in the list with its end set to now, so today shows it.
    /// </summary>
    /// <param name="days">The history's days.</param>
    /// <param name="outages">The outage log, in UTC ticks.</param>
    /// <param name="year">The year.</param>
    /// <param name="month">The month, 1 to 12.</param>
    /// <param name="today">The local day today.</param>
    /// <param name="culture">For the dates and the first day of the week; en-AU when left out.</param>
    /// <param name="zone">The time zone the days are local to; this PC's when left out.</param>
    public static CalendarMonth Build(IReadOnlyDictionary<string, double[]> days, IReadOnlyList<Outage> outages, int year, int month, DateOnly today, CultureInfo? culture = null, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(outages);
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        culture ??= CultureInfo.GetCultureInfo("en-AU");
        zone ??= TimeZoneInfo.Local;
        DateOnly kept = today.AddDays(-OutageDaysKept);
        int count = DateTime.DaysInMonth(year, month);
        var raw = new List<(DateOnly Date, bool Has, double In, double Out, int N, double Secs, string Q)>(count);
        for (int i = 1; i <= count; i++)
        {
            var date = new DateOnly(year, month, i);
            bool has = days.TryGetValue(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out double[]? d) && d.Length >= 2;
            double dIn = has ? Math.Max(0, d![0]) : 0, dOut = has ? Math.Max(0, d![1]) : 0;
            int n = -1;
            double secs = 0;
            if (date > kept)
            {
                long start = LocalMidnightUtc(date, zone), end = LocalMidnightUtc(date.AddDays(1), zone);
                n = 0;
                foreach (Outage o in outages)
                {
                    // a span touches the day when it overlaps it; one with no length, when it falls inside
                    bool touches = o.EndTicks > o.StartTicks ? o.StartTicks < end && o.EndTicks > start : o.StartTicks >= start && o.StartTicks < end;
                    if (!touches) { continue; }
                    n++;
                    secs += Math.Max(0, Math.Min(o.EndTicks, end) - Math.Max(o.StartTicks, start)) / (double)TimeSpan.TicksPerSecond;
                }
            }
            string q = n > 0 ? "poor" : has ? ProbeQuality(d!) : string.Empty;
            raw.Add((date, has, dIn, dOut, n, secs, q));
        }
        double peak = raw.Count == 0 ? 0 : raw.Max(r => r.In + r.Out);
        var list = raw.Select(r => new CalendarDay(r.Date, r.Has, r.In, r.Out, r.N, r.Secs, r.Q, BandOf(r.In + r.Out, peak))).ToArray();
        return new CalendarMonth(year, month, culture, list, peak);
    }

    /// <summary>The shade for a day's bytes against the month's busiest day: 0 for none, else 1 to <see cref="BandCount"/>.</summary>
    public static int BandOf(double total, double peak)
    {
        if (!(total > 0) || !(peak > 0)) { return 0; }
        return Math.Clamp((int)Math.Ceiling(BandCount * total / peak), 1, BandCount);
    }

    /// <summary>
    /// A day's quality from its probes (history day slots 7 to 9: latency sum, answered, sent), by the
    /// same limits as the quality dot; a whole day has no jitter figure, so only latency and loss count.
    /// '' when the day has no probes.
    /// </summary>
    public static string ProbeQuality(double[] day)
    {
        ArgumentNullException.ThrowIfNull(day);
        if (day.Length < 10 || day[9] <= 0) { return string.Empty; }
        double loss = (day[9] - day[8]) / day[9] * 100.0;
        var stats = day[8] > 0 ? new LegStats((int)day[9], day[7] / day[8], 0, loss) : new LegStats((int)day[9], -1, -1, 100);
        return Sgc.Core.Quality.Summary(stats, null);
    }

    /// <summary>
    /// The day's tooltip: 'Tue 3 Nov: 4.20 GB used (3.80 GB down, 400.0 MB up), 1 outage (6 min),
    /// connection poor.' With <paramref name="hoursAvailable"/>, it ends with the hint to click for
    /// the day's hours (the history keeps hours for the last 24 only).
    /// </summary>
    public string Tooltip(CalendarDay day, bool hoursAvailable)
    {
        ArgumentNullException.ThrowIfNull(day);
        string text = Summary(day);
        return hoursAvailable ? text + " Next: click the day for its hours." : text;
    }

    private string Summary(CalendarDay day)
    {
        string head = day.Date.ToString("ddd d MMM", Culture) + ": ";
        if (!day.HasData && day.Outages <= 0) { return head + "nothing recorded."; }
        var parts = new List<string>
        {
            day.HasData
                ? Formats.FormatTotal(day.Total) + " used (" + Formats.FormatTotal(day.In) + " down, " + Formats.FormatTotal(day.Out) + " up)"
                : "no use recorded",
        };
        if (day.Outages == 0) { parts.Add("no outages"); }
        else if (day.Outages > 0) { parts.Add(OutageText(day)); }
        if (day.Quality.Length > 0) { parts.Add("connection " + day.Quality); }
        return head + string.Join(", ", parts) + ".";
    }

    /// <summary>The day's name for a screen reader: '3 November, 4.20 gigabytes, 1 outage'.</summary>
    public string SpokenName(CalendarDay day)
    {
        ArgumentNullException.ThrowIfNull(day);
        var parts = new List<string> { day.Date.ToString("d MMMM", Culture) };
        parts.Add(day.HasData ? Spoken(Formats.FormatTotal(day.Total)) : "nothing recorded");
        if (day.Outages > 0) { parts.Add(Formats.FormatCount(day.Outages, "outage", "outages")); }
        if (day.Quality is "fair" or "poor") { parts.Add("connection " + day.Quality); }
        return string.Join(", ", parts);
    }

    private static string OutageText(CalendarDay day)
    {
        string time = Formats.FormatMinutes((long)Math.Ceiling(day.OutageSeconds));
        return Formats.FormatCount(day.Outages, "outage", "outages") + " (" + time + (day.Outages > 1 ? " in all)" : ")");
    }

    private static string Spoken(string total) =>
        total.EndsWith(" GB", StringComparison.Ordinal) ? total[..^3] + " gigabytes"
        : total.EndsWith(" MB", StringComparison.Ordinal) ? total[..^3] + " megabytes"
        : total.EndsWith(" KB", StringComparison.Ordinal) ? total[..^3] + " kilobytes"
        : total;

    // A local midnight in UTC ticks. Where a clock change skips midnight, the day starts at the first
    // time that exists; where midnight happens twice, at the first.
    private static long LocalMidnightUtc(DateOnly date, TimeZoneInfo zone)
    {
        DateTime t = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        for (int i = 0; i < 4 && zone.IsInvalidTime(t); i++) { t = t.AddMinutes(30); }
        if (zone.IsAmbiguousTime(t)) { return (t - zone.GetAmbiguousTimeOffsets(t).Max()).Ticks; }
        return TimeZoneInfo.ConvertTimeToUtc(t, zone).Ticks;
    }
}
