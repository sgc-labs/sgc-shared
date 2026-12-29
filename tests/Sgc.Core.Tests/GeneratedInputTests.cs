// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// Inputs nobody thought of: each test makes many from fixed seeds and holds the code to what its comments promise.
/// The same seed always makes the same input, and a failure names its seed. Ordinary readings are ones a PC could
/// produce; the damaged files are real saved files with pieces cut out, changed or put in.
/// </summary>
public sealed class GeneratedInputTests : IDisposable
{
    private const int Many = 1500;
    private const int WithDisk = 150;       // the settings test writes two files for each input

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;
    private readonly string _folder = Directory.CreateTempSubdirectory("sgc-generated-").FullName;

    public GeneratedInputTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _before;
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void NetworkUsageIsReadBackAsSaved() => ForSeeds(Many, r => SavesAndReadsBack(Usage(r, Ordinary)));

    [Fact]
    public void NetworkUsageSavesWhateverTheReadings() => ForSeeds(Many, r => SavesAndReadsBack(Usage(r, Any)));

    [Fact]
    public void NetworkUsageFromDamagedFilesIsRefusedOrStillSaves() => ForSeeds(Many, r =>
    {
        NetworkUsage u = Usage(r, Ordinary);
        string before = u.ToJson();
        try { u.Import(Damage(r, before)); }
        // as Import's comment says; anything else fails the test
        catch (InvalidDataException)
        {
            Assert.Equal(before, u.ToJson());
            return;
        }
        SavesAndReadsBack(u);
    });

    [Fact]
    public void HistoryIsReadBackAsSaved() => ForSeeds(Many, r =>
    {
        string saved = History(r, Ordinary).ToJson();
        Assert.Equal(saved, ReadHistory(saved).ToJson());
    });

    [Fact]
    public void HistorySavesWhateverTheReadings() => ForSeeds(Many, r =>
    {
        HistoryStore h = History(r, Any);
        Assert.All(h.Days.Values.Concat(h.Minutes.Values).Concat(h.Hours.Values).SelectMany(row => row),
            x => Assert.InRange(x, 0, double.MaxValue));
        HistoryStore back = ReadHistory(h.ToJson());
        Assert.Equal(h.Days.Keys.Order(StringComparer.Ordinal), back.Days.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(h.Minutes.Keys, back.Minutes.Keys);
    });

    [Fact]
    public void HistoryFromDamagedFilesIsRefusedOrStillSaves() => ForSeeds(Many, r =>
    {
        HistoryStore h = History(r, Ordinary);
        string before = h.ToJson();
        try { h.Import(Damage(r, before)); }
        // Import names no kind of error: Load takes them all
        catch (Exception)
        {
            Assert.Equal(before, h.ToJson());
            return;
        }
        ReadHistory(h.ToJson());
    });

    [Fact]
    public void ACorrectionIsReadBackAsMade() => ForSeeds(Many, r =>
    {
        UsageCorrection c = Correction(r);
        Assert.Equal(c, UsageCorrection.FromJson(c.ToJson()));
    });

    [Fact]
    public void CorrectionsFromDamagedTextAreNeverAnError() => ForSeeds(Many, r =>
    {
        if (UsageCorrection.FromJson(Damage(r, Correction(r).ToJson())) is { } c)
        {
            // on a month's last day the reset day may be a later one
            int day = c.PeriodStart.Day;
            Assert.Contains(Enumerable.Range(day, 32 - day), d => Allowance.Period(c.SetAt, d).Start == c.PeriodStart);
            Assert.True(double.IsFinite(c.Apply(0)));
        }
    });

    [Fact]
    public void TodayIsAlwaysInsideItsAllowancePeriod() => ForSeeds(Many, r =>
    {
        DateTime now = When(r);
        (DateTime start, DateTime end) = Allowance.Period(now, r.Next(-2, 34));
        Assert.True(start <= now && now < end, $"{now:o} is not in {start:o} to {end:o}");
    });

    [Fact]
    public void TheMonthChartStaysInsideItsFrame() => ForSeeds(Many, r =>
    {
        DateTime now = When(r);
        double limitGB = r.Next(3) == 0 ? Any(r) : Ordinary(r);
        MonthChart m = MonthChart.Build(Days(r, now), r.Next(2) == 0, now, limitGB, r.Next(-2, 34));
        Assert.Equal(12, m.Bars.Count);
        Assert.All(m.Bars, b => Assert.InRange(m.Fraction(b), 0, 1));
        if (m.LimitFraction is double line) { Assert.InRange(line, 0, 1); }
        Assert.All(m.Bars.Select(b => b.Tip).Append(m.Summary).Append(m.ScaleText), words =>
        {
            Assert.DoesNotContain("NaN", words, StringComparison.Ordinal);
            Assert.DoesNotContain("∞", words, StringComparison.Ordinal);
        });
    });

    [Fact]
    public void SettingsFromDamagedFilesAreNeverAnErrorAndReadBackAsSaved() => ForSeeds(WithDisk, r =>
    {
        string path = Path.Join(_folder, "settings.json");
        File.WriteAllText(path, Damage(r, "{\"On\":false,\"Count\":12,\"Limit\":2.25,\"Name\":\"abc\"}"));
        SettingsStore s = Settings(path);
        s.Load();
        if (s.Unreadable.Length > 0) { return; }
        File.WriteAllText(path, s.ToJson());
        SettingsStore back = Settings(path);
        back.Load();
        Assert.Equal("", back.Unreadable);
        Assert.Equal(s.ToJson(), back.ToJson());
    });

    /// <summary>Runs the test for each seed from 0; the first that fails is named with what went wrong.</summary>
    private static void ForSeeds(int count, Action<Random> test)
    {
        for (int seed = 0; seed < count; seed++)
        {
            try { test(new Random(seed)); }
            catch (Exception ex) { throw new Xunit.Sdk.XunitException($"Seed {seed}: {ex.GetType().Name}: {ex.Message}", ex); }
        }
    }

    private static void SavesAndReadsBack(NetworkUsage u)
    {
        string saved = u.ToJson();
        var back = new NetworkUsage();
        back.Import(saved);
        Assert.Equal(saved, back.ToJson());
    }

    private static HistoryStore ReadHistory(string text)
    {
        var h = new HistoryStore("not-written.json");
        h.Import(text);
        return h;
    }

    private static SettingsStore Settings(string path) =>
        new(path, [new("On", true), new("Count", 3), new("Limit", 1.5), new("Name", "x")]);

    /// <summary>A figure a PC could produce: 0, or up to about a terabyte.</summary>
    private static double Ordinary(Random r) => r.Next(8) == 0 ? 0 : r.NextDouble() * Math.Pow(10, r.Next(0, 13));

    /// <summary>A figure from a counter gone wrong, half the time. No finite one is past what a PC could count:
    /// those only give false alarms.</summary>
    private static double Any(Random r) => r.Next(14) switch
    {
        0 => double.NaN,
        1 => double.PositiveInfinity,
        2 => double.NegativeInfinity,
        3 => -1,
        4 => -0.2,
        5 => 1e15,
        6 => 0.4999999,
        _ => Ordinary(r),
    };

    /// <summary>A local time in 2024 to 2026: a leap year, every month's end,
    /// and the clock changes where the PC's time zone has them.</summary>
    private static DateTime When(Random r) =>
        new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Local).AddTicks(r.NextInt64(1096 * TimeSpan.TicksPerDay));

    private static string Name(Random r)
    {
        string[] pieces = ["", " ", "Home", "home", "HOME ", "Kafé", "\"q\"", "a\\b", "\n", "\0", "日本", "😀", "\ud83d", "İ", "ı",
            "ß", "{", "}", "\u202e", "null"];
        return string.Concat(Enumerable.Range(0, r.Next(1, 4)).Select(_ => pieces[r.Next(pieces.Length)]));
    }

    private static NetworkUsage Usage(Random r, Func<Random, double> figure)
    {
        var u = new NetworkUsage();
        for (int i = r.Next(1, 12); i > 0; i--)
        {
            string? gateway = r.Next(3) == 0 ? null : "aa:bb:cc:dd:ee:0" + r.Next(3).ToString(Inv);
            u.Add(new NetworkIdentity(Name(r), gateway), figure(r), figure(r), figure(r), figure(r), When(r));
        }
        return u;
    }

    private static HistoryStore History(Random r, Func<Random, double> figure)
    {
        var h = new HistoryStore("not-written.json");
        for (int i = r.Next(1, 12); i > 0; i--)
        {
            if (r.Next(2) == 0) { h.Add(figure(r), figure(r), figure(r), figure(r), r.Next(-1, 50), r.Next(-1, 50), When(r), figure(r)); }
            else { h.AddProbe(When(r).ToUniversalTime().Ticks, r.Next(6) == 0 ? -1 : figure(r)); }
        }
        return h;
    }

    private static Dictionary<string, double[]> Days(Random r, DateTime near)
    {
        var days = new Dictionary<string, double[]>();
        for (int i = r.Next(0, 30); i > 0; i--)
        {
            days[near.AddDays(-r.Next(-3, 400)).ToString("yyyy-MM-dd", Inv)] = Enumerable.Range(0, r.Next(3, 11))
                .Select(_ => Ordinary(r))
                .ToArray();
        }
        return days;
    }

    private static UsageCorrection Correction(Random r)
    {
        DateTime now = When(r);
        return UsageCorrection.Create(Days(r, now), Ordinary(r) / 1e9, r.Next(-2, 34), r.Next(2) == 0, now,
            r.Next(3) == 0 ? null : new NetworkIdentity(Name(r), null).Key);
    }

    /// <summary>
    /// The text damaged in one to three places: often a whole value swapped for another, so the file still parses and its
    /// values are what is wrong; else a piece cut out or put in, or everything after a point lost.
    /// </summary>
    private static string Damage(Random r, string text)
    {
        string[] pieces =
        [
            "-", "-0", "0", "1.5", "1e308", "1e999", "99999999999999999999", "null", "true", "\"\"", "[", "]", "{",
            "}", "[]", "{}", ",", ":", "\0",
            "\\ude00", "\"\\ude00\"", "\"2024-02-31\"", "\"9999-12-01\"", "\"0001-01-01\"", "2024-02-31", "9999-12-31",
        ];
        var sb = new StringBuilder(text);
        for (int i = r.Next(1, 4); i > 0 && sb.Length > 0; i--)
        {
            int at = r.Next(sb.Length);
            string piece = pieces[r.Next(pieces.Length)];
            switch (r.Next(8))
            {
                case 0:
                    sb.Remove(at, Math.Min(r.Next(1, 9), sb.Length - at));
                    break;
                case 1:
                    sb.Insert(at, piece);
                    break;
                case 2:
                    sb.Length = at;
                    break;
                default:
                    const string between = ",:[]{}";
                    int from = at, to = at;
                    while (from > 0 && !between.Contains(sb[from - 1])) { from--; }
                    while (to < sb.Length && !between.Contains(sb[to])) { to++; }
                    sb.Remove(from, to - from).Insert(from, piece);
                    break;
            }
        }
        return sb.ToString();
    }
}
