// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Sgc.Core.Tests;

/// <summary>
/// Ending the installed app a silent removal finds open (issue sgc-labs/PuddleJumper#25): only the process whose full image path is exactly the app's file, read from the
/// handle that ends it, in bounded time, never failing the removal. The real process table is tried on a harmless program of this PC's own.
/// </summary>
public sealed class InstalledAppEnderTests
{
    private const string App = @"C:\Program Files\Fake\current\Fake.App.exe";

    private sealed class FakeProcess(string? path, List<string> log, int id, bool accepts = true, Action? onTerminate = null) : IOpenedProcess
    {
        public string? ImagePath => path;

        public bool Terminate()
        {
            log.Add("terminate " + id);
            onTerminate?.Invoke();
            return accepts;
        }

        public bool WaitForExit(TimeSpan span)
        {
            log.Add("wait " + id);
            return true;
        }

        public void Dispose() => log.Add("dispose " + id);
    }

    private sealed class FakeTable(List<string> log, Dictionary<int, string?> paths, bool listFails = false, HashSet<int>? cannotOpen = null, Action<int>? onOpen = null) : IProcessTable
    {
        public List<string> Named { get; } = [];

        public IReadOnlyList<int> IdsNamed(string imageName)
        {
            Named.Add(imageName);
            return listFails ? throw new InvalidOperationException("no list") : [.. paths.Keys];
        }

        public IOpenedProcess? Open(int id)
        {
            onOpen?.Invoke(id);
            return cannotOpen?.Contains(id) == true ? null : new FakeProcess(paths[id], log, id);
        }
    }

    [Fact]
    public void OnlyTheProcessWhoseFullPathIsExactlyTheAppsFileIsEndedWhateverTheCapitalsAndAnythingElseIsLeftAlone()
    {
        List<string> log = [];
        FakeTable table = new(log, new Dictionary<int, string?>
        {
            [1] = @"c:\program files\fake\CURRENT\fake.app.EXE",       // the app, written in other capitals
            [2] = @"D:\Downloads\Fake.App.exe",           // a copy of it elsewhere
            [3] = @"C:\Program Files\Fake\Fake.App.exe",                // the same name one folder up
            [4] = @"C:\Program Files\Fake\current\Fake.App.exe.bak",    // a longer name
            [5] = @"C:\Program Files\Fake\current\Fake.Elevated.exe",   // the helper itself
            [6] = null,                                                 // Windows does not say
            [7] = "Fake.App.exe",                                       // not a full path
            [8] = @"C:\Program Files\Fake\current\..\current\Fake.App.exe",   // the same file by a longer way
        });
        Assert.Equal(2, new InstalledAppEnder(table).EndRunning(App, TimeSpan.FromSeconds(5)));
        Assert.Equal(["Fake.App"], table.Named);
        Assert.Equal(["terminate 1", "terminate 8"], log.Where(l => l.StartsWith("terminate ", StringComparison.Ordinal)));
        Assert.Equal(8, log.Count(l => l.StartsWith("dispose ", StringComparison.Ordinal)));   // every handle that was opened is closed again
    }

    [Fact]
    public void WhatIsAskedOfTheHandleIsWhatIsEndedSoAnIdPassedToAnotherProgramCannotBeEnded()
    {
        // the id names the app when the list is made; by the time it is opened it is another program (the id was handed on): the path read from the handle decides
        List<string> log = [];
        Dictionary<int, string?> paths = new() { [10] = App };
        FakeTable table = new(log, paths, onOpen: id => paths[id] = @"C:\Windows\System32\notepad.exe");
        Assert.Equal(0, new InstalledAppEnder(table).EndRunning(App, TimeSpan.FromSeconds(5)));
        Assert.DoesNotContain(log, l => l.StartsWith("terminate", StringComparison.Ordinal));
    }

    [Fact]
    public void WhateverGoesWrongNothingIsThrownAndTheOthersAreStillEnded()
    {
        List<string> log = [];
        FakeTable cannotOpen = new(log, new Dictionary<int, string?> { [1] = App, [2] = App }, cannotOpen: [1]);
        Assert.Equal(1, new InstalledAppEnder(cannotOpen).EndRunning(App, TimeSpan.FromSeconds(5)));   // one is gone or may not be opened
        Assert.Equal(0, new InstalledAppEnder(new FakeTable(log, new Dictionary<int, string?>(), listFails: true)).EndRunning(App, TimeSpan.FromSeconds(5)));
        Assert.Equal(0, new InstalledAppEnder(new FakeTable(log, new Dictionary<int, string?> { [3] = App }, listFails: true)).EndRunning(App, TimeSpan.FromSeconds(5)));

        List<string> refused = [];
        FakeTable throwing = new(refused, new Dictionary<int, string?> { [1] = App, [2] = App }, onOpen: id => { if (id == 1) { throw new UnauthorizedAccessException(); } });
        Assert.Equal(1, new InstalledAppEnder(throwing).EndRunning(App, TimeSpan.FromSeconds(5)));   // a handle that throws costs only itself

        List<string> declined = [];
        Dictionary<int, string?> one = new() { [1] = App };
        Assert.Equal(0, new InstalledAppEnder(new DecliningTable(declined, one)).EndRunning(App, TimeSpan.FromSeconds(5)));   // Windows refused to end it: not counted
        Assert.Contains("terminate 1", declined);
    }

    private sealed class DecliningTable(List<string> log, Dictionary<int, string?> paths) : IProcessTable
    {
        public IReadOnlyList<int> IdsNamed(string imageName) => [.. paths.Keys];

        public IOpenedProcess? Open(int id) => new FakeProcess(paths[id], log, id, accepts: false);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Fake.App.exe")]
    [InlineData(@"current\Fake.App.exe")]
    public void AnAppPathThatIsNotAFullPathEndsNothingAndAsksForNoProcessList(string path)
    {
        FakeTable table = new([], new Dictionary<int, string?> { [1] = App });
        Assert.Equal(0, new InstalledAppEnder(table).EndRunning(path, TimeSpan.FromSeconds(5)));
        Assert.Empty(table.Named);
    }

    [Fact]
    public void TheTimeGivenIsTheTimeTakenAfterItRunsOutNoMoreProcessesAreLookedAt()
    {
        TimeSpan now = TimeSpan.Zero;
        List<string> log = [];
        Dictionary<int, string?> paths = [];
        for (int i = 1; i <= 20; i++) { paths[i] = App; }
        FakeTable table = new(log, paths, onOpen: _ => now += TimeSpan.FromSeconds(1));   // every look takes a second
        int ended = new InstalledAppEnder(table, () => now).EndRunning(App, TimeSpan.FromSeconds(3));
        Assert.InRange(ended, 1, 4);
        Assert.True(table.Named.Count == 1);
        Assert.True(log.Count(l => l.StartsWith("terminate", StringComparison.Ordinal)) <= 4);   // the rest were never opened
    }

    [Fact]
    public void TheRealProcessTableEndsAProgramOfThisPcsOwnAndNothingElseAndALookAtANeverRunningFileEndsNothing()
    {
        // a copy of a harmless built-in program under a name of its own, started with no window, in a folder of this test's own
        string folder = Path.Combine(Path.GetTempPath(), "SgcEnderTest-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(folder);
        folder = LongPath(folder);   // where TEMP is in its short 8.3 spelling Windows still reports the long one for a running program
        try
        {
            string source = Path.Combine(Environment.SystemDirectory, "ping.exe");
            string mine = Path.Combine(folder, "SgcEnderProbe.exe");
            File.Copy(source, mine);
            string other = Path.Combine(folder, "other");
            _ = Directory.CreateDirectory(other);
            string theirs = Path.Combine(other, "SgcEnderProbe.exe");   // the same file name, another folder
            File.Copy(source, theirs);
            ProcessStartInfo Start(string exe) => new(exe, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            using Process target = Process.Start(Start(mine))!;
            using Process bystander = Process.Start(Start(theirs))!;
            try
            {
                Assert.Equal(1, new InstalledAppEnder(new WindowsProcessTable()).EndRunning(mine.ToUpperInvariant(), TimeSpan.FromSeconds(10)));
                Assert.True(target.WaitForExit(5000));
                Assert.False(bystander.HasExited);   // same name, another folder: untouched
                Assert.Equal(0, new InstalledAppEnder(new WindowsProcessTable()).EndRunning(Path.Combine(folder, "NeverRun.exe"), TimeSpan.FromSeconds(2)));
            }
            finally
            {
                if (!bystander.HasExited) { bystander.Kill(); }
                if (!target.HasExited) { target.Kill(); }
            }
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetLongPathName(string shortPath, [Out] char[] longPath, int size);

    /// <summary>The folder spelled in full (no 8.3 short names), as Windows reports the program that runs in it.</summary>
    private static string LongPath(string path)
    {
        char[] text = new char[1024];
        int length = GetLongPathName(path, text, text.Length);
        return length > 0 && length < text.Length ? new string(text, 0, length) : path;
    }
}
