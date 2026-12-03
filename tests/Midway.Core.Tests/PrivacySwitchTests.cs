// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;
using Midway.Core;

namespace Midway.Core.Tests;

/// <summary>
/// The one privacy switch (issue #163): "Keep history and logs". With it off a run writes no history, outage or log file; the delete
/// offer lists and removes only Midway's own files; the widget (Midway.ps1) and the library name the same files. Every test works in a
/// folder of its own under the temp folder, never in %APPDATA%.
/// </summary>
public sealed class PrivacySwitchTests : IDisposable
{
    private static readonly string[] Own =
    [
        "history.json", "history.json.bak", "history.json.damaged-20261203-101500", "history.json.4242.tmp",
        "outages.json", "outages.json.tmp", "outages.json.damaged-20261203-101500", "errors.log", "errors.log.old",
    ];

    private static readonly string[] NotOwn =
    [
        "settings.json", "settings.json.tmp", "notes.txt", "history.jsonx", "my-history.json", "errors.log.bak", "history.json.keep", "outages.json.old", "errors.txt",
    ];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "midway-core-privacy-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
            {
                foreach (string f in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories)) { File.SetAttributes(f, FileAttributes.Normal); }
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch (IOException) { }
    }

    private string Settings => PrivacySwitch.SettingsPath(_dir);

    private void WriteSettings(string json)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Settings, json);
    }

    private void Fill(IEnumerable<string> names)
    {
        Directory.CreateDirectory(_dir);
        foreach (string n in names) { File.WriteAllText(Path.Combine(_dir, n), "x"); }
    }

    [Fact]
    public void HistoryAndLogsAreKeptUnlessTheFileSaysOtherwise()
    {
        Assert.True(PrivacySwitch.Default);
        Assert.True(PrivacySwitch.IsKeeping(Settings));                       // no file
        WriteSettings("");
        Assert.True(PrivacySwitch.IsKeeping(Settings));                       // nothing in it
        WriteSettings("{ not json");
        Assert.True(PrivacySwitch.IsKeeping(Settings));                       // cannot be read: says nothing
        WriteSettings("{ \"Unit\": \"Mbps\", \"ShowTor\": false }");
        Assert.True(PrivacySwitch.IsKeeping(Settings));                       // an unrelated setting that is false
        WriteSettings("{ \"KeepHistoryAndLogs\": null }");
        Assert.True(PrivacySwitch.IsKeeping(Settings));
        WriteSettings("{ \"KeepHistoryAndLogs\": true }");
        Assert.True(PrivacySwitch.IsKeeping(Settings));
        WriteSettings("{ \"KeepHistoryAndLogs\": false }");
        Assert.False(PrivacySwitch.IsKeeping(Settings));
        WriteSettings("{ \"keephistoryandlogs\": \"false\" }");
        Assert.False(PrivacySwitch.IsKeeping(Settings));                      // a key is matched without regard to case; "false" reads as false, as the widget reads it
        WriteSettings("{ \"KeepHistoryAndLogs\": \"maybe\" }");
        Assert.True(PrivacySwitch.IsKeeping(Settings));                       // not a yes or no: the default
        Assert.True(PrivacySwitch.IsKeeping(""));
        Assert.True(PrivacySwitch.IsKeeping("settings.json"));                // never a file in the current folder
    }

    [Fact]
    public void TheListHasMidwaysOwnFilesAndNothingElse()
    {
        Fill(Own);
        Fill(NotOwn);
        Directory.CreateDirectory(Path.Combine(_dir, "errors.log.old.d"));
        Directory.CreateDirectory(Path.Combine(_dir, "history.json.bak.d"));
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        File.WriteAllText(Path.Combine(_dir, "sub", "history.json"), "x");   // a folder under the app folder is not looked into
        Assert.Equal(Own.Order(StringComparer.Ordinal), PrivacySwitch.KeptFiles(_dir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(Own.Length, PrivacySwitch.KeptFiles(_dir).Count);
        Assert.Empty(PrivacySwitch.KeptFiles(Path.Combine(_dir, "no-such-folder")));
        Assert.Empty(PrivacySwitch.KeptFiles(""));
        Assert.Empty(PrivacySwitch.KeptFiles("Midway"));                      // not a full path
    }

    [Fact]
    public void DeletingTakesOnlyMidwaysOwnFilesAndLeavesTheRest()
    {
        Fill(Own);
        Fill(NotOwn);
        Directory.CreateDirectory(Path.Combine(_dir, "errors.log.old.d"));
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        File.WriteAllText(Path.Combine(_dir, "sub", "history.json"), "x");
        File.SetAttributes(Path.Combine(_dir, "errors.log"), FileAttributes.ReadOnly);   // made writable first
        PrivacyCleanup done = PrivacySwitch.DeleteKept(_dir);
        Assert.Equal(new PrivacyCleanup(Own.Length, 0), done);
        string[] left = Directory.EnumerateFileSystemEntries(_dir).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;
        Assert.Equal(NotOwn.Concat(["errors.log.old.d", "sub"]).Order(StringComparer.Ordinal), left);
        Assert.True(File.Exists(Path.Combine(_dir, "sub", "history.json")));
        Assert.Equal(new PrivacyCleanup(0, 0), PrivacySwitch.DeleteKept(_dir));        // nothing left to take
        Assert.Equal(new PrivacyCleanup(0, 0), PrivacySwitch.DeleteKept(Path.Combine(_dir, "none")));
    }

    [Fact]
    public void AFileInUseIsCountedAsLeftAndTheOthersAreStillRemoved()
    {
        Fill(["history.json", "errors.log"]);
        using FileStream held = new(Path.Combine(_dir, "errors.log"), FileMode.Open, FileAccess.Read, FileShare.None);
        PrivacyCleanup done = PrivacySwitch.DeleteKept(_dir);
        Assert.Equal(new PrivacyCleanup(1, 1), done);
        Assert.False(File.Exists(Path.Combine(_dir, "history.json")));
    }

    [Fact]
    public void WithTheSwitchOffTheErrorLogWritesNothingButKeepsTheLastError()
    {
        bool keep = false;
        ErrorLog log = new(_dir, () => new DateTime(2026, 12, 3, 10, 0, 0), () => keep);
        log.Write("licence", new InvalidOperationException("no file name"));
        log.Write("other place", "a plain message");
        Assert.False(Directory.Exists(_dir));                                 // not even the folder
        Assert.Equal("10:00:00 other place: a plain message", log.LastError, ignoreCase: false);
        keep = true;
        log.Write("licence", "now kept");                                     // asked each time: the earlier line did not use up the minute
        Assert.Equal(["2026-12-03 10:00:00 licence: now kept"], File.ReadAllLines(log.FilePath));
        keep = false;
        log.Write("third place", "off again");
        Assert.Single(File.ReadAllLines(log.FilePath));
    }

    [Fact]
    public void WithTheSwitchOffTheHistoryIsKeptInMemoryAndNeverWritten()
    {
        bool keep = false;
        string path = Path.Combine(_dir, "history.json");
        HistoryStore h = new(path, () => new DateTime(2026, 12, 3, 10, 0, 0)) { Keep = () => keep };
        h.Add(1000, 200, 50, 40, 3, 7, new DateTime(2026, 12, 3, 10, 0, 0));
        h.Save();
        h.Save(background: true);
        h.CompleteSave(5000);
        Assert.False(Directory.Exists(_dir));
        Assert.False(h.SaveRunning);
        Assert.Equal(1000, h.Last24Hours(0, new DateTime(2026, 12, 3, 10, 0, 0))[1439]);   // still counted
        keep = true;
        h.Save();
        Assert.True(File.Exists(path));
        Assert.Empty(Directory.EnumerateFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void WithTheSwitchOffWhatWasKeptIsStillReadAndNoCopyIsMadeOfABrokenFile()
    {
        string path = Path.Combine(_dir, "history.json");
        HistoryStore first = new(path, () => new DateTime(2026, 12, 3, 10, 0, 0));
        first.Add(1000, 200, 50, 40, 3, 7, new DateTime(2026, 12, 3, 10, 0, 0));
        first.Save();
        HistoryStore off = new(path, () => new DateTime(2026, 12, 3, 10, 0, 0)) { Keep = () => false };
        off.Load();
        Assert.Single(off.Minutes);                                           // what the person chose to keep is still shown
        File.WriteAllText(path, "{\"v\":1,\"days\":{\"broken");
        File.Delete(path + ".bak");
        HistoryStore damaged = new(path, () => new DateTime(2026, 12, 3, 10, 0, 0)) { Keep = () => false };
        damaged.Load();
        Assert.Empty(Directory.EnumerateFiles(_dir, "history.json.damaged-*"));
    }

    [Fact]
    public void AnEntireRunWithTheSwitchOffLeavesTheFolderAsItFound()
    {
        // the "done when" of #163: a run writes no history or log file. Settings say off; the error log and the history follow the file.
        WriteSettings("{ \"KeepHistoryAndLogs\": false }");
        Func<bool> keep = () => PrivacySwitch.IsKeeping(Settings);
        ErrorLog log = new(_dir, keep: keep);
        HistoryStore h = new(Path.Combine(_dir, "history.json")) { Keep = keep };
        h.Add(1, 2, 3, 4, 1, 1);
        h.Save();
        h.Save(background: true);
        h.CompleteSave(5000);
        log.Write("a place", "a failure");
        Assert.Equal(["settings.json"], Directory.EnumerateFileSystemEntries(_dir).Select(Path.GetFileName));
        WriteSettings("{ \"KeepHistoryAndLogs\": true }");                    // turned on in another app: seen at the next write
        log.Write("a place", "a failure");
        h.Save();
        Assert.Equal(["errors.log", "history.json", "settings.json"], Directory.EnumerateFileSystemEntries(_dir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheWidgetAndTheLibraryNameTheSameFiles()
    {
        string ps = File.ReadAllText(Path.Combine(RepoRoot.Path, "Midway.ps1"));
        string cs = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "Midway.Core", "PrivacySwitch.cs"));
        string psPattern = Regex.Match(ps, @"\$script:KeptFilesPattern = '([^']+)'").Groups[1].Value;
        string csPattern = Regex.Match(cs, "@\"(\\^\\(history[^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(psPattern);
        Assert.Equal(csPattern, psPattern);
        Regex re = new(psPattern, RegexOptions.IgnoreCase);                   // PowerShell's -match ignores case
        Assert.All(Own, n => Assert.Matches(re, n));
        Assert.All(NotOwn, n => Assert.DoesNotMatch(re, n));
        Assert.Contains("KeepHistoryAndLogs = $true", ps);
        Assert.Equal("KeepHistoryAndLogs", PrivacySwitch.SettingName);
    }

    [Fact]
    public void TheExeAndTheReadmeSayWhatTheCodeDoes()
    {
        string app = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "Midway.App", "App.xaml.cs"));
        Assert.Contains("PrivacySwitch.IsKeeping", app);                      // the .exe's errors.log follows the switch
        string readme = File.ReadAllText(Path.Combine(RepoRoot.Path, "README.txt"));
        Assert.Contains("Settings > Privacy", readme);
        Assert.Contains("Keep history and logs", readme);
        Assert.Contains("KeepHistoryAndLogs", readme);
        Assert.Contains("tor's own logs", readme);
        string pj = File.ReadAllText(Path.Combine(RepoRoot.Path, "src", "PuddleJumper.App", "README.md"));
        Assert.Contains("support.log", pj);
        Assert.Contains("snowflake.log", pj);
        Assert.Contains("Keep logs to help fix problems", pj);                // said plainly: Puddle Jumper has its own switch (#202)
        Assert.DoesNotContain("There is no switch here yet", pj);             // and no longer says it has none
    }
}
