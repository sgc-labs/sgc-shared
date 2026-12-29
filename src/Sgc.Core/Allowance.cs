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
/// Where a monthly data allowance stands. <paramref name="Correction"/> is the provider's figure the count was matched to, when one applies
/// to this period; <see cref="Used"/> already includes it. <paramref name="Network"/> is the name of the one network the allowance counts,
/// or null when it counts them all. <paramref name="CountedFrom"/> is the first day there is a count for, or null when that is not known.
/// </summary>
public sealed record AllowanceStatus(double Used, double Limit, long Percent, DateTime Start, DateTime End,
    UsageCorrection? Correction = null, string? Network = null, DateTime? CountedFrom = null)
{
    /// <summary>
    /// The line both apps show: 'Data allowance: 12.3 GB of 50 GB used (24%), starts again 1 Dec'. For one network, 'Data allowance on
    /// Phone hotspot: ...'.
    /// </summary>
    public string Text(double limitGB)
    {
        CultureInfo au = CultureInfo.GetCultureInfo("en-AU");
        string on = string.IsNullOrEmpty(Network) ? string.Empty : " on " + Network;
        return string.Format(CultureInfo.CurrentCulture, "Data allowance{0}: {1} of {2} GB used ({3}%), starts again {4}",
            on, Formats.FormatTotal(Used), Formats.FormatAmount(limitGB), Percent, End.ToString("d MMM", au));
    }

    /// <summary>
    /// Where the period is heading, from the third day counted (before that it is noise), and what is left a day; over the limit, by how
    /// much.
    /// </summary>
    public string Pace(DateTime now)
    {
        static string Gb(double bytes)
        {
            double g = bytes / 1e9;
            return FrameworkNumber.Format(g, g >= 10 ? "N0" : g >= 1 ? "N1" : "N2", CultureInfo.CurrentCulture);
        }
        if (Used >= Limit) { return "About " + Gb(Used - Limit) + " GB over the allowance"; }
        double daysLeft = Math.Max(1.0, Math.Ceiling((End - now).TotalDays));
        string left = "about " + Gb((Limit - Used) / daysLeft) + " GB a day left";
        // the provider's figure is for the whole period, whenever the counting began
        DateTime from = Correction is null && CountedFrom is DateTime first && first > Start ? first : Start;
        double elapsed = (now - from).TotalDays;
        if (elapsed < 2) { return "A" + left[1..]; }
        double pace = Used / elapsed * (End - Start).TotalDays;
        return "On pace for about " + Gb(pace) + " of " + Formats.FormatAmount(Limit / 1e9) + " GB  ·  " + left;
    }
}

/// <summary>
/// A monthly data allowance counted from the usage history. The history's service slots (2 and 3) are what an app may leave out.
/// </summary>
public static class Allowance
{
    /// <summary>
    /// The period that <paramref name="now"/> falls in: from the reset day (1 to 31) to the same day a month later, or the last day of a month
    /// that has no such day. The reset day itself starts a new period.
    /// </summary>
    public static (DateTime Start, DateTime End) Period(DateTime now, int resetDay)
    {
        var month = new DateTime(now.Year, now.Month, 1, 0, 0, 0, now.Kind);
        DateTime start = ResetIn(month, resetDay);
        return now.Date < start ? (ResetIn(month.AddMonths(-1), resetDay), start) : (start, ResetIn(month.AddMonths(1), resetDay));
    }

    private static DateTime ResetIn(DateTime month, int day) =>
        month.AddDays(Math.Clamp(day, 1, DateTime.DaysInMonth(month.Year, month.Month)) - 1);

    /// <summary>
    /// The allowance across all networks, or null when no limit is set (0 or less, NaN or infinite). Each day counts the PC's bytes both
    /// ways, less the service's when <paramref name="countService"/> is false, never below zero for a day. A <paramref name="correction"/>
    /// counts only if made this period, for all networks, with the same service setting. For one network use
    /// <see cref="NetworkUsage.Status"/>.
    /// </summary>
    public static AllowanceStatus? Status(IReadOnlyDictionary<string, double[]> days, double limitGB, int resetDay, bool countService,
        DateTime now, UsageCorrection? correction = null) =>
        Status(days, limitGB, resetDay, countService, now, correction, string.Empty);

    /// <summary>
    /// As the public <see cref="Status(IReadOnlyDictionary{string, double[]}, double, int, bool, DateTime, UsageCorrection?)"/>, for the
    /// days of the network kept under <paramref name="networkKey"/> ('' for all).
    /// </summary>
    internal static AllowanceStatus? Status(IReadOnlyDictionary<string, double[]> days, double limitGB, int resetDay, bool countService,
        DateTime now, UsageCorrection? correction, string networkKey)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (!(limitGB > 0) || double.IsInfinity(limitGB)) { return null; }   // NaN is not above 0
        (DateTime start, DateTime end) = Period(now, resetDay);
        double used = Counted(days, start, now, countService);
        if (correction is not null && correction.AppliesTo(start, networkKey, countService)) { used = correction.Apply(used); }
        else { correction = null; }
        double limit = limitGB * 1e9;
        // one network may only have been joined late in the period, and then nothing was used on it before
        DateTime? from = networkKey.Length == 0 ? FirstRecorded(days) : null;
        return new AllowanceStatus(used, limit, PercentOf(used, limit), start, end, correction, CountedFrom: from);
    }

    /// <summary>The first day the history holds a record for (as the allowance counts one: 4 slots or more), or null for none.</summary>
    public static DateTime? FirstRecorded(IReadOnlyDictionary<string, double[]> days)
    {
        ArgumentNullException.ThrowIfNull(days);
        DateTime? first = null;
        foreach (KeyValuePair<string, double[]> kv in days)
        {
            if (kv.Value is not { Length: >= 4 }
                || !DateTime.TryParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d))
            {
                continue;
            }
            if (first is null || d < first) { first = d; }
        }
        return first;
    }

    /// <summary>
    /// The whole percentage of <paramref name="limit"/> that <paramref name="used"/> bytes are, rounded down and capped at
    /// <see cref="long.MaxValue"/>.
    /// </summary>
    internal static long PercentOf(double used, double limit)
    {
        double ratio = Math.Floor(100.0 * used / limit);
        return ratio < 9e18 ? (long)ratio : long.MaxValue;
    }

    /// <summary>
    /// The bytes the allowance counts from the day of <paramref name="start"/> to the day of <paramref name="now"/>, both included, less
    /// the service's own bytes when <paramref name="countService"/> is false (never below zero for a day).
    /// </summary>
    public static double Counted(IReadOnlyDictionary<string, double[]> days, DateTime start, DateTime now, bool countService)
    {
        ArgumentNullException.ThrowIfNull(days);
        double used = 0;
        for (DateTime d = start.Date; d <= now.Date; d = d.AddDays(1))
        {
            if (!days.TryGetValue(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out double[]? v) || v.Length < 4) { continue; }
            double day = v[0] + v[1];
            if (!countService) { day = Math.Max(0.0, day - v[2] - v[3]); }
            used += day;
        }
        return used;
    }

    /// <summary>
    /// A day's bytes both ways, counted as the allowance counts them;
    /// the daily alert compares it with the amount set.
    /// </summary>
    public static double DayUse(IReadOnlyDictionary<string, double[]> days, bool countService, DateTime day)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (!days.TryGetValue(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), out double[]? v) || v.Length < 4) { return 0; }
        double d = v[0] + v[1];
        return countService ? d : Math.Max(0.0, d - v[2] - v[3]);
    }
}
