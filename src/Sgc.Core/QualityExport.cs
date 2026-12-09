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
using System.Text;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// Issue sgc-labs/MALP#7: outages and connection quality in the CSV export and in Copy as text, for a
/// complaint to a provider. Extends Export-HistoryCsv and Get-HistoryText of Chappaai.ps1 the same
/// way: CSV numbers and dates in the invariant culture only (nothing can be read as a formula),
/// empty where nothing was recorded; text in the current culture with en-AU dates.
/// <para>
/// Decisions: the quality columns are added after the existing ones, so a spreadsheet built on
/// The relay app's file keeps working; the monitor app's file is the same without the Tor, clients and relays
/// columns, keeping the 'pc_' names so one spreadsheet reads both. Outage minutes for a day are
/// empty where they cannot be known: on a day without probes (quality was not measured, so an
/// outage could not be seen) or a day older than the 30 days outages are kept. The outage list is
/// a file of its own beside the daily one, as the minute table already is, so each file stays one
/// table a spreadsheet can sort. 'local network' outages (the router did not answer) are written
/// 'router', 'internet' ones (the router answered, the internet did not) 'internet'. Time is
/// counted in the local time zone given (the PC's when left out); an outage over midnight is split
/// between its days.
/// </para>
/// </summary>
public static partial class QualityExport
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The daily file's columns in the relay app (with the Tor relay's).</summary>
    public const string ChappaaiDailyHeader = "date,pc_download_bytes,pc_upload_bytes,tor_in_bytes,tor_out_bytes,most_clients,most_relays,average_latency_ms,loss_percent,outage_minutes";

    /// <summary>The daily file's columns in the monitor app (no relay).</summary>
    public const string MalpDailyHeader = "date,pc_download_bytes,pc_upload_bytes,average_latency_ms,loss_percent,outage_minutes";

    /// <summary>The outage file's columns.</summary>
    public const string OutagesHeader = "start_utc,start_local,end_utc,end_local,minutes,kind";

    /// <summary>A day's average latency in ms from its probes (slots 7 and 8); null when none was answered.</summary>
    public static double? AverageLatency(double[]? day) => day is { Length: >= 10 } && day[8] > 0 ? day[7] / day[8] : null;

    /// <summary>A day's probe loss in % (slots 8 and 9); null when none was sent.</summary>
    public static double? LossPercent(double[]? day) => day is { Length: >= 10 } && day[9] > 0 ? (day[9] - day[8]) / day[9] * 100.0 : null;

    /// <summary>'router' for an outage where the router did not answer ('local network'), 'internet' where it did; anything else as it is.</summary>
    public static string Kind(string? kind) => kind switch
    {
        "local network" => "router",
        null => string.Empty,
        _ => kind,
    };

    /// <summary>The outages inside the local day of <paramref name="day"/>: how many touch it, and the seconds of them inside it.</summary>
    public static (int Count, double Seconds) OutagesOn(IReadOnlyList<Outage> outages, DateTime day, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        long from = DayStartUtc(day.Date, z).Ticks, to = DayStartUtc(day.Date.AddDays(1), z).Ticks;
        int n = 0;
        double secs = 0;
        foreach (Outage o in outages)
        {
            // inside the day: overlapping it, or (one of no length) starting in it
            bool inside = o.StartTicks < to && (o.EndTicks > from || (o.EndTicks == o.StartTicks && o.StartTicks >= from));
            if (!inside) { continue; }
            n++;
            secs += (Math.Min(o.EndTicks, to) - Math.Max(o.StartTicks, from)) / 1e7;
        }
        return (n, secs);
    }

    /// <summary>
    /// The daily CSV: every recorded day in order, with its bytes, (in the relay app) the relay's figures,
    /// then average latency (ms), loss (%) and outage minutes. A day needs only the slots its
    /// file uses: 0 and 1 in the monitor app's, 0 to 5 in the relay app's (the quality slots are optional in both).
    /// Days are the keys written 'yyyy-MM-dd' in ASCII digits, as Export-HistoryCsv takes them; one
    /// of that form that is not a real date ('2026-02-30') is written as it is, as the PowerShell
    /// does, with its outage minutes empty, since no day of the calendar holds them.
    /// </summary>
    /// <param name="days">The history's days.</param>
    /// <param name="outages">The outages kept (30 days).</param>
    /// <param name="relayColumns">True for the relay app's file, with the Tor, clients and relays columns.</param>
    /// <param name="nowUtc">Now, to know which days the outages kept still cover.</param>
    /// <param name="zone">The local time zone; the PC's when left out.</param>
    public static string DailyCsv(IReadOnlyDictionary<string, double[]> days, IReadOnlyList<Outage> outages, bool relayColumns, DateTime nowUtc, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        long kept = nowUtc.AddDays(-30).Ticks;
        var sb = new StringBuilder();
        sb.Append(relayColumns ? ChappaaiDailyHeader : MalpDailyHeader).Append("\r\n");
        int needed = relayColumns ? 6 : 2;
        foreach (string k in days.Keys.Where(k => DayKey().IsMatch(k)).Order(StringComparer.Ordinal))
        {
            double[] d = days[k];
            if (d is null || d.Length < needed) { continue; }
            sb.Append(k).Append(',').Append(F(d[0], "0")).Append(',').Append(F(d[1], "0"));
            if (relayColumns)
            {
                for (int i = 2; i < 6; i++) { sb.Append(',').Append(F(d[i], "0")); }
            }
            double? lat = AverageLatency(d), loss = LossPercent(d);
            sb.Append(',').Append(lat is double l ? F(l, "0.#") : string.Empty);
            sb.Append(',').Append(loss is double p ? F(p, "0.##") : string.Empty);
            bool real = DateTime.TryParseExact(k, "yyyy-MM-dd", Inv, DateTimeStyles.None, out DateTime date);
            bool known = real && d.Length >= 10 && d[9] > 0 && DayStartUtc(date, z).Ticks >= kept;
            sb.Append(',').Append(known ? F(OutagesOn(outages, date, z).Seconds / 60, "0.#") : string.Empty);
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    /// <summary>The outage CSV: each outage oldest first, in UTC and local time to the second, its minutes and 'router' or 'internet'.</summary>
    public static string OutagesCsv(IReadOnlyList<Outage> outages, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        var sb = new StringBuilder();
        sb.Append(OutagesHeader).Append("\r\n");
        foreach (Outage o in outages.OrderBy(o => o.StartTicks))
        {
            var s = new DateTime(o.StartTicks, DateTimeKind.Utc);
            var e = new DateTime(o.EndTicks, DateTimeKind.Utc);
            sb.Append(s.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv)).Append(',').Append(Local(s, z).ToString("yyyy-MM-dd HH:mm:ss", Inv)).Append(',')
              .Append(e.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv)).Append(',').Append(Local(e, z).ToString("yyyy-MM-dd HH:mm:ss", Inv)).Append(',')
              .Append(F((o.EndTicks - o.StartTicks) / 6e8, "0.#")).Append(',').Append(KindCsv().Replace(Kind(o.Kind), string.Empty)).Append("\r\n");
        }
        return sb.ToString();
    }

    /// <summary>
    /// What Copy as text adds to a day's row after its latency and loss: '2 outages, 12 min in
    /// all' or '1 outage, under 1 min'; '' with none.
    /// </summary>
    public static string DayText(IReadOnlyList<Outage> outages, DateTime day, TimeZoneInfo? zone = null)
    {
        (int n, double secs) = OutagesOn(outages, day, zone);
        if (n == 0) { return string.Empty; }
        return n == 1 ? "1 outage, " + Minutes(secs) : string.Format(CultureInfo.CurrentCulture, "{0} outages, {1} in all", n, Minutes(secs));
    }

    /// <summary>
    /// Copy as text's list of the outages of the last 30 days (<see cref="WindowStartUtc"/>), oldest
    /// first, one a line: 'Tue 3 Nov 14:05 to 14:27 (22 min): the router answered, the internet did not'.
    /// </summary>
    public static IReadOnlyList<string> OutageLines(IReadOnlyList<Outage> outages, DateTime nowUtc, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        CultureInfo au = CultureInfo.GetCultureInfo("en-AU");
        long cut = WindowStartUtc(nowUtc, z).Ticks;
        var lines = new List<string>();
        foreach (Outage o in outages.Where(o => InWindow(o, cut)).OrderBy(o => o.StartTicks))
        {
            DateTime s = Local(new DateTime(o.StartTicks, DateTimeKind.Utc), z), e = Local(new DateTime(o.EndTicks, DateTimeKind.Utc), z);
            string end = e.Date == s.Date ? e.ToString("HH:mm", au) : e.ToString("ddd d MMM HH:mm", au);
            lines.Add(s.ToString("ddd d MMM HH:mm", au) + " to " + end + " (" + Minutes((o.EndTicks - o.StartTicks) / 1e7) + "): " + Cause(o.Kind));
        }
        return lines;
    }

    /// <summary>
    /// Copy as text's paragraph for a provider's support line: the outages of the last 30 days
    /// (how many, how long, where, the longest) and the internet latency and loss over the days
    /// measured, with the worst day. 'Connection quality was not measured in the last 30 days.'
    /// when there is nothing to say. 'The last 30 days' is one window for all of it: today and the
    /// 29 local days before (<see cref="WindowStartUtc"/>); an outage that began before the window
    /// counts only its minutes inside it.
    /// </summary>
    public static string ProviderSummary(IReadOnlyDictionary<string, double[]> days, IReadOnlyList<Outage> outages, DateTime nowUtc, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        CultureInfo c = CultureInfo.CurrentCulture, au = CultureInfo.GetCultureInfo("en-AU");
        DateTime today = Local(nowUtc, z).Date;
        long cut = WindowStartUtc(nowUtc, z).Ticks;

        double sum = 0, answered = 0, sent = 0;
        int measured = 0;
        (DateTime Day, double Loss, double Latency)? worst = null;
        for (DateTime d = today.AddDays(-29); d <= today; d = d.AddDays(1))
        {
            if (!days.TryGetValue(d.ToString("yyyy-MM-dd", Inv), out double[]? v) || LossPercent(v) is not double loss) { continue; }
            measured++;
            sum += v[7]; answered += v[8]; sent += v[9];
            double lat = AverageLatency(v) ?? double.PositiveInfinity;
            if (worst is null || loss > worst.Value.Loss || (loss == worst.Value.Loss && lat > worst.Value.Latency)) { worst = (d, loss, lat); }
        }
        List<Outage> inside = outages.Where(o => InWindow(o, cut)).ToList();
        if (measured == 0 && inside.Count == 0) { return "Connection quality was not measured in the last 30 days."; }

        var sb = new StringBuilder("Connection quality over the last 30 days, measured from this PC: ");
        if (inside.Count == 0) { sb.Append("no outages."); }
        else
        {
            double Secs(Outage o) => (o.EndTicks - Math.Max(o.StartTicks, cut)) / 1e7;
            int atRouter = inside.Count(o => o.Kind == "local network"), net = inside.Count - atRouter;
            sb.Append(inside.Count == 1 ? "1 outage, " : string.Format(c, "{0} outages, ", inside.Count)).Append(Minutes(inside.Sum(Secs))).Append(" in all");
            var where = new List<string>();
            if (net > 0) { where.Add(string.Format(c, "{0} on the internet side (the router answered, the internet did not)", net)); }
            if (atRouter > 0) { where.Add(string.Format(c, "{0} at the router (it did not answer)", atRouter)); }
            sb.Append("; ").Append(string.Join(", ", where));
            Outage longest = inside.MaxBy(o => o.EndTicks - o.StartTicks)!;
            DateTime ls = Local(new DateTime(longest.StartTicks, DateTimeKind.Utc), z);
            sb.Append(inside.Count == 1 ? "; it lasted " : "; the longest lasted ").Append(Minutes((longest.EndTicks - longest.StartTicks) / 1e7))
              .Append(", from ").Append(ls.ToString("HH:mm", au)).Append(" on ").Append(ls.ToString("ddd d MMM", au)).Append('.');
        }
        if (measured > 0)
        {
            string over = measured == 1 ? " on the 1 day measured" : string.Format(c, " over the {0} days measured", measured);
            if (answered <= 0) { sb.Append(" No internet probe was answered (100% loss)").Append(over).Append('.'); }
            else
            {
                sb.Append(" Internet latency averaged ").Append(FrameworkNumber.Format(sum / answered, "N0", c)).Append(" ms with ")
                  .Append(FrameworkNumber.Format((sent - answered) / sent * 100.0, "N1", c)).Append("% loss").Append(over);
                if (measured >= 2 && worst is { } w)
                {
                    string lat = double.IsPositiveInfinity(w.Latency) ? "no answer" : FrameworkNumber.Format(w.Latency, "N0", c) + " ms";
                    sb.Append("; the worst day was ").Append(w.Day.ToString("ddd d MMM", au)).Append(", with ").Append(lat)
                      .Append(" and ").Append(FrameworkNumber.Format(w.Loss, "N1", c)).Append("% loss");
                }
                sb.Append('.');
            }
        }
        return sb.ToString();
    }

    /// <summary>Minutes in words, to the nearest: '22 min', or 'under 1 min' below a minute.</summary>
    private static string Minutes(double seconds) =>
        seconds < 60 ? "under 1 min" : FrameworkNumber.Format(seconds / 60, "N0", CultureInfo.CurrentCulture) + " min";

    private static string Cause(string? kind) => kind switch
    {
        "local network" => "the router did not answer",
        "internet" => "the router answered, the internet did not",
        _ => kind ?? string.Empty,
    };

    /// <summary>
    /// Where 'the last 30 days' of Copy as text begins: the start of the local day 29 days before
    /// today, so the window is 30 local calendar days, today included. It lies inside the 30 days
    /// (720 hours) the outages are kept, but for at most the hour a clock going back adds.
    /// </summary>
    public static DateTime WindowStartUtc(DateTime nowUtc, TimeZoneInfo? zone = null)
    {
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        return DayStartUtc(Local(nowUtc, z).Date.AddDays(-29), z);
    }

    /// <summary>True for an outage inside the window from <paramref name="cut"/>: one overlapping it, or one of no length starting in it.</summary>
    private static bool InWindow(Outage o, long cut) => o.EndTicks > cut || o.StartTicks >= cut;

    private static DateTime Local(DateTime utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(utc, zone);

    /// <summary>The UTC moment a local day starts; where midnight does not exist (a clock change at midnight), the first moment after it that does.</summary>
    private static DateTime DayStartUtc(DateTime day, TimeZoneInfo zone)
    {
        DateTime t = DateTime.SpecifyKind(day, DateTimeKind.Unspecified);
        for (int i = 0; i < 24 * 4 && zone.IsInvalidTime(t); i++) { t = t.AddMinutes(15); }
        return TimeZoneInfo.ConvertTimeToUtc(t, zone);
    }

    private static string F(double value, string format) => FrameworkNumber.Format(value, format, Inv);

    /// <summary>A day key: 'yyyy-MM-dd' in ASCII digits, nothing before or after (not even a line end).</summary>
    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}\z")]
    private static partial Regex DayKey();

    /// <summary>
    /// What may not go into a CSV cell: anything but ASCII letters, either case, and spaces (the
    /// stored kinds are only those): what Chappaai.ps1 keeps when it saves the outages with
    /// -replace '[^a-z ]', since PowerShell's -replace ignores case.
    /// </summary>
    [GeneratedRegex("[^A-Za-z ]")]
    private static partial Regex KindCsv();
}
