// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;

namespace Sgc.Core.Tests;

/// <summary>
/// Ending what a stopped service left running: only what carries the service's own identity, read again from the handle that ends it. The
/// real one is tried on a harmless program of this PC's own, started by the test.
/// </summary>
public sealed class ServiceProcessEnderTests
{
    private const string Service = "S-1-5-80-1-2-3-4-5", Folder = @"C:\ProgramData\Fake\Service", Exe = Folder + @"\service.exe";

    private sealed class Entry
    {
        public string? Path { get; init; } = Exe;

        /// <summary>What the token says; null when Windows does not show it.</summary>
        public bool? Carries { get; set; } = true;

        public bool Gone { get; set; }

        public bool RefusesTheEnd { get; init; }

        /// <summary>Windows lets nobody open it.</summary>
        public bool RefusesToOpen { get; init; }

        public Action? OnEnd { get; init; }

        /// <summary>Asked each time it is opened for ending.</summary>
        public Action? OnOpenToEnd { get; init; }
    }

    private sealed class Pc : IServiceProcesses
    {
        public Dictionary<int, Entry> All { get; } = [];

        public List<string> Log { get; } = [];

        public TimeSpan Clock { get; private set; }

        public int Open { get; private set; }

        public ServiceProcessEnder Ender() => new(() => this, () => Clock, span => Clock += span);

        public IReadOnlyList<int> Ids() => [.. All.Where(p => !p.Value.Gone).Select(p => p.Key)];

        IServiceProcess? IServiceProcesses.Open(int id, bool toEnd)
        {
            if (!All.TryGetValue(id, out Entry? entry) || entry.Gone || entry.RefusesToOpen) { return null; }
            if (toEnd)
            {
                Log.Add("open to end " + id);
                entry.OnOpenToEnd?.Invoke();
            }
            Open++;
            return new Held(this, id, entry);
        }

        public void EndAll(IReadOnlyList<IServiceProcess> found)
        {
            Log.Add("end " + string.Join(" ", found.Cast<Held>().Select(p => p.Id)));
            foreach (Held held in found.Cast<Held>())
            {
                held.Entry.Gone = !held.Entry.RefusesTheEnd;
                held.Entry.OnEnd?.Invoke();
            }
        }

        public void Dispose() { }

        private sealed class Held(Pc pc, int id, Entry entry) : IServiceProcess
        {
            public int Id => id;

            public Entry Entry => entry;

            public string? ImagePath => entry.Path;

            public bool HasEnded => entry.Gone;

            public bool? Carries(string sid) => sid == Service ? entry.Carries : false;

            public void Dispose() => pc.Open--;
        }
    }

    [Fact]
    public void OneThatEndsByItselfInTimeIsNotEnded()
    {
        Pc pc = new() { All = { [10] = new Entry() } };
        ServiceProcessEnder ender = new(() => pc, () => pc.Clock, span =>
        {
            pc.All[10].Gone = true;
        });
        Assert.True(ender.End(Service, Folder));
        Assert.Empty(pc.Log);
    }

    [Fact]
    public void WhatStaysIsEndedTogetherWhateverItsProgramAndNothingElseIs()
    {
        Pc pc = new()
        {
            All =
            {
                [10] = new Entry(),
                [11] = new Entry { Path = @"C:\Windows\System32\cmd.exe" },   // a child, or one that is no descendant
                [12] = new Entry { Carries = false },                          // the same file, started by a person
                [13] = new Entry { Path = @"C:\Windows\System32\other.exe", Carries = null },
            },
        };
        Assert.True(pc.Ender().End(Service, Folder));
        Assert.Equal(["open to end 10", "open to end 11", "end 10 11"], pc.Log);
        Assert.InRange(pc.Clock, ServiceProcessEnder.Grace, ServiceProcessEnder.Limit);
        Assert.Equal(0, pc.Open);
    }

    [Fact]
    public void TheOneThatWouldBeEndedIsAskedAgain()
    {
        Pc pc = new();
        // its number is another program's by the time it is opened for ending
        pc.All[10] = new Entry { OnOpenToEnd = () => pc.All[10].Carries = false };
        Assert.True(pc.Ender().End(Service, Folder));
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("end ", StringComparison.Ordinal));
        Assert.Equal(0, pc.Open);
    }

    [Theory]
    [InlineData(Exe, null, false)]
    [InlineData(@"C:\PROGRAMDATA\fake\service\other.exe", null, false)]
    [InlineData(@"C:\ProgramData\Fake\Service2\other.exe", null, true)]
    [InlineData(Folder + @"\data\x.exe", Folder + @"\data", true)]
    [InlineData(Folder + @"\data2\x.exe", Folder + @"\data", false)]
    [InlineData(null, null, true)]
    public void OneThatCannotBeReadCountsOnlyFromTheServicesFolderAndIsNeverEnded(string? path, string? writable, bool clean)
    {
        Pc pc = new() { All = { [10] = new Entry { Path = path, Carries = null } } };
        Assert.Equal(clean, pc.Ender().End(Service, Folder, writable));
        Assert.Empty(pc.Log);
    }

    [Fact]
    public void TheServicesOwnProcessIsEndedByItsNumberAlsoWhenItsTokenIsClosed()
    {
        Pc pc = new() { All = { [10] = new Entry { Path = null, Carries = null }, [11] = new Entry { Path = null, Carries = null } } };
        ServiceProcessEnder ender = pc.Ender();
        using (IServiceProcess own = ender.Hold(() => 10)!) { Assert.True(ender.End(Service, Folder, null, own)); }
        Assert.Equal((true, false), (pc.All[10].Gone, pc.All[11].Gone));
        Assert.Equal(["open to end 10", "end 10"], pc.Log);
        Assert.Equal(0, pc.Open);
    }

    [Fact]
    public void AProcessThatMayNotBeTheServicesAloneIsWatchedAndNeverEnded()
    {
        Pc pc = new() { All = { [10] = new Entry { Carries = true } } };
        ServiceProcessEnder ender = pc.Ender();
        using (IServiceProcess own = ender.Hold(() => 10, mayEnd: false)!)
        {
            Assert.False(ender.End(Service, Folder, null, own));
            Assert.Empty(pc.Log);
            pc.All[10].Gone = true;
            Assert.True(ender.End(Service, Folder, null, own));
        }
        Assert.Equal(0, pc.Open);
    }

    [Fact]
    public void TheServicesOwnProcessThatNobodyMayOpenIsLeftUntilItsNumberIsGone()
    {
        Pc pc = new() { All = { [10] = new Entry { RefusesToOpen = true } } };
        ServiceProcessEnder ender = pc.Ender();
        using IServiceProcess own = ender.Hold(() => 10)!;
        Assert.False(ender.End(Service, Folder, null, own));
        pc.All[10] = new Entry { Carries = false };   // the number is another program's by now
        Assert.False(ender.End(Service, Folder, null, own));
        Assert.False(pc.All[10].Gone);
        pc.All[10].Gone = true;
        Assert.True(ender.End(Service, Folder, null, own));
    }

    [Fact]
    public void TwoThatStartEachOtherAndOneThatRefusesEndInTime()
    {
        Pc pc = new();
        int next = 20;
        Entry Again() => new() { OnEnd = () => pc.All[next++] = Again() };
        pc.All[10] = Again();
        Assert.False(pc.Ender().End(Service, Folder));
        Assert.InRange(pc.Clock, ServiceProcessEnder.Limit, ServiceProcessEnder.Limit + TimeSpan.FromSeconds(1));

        Pc refuses = new() { All = { [10] = new Entry { RefusesTheEnd = true } } };
        Assert.False(refuses.Ender().End(Service, Folder));
    }

    [Fact]
    public void OneCleanLookIsNotEnough()
    {
        Pc pc = new() { All = { [10] = new Entry() } };
        // nothing at the first look, one at the second, then nothing again
        int looks = 0;
        pc.All[10].Gone = true;
        ServiceProcessEnder ender = new(() => pc, () => pc.Clock, _ => pc.All[10].Gone = ++looks != 1);
        Assert.True(ender.End(Service, Folder));
        Assert.Equal(3, looks);
    }

    [Fact]
    public void TheOwnProcessIsTheOneWhoseNumberIsStillTheServicesOnceItIsHeld()
    {
        Pc pc = new() { All = { [10] = new Entry(), [11] = new Entry() } };
        Queue<int> numbers = new([10, 11, 11, 11]);   // it ended and was started again in between
        using (IServiceProcess? own = pc.Ender().Hold(numbers.Dequeue))
        {
            Assert.NotNull(own);
            Assert.Equal(1, pc.Open);
            pc.All[11].Gone = true;
            Assert.True(own.HasEnded);
        }
        Assert.Null(pc.Ender().Hold(() => 0));    // it does not run
        Assert.Null(pc.Ender().Hold(() => Environment.ProcessId));    // never this one
        int always = 10;
        Assert.Null(pc.Ender().Hold(() => always = always == 10 ? 12 : 10));
        Assert.Equal(0, pc.Open);
    }

    [Theory]
    [InlineData("S-1-5-19")]
    [InlineData("S-1-1-0")]
    [InlineData("S-1-5-80-0")]
    [InlineData(null)]
    public void OnlyAServicesOwnIdentityIsTaken(string? sid) =>
        _ = Assert.Throws<ArgumentException>(() => new Pc().Ender().End(sid!, Folder));

    /// <summary>A program that this process starts gets the process's rights: the debug right must never be among them.</summary>
    [ElevatedFact]
    public void TheDebugRightIsNeverSwitchedOnForTheWholeProcess()
    {
        Rights.SwitchDebugOff();   // Windows PowerShell and other tests start with it on
        using (new DebugRight())
        {
            Assert.True(Rights.DebugIsOn(ofThread: true));
            Assert.False(Rights.DebugIsOn(ofThread: false));
        }
        using (WindowsServiceProcesses real = new()) { Assert.NotEmpty(real.Ids()); }
        WindowsProcessTable table = new();
        _ = table.IdsNamed("explorer");
        using (IOpenedProcess? self = table.Open(Environment.ProcessId)) { Assert.True(self!.InThisSession); }
        Assert.False(Rights.DebugIsOn(ofThread: false));
    }

    [ElevatedFact]
    public async Task TheDebugRightIsOffAfterScExeAndCanStillBeTaken()
    {
        Rights.SwitchDebugOn();   // .NET may have had its first look in another test
        Assert.True(Rights.DebugIsOn(ofThread: false));
        Assert.NotEqual(-1, (await new ScExe().RunAsync(["query", "eventlog"], CancellationToken.None)).ExitCode);
        Assert.False(Rights.DebugIsOn(ofThread: false));
        using DebugRight right = new();
        Assert.True(Rights.DebugIsOn(ofThread: true));
    }

    [ElevatedFact]
    public void NoStartedProgramGetsTheDebugRight()
    {
        Rights.SwitchDebugOn();
        ProcessStartInfo look = new(Path.Join(Environment.SystemDirectory, "whoami.exe"), "/priv /fo csv /nh")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        };
        using Process child = ScExe.StartWithoutPrivileges(look)!;
        string[] rights = child.StandardOutput.ReadToEnd().Split((char)10);
        // its last column says on or off in Windows' language: SeChangeNotifyPrivilege is on in every process
        string on = Assert.Single(rights, r => r.Contains("SeChangeNotifyPrivilege", StringComparison.Ordinal)).Split(',')[^1];
        string debug = Assert.Single(rights, r => r.Contains("SeDebugPrivilege", StringComparison.Ordinal)).Split(',')[^1];
        Assert.NotEqual(on, debug);
    }

    [Fact]
    public async Task ScExeSwitchesTheDebugRightOffOnEveryWayOut()
    {
        int off = 0;
        ScExe sc = new() { DebugOff = () => off++ };
        Assert.Equal(0, (await sc.RunAsync(["query", "eventlog"], CancellationToken.None)).ExitCode);
        Assert.Equal(1, off);
        // out of time, unless sc.exe was quicker than the timer
        _ = await new ScExe { DebugOff = () => off++, Wait = TimeSpan.Zero }.RunAsync(["query"], CancellationToken.None);
        Assert.Equal(2, off);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sc.RunAsync(["query"], new CancellationToken(canceled: true)));
        Assert.Equal(3, off);
    }

    [Fact]
    public void TheThreadGivesItsRightsUpAlsoAfterAFailure()
    {
        Assert.False(Rights.ThreadHasItsOwn());
        _ = Assert.Throws<InvalidOperationException>(Fail);
        Assert.False(Rights.ThreadHasItsOwn());

        static void Fail()
        {
            using DebugRight right = new();
            Assert.True(Rights.ThreadHasItsOwn());
            throw new InvalidOperationException();
        }
    }

    [Fact]
    public void TheOwnSessionIsTheOneWindowsNames()
    {
        using Process self = Process.GetCurrentProcess();
        Assert.Equal(self.SessionId, ProcessIds.OwnSession);
    }

    /// <summary>.NET's own ways to processes switch the debug right on for the whole process: the helper and setup use none.</summary>
    [Theory]
    [InlineData("Sgc.Core")]
    [InlineData("Sgc.Setup")]
    public void NoCodeOfTheHelperAsksDotNetForProcesses(string project)
    {
        string[] files = Directory.GetFiles(Path.Join(RepoRoot.Library, "src", project), "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (string line in files.Where(f => !f.Contains(@"\obj\", StringComparison.Ordinal)).SelectMany(File.ReadLines))
        {
            string code = line.Split("//")[0];
            foreach (string way in new[] { "Process.GetProcess", "Process.GetCurrentProcess()", ".SessionId", ".MainModule" })
            {
                Assert.DoesNotContain(way, code, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void TheRealOneReadsAndEndsAProgramOfTheTestsOwn()
    {
        using Process target = Process.Start(
            new ProcessStartInfo(Path.Join(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.1")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        try
        {
            using IServiceProcess? own = new ServiceProcessEnder().Hold(() => target.Id);
            Assert.NotNull(own);
            Assert.EndsWith("ping.exe", own.ImagePath, StringComparison.OrdinalIgnoreCase);
            Assert.Equal((true, false, false), (own.Carries("S-1-1-0"), own.Carries(Service), own.HasEnded));   // Everyone
            using (WindowsServiceProcesses real = new())
            {
                Assert.Equal(target.Id, own.Id);
                Assert.Contains(target.Id, real.Ids());
                Assert.DoesNotContain(Environment.ProcessId, real.Ids());
                using IServiceProcess held = real.Open(target.Id, toEnd: true)!;
                real.EndAll([held]);
            }
            Assert.True(target.WaitForExit(5000));
            Assert.True(own.HasEnded);
        }
        finally
        {
            if (!target.HasExited) { target.Kill(); }
        }
    }
}
