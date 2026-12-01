// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;

namespace Midway.Core;

/// <summary>
/// One bar of the 12-month chart: a period's bytes, as the allowance counts them.
/// </summary>
/// <param name="Start">The first day of the period.</param>
/// <param name="End">The day after its last (the next period's first day).</param>
/// <param name="Bytes">Bytes both ways over the period (to today, for the current one).</param>
/// <param name="HasData">True when any day of it was recorded; false before the history began.</param>
/// <param name="Partial">True for the period still running.</param>
/// <param name="Label">The axis label: 'Nov', or '15 Nov' when periods start on another day than the 1st.</param>
/// <param name="Tip">What hovering the bar says: 'November 2026: 123.45 GB', and the share of the allowance when one is set.</param>
public sealed record MonthBar(DateTime Start, DateTime End, double Bytes, bool HasData, bool Partial, string Label, string Tip);

/// <summary>
/// Issue #106: the data for the 12-month chart in History: the last 12 periods as bars, oldest
/// first, ending with the one running now; the allowance as a line when one is set; and a round
/// ceiling for the scale (<see cref="Formats.NiceMax"/>, labelled with <see cref="Formats.FormatScale"/>).
/// <para>
/// Decisions: with an allowance set the bars are its periods (from the reset day to the same day a
/// month later, <see cref="Allowance.Period"/>), so each bar can be read against the line; without
/// one they are calendar months. With the reset day on the 1st the two are the same. Bytes are
/// counted as the allowance counts them (both ways; the service's own bytes left out unless
/// counted), from whichever days are passed in, so a chart for one network (issue #105) takes
/// that network's days. A correction (issue #103) is not shown: it is a figure for the period as a
/// whole, not for its days, and the chart shows what was measured. The scale is in GB.
/// </para>
/// </summary>
/// <param name="Bars">Twelve bars, oldest first.</param>
/// <param name="ScaleGB">The chart's ceiling in GB: a round number a little above the tallest bar or the allowance.</param>
/// <param name="ScaleText">The ceiling's label: '200 GB'.</param>
/// <param name="LimitGB">The allowance in GB for the line, or null when none is set.</param>
/// <param name="Summary">The chart's name for a screen reader: its busiest period, and the allowance.</param>
public sealed record MonthChart(IReadOnlyList<MonthBar> Bars, double ScaleGB, string ScaleText, double? LimitGB, string Summary)
{
    /// <summary>How many bars the chart has.</summary>
    public const int Count = 12;

    /// <summary>A bar's height as a share of the chart (0 to 1).</summary>
    public double Fraction(MonthBar bar)
    {
        ArgumentNullException.ThrowIfNull(bar);
        return Math.Clamp(bar.Bytes / 1e9 / ScaleGB, 0.0, 1.0);
    }

    /// <summary>The allowance line's height as a share of the chart, or null when none is set.</summary>
    public double? LimitFraction => LimitGB is double l ? Math.Clamp(l / ScaleGB, 0.0, 1.0) : null;

    /// <summary>
    /// Builds the chart from the history's days (local 'yyyy-MM-dd' to the day slots). An allowance
    /// of 0 or less is none; the reset day is then ignored.
    /// </summary>
    public static MonthChart Build(IReadOnlyDictionary<string, double[]> days, bool countService, DateTime now, double limitGB, int resetDay)
    {
        ArgumentNullException.ThrowIfNull(days);
        bool limited = limitGB > 0;
        int day = limited ? Math.Clamp(resetDay, 1, 28) : 1;
        CultureInfo au = CultureInfo.GetCultureInfo("en-AU");
        (DateTime current, _) = Allowance.Period(now, day);
        var bars = new List<MonthBar>(Count);
        for (int i = Count - 1; i >= 0; i--)
        {
            DateTime start = current.AddMonths(-i), end = start.AddMonths(1);
            bool partial = i == 0;
            DateTime last = partial ? now : end.AddDays(-1);
            double bytes = Allowance.Counted(days, start, last, countService);
            bool has = false;
            for (DateTime d = start.Date; d <= last.Date && !has; d = d.AddDays(1))
            {
                has = days.TryGetValue(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out double[]? v) && v.Length >= 4;
            }
            string label = day == 1 ? start.ToString("MMM", au) : start.ToString("d MMM", au);
            string name = day == 1 ? start.ToString("MMMM yyyy", au) : start.ToString("d MMM", au) + " to " + end.AddDays(-1).ToString("d MMM yyyy", au);
            string tip = name + (partial ? " so far: " : ": ");
            if (!has) { tip += "nothing recorded"; }
            else
            {
                tip += Formats.FormatTotal(bytes);
                if (limited)
                {
                    tip += string.Format(CultureInfo.CurrentCulture, " ({0}% of the {1} GB allowance)", (int)Math.Floor(100.0 * bytes / (limitGB * 1e9)), Formats.FormatScale(limitGB));
                }
            }
            bars.Add(new MonthBar(start, end, bytes, has, partial, label, tip));
        }
        double peak = bars.Max(b => b.Bytes) / 1e9;
        double scale = Formats.NiceMax(Math.Max(peak, limited ? limitGB : 0));
        string summary;
        MonthBar? busiest = bars.Where(b => b.HasData).OrderByDescending(b => b.Bytes).FirstOrDefault();
        if (busiest is null) { summary = "Chart, last 12 months: nothing recorded yet"; }
        else
        {
            string when = day == 1 ? busiest.Start.ToString("MMMM yyyy", au) : "the period from " + busiest.Start.ToString("d MMM yyyy", au);
            summary = "Chart, last 12 months: busiest " + when + ", " + Formats.FormatTotal(busiest.Bytes);
        }
        if (limited) { summary += "; allowance " + Formats.FormatScale(limitGB) + " GB"; }
        return new MonthChart(bars, scale, Formats.FormatScale(scale) + " GB", limited ? limitGB : null, summary);
    }
}
