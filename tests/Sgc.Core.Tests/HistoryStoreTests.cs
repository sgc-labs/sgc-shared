// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>The history file: traffic by day and minute, clients and relays, the uptime slot and the latency probes.</summary>
public sealed class HistoryStoreTests : IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly CultureInfo _before = CultureInfo.CurrentCulture;
    private readonly string _dir = Path.Join(Path.GetTempPath(), "chappaai-core-hist-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly List<string> _logged = [];
    private readonly DateTime _t0 = DateTime.Now;

    public HistoryStoreTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");
        _path = Path.Join(_dir, "history.json");         // the folder is made by the first save
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _before;
        try { if (Directory.Exists(_dir)) { Directory.Delete(_dir, recursive: true); } } catch (IOException) { }
    }

    private HistoryStore NewStore(string? path = null) =>
        new(path ?? _path, () => _t0, (where, ex) => _logged.Add(where + ": " + ex.Message));

    private string Today => _t0.ToString("yyyy-MM-dd", Inv);

    private static void Clear(HistoryStore h)
    {
        h.Days.Clear();
        h.Minutes.Clear();
    }

    [Fact]
    public void DaysMinutesLimitsSaveLoadBackupDamageAndALockedFile()
    {
        HistoryStore h = NewStore();
        h.Add(1000, 200, 50, 40, 3, 7, _t0);
        h.Add(500, 100, 0, 0, 5, 2, _t0);
        double[] d = h.Days[Today];
        Assert.Equal([1500, 300, 50, 40, 5, 7, 0], d);       // a day sums bytes and keeps the peaks

        h.Add(9, 9, 9, 9, 1, 1, _t0.AddHours(-30));
        h.Add(9, 9, 9, 9, 1, 1, _t0.AddDays(-401));
        h.Limit(_t0);
        Assert.Single(h.Minutes);                            // minutes older than 24 h are dropped
        Assert.False(h.Days.ContainsKey(_t0.AddDays(-401).ToString("yyyy-MM-dd", Inv)));   // days older than 400 too
        Assert.True(h.Days.ContainsKey(_t0.AddHours(-30).ToString("yyyy-MM-dd", Inv)));

        double[] v24 = h.Last24Hours(0, _t0);
        Assert.Equal(1440, v24.Length);
        Assert.Equal(1500, v24[1439]);                       // newest last
        Assert.Equal(0, v24[0]);

        h.Save();
        Assert.True(File.Exists(_path));
        Assert.Empty(Directory.GetFiles(_dir, "history.json*.tmp"));   // through a temp file, and none left behind
        Assert.False(h.Dirty);

        Clear(h);
        h.Load();
        Assert.Equal(1500, h.Days[Today][0]);
        Assert.Single(h.Minutes);                            // history survives a save and load
        Assert.True(h.Sum(Today[..7])[0] >= 1500);           // month sums include today
        Assert.Equal(7, h.Sum(Today)[5]);

        h.Save();                                            // a second save leaves the first as history.json.bak
        Assert.True(File.Exists(_path + ".bak"));

        h.Add(7, 0, 0, 0, 0, 0, _t0);
        h.Save(background: true);
        Assert.True(h.SaveRunning);                          // the 5-minute save is written off the caller's thread
        h.CompleteSave(5000);
        Assert.False(h.SaveRunning);
        using (JsonDocument bj = JsonDocument.Parse(File.ReadAllText(_path)))
        {
            Assert.Equal(1507, bj.RootElement.GetProperty("days").GetProperty(Today)[0].GetDouble());
        }
        Assert.Empty(Directory.GetFiles(_dir, "history.json*.tmp"));
        Assert.Empty(_logged);

        // a background save that fails is noticed, and retried on the next save
        HistoryStore bad = NewStore(Path.Join(_dir, "no", "such", "<bad>", "history.json"));
        bad.Add(1, 1, 0, 0, 0, 0, _t0);
        bad.Save(background: true);
        bad.CompleteSave(5000);
        Assert.True(bad.Dirty);
        Assert.Single(_logged);
        Assert.StartsWith("saving history: ", _logged[0]);
        _logged.Clear();

        // a damaged file is kept under a dated name, and the save before (.bak) is used
        File.WriteAllText(_path, "{\"v\":1,\"days\":{\"broken");
        Clear(h);
        h.Load();
        Assert.Single(Directory.GetFiles(_dir, "history.json.damaged-*"));
        Assert.Equal(1500, h.Days[Today][0]);
        Assert.Equal((false, true), (h.LoadFailed, h.WasDamaged));
        Assert.StartsWith("loading history (damaged; a copy was kept): ", Assert.Single(_logged));
        _logged.Clear();

        // another program holding the file: it could not be read, so it is never overwritten
        DateTime before;
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Clear(h);
            h.Load();
            before = File.GetLastWriteTimeUtc(_path);
        }
        h.Add(1, 1, 0, 0, 0, 0, _t0);
        h.Save();
        Assert.True(h.LoadFailed);
        Assert.Equal(before, File.GetLastWriteTimeUtc(_path));
        Assert.Single(_logged);
        Assert.StartsWith("loading history (not saving): ", _logged[0]);
    }

    [Fact]
    public void WithoutACopyTheLogDoesNotSayThereIsOne()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(_path, "not json");
        HistoryStore h = NewStore();
        h.Keep = static () => false;
        h.Load();
        Assert.Empty(Directory.GetFiles(_dir, "history.json.damaged-*"));
        Assert.StartsWith("loading history (damaged): ", Assert.Single(_logged));
    }

    [Theory]
    [InlineData("th-TH")]   // a Buddhist-era year: 2569
    [InlineData("fi-FI")]   // a '.' between hours, minutes and seconds
    public void TheDamagedCopysNameIsTheSameWhateverThePcsCalendar(string culture)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(_path, "{\"v\":1,\"days\":{\"broken");
        var at = new DateTime(2026, 12, 2, 9, 5, 7);
        var h = new HistoryStore(_path, () => at, (where, ex) => _logged.Add(where + ": " + ex.Message));
        h.Load();
        Assert.Equal(["history.json.damaged-20261202-090507"], Directory.GetFiles(_dir, "history.json.damaged-*").Select(Path.GetFileName));
    }

    [Fact]
    public void AnOlderSaveFinishingAfterANewerOneNeverReplacesIt()
    {
        Directory.CreateDirectory(_dir);
        string gp = Path.Join(_dir, "gen-test.json");
        var gs = new HistoryWriteState();
        HistoryStore.WriteFile(Encoding.ASCII.GetBytes("newer"), gp, 10, gs);
        HistoryStore.WriteFile(Encoding.ASCII.GetBytes("older"), gp, 9, gs);        // a slow earlier save finishing last
        Assert.Equal("newer", File.ReadAllText(gp));
        Assert.Equal(10, gs.Committed);
        Assert.Empty(Directory.GetFiles(_dir, "gen-test.json*.tmp"));
    }

    [Fact]
    public void NothingToLoadAndNothingUsableToLoad()
    {
        HistoryStore h = NewStore();
        h.Load();                                            // no file, no backup: nothing, and no error
        Assert.Empty(h.Days);
        Assert.Empty(_logged);

        Directory.CreateDirectory(_dir);
        File.WriteAllText(_path, "not json");                // damaged, and no backup: starts empty, a copy is kept
        h.Add(5, 5, 0, 0, 0, 0, _t0);
        h.Load();
        Assert.Empty(h.Days);
        Assert.Empty(h.Minutes);
        Assert.False(h.LoadFailed);
        Assert.Single(Directory.GetFiles(_dir, "history.json.damaged-*"));
        Assert.Single(_logged);
        Assert.StartsWith("loading history (damaged; a copy was kept): ", _logged[0]);
    }

    [Fact]
    public void ClientsAndPeersPerMinuteVersion2AndVersion1Files()
    {
        HistoryStore h = NewStore();
        DateTime tm = _t0;
        h.Add(0, 0, 0, 0, 2, 5, tm);
        h.Add(0, 0, 0, 0, 4, 3, tm);
        h.Add(0, 0, 0, 0, -1, 6, tm);
        h.Add(0, 0, 0, 0, -1, -1, tm);
        long mk = HistoryStore.UnixMinute(tm.ToUniversalTime());
        double[] mb = h.Minutes[mk];
        // sum, peak and samples, counting only known readings
        Assert.Equal([0, 0, 0, 0, 6, 4, 2, 14, 6, 3, 0, 0, 0, 0], mb);
        Assert.True(h.LastClient > 0 && Math.Abs(h.LastClient - new DateTimeOffset(tm).ToUnixTimeSeconds()) <= 1);

        h.Save();
        string raw = File.ReadAllText(_path);
        using (JsonDocument rj = JsonDocument.Parse(raw))
        {
            Assert.Equal(2, rj.RootElement.GetProperty("v").GetInt32());
            Assert.Equal(h.LastClient, rj.RootElement.GetProperty("lastClient").GetInt64());
            // ten figures a minute
            Assert.Equal(10, rj.RootElement.GetProperty("minutes").EnumerateObject().First().Value.GetArrayLength());
        }
        Assert.Equal(raw, h.ToJson());

        long keep = h.LastClient;
        double[] mbCopy = [.. mb];
        h.Minutes.Clear();
        h.LastClient = 0;
        h.Load();
        Assert.Equal(mbCopy, h.Minutes[mk]);
        Assert.Equal(keep, h.LastClient);

        // a version 1 file (bytes only per minute) still loads, with no clients or peers recorded
        long m1 = mk - 3;
        File.WriteAllText(_path,
            "{\"v\":1,\"days\":{\"" + Today + "\":[100,200,30,40,2,9]},\"minutes\":{\"" + m1.ToString(Inv) + "\":[11,22,33,44]}}");
        File.Delete(_path + ".bak");
        h.Load();
        Assert.Equal([11, 22, 33, 44, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], h.Minutes[m1]);
        Assert.Equal([100, 200, 30, 40, 2, 9, 0], h.Days[Today]);
        Assert.Equal(0, h.LastClient);

        h.Save();
        using (JsonDocument back = JsonDocument.Parse(File.ReadAllText(_path)))
        {
            Assert.Equal(2, back.RootElement.GetProperty("v").GetInt32());      // written back as version 2
        }

        // a file from a later version is refused, not misread
        var ex = Assert.Throws<InvalidDataException>(() => h.Import("{\"v\":9,\"days\":{},\"minutes\":{}}"));
        Assert.Equal("not a history file this app can read (version '9')", ex.Message);
        Assert.Equal(9, h.Days[Today][5]);                   // and nothing was changed
    }

    [Fact]
    public void FiveMinuteBucketsOfClientsAndPeers()
    {
        HistoryStore h = NewStore();
        DateTime pn = _t0;
        h.Add(0, 0, 0, 0, 1, 4, pn);
        h.Add(0, 0, 0, 0, 3, 4, pn);
        h.Add(0, 0, 0, 0, 0, 0, pn.AddMinutes(-30));
        Peers24Hours p = h.GetPeers24Hours(pn);
        Assert.Equal(288, p.ClientsMax.Length);
        Assert.Equal(3, p.ClientsMax[287]);                  // the most at once
        Assert.Equal(2, p.ClientsAverage[287]);              // and the average
        Assert.Equal(4, p.PeersMax[287]);
        Assert.Equal(4, p.PeersAverage[287]);
        Assert.Equal(0, p.ClientsMax[281]);                  // an idle service records zero
        Assert.Equal(-1, p.ClientsMax[200]);                 // time with no reading is a gap, not zero
        Assert.Equal(-1, p.PeersMax[200]);
        Assert.Equal(-1, p.ClientsAverage[200]);
    }

    [Fact]
    public void EachReadingAddsItsSecondsOfUptimeToTheDay()
    {
        HistoryStore h = NewStore();
        h.Add(0, 0, 0, 0, 0, 0, _t0, 2.5);
        h.Add(0, 0, 0, 0, 0, 0, _t0, 3.0);
        Assert.Equal(5.5, h.Days[Today][6]);
        Assert.True(h.Dirty);
    }

    [Fact]
    public void LatencyProbesByBucketByDayAndThroughASave()
    {
        HistoryStore h = NewStore();
        DateTime now = _t0;
        DateTime t = now.AddMinutes(-3).ToUniversalTime();
        foreach (double ms in new double[] { 20, 30, -1, 40, -2 })
        {
            h.AddProbe(t.Ticks, ms);
            t = t.AddSeconds(3);
        }
        Probes24Hours r = h.GetProbes24Hours(now);
        int i = 287;
        while (i >= 0 && r.Sent[i] <= 0) { i--; }
        Assert.True(i >= 285);
        // if the five probes straddled a bucket edge, the last bucket holding any still holds the tail
        double sent = r.Sent.Sum(), answered = r.Answered.Sum();
        Assert.Equal(4, sent);                               // 'not measured' (-2) is not counted
        Assert.Equal(3, answered);
        Assert.Equal(-1, r.Mean[0]);                         // an empty bucket is a gap, not zero
        Assert.Equal(-1, r.Loss[0]);
        Assert.Equal(-1, r.Worst[0]);

        string key = now.AddMinutes(-3).ToString("yyyy-MM-dd", Inv);
        string keyEnd = t.ToLocalTime().ToString("yyyy-MM-dd", Inv);
        if (key == keyEnd)
        {
            Assert.Equal("Internet: latency 30 ms on average, loss 25.0%", HistoryStore.ProbeDayText(h.Days[key]));
        }
        Assert.Equal("", HistoryStore.ProbeDayText(new double[7]));
        Assert.Equal("", HistoryStore.ProbeDayText(null));
        Assert.Contains("100% loss", HistoryStore.ProbeDayText([0, 0, 0, 0, 0, 0, 0, 0, 0, 5]));

        h.Add(1000, 2000, 0, 0, -1, -1, now);
        h.Save();
        string text = File.ReadAllText(_path);
        Clear(h);
        h.Import(text);
        Probes24Hours r2 = h.GetProbes24Hours(now);
        Assert.Equal(r.Sent, r2.Sent);
        Assert.Equal(r.Answered, r2.Answered);
        Assert.Equal(r.Mean, r2.Mean);
        Assert.Equal(r.Worst, r2.Worst);                     // saved and read back the same
        Assert.Matches("\"minutes\":\\{\"\\d+\":\\[[^\\]]*\\]", text);
        Assert.DoesNotContain(",]", text);                   // the file stays well formed

        // a file from before reads as before, with no latency
        h.Import("{\"v\":2,\"lastClient\":0,\"days\":{\"2026-11-01\":[1,2,3,4,5,6,7]},\"minutes\":{\"29000000\":[1,2,3,4,5,6,7,8,9,10]}}");
        Assert.Equal(14, h.Minutes[29000000].Length);
        Assert.Equal(10, h.Minutes[29000000][9]);
        Assert.Equal(0, h.Minutes[29000000][12]);
        Assert.Equal(7, h.Days["2026-11-01"].Length);
    }

    [Fact]
    public void OneBucketOfProbesExactly()
    {
        // the bucket figures themselves, at a fixed time well inside one five-minute bucket
        var now = new DateTime(2026, 11, 30, 12, 4, 30, DateTimeKind.Local);
        var h = new HistoryStore(_path, () => now);
        DateTime t = now.AddMinutes(-3).ToUniversalTime();
        foreach (double ms in new double[] { 20, 30, -1, 40, -2 })
        {
            h.AddProbe(t.Ticks, ms);
            t = t.AddSeconds(3);
        }
        Probes24Hours r = h.GetProbes24Hours(now);
        int i = 287;
        while (i >= 0 && r.Sent[i] <= 0) { i--; }
        Assert.True(i >= 285);
        Assert.Equal(4, r.Sent[i]);
        Assert.Equal(3, r.Answered[i]);
        Assert.Equal(30, r.Mean[i], 2);
        Assert.Equal(40, r.Worst[i]);
        Assert.Equal(25, r.Loss[i]);                         // 1 of 4 lost
        Assert.Equal("Internet: latency 30 ms on average, loss 25.0%", HistoryStore.ProbeDayText(h.Days["2026-11-30"]));
        Assert.Equal(10, h.Days["2026-11-30"].Length);
        Assert.Equal([90, 3, 4, 40], h.Minutes.Values.Single()[10..]);
    }

    [Fact]
    public void AFileWrittenByThePowerShellAppLoadsAndSavesUnchanged()
    {
        var now = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Local);
        long m = HistoryStore.UnixMinute(now.ToUniversalTime());
        string text =
            "{\"v\":2,\"lastClient\":1795000000,\"days\":{" +
            "\"2026-11-29\":[1500,300,50,40,5,7,3600]," +
            "\"2026-11-30\":[123456789012,2,3,4,5,6,86400,61.5,3,4]}," +
            "\"minutes\":{" +
            "\"" + (m - 5).ToString(Inv) + "\":[11,22,33,44,6,4,2,14,6,3]," +
            "\"" + (m - 1).ToString(Inv) + "\":[1,2,3,4,0,0,0,0,0,0,61.5,3,4,40.2]}}";
        var h = new HistoryStore(_path, () => now);
        h.Import(text);
        Assert.Equal(1795000000, h.LastClient);
        Assert.Equal(7, h.Days["2026-11-29"].Length);
        Assert.Equal(10, h.Days["2026-11-30"].Length);
        Assert.Equal(text, h.ToJson());

        h.Save();
        byte[] bytes = File.ReadAllBytes(_path);
        Assert.Equal(new UTF8Encoding(false).GetBytes(text), bytes);     // no byte-order mark, nothing moved
    }

    [Fact]
    public void ImportTakesWhatThePowerShellTakesAndRefusesWhatItRefuses()
    {
        HistoryStore h = NewStore();
        // keys that are not a day or a minute are passed over; short rows too; text figures convert
        h.Import("{\"v\":\"2\",\"lastClient\":\"-5\",\"days\":{\"today\":[1,2,3,4,5,6],\"2026-11-02\":[1,2,3,4,5],"
            + "\"2026-11-03\":[\"1\",null,true,\"\",5,6,7,8]}," +
                 "\"minutes\":{\"abc\":[1,2,3,4],\"100\":[1,2,3],\"200\":[1,2,3,4,5,6,7,8,9],\"300\":7}}");
        Assert.Equal(0, h.LastClient);                       // below zero: none recorded
        Assert.Equal(["2026-11-03"], h.Days.Keys);
        Assert.Equal([1, 0, 1, 0, 5, 6, 7], h.Days["2026-11-03"]);
        Assert.Equal([200L], h.Minutes.Keys);
        Assert.Equal([1, 2, 3, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], h.Minutes[200]);   // nine figures: only the bytes are taken

        h.Import("{\"v\":1,\"lastClient\":77}");            // version 1 has no last client; no days or minutes at all is fine
        Assert.Equal(0, h.LastClient);
        Assert.Empty(h.Days);

        Assert.Equal("not a history file this app can read (version '')",
            Assert.Throws<InvalidDataException>(() => h.Import("{\"days\":{}}")).Message);
        Assert.Equal("not a history file this app can read (version '3.5')",
            Assert.Throws<InvalidDataException>(() => h.Import("{\"v\":3.5}")).Message);
        // a figure that is not a number: damaged
        Assert.Throws<InvalidCastException>(() => h.Import("{\"v\":2,\"days\":{\"2026-11-03\":[1,2,\"x\",4,5,6]}}"));
        Assert.ThrowsAny<JsonException>(() => h.Import("{\"v\":2,"));
    }

    [Fact]
    public void ADayKeyIsAsciiDigitsWithNothingAfter()
    {
        HistoryStore h = NewStore();
        // a line end after the date, and other scripts' digits, are not days;
        // a date of the right form is kept as it is, as the PowerShell keeps it
        h.Import("{\"v\":2,\"days\":{\"2026-11-02\\n\":[1,2,3,4,5,6,7],"
            + "\"\\u0662\\u0660\\u0662\\u0666-\\u0661\\u0661-\\u0660\\u0662\":[1,2,3,4,5,6,7]," +
                 "\"2026-02-30\":[1,2,3,4,5,6,7],\"2026-11-03\":[1,2,3,4,5,6,7]}}");
        Assert.Equal(["2026-02-30", "2026-11-03"], h.Days.Keys.Order(StringComparer.Ordinal));
        // and the export takes it without throwing, its outage minutes empty
        Assert.StartsWith("2026-02-30,1,2,,,\r\n",
            QualityExport.DailyCsv(h.Days, [], false, DateTime.UtcNow).Split("\r\n", 2)[1], StringComparison.Ordinal);
    }

    [Fact]
    public void OldTempFilesFromASaveCutOffAreRemoved()
    {
        Directory.CreateDirectory(_dir);
        string old = _path + ".3.tmp", fresh = _path + ".4.tmp", other = Path.Join(_dir, "settings.json.tmp");
        foreach (string f in new[] { old, fresh, other }) { File.WriteAllText(f, "x"); }
        File.SetLastWriteTime(old, _t0.AddDays(-2));
        File.SetLastWriteTime(other, _t0.AddDays(-2));
        NewStore().DeleteStaleTempFiles();
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void TheVersionIsComparedExactly()
    {
        HistoryStore h = NewStore();
        Assert.Throws<InvalidDataException>(() => h.Import("{\"v\":2.0000000000000001,\"days\":{},\"minutes\":{}}"));
        Assert.Throws<InvalidDataException>(() => h.Import("{\"v\":1.9999999999999999,\"days\":{},\"minutes\":{}}"));
        h.Import("{\"v\":2.0,\"lastClient\":5,\"days\":{},\"minutes\":{}}");
        Assert.Equal(5, h.LastClient);
    }

    [Fact]
    public void WhenTheFileIsDamagedAndNoBackupWorksTheLastClientIsForgottenToo()
    {
        HistoryStore h = NewStore();
        h.Add(1, 1, 1, 1, 2, 2, _t0);
        Assert.True(h.LastClient > 0);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(_path, "not json");
        File.WriteAllText(_path + ".bak", "not json either");
        h.Load();
        Assert.Empty(h.Days);
        Assert.Equal(0, h.LastClient);
    }

    [Fact]
    public void StaleTempFilesGoEvenWhenOneIsReadOnly()
    {
        Directory.CreateDirectory(_dir);
        string a = _path + ".1.tmp", b = _path + ".2.tmp";
        foreach (string f in new[] { a, b })
        {
            File.WriteAllText(f, "x");
            File.SetLastWriteTime(f, _t0.AddDays(-3));
        }
        File.SetAttributes(a, FileAttributes.ReadOnly);
        NewStore().DeleteStaleTempFiles();
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.Empty(_logged);
    }

    // test gaps the review found: what Sum, Add and the five-minute buckets must do
    [Fact]
    public void SumTakesOnlyThePrefixAddsBytesAndKeepsThePeaks()
    {
        HistoryStore h = NewStore();
        h.Days["2026-11-01"] = [1, 2, 3, 4, 5, 6, 0];
        h.Days["2026-11-02"] = [10, 20, 30, 40, 2, 9, 0];
        h.Days["2026-12-01"] = [100, 100, 100, 100, 100, 100, 0];
        Assert.Equal([11, 22, 33, 44, 5, 9], h.Sum("2026-11"));
        Assert.Equal([10, 20, 30, 40, 2, 9], h.Sum("2026-11-02"));
    }

    [Fact]
    public void NoClientsConnectedIsNotALastClient()
    {
        HistoryStore h = NewStore();
        h.Add(1, 1, 1, 1, 0, 3, _t0);
        Assert.Equal(0, h.LastClient);
    }

    private static DateTime Utc(int hour, int minute, int second = 0) => new(2026, 11, 30, hour, minute, second, DateTimeKind.Utc);

    [Fact]
    public void AnHourKeepsItsSlowestReplyAndItsLatencyJitterAndLoss()
    {
        var now = new DateTime(2026, 11, 30, 23, 0, 0, DateTimeKind.Utc);
        var h = new HistoryStore(_path, () => now);
        // hour 10: 20, 50, unanswered, 30 ms (differences 30 and, across the gap, 20), then -2 (not measured)
        foreach ((int m, double ms) in new[] { (0, 20.0), (1, 50), (2, -1), (3, 30), (4, -2) }) { h.AddProbe(Utc(10, m).Ticks, ms); }
        // the next hour: its first probe has no pair (the one before is 57 minutes back)
        h.AddProbe(Utc(11, 0).Ticks, 100);
        h.AddProbe(Utc(11, 1).Ticks, 80);
        IReadOnlyList<HourReading> r = h.ProbeHours(Utc(10, 0), Utc(11, 59));
        Assert.Equal(2, r.Count);
        HourReading a = r[0];
        Assert.Equal(Utc(10, 0), a.StartUtc);
        Assert.Equal(3, a.Answered);
        Assert.Equal(4, a.Sent);                             // -2 is not counted
        Assert.Equal(50, a.WorstMs);
        Assert.Equal(100.0 / 3, a.AverageMs, 6);
        Assert.Equal(25, a.LossPercent);
        Assert.Equal(25, a.JitterMs);                        // (|50-20| + |30-50|) / 2: unanswered probes are skipped
        HourReading b = r[1];
        Assert.Equal(100, b.WorstMs);
        Assert.Equal(20, b.JitterMs);
        Assert.Equal(new ProbeSlot(100, 3, 4, 50), a.ToSlot());
        Assert.Single(h.ProbeHours(Utc(11, 30), Utc(12, 0)));        // only the hours asked for
        Assert.Empty(h.ProbeHours(Utc(12, 0), Utc(13, 0)));
    }

    [Fact]
    public void AnHourWithNoAnswerHasNoSlowestReplyAndNoJitter()
    {
        var h = new HistoryStore(_path, () => Utc(12, 0));
        h.AddProbe(Utc(10, 0).Ticks, -1);
        h.AddProbe(Utc(10, 1).Ticks, -1);
        HourReading a = Assert.Single(h.ProbeHours(Utc(10, 0), Utc(10, 0)));
        Assert.Equal(2, a.Sent);
        Assert.Equal(0, a.Answered);
        Assert.Equal(-1, a.WorstMs);
        Assert.Equal(-1, a.JitterMs);
        Assert.Equal(-1, a.AverageMs);
        Assert.Equal(100, a.LossPercent);
        h.AddProbe(Utc(10, 2).Ticks, 40);                    // one answer alone has no jitter
        Assert.Equal(-1, h.ProbeHours(Utc(10, 0), Utc(10, 0))[0].JitterMs);
    }

    [Fact]
    public void ProbesFarApartAreNotAPairForTheJitter()
    {
        var h = new HistoryStore(_path, () => Utc(12, 0));
        h.AddProbe(Utc(10, 0).Ticks, 20);
        h.AddProbe(Utc(10, 30).Ticks, 200);                  // the PC slept: not the line's difference
        h.AddProbe(Utc(10, 30, 5).Ticks, 210);
        Assert.Equal(10, h.ProbeHours(Utc(10, 0), Utc(10, 0))[0].JitterMs);
        h.AddProbe(Utc(10, 30, 1).Ticks, 5);                 // out of order: not a pair either
        Assert.Equal(10, h.ProbeHours(Utc(10, 0), Utc(10, 0))[0].JitterMs);
    }

    [Fact]
    public void HoursAreSavedReadBackAndKeptNinetyDays()
    {
        var now = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
        var h = new HistoryStore(_path, () => now);
        h.AddProbe(Utc(10, 0).Ticks, 20);
        h.AddProbe(Utc(10, 1).Ticks, 50.5);
        h.AddProbe(now.AddDays(-91).Ticks, 10);
        h.AddProbe(now.AddDays(-89).Ticks, 10);
        h.Save();
        string text = File.ReadAllText(_path);
        Assert.Matches("\"hours\":\\{\"\\d+\":\\[[^\\]]*\\]", text);
        Assert.DoesNotContain(",]", text);
        Assert.Equal(2, h.Hours.Count);                      // Save drops the hour 91 days back
        long hour10 = HistoryStore.UnixHour(Utc(10, 0));
        Assert.Contains("\"" + hour10.ToString(Inv) + "\":[70.5,2,2,50.5,30.5,1]", text);

        var g = new HistoryStore(_path, () => now);
        g.Load();
        Assert.Equal(h.Hours.Keys, g.Hours.Keys);
        Assert.Equal(h.Hours[hour10], g.Hours[hour10]);
        Assert.Equal(text, g.ToJson());                      // written back the same
        Assert.Equal(30.5, g.ProbeHours(Utc(10, 0), Utc(10, 0))[0].JitterMs);
    }

    [Fact]
    public void AFileWithoutHoursLoadsAndIsWrittenAsBeforeAndOneWithAnOddHourKeepsTheRest()
    {
        var now = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Local);
        HistoryStore h = NewStore();
        h.Import("{\"v\":2,\"lastClient\":0,\"days\":{\"2026-11-01\":[1,2,3,4,5,6,7]},\"minutes\":{}}");
        Assert.Empty(h.Hours);
        Assert.DoesNotContain("hours", h.ToJson());          // an old file stays as it was written
        h.Hours[5] = new double[HistoryStore.HourSlots];     // an hour with nothing sent is not written
        Assert.DoesNotContain("hours", h.ToJson());

        // short, text, negative and non-array hours are passed over; four figures (no jitter yet) are taken
        h.Import("{\"v\":2,\"lastClient\":0,\"days\":{\"2026-11-01\":[1,2,3,4,5,6,7]},\"minutes\":{}," +
                 "\"hours\":{\"x\":[1,2,3,4],\"10\":[1,2,3],\"11\":7,\"12\":[-5,1,1,9,0,0],\"13\":[40,2,3,25],\"14\":[40,2,3,25,6,2,99]}}");
        Assert.Equal([13L, 14L], h.Hours.Keys);
        Assert.Equal([40, 2, 3, 25, 0, 0], h.Hours[13]);
        Assert.Equal([40, 2, 3, 25, 6, 2], h.Hours[14]);
        Assert.Single(h.Days);

        h.Import("{\"v\":2,\"lastClient\":0,\"days\":{},\"minutes\":{},\"hours\":[1,2]}");
        Assert.Empty(h.Hours);                               // "hours" of the wrong shape is no hours, not an error
    }

    [Fact]
    public void AFileThatCannotBeReadLeavesNoHours()
    {
        HistoryStore h = NewStore();
        h.AddProbe(Utc(10, 0).Ticks, 20);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(_path, "not json");
        h.Load();
        Assert.Empty(h.Hours);
    }

    [Theory]
    [InlineData("\"NaN\"")]
    [InlineData("\"Infinity\"")]
    [InlineData("\"-Infinity\"")]
    [InlineData("-1")]
    public void ABadFigureInTheFileCostsItsOwnRowNotTheHistory(string bad)
    {
        long m = HistoryStore.UnixMinute(_t0.ToUniversalTime());
        Directory.CreateDirectory(_dir);
        File.WriteAllText(_path,
            "{\"v\":2,\"lastClient\":0,\"days\":{\"2026-11-01\":[1,2,3,4,5,6,7],\"2026-11-02\":[" + bad + ",2,3,4,5,6,7]}," +
            "\"minutes\":{\"" + m.ToString(Inv) + "\":[1,2,3,4],\"" + (m - 1).ToString(Inv) + "\":[1," + bad + ",3,4]}}");
        HistoryStore h = NewStore();
        h.Load();
        Assert.Equal(["2026-11-01"], h.Days.Keys);
        Assert.Equal([m], h.Minutes.Keys);
        h.Save();
        h.Save();                                            // the second save makes the first one the .bak
        HistoryStore again = NewStore();
        again.Load();
        Assert.Equal(["2026-11-01"], again.Days.Keys);
        Assert.Equal([m], again.Minutes.Keys);
        Assert.Empty(_logged);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ABadFigureAddedIsIgnoredAndTheFileStillReads(double bad)
    {
        HistoryStore h = NewStore();
        h.Add(10, 20, 30, 40, 1, 2, _t0, upSeconds: 5);
        h.Add(bad, bad, bad, bad, 1, 2, _t0, upSeconds: bad);
        h.AddProbe(_t0.ToUniversalTime().Ticks, bad);
        Assert.Equal([10, 20, 30, 40, 1, 2, 5], h.Days[Today]);
        h.Save();
        HistoryStore again = NewStore();
        again.Load();
        Assert.Equal([10, 20, 30, 40, 1, 2, 5], again.Days[Today]);
        Assert.Empty(_logged);
    }

    [Fact]
    public void AFigureThatIsNotFiniteIsNeverWritten()        // whatever put it there, or a sum too large to hold
    {
        HistoryStore h = NewStore();
        h.Add(double.MaxValue, 0, 0, 0, 0, 0, _t0);
        h.Add(double.MaxValue, 0, 0, 0, 0, 0, _t0);
        h.Days[Today][1] = double.NaN;
        string json = h.ToJson();
        Assert.DoesNotContain("NaN", json);
        Assert.DoesNotContain("Infinity", json);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
    }

    [Fact]
    public void AFiveMinuteBucketWithOnlyUnknownReadingsShowsNothingNotZero()
    {
        HistoryStore h = NewStore();
        h.Add(1, 1, 1, 1, -1, -1, _t0);
        Peers24Hours p = h.GetPeers24Hours(_t0);
        int last = Array.FindLastIndex(p.ClientsMax, v => v is not -1);
        Assert.Equal(-1, last);                              // nothing was read, so no bucket claims 0
        Assert.All(p.ClientsAverage, v => Assert.Equal(-1, v));
    }
}
