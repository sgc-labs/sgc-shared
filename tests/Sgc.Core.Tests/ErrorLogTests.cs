// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// errors.log: its line format, once a minute per place, the 256 KB limit, the byte order mark, and that writing it never throws.
/// Each test uses its own temp folder, not %APPDATA%.
/// </summary>
public sealed class ErrorLogTests : IDisposable
{
    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    private readonly string _dir = Path.Join(Path.GetTempPath(), "chappaai-core-errorlog-" + Guid.NewGuid().ToString("N"));
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private DateTime _now = new(2026, 12, 2, 9, 5, 7);

    public ErrorLogTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private string AppDir => Path.Join(_dir, "Chappaai");

    private ErrorLog NewLog() => new(AppDir, () => _now);

    private static string[] Lines(ErrorLog log) => File.ReadAllLines(log.FilePath);

    [Theory]
    [InlineData("th-TH")]   // a Buddhist-era year: 2569
    [InlineData("fi-FI")]   // a '.' between hours, minutes and seconds
    public void TheTimeIsTheSameWhateverThePcsCalendarOrSeparator(string culture)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        ErrorLog log = NewLog();
        log.Write("licence", "no file name");
        Assert.Equal(["2026-12-02 09:05:07 licence: no file name"], Lines(log));
        Assert.Equal("09:05:07 licence: no file name", log.LastError);
    }

    [Fact]
    public void LineIsTheTimeThePlaceAndTheMessage()
    {
        ErrorLog log = NewLog();
        Assert.Equal("", log.LastError);
        Assert.Equal(Path.Join(AppDir, "errors.log"), log.FilePath);
        log.Write("licence", new InvalidOperationException("no file name"));
        Assert.True(Directory.Exists(AppDir));     // the folder is made for it
        Assert.Equal(["2026-12-02 09:05:07 licence: no file name"], Lines(log));
        Assert.Equal("09:05:07 licence: no file name", log.LastError);
        _now = _now.AddHours(14);
        log.Write("frosted background", "Windows did not accept the blur");   // a plain message
        Assert.Equal("2026-12-02 23:05:07 frosted background: Windows did not accept the blur", Lines(log)[1]);
        Assert.Equal("23:05:07 frosted background: Windows did not accept the blur", log.LastError);
    }

    [Fact]
    public void SamePlaceIsLoggedAtMostOnceAMinute()
    {
        ErrorLog log = NewLog();
        log.Write("unit test", "boom");
        _now = _now.AddSeconds(59);
        log.Write("unit test", "boom again");
        Assert.Equal("09:06:06 unit test: boom again", log.LastError);      // kept for the tooltip
        log.Write("Unit Test", "boom in capitals");                         // places match without regard to case
        log.Write("history", "another place");
        Assert.Equal(["2026-12-02 09:05:07 unit test: boom", "2026-12-02 09:06:06 history: another place"], Lines(log));
        _now = _now.AddSeconds(1);                                           // a minute after the first: logged again
        log.Write("unit test", "boom a minute on");
        Assert.Equal("2026-12-02 09:06:07 unit test: boom a minute on", Lines(log)[^1]);
        _now = _now.AddHours(-3);                                            // a clock put back does not silence the log
        log.Write("unit test", "boom after the clock");
        Assert.EndsWith("boom after the clock", Lines(log)[^1]);
        _now = _now.AddHours(3);
        log.Write("unit test", "boom again");
        _now = _now.AddSeconds(30);                                          // and the minute counts from there
        log.Write("unit test", "too soon");
        Assert.Equal(5, Lines(log).Length);
    }

    [Fact]
    public void LogOver256KbIsMovedToOldBeforeTheNextLine()
    {
        ErrorLog log = NewLog();
        Directory.CreateDirectory(AppDir);
        File.WriteAllBytes(log.FilePath, new byte[ErrorLog.SizeLimit]);      // at the limit: kept
        log.Write("first", "at the limit");
        Assert.False(File.Exists(log.FilePath + ".old"));
        Assert.Equal(ErrorLog.SizeLimit + 41, new FileInfo(log.FilePath).Length);

        File.WriteAllText(log.FilePath + ".old", "an older log");
        log.Write("second", "over the limit");
        Assert.Equal(ErrorLog.SizeLimit + 41, new FileInfo(log.FilePath + ".old").Length);   // replaces the older one
        Assert.Equal(["2026-12-02 09:05:07 second: over the limit"], Lines(log));
        Assert.Equal(Bom, File.ReadAllBytes(log.FilePath)[..3]);            // a new file again
    }

    [Fact]
    public void ByteOrderMarkOnlyStartsANewOrEmptyFile()
    {
        // the file starts with a byte order mark, once
        ErrorLog log = NewLog();
        log.Write("new", "caf\u00e9");
        log.Write("next", "two");
        byte[] fresh = File.ReadAllBytes(log.FilePath);
        Assert.Equal([.. Bom, .. Encoding.UTF8.GetBytes("2026-12-02 09:05:07 new: caf\u00e9\r\n2026-12-02 09:05:07 next: two\r\n")], fresh);

        File.WriteAllText(log.FilePath, "x");                                // a file without one gets none
        log.Write("third", "y");
        Assert.Equal(Encoding.UTF8.GetBytes("x2026-12-02 09:05:07 third: y\r\n"), File.ReadAllBytes(log.FilePath));

        File.WriteAllBytes(log.FilePath, []);                                // an empty file gets one
        log.Write("fourth", "z");
        Assert.Equal([.. Bom, .. Encoding.UTF8.GetBytes("2026-12-02 09:05:07 fourth: z\r\n")], File.ReadAllBytes(log.FilePath));
    }

    [Fact]
    public void LogThatCannotBeWrittenNeverThrows()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(AppDir, "a file where the folder should be");
        ErrorLog log = NewLog();
        log.Write("saving settings", new IOException("disk full"));
        Assert.Equal("09:05:07 saving settings: disk full", log.LastError);  // still kept for the tooltip
        Assert.False(File.Exists(log.FilePath));
    }

    [Fact]
    public void AppFolderIsTheNameTheAppGivesUnderAppData()
    {
        // The app names its folder; the library names none
        string? appData = Environment.GetEnvironmentVariable("APPDATA");
        Assert.False(string.IsNullOrEmpty(appData), "APPDATA is not set, so this test cannot check the app's folder");
        Assert.Equal(Path.Join(appData, "SampleApp"), ErrorLog.AppDirFor("SampleApp"));
        Assert.True(Path.IsPathRooted(ErrorLog.AppDirFor("SampleApp")));
    }

    [Fact]
    public void AppFolderIsNeverARelativePath()
    {
        Assert.Equal(@"E:\Roaming\SampleApp", ErrorLog.AppDirFrom(@"E:\Roaming", @"D:\other", "SampleApp"));
        Assert.Equal(@"D:\other\SampleApp", ErrorLog.AppDirFrom("", @"D:\other", "SampleApp"));     // no APPDATA: Windows' Roaming folder
        Assert.Equal(@"D:\other\SampleApp", ErrorLog.AppDirFrom(null, @"D:\other", "SampleApp"));
        Assert.Equal("", ErrorLog.AppDirFrom(null, "", "SampleApp"));                            // no profile folder at all
        Assert.Equal("", ErrorLog.AppDirFrom("", null, "SampleApp"));
        Assert.Equal("", ErrorLog.AppDirFrom("Roaming", @"D:\other", "SampleApp"));              // a relative APPDATA
        Assert.Equal("", ErrorLog.AppDirFrom(@"\Roaming", @"D:\other", "SampleApp"));            // no drive
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData(@"..\Other")]
    [InlineData("Sample/App")]
    [InlineData(@"C:\Elsewhere")]
    [InlineData(" SampleApp")]
    [InlineData("Sample:App")]
    public void AFolderNameThatIsNotOnePlainFolderIsRefused(string folderName)
    {
        Assert.ThrowsAny<ArgumentException>(() => ErrorLog.AppDirFrom(@"E:\Roaming", @"D:\other", folderName));
        Assert.ThrowsAny<ArgumentException>(() => ErrorLog.AppDirFor(folderName));
    }

    [Fact]
    public void EmptyOrRelativeFolderWritesNoFile()
    {
        string relative = "chappaai-core-errorlog-" + Guid.NewGuid().ToString("N");
        bool hadLog = File.Exists("errors.log");
        long logLength = hadLog ? new FileInfo("errors.log").Length : -1;
        try
        {
            ErrorLog none = new("", () => _now);
            none.Write("tick", "no folder");
            Assert.Equal("09:05:07 tick: no folder", none.LastError);              // still kept for the tooltip

            ErrorLog rel = new(relative, () => _now);
            rel.Write("tick", "relative folder");
            Assert.Equal("09:05:07 tick: relative folder", rel.LastError);

            Assert.False(Directory.Exists(relative));
            Assert.Equal(hadLog, File.Exists("errors.log"));
            if (hadLog) { Assert.Equal(logLength, new FileInfo("errors.log").Length); }
        }
        finally
        {
            try { Directory.Delete(relative, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
