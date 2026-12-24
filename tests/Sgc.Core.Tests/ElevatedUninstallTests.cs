// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace Sgc.Core.Tests;

/// <summary>
/// The helper started by Windows Installer for a removal (docs/elevated-helper.md, "Removal by the installer"): who may start it, what it
/// runs, and that nothing it meets can fail or hold up the removal of the app. The real removal, on a real PC, is tested in each app.
/// </summary>
public sealed class ElevatedUninstallTests
{
    private const string Folder = @"C:\Program Files\Fake";
    private static readonly string Self = Folder + @"\Fake.Elevated.exe";
    private static readonly string Me = WindowsIdentity.GetCurrent().User!.Value;
    private static readonly string[] Uninstall = [ElevatedUninstallJob.Argument];

    private sealed class Env : IElevatedEnvironment
    {
        public string? SelfPath { get; set; } = Self;

        public string? Problem { get; set; }

        public bool IsAdministrator { get; set; } = true;

        public string? UserSid { get; set; } = ElevatedUninstallJob.LocalSystemSid;

        public bool IsRealUser(string sid) => sid == Me;   // the person running the test: no other account is known to this fake PC

        public IPipePeers Peers { get; } = new FakePeers(server: new ElevatedPeer(Me, Folder + @"\Fake.App.exe"));

        public List<string> Folders { get; } = [];

        public bool Busy { get; set; }

        /// <summary>How many looks find another helper still at work.</summary>
        public int BusyLooks { get; set; }

        public int LocksTaken { get; private set; }

        public int LocksReleased { get; private set; }

        public int CreatingLogsOpened { get; private set; }

        public int ExistingLogsOpened { get; private set; }

        public string? CheckFolder(string path) => Problem;

        public void SetCurrentFolder(string folder) => Folders.Add(folder);

        public ISupportLog OpenSupportLog(string folder)
        {
            CreatingLogsOpened++;
            return NoSupportLog.Instance;
        }

        public ISupportLog OpenExistingSupportLog(string folder)
        {
            ExistingLogsOpened++;
            return Log ?? NoSupportLog.Instance;
        }

        public ISupportLog? Log { get; set; }

        public IDisposable? TakeLock(string folder)
        {
            LocksTaken++;
            return Busy || BusyLooks-- > 0 ? null : new Released(this);
        }

        public List<string> LockFilesRemoved { get; } = [];

        public bool RemovalThrows { get; set; }

        public void RemoveLockFiles(string folder)
        {
            LockFilesRemoved.Add($"{folder}, locks released {LocksReleased}, log closed {(Log as RecordingLog)?.Closed}");
            if (RemovalThrows) { throw new IOException("the support folder is in use"); }
        }

        private sealed class Released(Env env) : IDisposable
        {
            public void Dispose() => env.LocksReleased++;
        }
    }

    private sealed class Op(List<string> log, Func<CancellationToken, Task>? work = null) : IElevatedOperation
    {
        public string Name => "fake-remove";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
        {
            log.Add("plan " + args.Count);
            return [new ElevatedStep("Removing it", async ct =>
            {
                log.Add("do");
                if (work is not null) { await work(ct); }
            }, Irreversible: true)];
        }
    }

    private static ElevatedUninstallJob Job(Func<IElevatedOperation>? make = null, bool keepsLog = true, TimeSpan? waits = null,
        TimeSpan? whole = null, List<string>? log = null) =>
        new(_ => (make ?? (() => new Op(log ?? [])))(), () => keepsLog, waits, whole);

    private static Func<string, IReadOnlyDictionary<string, IElevatedOperation>> NoOperations(List<string> asked) => folder =>
    {
        asked.Add(folder);
        return new Dictionary<string, IElevatedOperation>();
    };

    private static Task<int> RunAsync(string[] args, Env env, ElevatedUninstallJob? job, List<string>? asked = null) =>
        ElevatedEntry.RunAsync(args, NoOperations(asked ?? []), "Fake.App.exe", job, env);

    [Fact]
    public async Task TheSystemAccountRunsTheOneOperationInTheHelpersFolderWithNoArgumentsAndTheRemovalGoesOn()
    {
        List<string> log = [];
        Env env = new();
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, env, Job(log: log)));
        Assert.Equal(["plan 0", "do"], log);   // no arguments of any kind reach the operation
        Assert.Equal([Folder], env.Folders);   // its own folder becomes the current folder first
        Assert.Equal((1, 1), (env.LocksTaken, env.LocksReleased));
    }

    [Fact]
    public async Task ARealAdministratorMayStartItAsWellAsTheSystemButNoOtherAccountMay()
    {
        List<string> log = [];
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env { UserSid = Me }, Job(log: log)));
        Assert.Equal(["plan 0", "do"], log);
        foreach (string other in new[] { "S-1-5-19", "S-1-5-20", "S-1-5-80-1-2-3-4-5", "S-1-5-21-1111111111-2222222222-3333333333-1002" })
        {
            List<string> refused = [];
            Assert.Equal(ElevatedHost.Refused, await RunAsync(Uninstall, new Env { UserSid = other }, Job(log: refused)));
            Assert.Empty(refused);   // a service account, a made-up account: nothing is run
        }
    }

    [Theory]
    [InlineData("no-path")]
    [InlineData("relative-path")]
    [InlineData("folder-others-can-change")]
    [InlineData("not-administrator")]
    [InlineData("no-account")]
    [InlineData("a-standard-account")]
    public async Task AHelperThatIsNotTheInstalledOneRunningWithAdministratorRightsAsTheSystemOrARealAccountDoesNothing(string kind)
    {
        List<string> log = [];
        Env env = new();
        switch (kind)
        {
            case "no-path":
                env.SelfPath = null;
                break;
            case "relative-path":
                env.SelfPath = "Fake.Elevated.exe";
                break;
            case "folder-others-can-change":
                env.Problem = @"C:\Program Files\Fake can be changed by Users";
                break;
            case "not-administrator":
                env.IsAdministrator = false;
                env.UserSid = Me;
                break;
            case "no-account":
                env.UserSid = null;
                break;
            default:
                env.UserSid = "S-1-5-21-1111111111-2222222222-3333333333-1002";
                break;
        }
        Assert.Equal(ElevatedHost.Refused, await RunAsync(Uninstall, env, Job(log: log)));
        Assert.Empty(log);
        Assert.Empty(env.Folders);   // nothing was even changed in the process
        // and no file was opened, made or locked
        Assert.Equal((0, 0, 0), (env.LocksTaken, env.ExistingLogsOpened, env.CreatingLogsOpened));
    }

    [Fact]
    public async Task OnlyTheOneArgumentStartsItNothingFollowsItAndAHelperWithNoJobRefusesIt()
    {
        List<string> log = [];
        foreach (string[] args in (string[][])
        [
            [ElevatedUninstallJob.Argument, "extra"],
            ["extra", ElevatedUninstallJob.Argument],
            [ElevatedUninstallJob.Argument + " "],
            ["--REMOVE-FOR-UNINSTALL"],
            ["--remove-for-uninstall", "--pipe", ElevatedPipe.NewName(), "--op", "fake-remove"],
            [],
        ])
        {
            Env env = new();
            Assert.Equal(ElevatedHost.Refused, await RunAsync(args, env, Job(log: log)));
            Assert.Empty(env.Folders);
        }
        Env noJob = new();
        // a helper that has no such job (Chappa'ai's) is refused like any odd command line
        Assert.Equal(ElevatedHost.Refused, await RunAsync(Uninstall, noJob, job: null));
        Assert.Equal((0, 0), (noJob.LocksTaken, noJob.Folders.Count));
        Assert.Empty(log);
    }

    [Fact]
    public async Task ItNeverOpensAPipeAndNeverBuildsTheAllowlist()
    {
        List<string> asked = [];
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), Job(), asked));
        Assert.Empty(asked);   // the app's own allowlist (and its pipe) is not what runs: only the job's one operation
    }

    private const string StepName = "remove-sample";

    private static readonly string[] Step = [ElevatedUninstallJob.Argument, StepName];

    private static ElevatedUninstallJob WithStep(Func<IElevatedOperation> make, List<string>? removal = null, TimeSpan? whole = null,
        params ElevatedWhy[] nothing) =>
        new(_ => new Op(removal ?? []), () => true,
            lockWait: TimeSpan.Zero) { Steps = [new(StepName, _ => make(), TimeSpan.FromMilliseconds(1),
                whole ?? TimeSpan.FromMinutes(1)) { NothingToDo = nothing }] };

    private sealed class Refuses(ElevatedWhy why) : IElevatedOperation
    {
        public string Name => "fake-refusal";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
            [new ElevatedStep("Looking", _ => throw new ElevatedRefusal(why), Checks: true)];
    }

    /// <summary>A step before the removal is a run of its own, whose result the installer gets:
    /// 0 for done and for nothing to do, 1 for anything else.</summary>
    [Fact]
    public async Task AStepsResultIsTheHelpersExitCodeAndTheRemovalItselfIsNotRunWithIt()
    {
        List<string> log = [], removal = [];
        Env env = new();
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Step, env, WithStep(() => new Op(log), removal)));
        Assert.Equal(["plan 0", "do"], log);
        Assert.Empty(removal);
        Assert.Equal((1, 1), (env.LocksTaken, env.LocksReleased));
        Assert.Empty(env.LockFilesRemoved);   // the removal comes after it, and takes them
        Assert.Equal(ElevatedHost.Failed, await RunAsync(Step, new Env(), WithStep(() => new Op([], _ => throw new IOException("held")))));
        Assert.Equal(ElevatedHost.Failed,
            await RunAsync(Step, new Env(), WithStep(() => throw new InvalidOperationException("cannot be made"))));
    }

    [Theory]
    [InlineData(ElevatedWhy.RelayNotFound, ElevatedHost.Worked)]
    [InlineData(ElevatedWhy.RelayNotRecognised, ElevatedHost.Failed)]
    public async Task ARefusalCountsAsDoneOnlyWhereItMeansThatNothingWasThere(ElevatedWhy why, int code) =>
        Assert.Equal(code, await RunAsync(Step, new Env(), WithStep(() => new Refuses(why), nothing: ElevatedWhy.RelayNotFound)));

    [Fact]
    public async Task AStepThatFindsAnotherHelperAtWorkOrRunsOutOfTimeHasNotWorked()
    {
        List<string> log = [];
        Assert.Equal(ElevatedHost.Failed, await RunAsync(Step, new Env { Busy = true }, WithStep(() => new Op(log))));
        Assert.Empty(log);
        Env env = new();
        Assert.Equal(ElevatedHost.Failed,
            await RunAsync(Step, env,
                WithStep(() => new Op(log, ct => Task.Delay(Timeout.Infinite, CancellationToken.None)),
                    whole: TimeSpan.FromMilliseconds(50))));
        Assert.Equal((1, 0), (env.LocksTaken, env.LocksReleased));   // the run has it until the helper ends
    }

    [Fact]
    public async Task AStepIsRefusedToAnyoneButTheSystemAndUnderAnyOtherArgument()
    {
        List<string> log = [];
        ElevatedUninstallJob job = WithStep(() => new Op(log));
        foreach (Env env in new[] { new Env { Problem = "others can change it" }, new Env { IsAdministrator = false },
            new Env { UserSid = "S-1-5-19" }, new Env { UserSid = Me }, new Env { SelfPath = null } })
        {
            Assert.Equal(ElevatedHost.Refused, await RunAsync(Step, env, job));
            Assert.Equal(0, env.LocksTaken);
        }
        foreach (string[] args in new string[][] { [.. Step, "x"], [Step[0], StepName + "x"], [Step[0], "Remove-Sample"], [Step[0], ""],
            [StepName], [StepName, Step[0]] })
        {
            Assert.Equal(ElevatedHost.Refused, await RunAsync(args, new Env(), job));
        }
        Assert.Equal(ElevatedHost.Refused, await RunAsync(Step, new Env(), Job(log: log)));   // a helper with no such step
        Assert.Empty(log);
        foreach (string bad in new[] { "", "-a", "--op", "A", "a b", "a1" })
        {
            Assert.ThrowsAny<ArgumentException>(() => new ElevatedUninstallStep(bad, _ => new Op([]),
                TimeSpan.Zero, TimeSpan.FromSeconds(1)));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new ElevatedUninstallStep(StepName, _ => new Op([]),
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task WhateverTheOperationDoesTheHelperEndsWithExitCodeZero()
    {
        List<string> log = [];
        foreach (Func<IElevatedOperation> make in new Func<IElevatedOperation>[]
        {
            () => new Op(log, _ => throw new IOException("the folder is in use")),
            () => new Op(log, _ => throw new UnauthorizedAccessException()),
            () => new Op(log, _ => throw new TimeoutException()),
            () => new Op(log, _ => throw new InvalidOperationException()),
            () => throw new InvalidOperationException("the job could not make its operation"),
            () => throw new DivideByZeroException(),
        })
        {
            Env env = new();
            Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, env, Job(make)));
            Assert.Equal((1, 1), (env.LocksTaken, env.LocksReleased));   // and the lock is let go
        }
    }

    /// <summary>The lock is waited for on a clock the waits themselves move, so a test takes no time.</summary>
    private static ElevatedUninstallJob WaitingJob(List<string> log, List<TimeSpan> waits, IInstalledAppEnder? ender = null) =>
        new(_ => new Op(log), () => true, appEnder: ender, delay: (span, _) =>
        {
            waits.Add(span);
            return Task.CompletedTask;
        }, clock: () => () => waits.Aggregate(TimeSpan.Zero, (a, b) => a + b));

    [Fact]
    public async Task ItWaitsForAnotherHelperToFinishThenEndsTheAppAndRemoves()
    {
        List<string> log = [];
        List<TimeSpan> waits = [];
        Env env = new() { BusyLooks = 5 };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, env, WaitingJob(log, waits, new Ender(log))));
        Assert.Equal(5, waits.Count);
        Assert.Equal(["plan 0", "do"], log.Skip(1));   // the app's end comes first
        Assert.Equal((6, 1), (env.LocksTaken, env.LocksReleased));
    }

    [Fact]
    public async Task AnotherHelperStillAtWorkAfterTheWaitIsNotInterruptedAndNothingIsRunButTheRemovalOfTheAppGoesOn()
    {
        List<string> log = [];
        List<TimeSpan> waits = [];
        Env env = new() { Busy = true, Log = new RecordingLog() };
        ElevatedUninstallJob job = WaitingJob(log, waits, new Ender(log));
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, env, job));
        Assert.Empty(log);   // the app is left to the other helper too
        Assert.Equal(TimeSpan.FromSeconds(60), job.LockWait);
        Assert.Equal(job.LockWait, waits.Aggregate(TimeSpan.Zero, (a, b) => a + b));   // the whole wait, and no more
        Assert.Contains("refused Busy", ((RecordingLog)env.Log!).Lines);
    }

    [Fact]
    public async Task AnOperationThatNeverFinishesIsLeftBehindWhenTheWholeRunsTimeIsUp()
    {
        TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> log = [];
        Env env = new();
        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        int exit = await RunAsync(Uninstall, env, Job(() => new Op(log, _ => never.Task), whole: TimeSpan.FromMilliseconds(300)));
        Assert.Equal(ElevatedHost.Worked, exit);
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(30), "the helper waited for an operation that never ends");
        Assert.Equal(["plan 0", "do"], log);   // it had started
        never.SetResult();
    }

    [Fact]
    public async Task TheLogIsOnlyOneThatIsAlreadyThereAndOnlyWhenThePersonHasNotTurnedLogsOff()
    {
        Env keeps = new();
        _ = await RunAsync(Uninstall, keeps, Job(keepsLog: true));
        // one that is there: a removal makes no file of its own
        Assert.Equal((1, 0), (keeps.ExistingLogsOpened, keeps.CreatingLogsOpened));
        Env off = new();
        _ = await RunAsync(Uninstall, off, Job(keepsLog: false));
        Assert.Equal((0, 0), (off.ExistingLogsOpened, off.CreatingLogsOpened));   // never opened: the person said so
        Env unknown = new();
        _ = await RunAsync(Uninstall, unknown,
            new ElevatedUninstallJob(_ => new Op([]), () => throw new IOException("settings unreadable")));
        // a choice that cannot be read is not a choice to write
        Assert.Equal((0, 0), (unknown.ExistingLogsOpened, unknown.CreatingLogsOpened));
    }

    [Fact]
    public async Task TheOperationIsGivenAWaitThatGivesUpWhenItsTimeRunsOut()
    {
        Func<TimeSpan, CancellationToken, Task>? delay = null;
        ElevatedUninstallJob job = new(d =>
        {
            delay = d;
            return new Op([]);
        }, () => false, waits: TimeSpan.FromSeconds(35));
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), job));
        Assert.NotNull(delay);
        await delay(TimeSpan.FromMilliseconds(1), CancellationToken.None);   // within the time: an ordinary wait
        Assert.Equal(TimeSpan.FromSeconds(35), job.Waits);
        Assert.Equal(TimeSpan.FromSeconds(50), job.Whole);
        Assert.True(job.Waits < job.Whole && job.Whole < TimeSpan.FromMinutes(1));   // well under a minute in all
    }

    [Fact]
    public async Task AWaitThatWouldPassTheDeadlineThrowsInsteadOfWaiting()
    {
        TimeSpan elapsed = TimeSpan.Zero;
        UninstallDeadline deadline = new(TimeSpan.FromSeconds(10), () => elapsed);
        await deadline.Delay(TimeSpan.FromMilliseconds(1), CancellationToken.None);
        elapsed = TimeSpan.FromSeconds(9.5);
        // thrown at once, not after the wait
        _ = Assert.Throws<TimeoutException>(() => { _ = deadline.Delay(TimeSpan.FromSeconds(1), CancellationToken.None); });
        elapsed = TimeSpan.FromSeconds(8);
        await deadline.Delay(TimeSpan.FromMilliseconds(1), CancellationToken.None);
    }

    private sealed class Ender(List<string> log, Exception? throws = null) : IInstalledAppEnder
    {
        public int EndRunning(string appPath, TimeSpan limit)
        {
            log.Add("end " + appPath + " " + limit.TotalSeconds);
            return throws is null ? 1 : throw throws;
        }
    }

    [Fact]
    public async Task TheAppLeftOpenIsEndedBeforeTheRemovalAndOnlyThePathBesideTheHelperIsNamedWhetherTheRemovalWorksFailsOrRunsOutOfTime()
    {
        foreach (string kind in new[] { "worked", "failed", "out-of-time" })
        {
            List<string> log = [];
            TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Func<IElevatedOperation> make = kind switch
            {
                "failed" => () => new Op(log, _ => throw new IOException("in use")),
                "out-of-time" => () => new Op(log, _ => never.Task),
                _ => () => new Op(log),
            };
            ElevatedUninstallJob job = new(_ => make(), () => false,
                whole: kind == "out-of-time" ? TimeSpan.FromMilliseconds(200) : null, appEnder: new Ender(log));
            Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), job));
            // before the removal does anything, on the app's file name in the helper's own folder, with a bound
            Assert.Equal(Folder + @"\Fake.App.exe 8", log[0][4..]);
            Assert.StartsWith("end ", log[0], StringComparison.Ordinal);
            Assert.Single(log, l => l.StartsWith("end ", StringComparison.Ordinal));
            Assert.Contains("do", log);   // the removal still ran
        }
    }

    private sealed class SlowEnder(TimeSpan takes) : IInstalledAppEnder
    {
        public int EndRunning(string appPath, TimeSpan limit)
        {
            Thread.Sleep(takes);
            return 1;
        }
    }

    [Fact]
    public async Task TheWholeRunsTimeIsCountedFromBeforeTheAppIsEndedSoEndingItIsNeverExtraTime()
    {
        // Ending the app takes 1 s, the removal 1 s more, and the whole run may take 1.5 s: the time is up half way through the removal, so
        // the helper does not wait for it. Counted from after the app was ended (the old way) it would have waited for it.
        TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ElevatedUninstallJob job = new(_ => new Op([], async ct =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
            finished.TrySetResult();
        }), () => false,
            whole: TimeSpan.FromSeconds(1.5), appEnder: new SlowEnder(TimeSpan.FromSeconds(1)));
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), job));
        Assert.False(finished.Task.IsCompleted,
            "the helper waited for the removal past the whole run's time, counting it from after the app was ended");
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(45));   // the removal it left behind still ends on its own
    }

    private sealed class RecordingLog : ISupportLog, IDisposable
    {
        public List<string> Lines { get; } = [];

        public bool Closed { get; private set; }

        public void Dispose() => Closed = true;

        public void RunStarted(SupportOp op) => Lines.Add("start " + op);

        public void StepBegan(int number, int count, SupportStep name) => Lines.Add("step " + number);

        public void StepEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took) =>
            Lines.Add("step ended " + number);

        public void UndoEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took) => Lines.Add("undo " + number);

        public void RunEnded(SupportOutcome outcome, int exitCode, TimeSpan took) => Lines.Add("end " + outcome + " " + exitCode);

        public void RunEnded(SupportOutcome outcome, ElevatedWhy why, int exitCode, TimeSpan took) =>
            Lines.Add("end " + outcome + " " + exitCode + " " + why);

        public void Refused(SupportRefusal why) => Lines.Add("refused " + why);
    }

    private sealed class RefusingOp : IElevatedOperation
    {
        public string Name => "fake-remove";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
            [new ElevatedStep("Checking", _ => throw new ElevatedRefusal(ElevatedWhy.NoProxy), Checks: true)];
    }

    [Fact]
    public async Task ARemovalWhoseCheckRefusesLogsTheReasonItRefusedFor()
    {
        RecordingLog log = new();
        ElevatedUninstallJob job = new(_ => new RefusingOp(), () => true);
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env { Log = log }, job));
        Assert.Contains("end Refused 0 NoProxy", log.Lines);   // the removal still goes on (exit 0); the log says why the check refused
    }

    [Fact]
    public async Task WhenEndingTheAppUsedUpTheWholeRunsTimeTheRemovalIsNotStartedOnlyToBeCutShortAndIsLoggedAsNotFinished()
    {
        List<string> ran = [];
        RecordingLog log = new();
        ElevatedUninstallJob job = new(_ => new Op(ran), () => true, whole: TimeSpan.FromMilliseconds(200),
            appEnder: new SlowEnder(TimeSpan.FromSeconds(1)));
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env { Log = log }, job));
        Assert.Empty(ran);   // never planned, never begun
        // the app was ended: not finished, not unchanged
        Assert.Equal(["start " + SupportVocabulary.OpOf("fake-remove"), "end CouldNotFinish 0"], log.Lines);
    }

    /// <summary>An ender that notes whether the account's start value was still there when the app was ended.</summary>
    private sealed class WatchingEnder(List<string> log, Func<bool> valueThere) : IInstalledAppEnder
    {
        public int EndRunning(string appPath, TimeSpan limit)
        {
            log.Add("end, value there: " + valueThere());
            return 0;
        }
    }

    [Fact]
    public async Task TheAppsStartValueIsTakenFromTheSignedInAccountsAfterTheAppIsEndedAndOnlyWhereItStartsTheAppBesideTheHelper()
    {
        string root = @"Software\ChappaaiTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            string run = root + @"\S-1-5-21-1-2-3-1001\" + StartWithWindows.RunKeyPath;
            string other = root + @"\S-1-5-21-1-2-3-1002\" + StartWithWindows.RunKeyPath;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(run))
            {
                k.SetValue("PjTest", StartWithWindows.CommandFor(Folder + @"\Fake.App.exe"));
            }
            string choice = root + @"\S-1-5-21-1-2-3-1002\Software\Maker\App";
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(choice)) { k.SetValue("PjTest", 0); }
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(other))
            {
                k.SetValue("PjTest", StartWithWindows.CommandFor(@"C:\Elsewhere\Fake.App.exe"));
            }
            bool There(string key)
            {
                using RegistryKey? k = Registry.CurrentUser.OpenSubKey(key);
                return k?.GetValue("PjTest") is not null;
            }
            List<string> log = [];
            ElevatedUninstallJob Make() => new(_ => new Op(log), () => false,
                appEnder: new WatchingEnder(log, () => There(run)), startEntry: "PjTest",
                accounts: () => Registry.CurrentUser.OpenSubKey(root, writable: true)!,
                personal: new PersonalValues(@"Software\Maker\App", "PjTest"), lockWait: TimeSpan.Zero);

            Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env { Busy = true }, Make()));
            Assert.True(There(run));   // another helper at work: nothing is changed, this value included
            Assert.Equal(ElevatedHost.Refused, await RunAsync(Uninstall, new Env { IsAdministrator = false, UserSid = Me }, Make()));
            Assert.True(There(run));   // a refused helper changes nothing
            Assert.True(There(choice));

            Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), Make()));
            // ended first, so the app cannot write it again after it is taken
            Assert.Equal(["end, value there: True", "plan 0", "do"], log);
            Assert.False(There(run));
            Assert.True(There(other));   // another program's value under the same name is left
            Assert.False(There(choice));   // what the app kept for a person goes with it
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    /// <summary>A removal that says whether the app's service is out of the way.</summary>
    private sealed class ServiceOp(bool goes, Func<Task>? work, Action seen) : IRemovalOperation
    {
        public string Name => "fake-remove";

        public bool AppCanGo { get; private set; }

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
        [
            new ElevatedStep("Removing it", async _ =>
            {
                seen();
                AppCanGo = goes;
                if (work is not null) { await work(); }
            }, Irreversible: true),
        ];
    }

    /// <summary>
    /// What a person chose goes last, and only when nothing says that the app will stay: a removal that failed on the service leaves an app
    /// that must still find "do not check for new versions".
    /// </summary>
    [Theory]
    [InlineData("worked", true, false)]
    [InlineData("failed", true, false)]            // a file that stays does not keep the app
    [InlineData("failed", false, true)]            // the service did
    [InlineData("out-of-time", true, false)]
    [InlineData("out-of-time", false, true)]
    [InlineData("no-time", false, true)]           // ending the app took it all: nothing is known of the service
    public async Task APersonsChoicesGoLastAndStayWhenTheAppMayStay(string kind, bool goes, bool stay)
    {
        string root = @"Software\SgcTest-" + Guid.NewGuid().ToString("N")[..8];
        string choice = root + @"\S-1-5-21-1-2-3-1001\Software\Maker\App",
            run = root + @"\S-1-5-21-1-2-3-1001\" + StartWithWindows.RunKeyPath;
        TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(choice)) { k.SetValue("Check", 0); }
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(run))
            {
                k.SetValue("PjTest", StartWithWindows.CommandFor(Folder + @"\Fake.App.exe"));
            }
            bool Choice()
            {
                using RegistryKey? k = Registry.CurrentUser.OpenSubKey(choice);
                return k?.GetValue("Check") is not null;
            }
            bool Start()
            {
                using RegistryKey? k = Registry.CurrentUser.OpenSubKey(run);
                return k?.GetValue("PjTest") is not null;
            }
            List<(bool, bool)> duringTheRemoval = [];
            Func<Task>? work = kind switch
            {
                "failed" => () => throw new IOException("in use"),
                "out-of-time" => () => never.Task,
                _ => null,
            };
            ElevatedUninstallJob job = new(_ => new ServiceOp(goes, work, () => duringTheRemoval.Add((Choice(), Start()))), () => false,
                // long enough for the step to begin on a busy PC
                whole: kind switch { "out-of-time" => TimeSpan.FromSeconds(3), "no-time" => TimeSpan.FromMilliseconds(300), _ => null },
                appEnder: kind == "no-time" ? new SlowEnder(TimeSpan.FromSeconds(1)) : null, startEntry: "PjTest",
                accounts: () => Registry.CurrentUser.OpenSubKey(root, writable: true)!,
                personal: new PersonalValues(@"Software\Maker\App", "Check"));
            Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), job));
            Assert.Equal(kind == "no-time" ? [] : [(true, true)], duringTheRemoval);   // still there while the service and the files go
            Assert.Equal((stay, stay), (Choice(), Start()));
        }
        finally
        {
            never.TrySetResult();
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public async Task AJobWithNoStartValueOrWhoseAccountsCannotBeOpenedStillRemovesAndEndsWithZero()
    {
        List<string> log = [];
        ElevatedUninstallJob throwing = new(_ => new Op(log), () => false, startEntry: "PjTest",
            accounts: () => throw new UnauthorizedAccessException("no"), personal: new PersonalValues(@"Software\Maker\App", "PjTest"));
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), throwing));
        Assert.Equal(["plan 0", "do"], log);
        Assert.Null(Job().Personal);
        Assert.Null(Job().StartEntry);   // an app with no such value (Chappa'ai's helper) gives none, and nothing is looked at
    }

    [Fact]
    public async Task OnceTheLockIsLetGoAndTheLogClosedTheLockFilesAreDeletedOnceWhateverTheRemovalDid()
    {
        foreach (Func<IElevatedOperation> make in new Func<IElevatedOperation>[]
        {
            () => new Op([]),
            () => new Op([], _ => throw new IOException("the folder is in use")),
            () => new RefusingOp(),
            () => throw new InvalidOperationException("the job could not make its operation"),
        })
        {
            Env env = new() { Log = new RecordingLog() };
            Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, env, Job(make)));
            // after both: the lock is ours to delete only once it is let go
            Assert.Equal([Folder + ", locks released 1, log closed True"], env.LockFilesRemoved);
        }
    }

    [Fact]
    public async Task ARunStillGoingWhenItsTimeIsUpKeepsTheLockAndTheLogUntilTheHelperEnds()
    {
        TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
        RecordingLog log = new();
        Env late = new() { Log = log };
        Assert.Equal(ElevatedHost.Worked,
            await RunAsync(Uninstall, late, Job(() => new Op([], _ => never.Task), whole: TimeSpan.FromMilliseconds(300))));
        Assert.Equal(1, late.LocksTaken);
        Assert.Equal(0, late.LocksReleased);   // its next step could still run: no other helper may start beside it
        Assert.False(log.Closed);
        Assert.Empty(late.LockFilesRemoved);
        never.SetResult();
    }

    [Fact]
    public async Task ADeletionOfTheLockFilesThatThrowsNeverFailsTheRemoval()
    {
        Env throwing = new() { RemovalThrows = true };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, throwing, Job()));
        Assert.Single(throwing.LockFilesRemoved);
    }

    [Fact]
    public async Task AHelperThatDidNotTakeTheLockNeverDeletesItsFiles()
    {
        Env busy = new() { Busy = true };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, busy, WaitingJob([], [])));
        Assert.Empty(busy.LockFilesRemoved);   // another helper holds them

        foreach (Env refused in new[] { new Env { IsAdministrator = false, UserSid = Me },
            new Env { Problem = "folder others can change" } })
        {
            Assert.Equal(ElevatedHost.Refused, await RunAsync(Uninstall, refused, Job()));
            Assert.Empty(refused.LockFilesRemoved);   // a refused helper changes nothing
        }
    }

    [Fact]
    public async Task AnEnderThatThrowsNeverFailsTheRemovalAndARefusedHelperNeverEndsAnything()
    {
        List<string> log = [];
        ElevatedUninstallJob throwing = new(_ => new Op([]), () => false,
            appEnder: new Ender(log, new InvalidOperationException("no process list")));
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), throwing));
        Assert.Single(log);

        List<string> refused = [];
        ElevatedUninstallJob job = new(_ => new Op([]), () => false, appEnder: new Ender(refused));
        Assert.Equal(ElevatedHost.Refused, await RunAsync(Uninstall, new Env { IsAdministrator = false, UserSid = Me }, job));
        Assert.Equal(ElevatedHost.Refused, await RunAsync(Uninstall, new Env { Problem = "folder others can change" }, job));
        Assert.Equal(ElevatedHost.Refused, await RunAsync(["--pipe", ElevatedPipe.NewName(), "--op", "fake-remove"], new Env(), job));
        Assert.Empty(refused);
    }

    [Fact]
    public async Task AnOperationWhoseStopWaitsPastTheDeadlineFailsAtThatPointAndTheHelperStillEndsWithZero()
    {
        // the real removal's service stop waits through the delay it is given;
        // here a stand-in does, one second at a time, on a clock that jumps
        TimeSpan elapsed = TimeSpan.Zero;
        List<string> log = [];
        ElevatedUninstallJob job = new(_ => new Op(log, async ct =>
        {
            UninstallDeadline deadline = new(TimeSpan.FromSeconds(3), () => elapsed);
            for (int i = 0; i < 100; i++)
            {
                elapsed += TimeSpan.FromSeconds(1);
                await deadline.Delay(TimeSpan.FromMilliseconds(1), ct);
                log.Add("waited " + i);
            }
        }), () => false);
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Uninstall, new Env(), job));
        Assert.Equal(["plan 0", "do", "waited 0", "waited 1"], log);   // the third look would pass the deadline: it threw there
    }
}
