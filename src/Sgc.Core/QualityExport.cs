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
/// Outages and connection quality in the CSV export and in Copy as text, for a complaint to a provider. CSV marks are those of the
/// <see cref="CsvFormat"/> given, dates are always the same, and a cell is empty where nothing was recorded; text is in the current culture
/// with en-AU dates.
/// <para>The quality columns come after the older ones, so a spreadsheet built on an earlier file keeps working. The monitor app's file is
/// the relay app's without the Tor, clients and relays columns, with the same 'pc_' names. Outage minutes are empty for a day without
/// probes or older than the 30 days outages are kept. The outage list is a file of its own, so each file stays one table a spreadsheet can
/// sort. 'local network' outages (the router did not answer) are written 'router'. An outage over midnight is split between its days, in
/// the local time zone given.</para>
/// <para>Time without a network (<see cref="NotConnected"/>) is in the outage list only: it is nobody's failure, so no total here has it and no
/// text for a provider.</para>
/// </summary>
public static partial class QualityExport
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The kind of an outage in which the PC had no network at all, as with Wi-Fi off or the cable out.</summary>
    public const string NotConnected = "not connected";

    /// <summary>The daily file's columns in the relay app (with the Tor relay's).</summary>
    public const string ChappaaiDailyHeader =
        "date,pc_download_bytes,pc_upload_bytes,tor_in_bytes,tor_out_bytes,most_clients,most_relays,"
        + "average_latency_ms,loss_percent,outage_minutes";

    /// <summary>The daily file's columns in the monitor app (no relay).</summary>
    public const string MalpDailyHeader = "date,pc_download_bytes,pc_upload_bytes,average_latency_ms,loss_percent,outage_minutes";

    /// <summary>The outage file's columns.</summary>
    public const string OutagesHeader = "start_utc,start_local,end_utc,end_local,minutes,kind";

    /// <summary>A day's average latency in ms from its probes (slots 7 and 8); null when none was answered.</summary>
    public static double? AverageLatency(double[]? day) => day is { Length: >= 10 } && day[8] > 0 ? day[7] / day[8] : null;

    /// <summary>A day's probe loss in % (slots 8 and 9); null when none was sent.</summary>
    public static double? LossPercent(double[]? day) => day is { Length: >= 10 } && day[9] > 0 ? (day[9] - day[8]) / day[9] * 100.0 : null;

    /// <summary>
    /// 'router' for an outage where the router did not answer ('local network'), 'internet' where it did; anything else as it is.
    /// </summary>
    public static string Kind(string? kind) => kind switch
    {
        "local network" => "router",
        null => string.Empty,
        _ => kind,
    };

    /// <summary>
    /// The outages inside the local day of <paramref name="day"/>, those without a network left out: how many touch it, and the seconds of
    /// them inside it.
    /// </summary>
    public static (int Count, double Seconds) OutagesOn(IReadOnlyList<Outage> outages, DateTime day, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        // the calendar's last day has no day after it
        long from = DayStartUtc(day.Date, z).Ticks,
            to = day.Date == DateTime.MaxValue.Date ? DateTime.MaxValue.Ticks : DayStartUtc(day.Date.AddDays(1), z).Ticks;
        int n = 0;
        double secs = 0;
        foreach (Outage o in outages.Where(IsOutage))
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
    /// The daily CSV: every recorded day in order, with its bytes, (in the relay app) the relay's figures, then average latency (ms), loss
    /// (%) and outage minutes. A day needs only the slots its file uses: 0 and 1 in the monitor app's, 0 to 5 in the relay app's. A key
    /// that is not a real date ('2026-02-30') is written as it is, with its outage minutes empty.
    /// </summary>
    /// <param name="days">The history's days.</param>
    /// <param name="outages">The outages kept (30 days).</param>
    /// <param name="relayColumns">True for the relay app's file, with the Tor, clients and relays columns.</param>
    /// <param name="nowUtc">Now, to know which days the outages kept still cover.</param>
    /// <param name="zone">The local time zone; the PC's when left out.</param>
    /// <param name="format">The file's marks; <see cref="CsvFormat.Plain"/> when left out.</param>
    public static string DailyCsv(IReadOnlyDictionary<string, double[]> days, IReadOnlyList<Outage> outages, bool relayColumns,
        DateTime nowUtc, TimeZoneInfo? zone = null, CsvFormat? format = null)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        CsvFormat f = format ?? CsvFormat.Plain;
        long kept = nowUtc.AddDays(-30).Ticks;
        var sb = new StringBuilder();
        sb.Append(f.Header(relayColumns ? ChappaaiDailyHeader : MalpDailyHeader));
        int needed = relayColumns ? 6 : 2;
        foreach (string k in days.Keys.Where(k => DayKey().IsMatch(k)).Order(StringComparer.Ordinal))
        {
            double[] d = days[k];
            if (d is null || d.Length < needed) { continue; }
            List<string> cells = [k, .. d.Take(needed).Select(bytes => f.Number(bytes, "0"))];
            double? lat = AverageLatency(d), loss = LossPercent(d);
            cells.Add(lat is double l ? f.Number(l, "0.#") : string.Empty);
            cells.Add(loss is double p ? f.Number(p, "0.##") : string.Empty);
            bool real = DateTime.TryParseExact(k, "yyyy-MM-dd", Inv, DateTimeStyles.None, out DateTime date);
            bool known = real && d.Length >= 10 && d[9] > 0 && DayStartUtc(date, z).Ticks >= kept;
            cells.Add(known ? f.Number(OutagesOn(outages, date, z).Seconds / 60, "0.#") : string.Empty);
            sb.Append(f.Row(cells));
        }
        return sb.ToString();
    }

    /// <summary>
    /// The outage CSV: each outage oldest first, in UTC and local time to the second, its minutes and 'router', 'internet' or 'not
    /// connected'.
    /// </summary>
    /// <param name="outages">The outages, in any order.</param>
    /// <param name="zone">The local time zone; the PC's when left out.</param>
    /// <param name="newestGoesOn">Whether the newest is not over: it has no end then, and its minutes are those so far.</param>
    /// <param name="format">The file's marks; <see cref="CsvFormat.Plain"/> when left out.</param>
    public static string OutagesCsv(IReadOnlyList<Outage> outages, TimeZoneInfo? zone = null, bool newestGoesOn = false,
        CsvFormat? format = null)
    {
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        CsvFormat f = format ?? CsvFormat.Plain;
        var sb = new StringBuilder();
        sb.Append(f.Header(OutagesHeader));
        Outage[] ordered = [.. outages.OrderBy(o => o.StartTicks)];
        for (int i = 0; i < ordered.Length; i++)
        {
            Outage o = ordered[i];
            bool over = !newestGoesOn || i < ordered.Length - 1;
            var s = new DateTime(o.StartTicks, DateTimeKind.Utc);
            var e = new DateTime(o.EndTicks, DateTimeKind.Utc);
            sb.Append(f.Row(
                [
                    s.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv),
                    Local(s, z).ToString("yyyy-MM-dd HH:mm:ss", Inv),
                    over ? e.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv) : "",
                    over ? Local(e, z).ToString("yyyy-MM-dd HH:mm:ss", Inv) : "",
                    f.Number((o.EndTicks - o.StartTicks) / 6e8, "0.#"),
                    KindCsv().Replace(Kind(o.Kind), string.Empty),
                ]));
        }
        return sb.ToString();
    }

    /// <summary>What Copy as text adds to a day's row: '2 outages, 12 min in all' or '1 outage, under 1 min'; '' with none.</summary>
    public static string DayText(IReadOnlyList<Outage> outages, DateTime day, TimeZoneInfo? zone = null)
    {
        (int n, double secs) = OutagesOn(outages, day, zone);
        if (n == 0) { return string.Empty; }
        return n == 1
            ? "1 outage, " + Length(secs)
            : string.Format(CultureInfo.CurrentCulture, "{0} outages, {1} in all", n, Length(secs));
    }

    /// <summary>
    /// Copy as text's outages of the last 30 days (<see cref="WindowStartUtc"/>), those without a network left out, oldest first, one a
    /// line: 'Tue 3 Nov 14:05 to 14:27 (22 min): the internet did not answer'.
    /// </summary>
    public static IReadOnlyList<string> OutageLines(IReadOnlyList<Outage> outages, DateTime nowUtc, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(outages);
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        CultureInfo au = CultureInfo.GetCultureInfo("en-AU");
        long cut = WindowStartUtc(nowUtc, z).Ticks;
        var lines = new List<string>();
        foreach (Outage o in outages.Where(o => IsOutage(o) && InWindow(o, cut)).OrderBy(o => o.StartTicks))
        {
            DateTime s = Local(new DateTime(o.StartTicks, DateTimeKind.Utc), z), e = Local(new DateTime(o.EndTicks, DateTimeKind.Utc), z);
            string end = e.Date == s.Date ? e.ToString("HH:mm", au) : e.ToString("ddd d MMM HH:mm", au);
            lines.Add(s.ToString("ddd d MMM HH:mm", au) + " to " + end + " ("
                + Length((o.EndTicks - o.StartTicks) / 1e7) + "): " + Cause(o.Kind));
        }
        return lines;
    }

    /// <summary>
    /// Copy as text's paragraph for a provider's support line: the outages of the last 30 days and the internet latency and loss over the
    /// days measured, with the worst day. 'The last 30 days' is today and the 29 local days before (<see cref="WindowStartUtc"/>); an
    /// outage that began before counts only its minutes inside it.
    /// </summary>
    public static string ProviderSummary(IReadOnlyDictionary<string, double[]> days, IReadOnlyList<Outage> outages,
        DateTime nowUtc, TimeZoneInfo? zone = null)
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
            sum += v[7];
            answered += v[8];
            sent += v[9];
            double lat = AverageLatency(v) ?? double.PositiveInfinity;
            if (worst is null || loss > worst.Value.Loss || (loss == worst.Value.Loss && lat > worst.Value.Latency))
            {
                worst = (d, loss, lat);
            }
        }
        List<Outage> inside = outages.Where(o => IsOutage(o) && InWindow(o, cut)).ToList();
        if (measured == 0 && inside.Count == 0) { return "Connection quality was not measured in the last 30 days."; }

        var sb = new StringBuilder("Connection quality over the last 30 days, measured from this PC: ");
        if (inside.Count == 0) { sb.Append("no outages."); }
        else
        {
            double Secs(Outage o) => (o.EndTicks - Math.Max(o.StartTicks, cut)) / 1e7;
            int atRouter = inside.Count(o => o.Kind == "local network"), net = inside.Count - atRouter;
            sb.Append(inside.Count == 1 ? "1 outage, " : string.Format(c, "{0} outages, ", inside.Count))
                .Append(Length(inside.Sum(Secs)))
                .Append(" in all");
            var where = new List<string>();
            if (net > 0) { where.Add(string.Format(c, "{0} on the internet side (the internet did not answer)", net)); }
            if (atRouter > 0) { where.Add(string.Format(c, "{0} at the router (it did not answer)", atRouter)); }
            sb.Append("; ").Append(string.Join(", ", where));
            Outage longest = inside.MaxBy(o => o.EndTicks - o.StartTicks)!;
            DateTime ls = Local(new DateTime(longest.StartTicks, DateTimeKind.Utc), z);
            sb.Append(inside.Count == 1 ? "; it lasted " : "; the longest lasted ")
              .Append(Length((longest.EndTicks - longest.StartTicks) / 1e7))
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

    /// <summary>How long an outage was, in words and cut to whole minutes: 'under 1 min', '22 min', '1 h', '1 h 5 min'.</summary>
    public static string Length(double seconds)
    {
        if (seconds < 60) { return "under 1 min"; }
        double minutes = Math.Floor(seconds / 60), hours = Math.Floor(minutes / 60), rest = minutes - (60.0 * hours);
        string min = FrameworkNumber.Format(rest, "0", Inv) + " min";
        if (hours < 1) { return min; }
        return FrameworkNumber.Format(hours, "N0", CultureInfo.CurrentCulture) + " h" + (rest < 1 ? string.Empty : " " + min);
    }

    private static bool IsOutage(Outage o) => o.Kind != NotConnected;

    private static string Cause(string? kind) => kind switch
    {
        "local network" => "the router did not answer",
        "internet" => "the internet did not answer",
        _ => kind ?? string.Empty,
    };

    /// <summary>
    /// The start of the local day 29 days ago, so 30 calendar days including today. It falls inside the 720 hours outages are kept, except
    /// for up to an hour when the clock goes back.
    /// </summary>
    public static DateTime WindowStartUtc(DateTime nowUtc, TimeZoneInfo? zone = null)
    {
        TimeZoneInfo z = zone ?? TimeZoneInfo.Local;
        return DayStartUtc(Local(nowUtc, z).Date.AddDays(-29), z);
    }

    /// <summary>
    /// True for an outage inside the window from <paramref name="cut"/>: one overlapping it, or one of no length starting in it.
    /// </summary>
    private static bool InWindow(Outage o, long cut) => o.EndTicks > cut || o.StartTicks >= cut;

    private static DateTime Local(DateTime utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(utc, zone);

    /// <summary>
    /// The UTC moment a local day starts; where midnight does not exist (a clock change at midnight), the first moment after it that does.
    /// </summary>
    private static DateTime DayStartUtc(DateTime day, TimeZoneInfo zone)
    {
        DateTime t = DateTime.SpecifyKind(day, DateTimeKind.Unspecified);
        for (int i = 0; i < 24 * 4 && zone.IsInvalidTime(t); i++) { t = t.AddMinutes(15); }
        return TimeZoneInfo.ConvertTimeToUtc(t, zone);
    }

    /// <summary>A day key: 'yyyy-MM-dd' in ASCII digits, nothing before or after (not even a line end).</summary>
    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}\z")]
    private static partial Regex DayKey();

    /// <summary>Characters kept out of a CSV cell: anything but ASCII letters and spaces, which all stored kinds use.</summary>
    [GeneratedRegex("[^A-Za-z ]")]
    private static partial Regex KindCsv();
}
