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
/// A period's readings: how many, the lowest, the average and the peak, and the 50th, 95th and 99th
/// percentiles, each null until there are enough readings to give it (<see cref="Statistics.Percentile"/>).
/// </summary>
public sealed record PeriodStats(int Count, double Min, double Average, double Peak, double? P50, double? P95, double? P99);

/// <summary>A reading at a local time.</summary>
public sealed record TimedReading(DateTime Local, double Value);

/// <summary>Connection drops in a period: how many, minutes in all, the longest, and how many were of the internet and of the local network.</summary>
public sealed record DropStats(int Count, double Minutes, double LongestMinutes, int Internet, int LocalNetwork);

/// <summary>
/// A minute or a day of internet probes, as History keeps them: latency sum (ms), answered, sent,
/// and the slowest answer (ms), -1 where History does not keep it: its day slots keep no slowest
/// answer, and its minute slots last only 24 hours.
/// </summary>
public sealed record ProbeSlot(double SumMs, int Answered, int Sent, double WorstMs = -1);

/// <summary>A period's internet latency and loss: probes sent and answered, average and slowest ms (-1 none), loss %, and 'good', 'fair', 'poor' or ''.</summary>
public sealed record LatencyStats(int Sent, int Answered, double Average, double Worst, double Loss, string Level);

/// <summary>
/// The History window's Statistics sheet (issue sgc-labs/MALP#5): the lowest, average and peak of a period,
/// percentiles only where there are enough readings, busy hours against the rest, connection
/// drops, and latency and loss by the tooltip's rules.
/// </summary>
public static class Statistics
{
    /// <summary>A percentile is given only with at least this many readings above it, so it is never just the highest one or two.</summary>
    public const int ReadingsAbove = 10;

    /// <summary>The busy hours start at 7 pm local time (when most people are online, as the ACCC's broadband measurements use).</summary>
    public const int BusyFrom = 19;

    /// <summary>The busy hours end at 11 pm local time.</summary>
    public const int BusyTo = 23;

    /// <summary>The figures for some readings; below zero (not measured) and non-numbers are left out. Null with none.</summary>
    public static PeriodStats? Of(IEnumerable<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        List<double> v = values.Where(x => double.IsFinite(x) && x >= 0).Order().ToList();
        if (v.Count == 0) { return null; }
        return new PeriodStats(v.Count, v[0], v.Average(), v[^1], Percentile(v, 50), Percentile(v, 95), Percentile(v, 99));
    }

    /// <summary>
    /// The nearest-rank percentile of sorted readings: always a reading itself, never a value made
    /// up between two. Null unless <see cref="ReadingsAbove"/> readings lie above it.
    /// </summary>
    public static double? Percentile(IReadOnlyList<double> sorted, double percent)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        if (percent <= 0 || percent >= 100 || sorted.Count == 0) { return null; }
        int rank = (int)Math.Ceiling(percent / 100 * sorted.Count);
        if (sorted.Count - rank < ReadingsAbove) { return null; }
        return sorted[rank - 1];
    }

    /// <summary>Whether a local time falls in the busy hours.</summary>
    public static bool IsBusyHour(DateTime local) => local.Hour >= BusyFrom && local.Hour < BusyTo;

    /// <summary>
    /// The figures for the busy hours and for the other hours; either is null with no readings. It
    /// needs readings by the hour, which History keeps only for the last 24 hours (its minute slots).
    /// </summary>
    public static (PeriodStats? Busy, PeriodStats? Other) BusyHours(IEnumerable<TimedReading> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);
        List<TimedReading> all = readings.ToList();
        return (Of(all.Where(r => IsBusyHour(r.Local)).Select(r => r.Value)), Of(all.Where(r => !IsBusyHour(r.Local)).Select(r => r.Value)));
    }

    /// <summary>A line of figures, each written by <paramref name="format"/>: 'lowest a, average b, peak c; 95% at or below d, 99% at or below e'.</summary>
    public static string Describe(PeriodStats stats, Func<double, string> format)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(format);
        string s = "lowest " + format(stats.Min) + ", average " + format(stats.Average) + ", peak " + format(stats.Peak);
        var pc = new List<string>();
        if (stats.P95 is double p95) { pc.Add("95% at or below " + format(p95)); }
        if (stats.P99 is double p99) { pc.Add("99% at or below " + format(p99)); }
        return pc.Count == 0 ? s : s + "; " + string.Join(", ", pc);
    }

    /// <summary>'Busy hours (7 to 11 pm): average a; other hours: average b', or '' unless both have readings.</summary>
    public static string BusyHoursText(PeriodStats? busy, PeriodStats? other, Func<double, string> format)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (busy is null || other is null) { return string.Empty; }
        return string.Format(CultureInfo.CurrentCulture, "Busy hours ({0} to {1} pm): average {2}; other hours: average {3}", BusyFrom - 12, BusyTo - 12, format(busy.Average), format(other.Average));
    }

    /// <summary>
    /// The outages that overlap [<paramref name="fromUtc"/>, <paramref name="toUtc"/>), each counted
    /// only for its part inside: one that ends as the period starts belongs to the period before.
    /// </summary>
    public static DropStats Drops(IReadOnlyList<Outage> outages, DateTime fromUtc, DateTime toUtc)
    {
        ArgumentNullException.ThrowIfNull(outages);
        List<Outage> inside = outages.Where(o => o.EndTicks > fromUtc.Ticks && o.StartTicks < toUtc.Ticks).ToList();
        if (inside.Count == 0) { return new DropStats(0, 0, 0, 0, 0); }
        List<double> mins = inside.Select(o => (Math.Min(o.EndTicks, toUtc.Ticks) - Math.Max(o.StartTicks, fromUtc.Ticks)) / 6e8).ToList();
        int net = inside.Count(o => o.Kind == "internet");
        return new DropStats(inside.Count, mins.Sum(), mins.Max(), net, inside.Count - net);
    }

    /// <summary>'No connection drops', or 'n drops (a internet, b local network), x in all, the longest y'.</summary>
    public static string DropsText(DropStats drops)
    {
        ArgumentNullException.ThrowIfNull(drops);
        if (drops.Count == 0) { return "No connection drops"; }
        var kinds = new List<string>();
        if (drops.Internet > 0) { kinds.Add(string.Format(CultureInfo.CurrentCulture, "{0} internet", drops.Internet)); }
        if (drops.LocalNetwork > 0) { kinds.Add(string.Format(CultureInfo.CurrentCulture, "{0} local network", drops.LocalNetwork)); }
        string head = Formats.FormatCount(drops.Count, "drop", "drops") + " (" + string.Join(", ", kinds) + ")";
        string all = Formats.FormatMinutes((long)Math.Round(drops.Minutes * 60));
        if (drops.Count == 1) { return head + ", " + all; }
        return head + ", " + all + " in all, the longest " + Formats.FormatMinutes((long)Math.Round(drops.LongestMinutes * 60));
    }

    /// <summary>
    /// The latency and loss of some minutes or days of probes. History keeps no jitter, so the level
    /// is the tooltip's (<see cref="Quality.Summary"/>) on the median of the slots' averages and the
    /// loss. The slowest is -1 when no slot kept one.
    /// </summary>
    public static LatencyStats Latency(IEnumerable<ProbeSlot> slots)
    {
        ArgumentNullException.ThrowIfNull(slots);
        List<ProbeSlot> m = slots.Where(x => x.Sent > 0).ToList();
        int sent = m.Sum(x => x.Sent), answered = m.Sum(x => x.Answered);
        if (sent == 0) { return new LatencyStats(0, 0, -1, -1, 0, string.Empty); }
        double loss = 100.0 * (sent - answered) / sent;
        if (answered == 0) { return new LatencyStats(sent, 0, -1, -1, loss, Quality.Summary(new LegStats(sent, -1, -1, loss), null)); }
        List<double> avg = m.Where(x => x.Answered > 0).Select(x => x.SumMs / x.Answered).Order().ToList();
        double median = avg.Count % 2 == 1 ? avg[avg.Count / 2] : (avg[avg.Count / 2 - 1] + avg[avg.Count / 2]) / 2;
        double worst = m.Where(x => x.Answered > 0 && x.WorstMs >= 0).Select(x => x.WorstMs).DefaultIfEmpty(-1).Max();
        string level = Quality.Summary(new LegStats(sent, median, 0, loss), null);
        return new LatencyStats(sent, answered, m.Sum(x => x.SumMs) / answered, worst, loss, level);
    }

    /// <summary>
    /// The latency line, worded as History's day line (Get-RespDayText), with the level; '' when
    /// nothing was measured. The slowest is left out when it was not kept.
    /// </summary>
    public static string LatencyText(LatencyStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        if (stats.Sent == 0) { return string.Empty; }
        if (stats.Answered == 0) { return "Internet: no answer to any probe (100% loss)"; }
        CultureInfo c = CultureInfo.CurrentCulture;
        string slowest = stats.Worst < 0 ? string.Empty : " (slowest " + Quality.FormatMs(stats.Worst) + ")";
        return "Internet: latency " + FrameworkNumber.Format(stats.Average, "N0", c) + " ms on average" + slowest + ", loss " + FrameworkNumber.Format(stats.Loss, "N1", c) + "%: " + stats.Level;
    }
}
