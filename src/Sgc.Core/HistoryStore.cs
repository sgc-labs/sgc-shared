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
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// The usage history kept in history.json (format "v":2; version 1 files still load): one row of
/// figures per local day, for up to 400 days, and one per UTC minute for the last 24 hours.
/// Ports the PowerShell functions Get-UnixMinute, Add-History, Add-HistoryProbe, Limit-History,
/// Save-History, Complete-HistorySave, Import-HistoryJson, Read-TextRetry, Load-History,
/// Get-HistorySum, Get-History24h, Get-Peers24h, Get-Resp24h and Get-RespDayText, the
/// $script:HistWrite block, and the clean-up of old temp files that follows Load-History, all
/// from Chappaai.ps1. A file written by the PowerShell app loads and is written back the same.
/// <para>
/// Day slots: 0 PC download, 1 PC upload, 2 and 3 the app's own service in and out (bytes);
/// 4 most clients, 5 most peers; 6 seconds the service was up; then, only on days with probes,
/// 7 latency sum (ms), 8 probes answered, 9 probes sent.
/// </para>
/// <para>
/// Minute slots: 0 to 3 the same bytes; 4, 5, 6 clients as sum, peak and samples; 7, 8, 9 the
/// same for peers (counting only readings where the figure was known); 10 latency sum (ms),
/// 11 probes answered, 12 probes sent, 13 worst latency.
/// </para>
/// <para>
/// Issue sgc-labs/MALP#2, hours: for each UTC hour that had internet probes, kept for <see cref="HourDays"/>
/// days (the minutes last only 24 hours, so the Statistics beyond a day read these): 0 latency sum
/// (ms), 1 probes answered, 2 probes sent, 3 slowest reply (ms), 4 the sum of the differences (ms)
/// between one answered probe and the one before it, 5 how many such differences (the hour's jitter
/// is slot 4 over slot 5, as the tooltip's is). They are in the file as "hours", written only when
/// there are some, so a file without them is written as before; a program that does not know
/// "hours" (the PowerShell app until it is updated) reads the rest of the file as ever.
/// </para>
/// </summary>
public sealed partial class HistoryStore
{
    /// <summary>Ports $script:HistMinSlots: the figures kept for each minute.</summary>
    public const int MinuteSlots = 14;

    /// <summary>The figures kept for each hour of probes (issue sgc-labs/MALP#2).</summary>
    public const int HourSlots = 6;

    /// <summary>How many days of hours are kept (issue sgc-labs/MALP#2): 90, about a quarter of a year.</summary>
    public const int HourDays = 90;

    /// <summary>
    /// Two answered probes further apart than this (a PC that slept, a gap in the meter) are not a
    /// pair for the jitter: the difference would be the time between them, not the line's.
    /// </summary>
    public static readonly TimeSpan JitterGap = TimeSpan.FromMinutes(10);

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly DateTime Epoch = new(1970, 1, 1);

    private readonly Func<DateTime> _now;
    private readonly Action<string, Exception>? _logError;
    private readonly HistoryWriteState _state = new();
    private long _generation;
    private long _lastAnsweredTicks;    // the answered probe before, for the jitter; not kept in the file
    private double _lastAnsweredMs;
    private Task? _saveJob;

    /// <param name="path">Full path of history.json.</param>
    /// <param name="now">The local time; the system clock when left out.</param>
    /// <param name="logError">Told where and why when loading or saving goes wrong.</param>
    public HistoryStore(string path, Func<DateTime>? now = null, Action<string, Exception>? logError = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path;
        _now = now ?? (() => DateTime.Now);
        _logError = logError;
    }

    /// <summary>Full path of history.json.</summary>
    public string Path { get; }

    /// <summary>
    /// Asked before anything is written to disk (issue sgc-labs/Chappaai#163): while it answers false the history is kept in memory only, so
    /// <see cref="Save"/> writes nothing and a damaged file is not copied aside. What is already on disk is still read by
    /// <see cref="Load"/>: it is what the person chose to keep. Null means always keep, as before.
    /// </summary>
    public Func<bool>? Keep { get; set; }

    private bool Keeping => Keep?.Invoke() ?? true;

    /// <summary>Ports $script:HistDays: local day 'yyyy-MM-dd' to its figures (7 of them, or 10 with probes).</summary>
    public Dictionary<string, double[]> Days { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Ports $script:HistMinutes: unix minute (UTC) to its 14 figures.</summary>
    public SortedDictionary<long, double[]> Minutes { get; private set; } = [];

    /// <summary>Issue sgc-labs/MALP#2: unix hour (UTC) to its 6 figures of internet probes (<see cref="HourSlots"/>).</summary>
    public SortedDictionary<long, double[]> Hours { get; private set; } = [];

    /// <summary>Ports $script:HistLastClient: unix seconds a client was last connected; 0 when never recorded.</summary>
    public long LastClient { get; set; }

    /// <summary>Ports $script:HistDirty: true when there is something not yet saved, or a save failed.</summary>
    public bool Dirty { get; set; }

    /// <summary>
    /// Ports $script:HistLoadFailed: true when the file was there but could not be read (locked,
    /// no permission). It is then never overwritten: <see cref="Save"/> does nothing.
    /// </summary>
    public bool LoadFailed { get; set; }

    /// <summary>True while a background save has been started and not yet collected by <see cref="CompleteSave"/>.</summary>
    public bool SaveRunning => _saveJob is not null;

    /// <summary>Ports Get-UnixMinute: whole minutes since 1970 for a UTC time.</summary>
    public static long UnixMinute(DateTime utc) => (long)Math.Floor((utc - Epoch).TotalMinutes);

    /// <summary>Whole hours since 1970 for a UTC time (issue sgc-labs/MALP#2).</summary>
    public static long UnixHour(DateTime utc) => (long)Math.Floor((utc - Epoch).TotalHours);

    /// <summary>
    /// Ports Add-History: adds one reading to its minute and its day. Clients and peers are -1
    /// when not known; such a reading is left out of the minute's samples.
    /// </summary>
    public void Add(double pcDown, double pcUp, double serviceIn, double serviceOut, int clients, int peers, DateTime? at = null, double upSeconds = 0)
    {
        pcDown = Figure(pcDown); pcUp = Figure(pcUp); serviceIn = Figure(serviceIn); serviceOut = Figure(serviceOut); upSeconds = Figure(upSeconds);
        DateTime when = at ?? _now();
        DateTime utc = when.ToUniversalTime();
        long m = UnixMinute(utc);
        if (!Minutes.TryGetValue(m, out double[]? b)) { b = new double[MinuteSlots]; Minutes[m] = b; }
        b[0] += pcDown; b[1] += pcUp; b[2] += serviceIn; b[3] += serviceOut;
        if (clients >= 0) { b[4] += clients; if (clients > b[5]) { b[5] = clients; } b[6]++; }
        if (peers >= 0) { b[7] += peers; if (peers > b[8]) { b[8] = peers; } b[9]++; }
        if (clients > 0) { LastClient = (long)Math.Floor((utc - Epoch).TotalSeconds); }
        double[] d = DayOfLength(when.ToString("yyyy-MM-dd", Inv), 7);
        d[0] += pcDown; d[1] += pcUp; d[2] += serviceIn; d[3] += serviceOut;
        if (clients > d[4]) { d[4] = clients; }
        if (peers > d[5]) { d[5] = peers; }
        d[6] += upSeconds;
        Dirty = true;
    }

    /// <summary>
    /// Ports Add-HistoryProbe: one latency probe (UTC ticks; milliseconds, or -1 unanswered).
    /// -2 or less, NaN and infinity mean not measured and are not counted.
    /// </summary>
    public void AddProbe(long utcTicks, double ms)
    {
        if (ms <= -2 || !double.IsFinite(ms)) { return; }
        var utc = new DateTime(utcTicks, DateTimeKind.Utc);
        long m = UnixMinute(utc);
        if (!Minutes.TryGetValue(m, out double[]? b)) { b = new double[MinuteSlots]; Minutes[m] = b; }
        else if (b.Length < 14) { var n = new double[14]; Array.Copy(b, n, b.Length); b = n; Minutes[m] = b; }
        b[12]++;
        if (ms >= 0) { b[10] += ms; b[11]++; if (ms > b[13]) { b[13] = ms; } }
        double[] d = DayOfLength(utc.ToLocalTime().ToString("yyyy-MM-dd", Inv), 10);
        d[9]++;
        if (ms >= 0) { d[7] += ms; d[8]++; }
        AddToHour(utc, ms);
        Dirty = true;
    }

    private void AddToHour(DateTime utc, double ms)
    {
        long h = UnixHour(utc);
        if (!Hours.TryGetValue(h, out double[]? b)) { b = new double[HourSlots]; Hours[h] = b; }
        b[2]++;
        if (ms < 0) { return; }
        b[0] += ms; b[1]++;
        if (ms > b[3]) { b[3] = ms; }
        long t = utc.Ticks;
        if (_lastAnsweredTicks > 0 && t >= _lastAnsweredTicks && t - _lastAnsweredTicks <= JitterGap.Ticks)
        {
            b[4] += Math.Abs(ms - _lastAnsweredMs); b[5]++;
        }
        _lastAnsweredTicks = t; _lastAnsweredMs = ms;
    }

    /// <summary>
    /// Issue sgc-labs/MALP#2: the hours of probes from the one holding <paramref name="fromUtc"/> to the one
    /// holding <paramref name="toUtc"/>, oldest first; an hour without probes is left out.
    /// </summary>
    public IReadOnlyList<HourReading> ProbeHours(DateTime fromUtc, DateTime toUtc)
    {
        long from = UnixHour(fromUtc), to = UnixHour(toUtc);
        var list = new List<HourReading>();
        foreach (KeyValuePair<long, double[]> kv in Hours)
        {
            if (kv.Key < from || kv.Key > to || kv.Value[2] <= 0) { continue; }
            double[] b = kv.Value;
            list.Add(new HourReading(Epoch.AddHours(kv.Key), b[0], (int)b[1], (int)b[2], b[1] > 0 ? b[3] : -1, b[5] > 0 ? b[4] / b[5] : -1));
        }
        return list;
    }

    /// <summary>Ports Limit-History: drops minutes older than 24 hours, days older than 400 and (issue sgc-labs/MALP#2) hours of probes older than 90 days.</summary>
    public void Limit(DateTime? now = null)
    {
        DateTime n = now ?? _now();
        long oldest = UnixMinute(n.ToUniversalTime()) - 1440;
        foreach (long k in Minutes.Keys.Where(k => k < oldest).ToArray()) { Minutes.Remove(k); }
        string cut = n.AddDays(-400).ToString("yyyy-MM-dd", Inv);
        foreach (string k in Days.Keys.Where(k => string.CompareOrdinal(k, cut) < 0).ToArray()) { Days.Remove(k); }
        long oldestHour = UnixHour(n.ToUniversalTime()) - HourDays * 24;
        foreach (long k in Hours.Keys.Where(k => k < oldestHour).ToArray()) { Hours.Remove(k); }
    }

    /// <summary>
    /// Ports Save-History: writes the file through a temp copy, keeping the one before as .bak.
    /// With <paramref name="background"/> the write runs on the thread pool (the 5-minute save);
    /// <see cref="CompleteSave"/> collects it. Never throws: a failure sets <see cref="Dirty"/>
    /// and is logged, and the next save tries again.
    /// </summary>
    public void Save(bool background = false)
    {
        if (LoadFailed) { return; }     // never overwrite a file we could not read
        if (!Keeping) { return; }       // the privacy switch is off (sgc-labs/Chappaai#163): memory only
        try
        {
            CompleteSave(5000);         // a save still running normally finishes first; if not, the numbering keeps the newest
            Limit();
            byte[] bytes = new UTF8Encoding(false).GetBytes(ToJson());
            Dirty = false;
            long gen = ++_generation;
            string path = Path;
            HistoryWriteState state = _state;
            if (background) { _saveJob = Task.Run(() => WriteFile(bytes, path, gen, state)); }
            else { WriteFile(bytes, path, gen, state); }
        }
        catch (Exception ex)
        {
            Dirty = true;
            _logError?.Invoke("saving history", ex);
        }
    }

    /// <summary>
    /// Ports Complete-HistorySave: collects a background save once it has finished, waiting up to
    /// <paramref name="waitMs"/> for it. A failure is logged and the next save retries.
    /// </summary>
    public void CompleteSave(int waitMs = 0)
    {
        Task? j = _saveJob;
        if (j is null) { return; }
        if (!j.IsCompleted && !(waitMs > 0 && ((IAsyncResult)j).AsyncWaitHandle.WaitOne(waitMs))) { return; }
        _saveJob = null;
        try
        {
            j.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Dirty = true;
            _logError?.Invoke("saving history", ex);
        }
    }

    /// <summary>
    /// Ports $script:HistWrite: writes the bytes to their own temp file, flushed to disk, then
    /// swaps it in (the file before is kept as .bak) unless a save with a later number has been
    /// swapped in already, so a slow save finishing last can never put older figures back.
    /// </summary>
    public static void WriteFile(byte[] bytes, string path, long generation, HistoryWriteState state)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(state);
        string? dir = System.IO.Path.GetDirectoryName(path);
        if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir!); }
        string tmp = path + "." + generation.ToString(Inv) + ".tmp";
        using (FileStream fs = File.Create(tmp))
        {
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(true);
        }
        lock (state)
        {
            if (state.Committed > generation) { File.Delete(tmp); return; }      // a later save got there first
            if (File.Exists(path)) { File.Replace(tmp, path, path + ".bak"); }
            else { File.Move(tmp, path); }
            state.Committed = generation;
        }
    }

    /// <summary>The file's text, as Save-History builds it: version 2, days in order, then minutes in order.</summary>
    public string ToJson()
    {
        var sb = new StringBuilder(65536);
        sb.Append(Inv, $"{{\"v\":2,\"lastClient\":{LastClient},\"days\":{{");
        bool first = true;
        foreach (string k in Days.Keys.Order(StringComparer.Ordinal))
        {
            if (!first) { sb.Append(','); }
            first = false;
            double[] d = Days[k];
            sb.Append('"').Append(k).Append("\":[");
            for (int i = 0; i < 6; i++) { sb.Append(F(d[i], "0")).Append(','); }
            sb.Append(F(d.Length >= 7 ? d[6] : 0, "0"));
            if (d.Length >= 10 && d[9] > 0) { sb.Append(',').Append(F(d[7], "0.#")).Append(',').Append(F(d[8], "0")).Append(',').Append(F(d[9], "0")); }   // only days that have probes
            sb.Append(']');
        }
        sb.Append("},\"minutes\":{");
        first = true;
        foreach (KeyValuePair<long, double[]> kv in Minutes)
        {
            if (!first) { sb.Append(','); }
            first = false;
            double[] b = kv.Value;
            sb.Append('"').Append(kv.Key.ToString(Inv)).Append("\":[");
            for (int i = 0; i < 10; i++) { if (i > 0) { sb.Append(','); } sb.Append(F(b[i], "0")); }
            if (b.Length >= 14 && b[12] > 0) { sb.Append(',').Append(F(b[10], "0.#")).Append(',').Append(F(b[11], "0")).Append(',').Append(F(b[12], "0")).Append(',').Append(F(b[13], "0.#")); }
            sb.Append(']');
        }
        sb.Append('}');
        if (Hours.Values.Any(b => b[2] > 0))
        {
            sb.Append(",\"hours\":{");
            first = true;
            foreach (KeyValuePair<long, double[]> kv in Hours)
            {
                if (kv.Value[2] <= 0) { continue; }     // nothing was sent that hour: nothing to keep
                if (!first) { sb.Append(','); }
                first = false;
                double[] b = kv.Value;
                sb.Append('"').Append(kv.Key.ToString(Inv)).Append("\":[").Append(F(b[0], "0.#")).Append(',').Append(F(b[1], "0")).Append(',').Append(F(b[2], "0"))
                  .Append(',').Append(F(b[3], "0.#")).Append(',').Append(F(b[4], "0.#")).Append(',').Append(F(b[5], "0")).Append(']');
            }
            sb.Append('}');
        }
        return sb.Append('}').ToString();
    }

    /// <summary>
    /// Ports Import-HistoryJson: fills the days and minutes from one file's text. Throws when it
    /// is not a version 1 or 2 history (nothing is changed then). Version 1, with bytes only per
    /// minute, loads with the other slots empty.
    /// </summary>
    public void Import(string text)
    {
        using JsonDocument? doc = PsJson.Parse(text);
        Dictionary<string, JsonElement> root = doc is null ? new(StringComparer.OrdinalIgnoreCase) : PsJson.Properties(doc.RootElement);
        root.TryGetValue("v", out JsonElement v);
        (bool is1, bool is2, string shown) = Version(v);
        if (!is1 && !is2) { throw new InvalidDataException($"not a history file this app can read (version '{shown}')"); }
        long last = 0;
        if (is2 && root.TryGetValue("lastClient", out JsonElement lc))
        {
            if (!long.TryParse(PsJson.ToPsString(lc), NumberStyles.Integer, CultureInfo.CurrentCulture, out last)) { last = 0; }
            if (last < 0) { last = 0; }
        }
        var days = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        var mins = new SortedDictionary<long, double[]>();
        if (root.TryGetValue("days", out JsonElement jd) && jd.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty p in jd.EnumerateObject())
            {
                if (!DayKey().IsMatch(p.Name)) { continue; }
                if (p.Value.ValueKind != JsonValueKind.Array) { continue; }
                JsonElement a = p.Value;
                int count = a.GetArrayLength();
                if (count < 6) { continue; }
                var d = new double[count >= 10 ? 10 : 7];     // 7: uptime, empty in older files; 8-10: probes
                int n = count >= 10 ? 10 : count >= 7 ? 7 : 6;
                for (int i = 0; i < n; i++) { d[i] = PsJson.ToPsDouble(a[i]); }
                if (!d.All(IsFigure)) { continue; }      // a damaged day is dropped (sgc-labs/sgc-shared#150)
                days[p.Name] = d;
            }
        }
        if (root.TryGetValue("minutes", out JsonElement jm) && jm.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty p in jm.EnumerateObject())
            {
                if (!long.TryParse(p.Name, NumberStyles.Integer, CultureInfo.CurrentCulture, out long k)) { continue; }
                if (p.Value.ValueKind != JsonValueKind.Array) { continue; }
                JsonElement a = p.Value;
                int count = a.GetArrayLength();
                if (count < 4) { continue; }
                var b = new double[MinuteSlots];
                int n = count >= 14 ? 14 : count >= 10 ? 10 : 4;   // bytes only; with clients and peers; with probes
                for (int i = 0; i < n; i++) { b[i] = PsJson.ToPsDouble(a[i]); }
                if (!b.All(IsFigure)) { continue; }
                mins[k] = b;
            }
        }
        var hours = new SortedDictionary<long, double[]>();
        if (root.TryGetValue("hours", out JsonElement jh) && jh.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty p in jh.EnumerateObject())
            {
                if (!long.TryParse(p.Name, NumberStyles.Integer, Inv, out long k) || k < 0) { continue; }
                if (p.Value.ValueKind != JsonValueKind.Array) { continue; }
                JsonElement a = p.Value;
                int count = a.GetArrayLength();
                if (count < 4) { continue; }
                var b = new double[HourSlots];
                for (int i = 0; i < Math.Min(count, HourSlots); i++) { b[i] = PsJson.ToPsDouble(a[i]); }
                if (!b.All(IsFigure)) { continue; }     // a damaged hour is dropped, not made into a figure
                hours[k] = b;
            }
        }
        Days = days; Minutes = mins; Hours = hours; LastClient = last;
        _lastAnsweredTicks = 0;
    }

    /// <summary>
    /// Ports Load-History. No file: nothing. A file that cannot be read (locked, no permission) is
    /// left alone and <see cref="LoadFailed"/> stops any save over it. A damaged file is copied to
    /// a dated '.damaged-' name and the .bak from the save before is tried; failing that the
    /// history starts empty.
    /// </summary>
    public void Load()
    {
        LoadFailed = false;
        string main = Path, bak = Path + ".bak";
        if (!File.Exists(main) && !File.Exists(bak)) { return; }
        string? text = null;
        try
        {
            if (File.Exists(main)) { text = ReadTextRetry(main); }
        }
        catch (Exception ex)
        {
            // could not READ it: keep it untouched and do not save over it
            LoadFailed = true;
            _logError?.Invoke("loading history (not saving until restart)", ex);
            return;
        }
        try
        {
            if (text is null) { throw new InvalidDataException("missing"); }
            Import(text);
            Limit();
            return;
        }
        catch (Exception) { /* damaged, or not there: the backup is next */ }
        // the main file is damaged: keep a dated copy, then try the backup from the save before
        try
        {
            if (Keeping && File.Exists(main)) { File.Copy(main, main + ".damaged-" + _now().ToString("yyyyMMdd-HHmmss", Inv), overwrite: true); }
        }
        catch (Exception) { /* the copy is a courtesy; loading goes on without it */ }
        try
        {
            Import(ReadTextRetry(bak));
            Limit();
        }
        catch (Exception ex)
        {
            Days = new(StringComparer.OrdinalIgnoreCase); Minutes = []; Hours = []; LastClient = 0;   // the PowerShell kept LastClient
            _logError?.Invoke("loading history (damaged; a copy was kept)", ex);
        }
    }

    /// <summary>
    /// Ports the clean-up after Load-History: temp files left by a save that was cut off (power
    /// loss, a killed process) and older than a day are deleted.
    /// </summary>
    public void DeleteStaleTempFiles()
    {
        try
        {
            string? dir = System.IO.Path.GetDirectoryName(Path);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) { return; }
            DateTime cut = _now().AddDays(-1);
            foreach (string f in Directory.GetFiles(dir, System.IO.Path.GetFileName(Path) + ".*.tmp"))
            {
                // one file that will not go does not stop the rest; read-only goes too, as Remove-Item -Force does
                try
                {
                    if (File.GetLastWriteTime(f) >= cut) { continue; }
                    File.SetAttributes(f, File.GetAttributes(f) & ~FileAttributes.ReadOnly);
                    File.Delete(f);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logError?.Invoke("history temp files", ex);
                }
            }
        }
        catch (Exception ex)
        {
            _logError?.Invoke("history temp files", ex);
        }
    }

    /// <summary>
    /// Ports Get-HistorySum: the day slots 0 to 5 over the days whose key starts with the prefix
    /// ('2026-11' for a month, '2026-11-29' for a day). Bytes are summed; the peaks take the most.
    /// </summary>
    public double[] Sum(string prefix)
    {
        var t = new double[6];
        foreach (KeyValuePair<string, double[]> kv in Days)
        {
            if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) { continue; }
            double[] d = kv.Value;
            for (int i = 0; i < 4; i++) { t[i] += d[i]; }
            if (d[4] > t[4]) { t[4] = d[4]; }
            if (d[5] > t[5]) { t[5] = d[5]; }
        }
        return t;
    }

    /// <summary>
    /// Ports Get-History24h: one value per minute of the last 24 hours for a minute slot, oldest
    /// first, zero where nothing was recorded.
    /// </summary>
    public double[] Last24Hours(int slot, DateTime? now = null)
    {
        long end = UnixMinute((now ?? _now()).ToUniversalTime());
        var o = new double[1440];
        for (int i = 0; i < 1440; i++)
        {
            if (!Minutes.TryGetValue(end - 1439 + i, out double[]? b)) { continue; }
            int at = slot < 0 ? b.Length + slot : slot;       // PowerShell indexing: -1 is the last, out of range is nothing
            if (at >= 0 && at < b.Length) { o[i] = b[at]; }
        }
        return o;
    }

    /// <summary>
    /// Ports Get-Peers24h: clients and peers over the last 24 hours in 288 five-minute buckets,
    /// oldest first: the most at once and the average; -1 where nothing was read.
    /// </summary>
    public Peers24Hours GetPeers24Hours(DateTime? now = null)
    {
        long end = UnixMinute((now ?? _now()).ToUniversalTime());
        var o = new Peers24Hours();
        for (int i = 0; i < 288; i++)
        {
            double cs = 0, cn = 0, cm = -1, rs = 0, rn = 0, rm = -1;
            for (int j = 0; j < 5; j++)
            {
                if (!Minutes.TryGetValue(end - 1439 + i * 5 + j, out double[]? b)) { continue; }
                if (b[6] > 0) { cs += b[4]; cn += b[6]; if (b[5] > cm) { cm = b[5]; } }
                if (b[9] > 0) { rs += b[7]; rn += b[9]; if (b[8] > rm) { rm = b[8]; } }
            }
            o.ClientsMax[i] = cm; o.ClientsAverage[i] = cn > 0 ? cs / cn : -1;
            o.PeersMax[i] = rm; o.PeersAverage[i] = rn > 0 ? rs / rn : -1;
        }
        return o;
    }

    /// <summary>
    /// Ports Get-Resp24h: the latency probes of the last 24 hours in 288 five-minute buckets:
    /// mean and worst (ms; -1 nothing answered), loss (%; -1 nothing sent), sent and answered.
    /// </summary>
    public Probes24Hours GetProbes24Hours(DateTime? now = null)
    {
        long end = UnixMinute((now ?? _now()).ToUniversalTime());
        var o = new Probes24Hours();
        for (int i = 0; i < 288; i++)
        {
            double sum = 0, ans = 0, sent = 0, worst = -1;
            for (int j = 0; j < 5; j++)
            {
                if (!Minutes.TryGetValue(end - 1439 + i * 5 + j, out double[]? b) || b.Length < 14) { continue; }
                sum += b[10]; ans += b[11]; sent += b[12];
                if (b[11] > 0 && b[13] > worst) { worst = b[13]; }
            }
            o.Sent[i] = sent; o.Answered[i] = ans;
            o.Mean[i] = ans > 0 ? sum / ans : -1;
            o.Worst[i] = worst;
            o.Loss[i] = sent > 0 ? (sent - ans) / sent * 100.0 : -1;
        }
        return o;
    }

    /// <summary>Ports Get-RespDayText: a day's latency and loss in words; '' when none was measured.</summary>
    public static string ProbeDayText(double[]? day)
    {
        if (day is null || day.Length < 10 || day[9] <= 0) { return ""; }
        double loss = (day[9] - day[8]) / day[9] * 100.0;
        if (day[8] <= 0) { return "Internet: no answer to any probe (100% loss)"; }
        CultureInfo c = CultureInfo.CurrentCulture;
        return "Internet: latency " + FrameworkNumber.Format(day[7] / day[8], "N0", c) + " ms on average, loss " + FrameworkNumber.Format(loss, "N1", c) + "%";
    }

    /// <summary>
    /// A day key: 'yyyy-MM-dd' in ASCII digits with nothing before or after. Stricter than the
    /// PowerShell's '^\d{4}-\d{2}-\d{2}$', which also takes other scripts' digits and a line end
    /// after the date; no file the apps write holds either, and the exports cannot write them.
    /// </summary>
    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex DayKey();

    /// <summary>A figure the history can hold: a finite number, not below zero.</summary>
    private static bool IsFigure(double x) => double.IsFinite(x) && x >= 0;

    private static double Figure(double x) => IsFigure(x) ? x : 0;

    // NaN and Infinity are not JSON, and a file holding one can't be read back: 0 is written in their place
    private static string F(double value, string format) => FrameworkNumber.Format(double.IsFinite(value) ? value : 0, format, Inv);

    private double[] DayOfLength(string key, int length)
    {
        Days.TryGetValue(key, out double[]? d);
        if (d is null || d.Length < length)
        {
            var n = new double[length];
            if (d is not null) { Array.Copy(d, n, d.Length); }
            d = n;
            Days[key] = d;
        }
        return d;
    }

    // PowerShell's "$j.v -ne 1 -and $j.v -ne 2" and "$j.v -eq 2", for each kind of value v can be
    private static (bool Is1, bool Is2, string Shown) Version(JsonElement v)
    {
        switch (v.ValueKind)
        {
            case JsonValueKind.Number:
                // compared exactly, as PowerShell compares the decimal it reads: 2.0000000000000001 is not 2
                bool exact = decimal.TryParse(v.GetRawText(), NumberStyles.Float, Inv, out decimal n);
                return (exact && n == 1m, exact && n == 2m, PsJson.ToPsString(v));
            case JsonValueKind.String:
                string s = v.GetString() ?? "";
                return (string.Equals(s, "1", StringComparison.OrdinalIgnoreCase), string.Equals(s, "2", StringComparison.OrdinalIgnoreCase), s);
            case JsonValueKind.True:
                return (true, true, "True");      // PowerShell compares a bool with [bool]1 and [bool]2, both true
            case JsonValueKind.Undefined:
                return (false, false, "");
            default:
                return (false, false, PsJson.ToPsString(v));
        }
    }

    /// <summary>Ports Read-TextRetry: another program (a scanner, a sync client) may hold the file for a moment.</summary>
    private static string ReadTextRetry(string path)
    {
        for (int i = 0; ; i++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException) when (i < 4)
            {
                Thread.Sleep(200);
            }
        }
    }
}

/// <summary>
/// One hour of internet probes (issue sgc-labs/MALP#2): its start (UTC), latency sum (ms), probes answered
/// and sent, the slowest reply (ms; -1 when none answered) and the jitter (ms; -1 when fewer than
/// two answered probes lay close enough to pair).
/// </summary>
public sealed record HourReading(DateTime StartUtc, double SumMs, int Answered, int Sent, double WorstMs, double JitterMs)
{
    /// <summary>The average latency in ms; -1 when none answered.</summary>
    public double AverageMs => Answered > 0 ? SumMs / Answered : -1;

    /// <summary>The loss in %; 0 when none was sent.</summary>
    public double LossPercent => Sent > 0 ? 100.0 * (Sent - Answered) / Sent : 0;

    /// <summary>The hour as the Statistics sheet's slot of probes (<see cref="Statistics.Latency"/>).</summary>
    public ProbeSlot ToSlot() => new(SumMs, Answered, Sent, WorstMs);
}

/// <summary>
/// The number of the newest history save swapped into place, shared by every save to one file.
/// Ports $script:HistState (its Committed entry), which the $script:HistWrite block locks on.
/// </summary>
public sealed class HistoryWriteState
{
    /// <summary>The number of the newest save that has been swapped in; 0 before any.</summary>
    public long Committed { get; set; }
}

/// <summary>
/// What Get-Peers24h returns: 288 five-minute buckets, oldest first; -1 where nothing was read.
/// </summary>
public sealed class Peers24Hours
{
    /// <summary>The most clients at once (CMax).</summary>
    public double[] ClientsMax { get; } = new double[288];

    /// <summary>The average number of clients (CAvg).</summary>
    public double[] ClientsAverage { get; } = new double[288];

    /// <summary>The most peers at once (RMax).</summary>
    public double[] PeersMax { get; } = new double[288];

    /// <summary>The average number of peers (RAvg).</summary>
    public double[] PeersAverage { get; } = new double[288];
}

/// <summary>
/// What Get-Resp24h returns: 288 five-minute buckets of latency probes, oldest first.
/// </summary>
public sealed class Probes24Hours
{
    /// <summary>Mean latency in ms; -1 when nothing answered.</summary>
    public double[] Mean { get; } = new double[288];

    /// <summary>Worst latency in ms; -1 when nothing answered.</summary>
    public double[] Worst { get; } = new double[288];

    /// <summary>Loss in per cent; -1 when nothing was sent.</summary>
    public double[] Loss { get; } = new double[288];

    /// <summary>Probes sent.</summary>
    public double[] Sent { get; } = new double[288];

    /// <summary>Probes answered.</summary>
    public double[] Answered { get; } = new double[288];
}
