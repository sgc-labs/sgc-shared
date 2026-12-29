// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// The settings file: keys only the file has, a file that cannot be read, values of the right type, the save through a temporary file and
/// a save that fails. The defaults here are a sample: each app declares its own.
/// </summary>
public sealed class SettingsStoreTests : IDisposable
{
    private static readonly string[] FileOnly = ["MetricsPort", "ListenPort", "ServiceName", "LogPath"];

    private readonly string _dir = Path.Join(Path.GetTempPath(), "chappaai-core-settings-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly List<string> _logged = [];

    public SettingsStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _path = Path.Join(_dir, "settings.json");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    // a sample app's settings: text, a switch, a fraction and whole numbers
    private static KeyValuePair<string, object>[] Sample() =>
    [
        new("Unit", "Mbps"),
        new("ShowPanel", true),
        new("Opacity", 0.96),
        new("MetricsPort", 9035),
        new("ListenPort", 9002),
        new("ServiceName", "sample"),
    ];

    private SettingsStore NewStore(string? path = null) =>
        new(path ?? _path, Sample(), FileOnly, (where, ex) => _logged.Add(where + ": " + ex.Message));

    [Fact]
    public void EditsToFileOnlyKeysOnDiskWinAndOtherKeysStayAsInMemory()
    {
        File.WriteAllText(_path, "{\"MetricsPort\": 9036, \"Unit\": \"KB/s\"}", new UTF8Encoding(true));
        SettingsStore s = NewStore();
        s["MetricsPort"] = 1;
        s.SyncFileOnlyKeys();
        Assert.Equal(9036, s["MetricsPort"]);
        Assert.Equal("Mbps", s["Unit"]);
    }

    [Fact]
    public void AnUnparseableFileIsLeftUntouchedBySaveAndPlainWordsSayWhatIsWrong()
    {
        // a hand edit with a single backslash is invalid JSON: report it, never overwrite it
        const string broken = "{\"Adapter\": \"Ethernet\\2\"}";
        File.WriteAllText(_path, broken);
        SettingsStore s = NewStore();
        Assert.False(s.Save());
        Assert.Equal(broken, File.ReadAllText(_path));
        Assert.Equal("Your settings file cannot be read, so changes are not being saved.", s.Unreadable);
        Assert.False(File.Exists(_path + ".tmp"));
        Assert.False(s.Save());
        // Windows' own words go to the log, once and not at every save
        Assert.StartsWith("reading settings: ", Assert.Single(_logged), StringComparison.Ordinal);

        // once the file parses again, saving goes on as before
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\"}");
        Assert.True(s.Save());
        Assert.Equal("", s.Unreadable);
    }

    [Fact]
    public void LoadOfAnUnparseableFileKeepsTheDefaultsAndSaysSo()
    {
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\", ");
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal("Mbps", s["Unit"]);
        Assert.Equal("Your saved settings could not be read, so the standard ones are in use. Changes are not being saved.", s.Unreadable);
        Assert.StartsWith("reading settings: ", Assert.Single(_logged), StringComparison.Ordinal);
    }

    [Fact]
    public void ALaterLoadThatFailsDoesNotSayTheStandardSettingsAreInUse()
    {
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\"}");
        SettingsStore s = NewStore();
        s.Load();
        File.WriteAllText(_path, "{");
        s.Load();
        Assert.Equal((SettingsStore.NotBeingSaved, "KB/s"), (s.Unreadable, s["Unit"]));
    }

    [Fact]
    public void FixUsesTheFilesSettingsWhenItCanBeReadAgainAndMovesNothing()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        const string repaired = "{\"Unit\": \"KB/s\"}";
        File.WriteAllText(_path, repaired);
        Assert.Equal("Your settings are back.", s.Fix());
        Assert.Equal(("", "KB/s"), (s.Unreadable, s["Unit"]));
        Assert.Equal(repaired, File.ReadAllText(_path));
        Assert.Equal([_path], Directory.GetFiles(_dir));
        Assert.True(s.Save());
    }

    [Fact]
    public void FixSavesTheStandardSettingsAndKeepsTheOldFileWhenNoneCouldBeRead()
    {
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\", ");
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal("Standard settings saved. Your old file is kept as settings-unreadable.json.", s.Fix());
        Assert.Equal("", s.Unreadable);
        Assert.Equal("{\"Unit\": \"KB/s\", ", File.ReadAllText(Path.Join(_dir, "settings-unreadable.json")));
        SettingsStore again = NewStore();
        again.Load();
        Assert.Equal(("", "Mbps"), (again.Unreadable, again["Unit"]));
        s["Unit"] = "KB/s";
        Assert.True(s.Save());   // changes are saved from here on
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void FixSavesThePersonsSettingsWhenTheyAreStillInUse()
    {
        SettingsStore s = NewStore();
        s["Unit"] = "KB/s";
        Assert.True(s.Save());
        File.WriteAllText(_path, "{");
        s["Opacity"] = 0.5;
        Assert.False(s.Save());
        Assert.Equal("Your settings are saved. The old file is kept as settings-unreadable.json.", s.Fix());
        SettingsStore again = NewStore();
        again.Load();
        Assert.Equal(("KB/s", 0.5), (again["Unit"], again["Opacity"]));
    }

    [Fact]
    public void FixKeepsThreeOldFilesAndSaysWhenOneTakesThePlaceOfTheOldest()
    {
        SettingsStore s = NewStore();
        List<string> said = [];
        for (int i = 1; i <= 5; i++)
        {
            Assert.True(s.Save());
            File.WriteAllText(_path, "{ " + i);
            File.SetLastWriteTimeUtc(_path, new DateTime(2026, 12, i, 0, 0, 0, DateTimeKind.Utc));
            Assert.False(s.Save());
            said.Add(s.Fix());
        }
        const string saved = "Your settings are saved. The old file is kept as ";
        Assert.Equal(
        [
            saved + "settings-unreadable.json.", saved + "settings-unreadable-2.json.", saved + "settings-unreadable-3.json.",
            saved + "settings-unreadable.json, in place of the oldest copy.",
            saved + "settings-unreadable-2.json, in place of the oldest copy.",
        ], said);
        Assert.Equal(["{ 5", "{ 3", "{ 4"],
            "-2,-3,".Split(',').Select(n => File.ReadAllText(Path.Join(_dir, "settings-unreadable" + n + ".json"))));
        Assert.Equal(4, Directory.GetFiles(_dir).Length);   // the settings and the three
    }

    [Fact]
    public void FixThatCannotPutTheNewFileInKeepsEveryOldFile()
    {
        SettingsStore s = NewStore();
        for (int i = 1; i <= 4; i++)
        {
            Assert.True(s.Save());
            File.WriteAllText(_path, "{ " + i);
            File.SetLastWriteTimeUtc(_path, new DateTime(2026, 12, i, 0, 0, 0, DateTimeKind.Utc));
            Assert.False(s.Save());
            if (i < 4) { s.Fix(); }
        }
        // the new file can be written but not moved, and by then the fourth has been put aside
        using (new FileStream(_path + ".tmp", FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.Equal(SettingsStore.NotBeingSaved, s.Fix());
        }
        Assert.Equal("{ 4", File.ReadAllText(_path));
        Assert.Equal(["{ 1", "{ 2", "{ 3"],
            ",-2,-3".Split(',').Select(n => File.ReadAllText(Path.Join(_dir, "settings-unreadable" + n + ".json"))));
        Assert.EndsWith("settings-unreadable.json, in place of the oldest copy.", s.Fix(), StringComparison.Ordinal);
        Assert.Equal(4, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void FixDoesNotCallSettingsChangedSinceTheStandardOnes()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        s["Unit"] = "KB/s";
        Assert.False(s.Save());
        Assert.Equal("Your settings are saved. Your old file is kept as settings-unreadable.json.", s.Fix());
        SettingsStore again = NewStore();
        again.Load();
        Assert.Equal("KB/s", again["Unit"]);
    }

    [Fact]
    public void AFileThatWasAwayAtTheFirstLoadIsNotOverwrittenWhenItComesBack()
    {
        SettingsStore s = NewStore();
        s.Load();   // no file: a first run, as far as can be told
        const string back = "{\"Unit\": \"KB/s\"}";
        File.WriteAllText(_path, back);
        s["Opacity"] = 0.5;
        Assert.False(s.Save());
        Assert.Equal((back, SettingsStore.StandardInUse), (File.ReadAllText(_path), s.Unreadable));
        Assert.Equal("Your settings are back.", s.Fix());   // the file's, and what was changed since
        Assert.Equal(("KB/s", 0.5), (s["Unit"], s["Opacity"]));
        Assert.True(s.Save());
    }

    [Fact]
    public void FixKeepsAndSavesWhatWasChangedWhileTheFileCouldNotBeRead()
    {
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\", \"Opacity\": 0.4, \"MetricsPort\": 9036}");
        SettingsStore s = NewStore();
        s.Load();
        s["Unit"] = "MB/s";
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None)) { Assert.False(s.Save()); }
        Assert.Equal(SettingsStore.NotBeingSaved, s.Unreadable);
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\", \"Opacity\": 0.6, \"MetricsPort\": 9037}");   // and changed by hand meanwhile
        Assert.Equal("Your settings are back.", s.Fix());
        SettingsStore again = NewStore();
        again.Load();
        Assert.Equal(("MB/s", 0.6, 9037), (again["Unit"], again["Opacity"], again["MetricsPort"]));
        Assert.Equal(("MB/s", 0.6, 9037), (s["Unit"], s["Opacity"], s["MetricsPort"]));
        Assert.Equal([_path], Directory.GetFiles(_dir));
    }

    [Fact]
    public void ChangesThatCannotBeSavedByFixAreKeptAndTheSentenceStays()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        s["Unit"] = "KB/s";
        const string repaired = "{\"Opacity\": 0.4}";
        File.WriteAllText(_path, repaired);
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(SettingsStore.StandardInUse, s.Fix());
        }
        Assert.Equal((repaired, "KB/s", 0.96), (File.ReadAllText(_path), s["Unit"], s["Opacity"]));
        // changed by hand once more: what the Fix that failed had read does not count as the person's change
        File.WriteAllText(_path, "{\"Opacity\": 0.6}");
        Assert.Equal("Your settings are back.", s.Fix());
        Assert.Equal(("KB/s", 0.6), (s["Unit"], s["Opacity"]));
    }

    [Fact]
    public void FixSavesChangesToAReadOnlyFileItCanRead()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        s["Unit"] = "KB/s";
        File.WriteAllText(_path, "{\"Opacity\": 0.4}");
        File.SetAttributes(_path, FileAttributes.ReadOnly);
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(SettingsStore.StandardInUse, s.Fix());
        }
        Assert.True(File.GetAttributes(_path).HasFlag(FileAttributes.ReadOnly));   // as it was
        Assert.Equal("Your settings are back.", s.Fix());
        SettingsStore again = NewStore();
        again.Load();
        Assert.Equal(("KB/s", 0.4), (again["Unit"], again["Opacity"]));
        Assert.True(s.Save());
    }

    [Fact]
    public void AFileThatWasEmptyAtTheFirstLoadIsNotOverwrittenOnceItHoldsSomething()
    {
        File.WriteAllText(_path, "");   // caught while something else writes it
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal(SettingsStore.StandardInUse, s.Unreadable);
        const string back = "{\"Unit\": \"KB/s\"}";
        File.WriteAllText(_path, back);
        Assert.False(s.Save());
        Assert.Equal((back, SettingsStore.StandardInUse), (File.ReadAllText(_path), s.Unreadable));
        Assert.Equal("Your settings are back.", s.Fix());
        Assert.Equal("KB/s", s["Unit"]);
    }

    [Fact]
    public void ACopyThePersonMadeBesideTheFileIsLeftAlone()
    {
        string copy = _path + ".old";
        File.WriteAllText(copy, "mine");
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        s["Unit"] = "KB/s";
        File.WriteAllText(_path, "{\"Opacity\": 0.4}");
        Assert.Equal("Your settings are back.", s.Fix());   // saves the change made in the app
        File.WriteAllText(_path, "");
        s = NewStore();
        s.Load();
        Assert.Equal("Standard settings saved.", s.Fix());
        Assert.Equal("mine", File.ReadAllText(copy));
        Assert.Equal([_path, copy], Directory.GetFiles(_dir).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AnEmptyReadOnlyFileIsWrittenByFix()
    {
        File.WriteAllText(_path, "");
        File.SetAttributes(_path, FileAttributes.ReadOnly);
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal("Standard settings saved.", s.Fix());
        Assert.True(s.Save());
        Assert.Equal([_path], Directory.GetFiles(_dir));   // and nothing is left beside it

        File.WriteAllText(_path, "{");
        s = NewStore();
        s.Load();
        File.WriteAllText(_path, "");
        File.SetAttributes(_path, FileAttributes.ReadOnly);
        Assert.Equal("Standard settings saved.", s.Fix());
        Assert.True(s.Save());
    }

    [Fact]
    public void AnOldFileLeftHalfWayByAStopDoesNotBlockFix()
    {
        string[] old = ["settings-unreadable.json", "settings-unreadable-2.json", "settings-unreadable-3.json"];
        foreach (string name in old) { File.WriteAllText(Path.Join(_dir, name), "{"); }
        File.SetLastWriteTimeUtc(Path.Join(_dir, old[0]), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        string left = Path.Join(_dir, old[0] + ".tmp");
        File.WriteAllText(left, "{");
        File.SetAttributes(left, FileAttributes.ReadOnly);
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        Assert.Contains("is kept as settings-unreadable.json, in place of the oldest copy", s.Fix(), StringComparison.Ordinal);
        Assert.False(File.Exists(left));
    }

    [Fact]
    public void AReadOnlyOldFileIsReplacedInItsTurnAndTheOldestIsTheOnePutAsideFirst()
    {
        foreach (string content in new[] { "{1", "{2", "{3", "{4" })
        {
            File.WriteAllText(_path, content);
            // each file older than the one put aside before it
            File.SetLastWriteTimeUtc(_path, new DateTime(2030 - content[1], 1, 1, 0, 0, 0, DateTimeKind.Utc));
            File.SetAttributes(_path, FileAttributes.ReadOnly);
            SettingsStore s = NewStore();
            s.Load();
            Assert.Contains("is kept as", s.Fix(), StringComparison.Ordinal);
            // as a person may
            foreach (string kept in Directory.GetFiles(_dir, "settings-unreadable*.json"))
            {
                File.SetAttributes(kept, FileAttributes.ReadOnly);
            }
            Thread.Sleep(20);   // the times on the kept files are to be apart
        }
        string[] left = Directory.GetFiles(_dir, "settings-unreadable*");
        foreach (string kept in left) { File.SetAttributes(kept, FileAttributes.Normal); }   // so that the folder can be deleted
        Assert.Equal(["{2", "{3", "{4"], left.Select(File.ReadAllText).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AFileThatHoldsAListIsNotOverwritten()
    {
        File.WriteAllText(_path, "[1]");
        SettingsStore s = NewStore();
        s.Load();
        Assert.False(s.Save());
        Assert.Equal(("[1]", SettingsStore.StandardInUse), (File.ReadAllText(_path), s.Unreadable));
    }

    [Fact]
    public void FixThatCannotMoveTheFileWritesNothingAndTheSentenceStays()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        // held by another program
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(SettingsStore.StandardInUse, s.Fix());
        }
        Assert.Equal(SettingsStore.StandardInUse, s.Unreadable);
        Assert.Equal("{", File.ReadAllText(_path));
        Assert.False(File.Exists(Path.Join(_dir, "settings-unreadable.json")));
        Assert.StartsWith("saving settings: ", _logged[^1], StringComparison.Ordinal);
        Assert.StartsWith("Standard settings saved.", s.Fix(), StringComparison.Ordinal);   // pressed again once it is free
    }

    [Fact]
    public void FixDoesNotSayTheSettingsAreBackWhenTheFileHoldsNone()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        File.WriteAllText(_path, "{\"SomethingElse\": 1}");
        Assert.Equal("Standard settings saved. Your old file is kept as settings-unreadable.json.", s.Fix());

        File.WriteAllText(_path, "{");
        Assert.False(s.Save());
        File.Delete(_path);
        Assert.Equal("Your settings are saved.", s.Fix());   // nothing to keep
        Assert.True(File.Exists(_path));
    }

    [Fact]
    public void FixDoesNothingWhenNothingIsWrong()
    {
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal("", s.Fix());
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void AFileRepairedAfterAFailedLoadIsNotOverwrittenUntilItIsLoaded()
    {
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\", ");
        SettingsStore s = NewStore();
        s.Load();
        const string repaired = "{\"Unit\": \"KB/s\", \"Opacity\": 0.75}";
        File.WriteAllText(_path, repaired);
        s["Opacity"] = 0.5;

        // the defaults held now must not replace what the person has put right
        Assert.False(s.Save());
        Assert.False(s.Save());
        Assert.Equal(repaired, File.ReadAllText(_path));
        Assert.Equal(SettingsStore.StandardInUse, s.Unreadable);

        s.Load();
        Assert.Equal(("", "KB/s", 0.75), (s.Unreadable, s["Unit"], s["Opacity"]));
        s["Opacity"] = 0.5;
        Assert.True(s.Save());
        SettingsStore again = NewStore();
        again.Load();
        Assert.Equal(("KB/s", 0.5), (again["Unit"], again["Opacity"]));
    }

    [Fact]
    public void AFileThatIsAwayDuringASaveThatFailsIsStillNotOverwritten()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        string problem = s.Unreadable;
        File.Delete(_path);
        Directory.CreateDirectory(_path + ".tmp");   // so the write fails
        Assert.False(s.Save());
        Directory.Delete(_path + ".tmp");
        const string repaired = "{\"Unit\": \"KB/s\"}";
        File.WriteAllText(_path, repaired);
        Assert.False(s.Save());
        Assert.Equal((repaired, problem), (File.ReadAllText(_path), s.Unreadable));
    }

    [Fact]
    public void AFileThatIsAwayDuringALoadIsStillNotOverwritten()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        File.Delete(_path);
        s.Load();
        Assert.Equal("", s.Unreadable);
        const string repaired = "{\"Unit\": \"KB/s\"}";
        File.WriteAllText(_path, repaired);
        Assert.False(s.Save());
        Assert.Equal(repaired, File.ReadAllText(_path));
        s.Load();
        Assert.True(s.Save());
        Assert.Equal("KB/s", s["Unit"]);
    }

    [Fact]
    public void AFileThatComesBackWhileASaveWritesIsNotOverwritten()
    {
        const string repaired = "{\"Unit\": \"KB/s\"}";
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        File.Delete(_path);
        s["Unit"] = new WritesWhenRead(_path, repaired);   // read after the save has looked for the file
        Assert.False(s.Save());
        Assert.Equal(repaired, File.ReadAllText(_path));
    }

    private sealed class WritesWhenRead(string path, string text) : IFormattable
    {
        public override string ToString()
        {
            File.WriteAllText(path, text);
            return "MB/s";
        }
        public string ToString(string? format, IFormatProvider? provider) => ToString();
    }

    [Fact]
    public void AFileDeletedAfterAFailedLoadIsWrittenAnew()
    {
        File.WriteAllText(_path, "{");
        SettingsStore s = NewStore();
        s.Load();
        File.Delete(_path);
        Assert.True(s.Save());   // nothing there to lose
        Assert.Equal("", s.Unreadable);
        Assert.True(s.Save());
    }

    [Fact]
    public void TypedLoadThenSaveThroughATempFile()
    {
        File.WriteAllText(_path,
            "{\"ShowPanel\": \"false\", \"Opacity\": \"0.85\", \"MetricsPort\": \"abc\", \"ListenPort\": 1e10, "
                + "\"OldCookie\": \"C:\\\\old\\\\cookie\"}",
            new UTF8Encoding(true));
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal(false, s["ShowPanel"]);                 // "false" loads as false, not as a non-empty string
        Assert.Equal(0.85, s["Opacity"]);
        Assert.Equal("abc", s["MetricsPort"]);               // kept as text so validation can report it
        Assert.Equal("", s.Unreadable);
        Assert.Equal("10000000000", s["ListenPort"]);        // out of range (1e10): kept as text, not discarding every setting
        Assert.Null(s["OldCookie"]);

        Assert.True(s.Save());
        Assert.False(File.Exists(_path + ".tmp"));
        using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(_path));
        Assert.Equal(0.85, saved.RootElement.GetProperty("Opacity").GetDouble());
        Assert.False(saved.RootElement.TryGetProperty("OldCookie", out _));   // an old setting is dropped on save
        Assert.Equal(6, saved.RootElement.EnumerateObject().Count());
    }

    [Fact]
    public void AFailedSaveIsLoggedNotSwallowed()
    {
        string blocker = Path.Join(_dir, "a-file");
        File.WriteAllText(blocker, "x");
        SettingsStore s = NewStore(Path.Join(blocker, "settings.json"));   // a folder cannot be made inside a file
        Assert.False(s.Save());
        Assert.Single(_logged);
        Assert.StartsWith("saving settings: ", _logged[0]);
    }

    [Fact]
    public void SaveMakesTheFolderAndWritesWhatWindowsPowerShellWrites()
    {
        string path = Path.Join(_dir, "new-folder", "settings.json");
        var s = new SettingsStore(path,
        [
            new("Left", -1.0), new("Opacity", 0.85), new("Count", 5), new("On", true),
            new("Name", "a<b>&'c\"\\d\t"), new("Big", 1e20), new("Small", 1.5e-7), new("Empty", ""),
        ]);
        Assert.True(s.Save());
        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);        // the byte order mark
        const string expected =
            "{\r\n" +
            "    \"Left\":  -1,\r\n" +
            "    \"Opacity\":  0.85,\r\n" +
            "    \"Count\":  5,\r\n" +
            "    \"On\":  true,\r\n" +
            "    \"Name\":  \"a\\u003cb\\u003e\\u0026\\u0027c\\\"\\\\d\\t\",\r\n" +
            "    \"Big\":  1E+20,\r\n" +
            "    \"Small\":  1.5E-07,\r\n" +
            "    \"Empty\":  \"\"\r\n" +
            "}\r\n";
        Assert.Equal(expected, Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));

        // and it reads back as the same values and types
        var again = new SettingsStore(path,
        [
            new("Left", 0.0), new("Opacity", 0.0), new("Count", 0), new("On", false),
            new("Name", ""), new("Big", 0.0), new("Small", 0.0), new("Empty", "x"),
        ]);
        again.Load();
        Assert.Equal("", again.Unreadable);
        Assert.Equal(-1.0, again["Left"]);
        Assert.Equal(0.85, again["Opacity"]);
        Assert.Equal(5, again["Count"]);
        Assert.Equal(true, again["On"]);
        Assert.Equal("a<b>&'c\"\\d\t", again["Name"]);
        Assert.Equal(1e20, again["Big"]);
        Assert.Equal(1.5e-7, again["Small"]);
        Assert.Equal("", again["Empty"]);
    }

    [Fact]
    public void NoFileLeavesTheDefaultsAndIsNotAnError()
    {
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal("", s.Unreadable);
        Assert.Equal(0.96, s["Opacity"]);
        Assert.True(s.Save());
        Assert.Contains("\"Opacity\":  0.96", File.ReadAllText(_path));
    }

    /// <summary>A power cut can leave the file empty: the person's settings are gone, and are not replaced without a word.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("  \r\n")]
    public void AFileEmptyAtTheFirstLoadIsSaidAndNotSavedOver(string nothing)
    {
        File.WriteAllText(_path, nothing);
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal((SettingsStore.StandardInUse, 9035), (s.Unreadable, s["MetricsPort"]));
        Assert.False(s.Save());
        Assert.Equal(nothing, File.ReadAllText(_path));
        Assert.StartsWith("Standard settings saved.", s.Fix(), StringComparison.Ordinal);
        Assert.Equal("", s.Unreadable);
        Assert.True(s.Save());
    }

    [Fact]
    public void AFileThatEmptiesOnceTheSettingsAreKnownIsWrittenAgain()
    {
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\"}");
        SettingsStore s = NewStore();
        s.Load();
        File.WriteAllText(_path, "");
        s.Load();
        Assert.Equal("", s.Unreadable);
        Assert.True(s.Save());
        Assert.Contains("KB/s", File.ReadAllText(_path), StringComparison.Ordinal);
    }

    [Fact]
    public void NullValuesAndValuesOfTheWrongKindKeepWhatIsHeld()
    {
        File.WriteAllText(_path, "{\"Unit\": null, \"ShowPanel\": \"perhaps\", \"Opacity\": \"wide\", \"MetricsPort\": true}");
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal("Mbps", s["Unit"]);                     // null in the file: not read
        Assert.Equal(true, s["ShowPanel"]);                  // a switch that will not parse keeps its value
        Assert.Equal(0.96, s["Opacity"]);                    // so does a fraction
        Assert.Equal("True", s["MetricsPort"]);              // a whole number is passed on as text for validation
    }

    [Fact]
    public void ValuesAreConvertedAsPowerShellConvertsThem()
    {
        File.WriteAllText(_path,
            "{\"unit\": 5, \"SHOWPANEL\": \" FALSE \", \"Opacity\": 1, \"MetricsPort\": 2.5, \"ListenPort\": "
                + "\"3.5\", \"ServiceName\": true}");
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal("5", s["Unit"]);                        // keys match without regard to case; text settings take any value as text
        Assert.Equal(false, s["ShowPanel"]);
        Assert.Equal(1.0, s["Opacity"]);
        Assert.IsType<double>(s["Opacity"]);
        Assert.Equal(2, s["MetricsPort"]);                   // [int] rounds halves to even
        Assert.Equal(4, s["ListenPort"]);
        Assert.Equal("True", s["ServiceName"]);
        Assert.Equal(6, s.Keys.Count);
    }

    [Fact]
    public void TwoKeysThatDifferOnlyByCaseMakeTheFileUnreadableAsConvertFromJsonHasIt()
    {
        File.WriteAllText(_path, "{\"Unit\": \"KB/s\", \"unit\": \"MB/s\"}");
        SettingsStore s = NewStore();
        s.Load();
        Assert.Contains("duplicated keys 'Unit' and 'unit'", Assert.Single(_logged));
        Assert.Equal("Mbps", s["Unit"]);
        Assert.False(s.Save());

        File.WriteAllText(_path, "{\"Unit\": \"KB/s\", \"Unit\": \"MB/s\"}");   // the very same key twice: the last wins
        s.Load();
        Assert.Equal("", s.Unreadable);
        Assert.Equal("MB/s", s["Unit"]);
    }



    [Fact]
    public void GetGivesTheFallbackWhenTheSettingHoldsAnotherType()
    {
        SettingsStore s = NewStore();
        s["MetricsPort"] = "abc";
        Assert.Equal(0, s.Get("MetricsPort", 0));
        Assert.Equal(9002, s.Get("ListenPort", 0));
        Assert.Equal("none", s.Get("NoSuchKey", "none"));
        Assert.True(s.Get("showpanel", false));
    }

    // a NaN double was once written bare, and the file could not be read again
    [Fact]
    public void ANaNOrInfiniteNumberIsNeverWrittenSoTheFileStaysReadable()
    {
        SettingsStore s = NewStore();
        s["Opacity"] = double.NaN;
        Assert.True(s.Save());
        Assert.Contains("\"Opacity\":  null", File.ReadAllText(_path), StringComparison.Ordinal);
        SettingsStore again = NewStore();
        again.Load();
        Assert.Equal("", again.Unreadable);
        Assert.Equal(0.96, again.Get("Opacity", 0.0));

        foreach (string word in new[] { "NaN", "Infinity", "-Infinity" })
        {
            File.WriteAllText(_path, "{\"Opacity\": \"" + word + "\"}", new UTF8Encoding(true));
            SettingsStore t = NewStore();
            t.Load();
            Assert.Equal(0.96, t.Get("Opacity", 0.0));      // refused: the setting keeps its value
        }
    }

    [Fact]
    public void AnEmptyPropertyNameMakesTheFileUnreadableAndItIsNeverOverwritten()
    {
        const string text = "{\"Unit\": \"KB/s\", \"\": \"y\"}";
        File.WriteAllText(_path, text, new UTF8Encoding(false));
        SettingsStore s = NewStore();
        s.Load();
        Assert.NotEqual("", s.Unreadable);
        Assert.False(s.Save());
        Assert.Equal(text, File.ReadAllText(_path));
    }

    [Fact]
    public void APortHeldAsTextReadsACorrectedNumberAsANumberAgain()
    {
        File.WriteAllText(_path, "{\"MetricsPort\": \"abc\"}", new UTF8Encoding(true));
        SettingsStore s = NewStore();
        s.Load();
        Assert.Equal("abc", s["MetricsPort"]);
        File.WriteAllText(_path, "{\"MetricsPort\": 9036}", new UTF8Encoding(true));
        s.SyncFileOnlyKeys();
        Assert.Equal(9036, s["MetricsPort"]);
    }

    [Fact]
    public void AFileOnlyKeyThatWasNotDeclaredIsNeitherReadNorWritten()
    {
        File.WriteAllText(_path, "{\"Ghost\": \"x\"}", new UTF8Encoding(true));
        var s = new SettingsStore(_path, Sample(), ["MetricsPort", "Ghost"]);
        Assert.True(s.Save());
        Assert.DoesNotContain("Ghost", File.ReadAllText(_path), StringComparison.Ordinal);
        Assert.Null(s["Ghost"]);
    }
}
