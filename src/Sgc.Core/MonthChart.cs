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
/// One bar of the 12-month chart: a period's bytes, as the allowance counts them.
/// </summary>
/// <param name="Start">The first day of the period.</param>
/// <param name="End">The day after its last (the next period's first day).</param>
/// <param name="Bytes">Bytes both ways over the period (to today, for the current one), with the correction when <paramref name="Corrected"/>.</param>
/// <param name="HasData">True when any day of it was recorded, or a correction gives it a figure; false before the history began.</param>
/// <param name="Partial">True for the period still running.</param>
/// <param name="Label">The axis label: 'Nov', or '15 Nov' when periods start on another day than the 1st.</param>
/// <param name="Tip">What hovering the bar says: 'November 2026: 123.45 GB', and the share of the allowance when one is set.</param>
/// <param name="FirstDay">
/// The first day recorded, when the history began after the period did (so the bar covers only
/// part of it, and its tip says 'from 28 Oct'); null when the period was recorded from its start,
/// or nothing of it was.
/// </param>
/// <param name="Corrected">True for the current period when the allowance's correction (issue sgc-labs/MALP#11) is in its figure.</param>
public sealed record MonthBar(DateTime Start, DateTime End, double Bytes, bool HasData, bool Partial, string Label, string Tip, DateTime? FirstDay = null, bool Corrected = false)
{
    /// <summary>True unless the history began part way through the period (<see cref="FirstDay"/>).</summary>
    public bool Complete => FirstDay is null;
}

/// <summary>
/// Issue sgc-labs/MALP#8: the data for the 12-month chart in History: the last 12 periods as bars, oldest
/// first, ending with the one running now; the allowance as a line when one is set; and a round
/// ceiling for the scale (<see cref="Formats.NiceMax"/>, labelled with <see cref="Formats.FormatScale"/>).
/// <para>
/// Decisions: with an allowance set the bars are its periods (from the reset day to the same day a
/// month later, <see cref="Allowance.Period"/>), so each bar can be read against the line; without
/// one they are calendar months. With the reset day on the 1st the two are the same. Bytes are
/// counted as the allowance counts them (both ways; the service's own bytes left out unless
/// counted), from whichever days are passed in, so a chart for one network (issue sgc-labs/MALP#9) takes
/// that network's days. The scale is in GB.
/// </para>
/// <para>
/// The period the history began in is usually recorded only from part way through; its bar says
/// so ('October 2026 (from 28 Oct): ...', <see cref="MonthBar.FirstDay"/>) rather than pass for a
/// light month.
/// </para>
/// <para>
/// A correction (issue sgc-labs/MALP#11) is in the current bar when it applies to the allowance
/// (<see cref="UsageCorrection.AppliesTo(DateTime, string?, bool)"/>), and its tip says so: the
/// bar is read against the allowance line, and the allowance's own figure is the corrected one,
/// so the two must agree. It is the provider's figure for the period as a whole, so that bar is
/// never marked as recorded from part way. Earlier periods had no correction and show what was
/// measured.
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
    /// of 0 or less (or NaN or infinite) is none; the reset day and any correction are then ignored.
    /// The allowance is named as set (<see cref="Formats.FormatAmount"/>), never rounded up.
    /// </summary>
    /// <param name="days">The days counted: the history's, or one network's.</param>
    /// <param name="countService">Whether the service's own bytes are counted.</param>
    /// <param name="now">The local time now.</param>
    /// <param name="limitGB">The allowance in GB; 0 or less, NaN or infinite for none.</param>
    /// <param name="resetDay">The allowance's reset day.</param>
    /// <param name="correction">The allowance's correction, if one was made; put in the current bar only when it applies.</param>
    /// <param name="networkKey">The key of the network <paramref name="days"/> are for; null or '' for all networks.</param>
    public static MonthChart Build(IReadOnlyDictionary<string, double[]> days, bool countService, DateTime now, double limitGB, int resetDay, UsageCorrection? correction = null, string? networkKey = null)
    {
        ArgumentNullException.ThrowIfNull(days);
        bool limited = limitGB > 0 && !double.IsInfinity(limitGB);   // NaN is not above 0; as Allowance.Status
        int day = limited ? Math.Clamp(resetDay, 1, 28) : 1;
        CultureInfo au = CultureInfo.GetCultureInfo("en-AU");
        (DateTime current, _) = Allowance.Period(now, day);
        DateTime? began = FirstRecorded(days);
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
            bool corrected = partial && limited && correction is not null && correction.AppliesTo(start, networkKey, countService);
            if (corrected) { bytes = correction!.Apply(bytes); }
            DateTime? first = !corrected && began is DateTime b && b > start.Date && b <= last.Date ? b : null;
            string label = day == 1 ? start.ToString("MMM", au) : start.ToString("d MMM", au);
            string name = day == 1 ? start.ToString("MMMM yyyy", au) : start.ToString("d MMM", au) + " to " + end.AddDays(-1).ToString("d MMM yyyy", au);
            string tip = name + (first is DateTime f ? " (from " + f.ToString("d MMM", au) + ")" : string.Empty) + (partial ? " so far: " : ": ");
            if (!has && !corrected) { tip += "nothing recorded"; }
            else
            {
                tip += Formats.FormatTotal(bytes);
                if (limited)
                {
                    tip += string.Format(CultureInfo.CurrentCulture, " ({0}% of the {1} GB allowance)", Allowance.PercentOf(bytes, limitGB * 1e9), Formats.FormatAmount(limitGB));
                }
                if (corrected) { tip += ", corrected to your provider's count on " + correction!.SetAt.ToString("d MMM", au); }
            }
            bars.Add(new MonthBar(start, end, bytes, has || corrected, partial, label, tip, first, corrected));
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
        if (limited) { summary += "; allowance " + Formats.FormatAmount(limitGB) + " GB"; }
        return new MonthChart(bars, scale, Formats.FormatScale(scale) + " GB", limited ? limitGB : null, summary);
    }

    /// <summary>The first day the history holds a record for (as the bars count one: 4 slots or more), or null for none.</summary>
    private static DateTime? FirstRecorded(IReadOnlyDictionary<string, double[]> days)
    {
        DateTime? first = null;
        foreach (KeyValuePair<string, double[]> kv in days)
        {
            if (kv.Value is not { Length: >= 4 } || !DateTime.TryParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d)) { continue; }
            if (first is null || d < first) { first = d; }
        }
        return first;
    }
}
