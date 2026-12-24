// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Principal;
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>
/// The helper's mode for Windows Installer's install and update (<see cref="ElevatedInstallJob"/>): only the installed helper, only as the
/// system, one fixed argument and at most one SID after it, never a failure for the install, and a time limit that cuts no step short.
/// </summary>
public sealed class ElevatedInstallTests
{
    private const string Folder = @"C:\Program Files\Fake";
    private const string Stranger = "S-1-5-21-1111111111-2222222222-3333333333-1002";
    // a real account of this fake PC that nobody is signed in to
    private const string Away = "S-1-5-21-1111111111-2222222222-3333333333-1003";
    private static readonly string Self = Folder + @"\Fake.Elevated.exe";
    private static readonly string Me = WindowsIdentity.GetCurrent().User!.Value;

    private sealed class Env : IElevatedEnvironment
    {
        public string? SelfPath { get; set; } = Self;

        public string? Problem { get; set; }

        public bool IsAdministrator { get; set; } = true;

        public string? UserSid { get; set; } = ElevatedUninstallJob.LocalSystemSid;

        // the person running the test and one more account: no other is known to this fake PC
        public bool IsRealUser(string sid) => sid == Me || sid == Away;

        public bool IsSignedIn(string sid) => sid == Me && SignedIn;

        public bool SignedIn { get; set; } = true;

        public IPipePeers Peers { get; } = new FakePeers(server: new ElevatedPeer(Me, Folder + @"\Fake.App.exe"));

        public List<string> Folders { get; } = [];

        /// <summary>How many looks at the lock find another helper holding it.</summary>
        public int BusyLooks { get; set; }

        public int LockLooks { get; private set; }

        public int LocksReleased { get; private set; }

        public int CreatingLogsOpened { get; private set; }

        public int ExistingLogsOpened { get; private set; }

        public List<string> LockFilesRemoved { get; } = [];

        public RecordingLog? Log { get; set; }

        public string? CheckFolder(string path) => Problem;

        /// <summary>Another program holds a file beside the helper.</summary>
        public bool InUse { get; set; }

        public bool AnyInUse(string path) => InUse && path == Self;

        public void SetCurrentFolder(string folder) => Folders.Add(folder);

        public ISupportLog OpenSupportLog(string folder)
        {
            CreatingLogsOpened++;
            return (ISupportLog?)Log ?? NoSupportLog.Instance;
        }

        public ISupportLog OpenExistingSupportLog(string folder)
        {
            ExistingLogsOpened++;
            return NoSupportLog.Instance;
        }

        public Exception? LockThrows { get; set; }

        public IDisposable? TakeLock(string folder)
        {
            LockLooks++;
            if (LockThrows is not null) { throw LockThrows; }
            return LockLooks <= BusyLooks ? null : new Released(this);
        }

        public void RemoveLockFiles(string folder) => LockFilesRemoved.Add(folder);

        private sealed class Released(Env env) : IDisposable
        {
            public void Dispose() => env.LocksReleased++;
        }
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

    /// <summary>An operation of three steps that says what it was given and what it did; <paramref name="during"/> runs inside each
    /// step.</summary>
    private sealed class Op(List<string> log, Action<int>? during = null, bool lastCannotBePutBack = false,
        Exception? planThrows = null) : IElevatedOperation
    {
        public string Name => "fake-ready";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
        {
            log.Add("plan " + string.Join(",", args.Select(a => a.Key + "=" + a.Value.GetString())));
            if (planThrows is not null) { throw planThrows; }
            return
            [
                Step(1, false),
                Step(2, false),
                Step(3, lastCannotBePutBack),
            ];
        }

        private ElevatedStep Step(int n, bool irreversible) => new(
            "Doing it",
            _ =>
            {
                log.Add("do " + n);
                during?.Invoke(n);
                return Task.CompletedTask;
            },
            irreversible ? null : _ =>
            {
                log.Add("undo " + n);
                return Task.CompletedTask;
            },
            Irreversible: irreversible);
    }

    /// <summary>A clock a test moves by hand.</summary>
    private sealed class Clock
    {
        public TimeSpan Now { get; set; }

        public Func<TimeSpan> Start()
        {
            TimeSpan began = Now;
            return () => Now - began;
        }
    }

    private static ElevatedInstallJob Job(List<string> log, bool keepsLog = true, Clock? clock = null, Action<int>? during = null,
        bool lastCannotBePutBack = false, Exception? planThrows = null, List<TimeSpan>? waits = null,
        TimeSpan? givesUpAfter = null)
    {
        clock ??= new Clock();
        return new ElevatedInstallJob(
            folder =>
            {
                Assert.Equal(Folder, folder);
                return new Op(log, during, lastCannotBePutBack, planThrows);
            }, () => keepsLog, givesUpAfter: givesUpAfter, clock: clock.Start,
            delay: (span, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                waits?.Add(span);
                clock.Now += span;
                return Task.CompletedTask;
            });
    }

    private static Func<string, IReadOnlyDictionary<string, IElevatedOperation>> NoOperations(List<string> asked) => folder =>
    {
        asked.Add(folder);
        return new Dictionary<string, IElevatedOperation>();
    };

    private static Task<int> RunAsync(string[] args, Env env, ElevatedInstallJob? job, List<string>? asked = null,
        ElevatedUninstallJob? uninstall = null, CancellationToken cancel = default) =>
        ElevatedEntry.RunAsync(args, NoOperations(asked ?? []), "Fake.App.exe", uninstall, job, env, cancel);

    private static string[] Install(string? sid = null) => sid is null ? [ElevatedInstallJob.Argument] : [ElevatedInstallJob.Argument, sid];

    [Fact]
    public async Task TheSystemRunsTheOneOperationInTheHelpersFolderAndTheInstallGoesOn()
    {
        List<string> log = [], asked = [];
        Env env = new();
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, Job(log), asked));
        Assert.Equal(["plan ", "do 1", "do 2", "do 3"], log);   // with no account on the command line the operation is given nothing
        Assert.Equal([Folder], env.Folders);
        Assert.Equal((1, 1), (env.LockLooks, env.LocksReleased));
        Assert.Empty(asked);   // the allowlist is never made: no operation of the pipe's can be reached this way
        Assert.Empty(env.LockFilesRemoved);   // the app stays: its lock file and log stay too
    }

    [Fact]
    public async Task TheAccountOnTheCommandLineReachesTheOperationOnlyWhenItIsAPersonsWhoIsSignedInHere()
    {
        List<string> mine = [];
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(Me), new Env(), Job(mine)));
        Assert.Equal("plan userSid=" + Me, mine[0]);

        // The system's own account (an install started by a management tool), a service's, a group's, a work-account shape the helper does
        // not act for, a person's account this PC does not know, and a real account nobody is signed in to (an administrator's whose
        // password was typed at this desk, the hidden account that approves under administrator protection):
        // the operation runs, with no account.
        foreach (string other in new[] { "S-1-5-18", "S-1-5-19", "S-1-5-32-544", "S-1-5-80-1-2-3-4-5",
            "S-1-12-1-1-2-3-4", "S-1-1-0", Stranger, Away })
        {
            List<string> log = [];
            Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(other), new Env(), Job(log)));
            Assert.Equal(["plan ", "do 1", "do 2", "do 3"], log);
        }

        List<string> signedOut = [];
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(Me), new Env { SignedIn = false }, Job(signedOut)));
        Assert.Equal("plan ", signedOut[0]);
    }

    [Fact]
    public async Task AnAccountSpeltAnotherWayThanWindowsSpellsItIsTheSameAsNone()
    {
        // Windows reads a number with noughts in front as the same account;
        // the helper passes on one spelling only, so this one names nobody
        int last = Me.LastIndexOf('-');
        string padded = string.Concat(Me.AsSpan(0, last + 1), "0", Me.AsSpan(last + 1));
        Assert.True(AppPeerRule.HasUserSidShape(padded) || Me.Length - last > 10);
        Assert.False(AppPeerRule.IsSpeltAsWindowsSpellsIt(padded));
        Assert.True(AppPeerRule.IsSpeltAsWindowsSpellsIt(Me));
        Assert.False(ElevatedInstallJob.NamesAPersonHere(new AnySpelling(), padded));
        Assert.True(ElevatedInstallJob.NamesAPersonHere(new AnySpelling(), Me));
    }

    /// <summary>A PC that knows every account and has everyone signed in: only the shape and the spelling are left to refuse one.</summary>
    private sealed class AnySpelling : IElevatedEnvironment
    {
        public string? SelfPath => Self;

        public bool IsAdministrator => true;

        public string? UserSid => ElevatedUninstallJob.LocalSystemSid;

        public IPipePeers Peers { get; } = new FakePeers(server: new ElevatedPeer(Me, Folder + @"\Fake.App.exe"));

        public string? CheckFolder(string path) => null;

        public bool IsRealUser(string sid) => true;

        public bool IsSignedIn(string sid) => true;

        public void SetCurrentFolder(string folder)
        {
        }
    }

    [Fact]
    public async Task AnEnvironmentThatCannotSayWhoIsSignedInGivesNoAccount()
    {
        // the interface's own answer, for any environment that does not say: nobody
        IElevatedEnvironment silent = new Silent();
        Assert.False(silent.IsSignedIn(Me));
        Assert.False(ElevatedInstallJob.NamesAPersonHere(silent, Me));
        await Task.CompletedTask;
    }

    private sealed class Silent : IElevatedEnvironment
    {
        public string? SelfPath => Self;

        public bool IsAdministrator => true;

        public string? UserSid => ElevatedUninstallJob.LocalSystemSid;

        public IPipePeers Peers { get; } = new FakePeers(server: new ElevatedPeer(Me, Folder + @"\Fake.App.exe"));

        public string? CheckFolder(string path) => null;

        public bool IsRealUser(string sid) => true;

        public void SetCurrentFolder(string folder)
        {
        }
    }

    [Theory]
    [InlineData("--ready-for-install", "S-1-5-21-1-2-3-4", "extra")]
    [InlineData("--ready-for-install", "not a sid")]
    [InlineData("--ready-for-install", "S-1-5-21-1-2-3-4\n")]
    [InlineData("--ready-for-install", "S-1-5-21-1-2-3-4 --op snowflake-remove")]
    [InlineData("--ready-for-install", "\"S-1-5-21-1-2-3-4\"")]
    [InlineData("--ready-for-install", "S-1-5-21-12345678901-2-3-4")]
    [InlineData("--ready-for-install", @"C:\Users\Public\x")]
    [InlineData("--READY-FOR-INSTALL")]
    [InlineData("--ready-for-install ", "S-1-5-18")]
    [InlineData("S-1-5-18", "--ready-for-install")]
    [InlineData("--ready-for-install", "--remove-for-uninstall")]
    public async Task AnyOtherCommandLineIsRefusedLikeAnyOtherAndNothingIsRun(params string[] args)
    {
        List<string> log = [], removed = [];
        Env env = new();
        ElevatedUninstallJob uninstall = new(_ => new Op(removed), () => true);
        Assert.Equal(ElevatedHost.Refused, await RunAsync(args, env, Job(log), uninstall: uninstall));
        Assert.Empty(log);
        Assert.Empty(removed);
        Assert.Equal(0, env.LockLooks);
    }

    [Fact]
    public async Task AnEmptyAccountWrittenInQuotesIsTheSameAsNone()
    {
        List<string> log = [];
        Assert.Equal(ElevatedHost.Worked, await RunAsync([ElevatedInstallJob.Argument, string.Empty], new Env(), Job(log)));
        Assert.Equal(["plan ", "do 1", "do 2", "do 3"], log);
    }

    [Fact]
    public async Task AStepThatNeverEndsIsLeftBehindAtTheLastResortAndTheInstallGoesOn()
    {
        List<string> log = [];
        using ManualResetEventSlim never = new();
        ElevatedInstallJob job = Job(log, givesUpAfter: TimeSpan.FromMilliseconds(300), during: n =>
        {
            if (n == 2) { never.Wait(TimeSpan.FromSeconds(20)); }
        });
        RecordingLog support = new();
        Env env = new() { Log = support };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, job).WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.Equal(["plan ", "do 1", "do 2"], log);
        // the run still has the lock and the log until the process ends: no other helper starts beside it
        Assert.Equal((1, 0), (env.LockLooks, env.LocksReleased));
        Assert.False(support.Closed);
        never.Set();
    }

    [Fact]
    [Trait("Tier", "Slow")]   // about ten seconds: each run waits out its own five
    public async Task SettingsThatNeverAnswerAreNoLogAndDoNotHoldUpTheInstallOrTheRemoval()
    {
        List<string> log = [];
        using ManualResetEventSlim never = new();
        bool Stuck() => never.Wait(TimeSpan.FromSeconds(60)) || true;
        Env installing = new(), removing = new();
        Task<int> install = RunAsync(Install(), installing, new ElevatedInstallJob(_ => new Op(log), Stuck));
        Task<int> removal = RunAsync([ElevatedUninstallJob.Argument], removing, null,
            uninstall: new ElevatedUninstallJob(_ => new Op([]), Stuck));
        int[] codes = await Task.WhenAll(install, removal).WaitAsync(TimeSpan.FromSeconds(40));
        Assert.All(codes, code => Assert.Equal(ElevatedHost.Worked, code));
        Assert.Equal((0, 0), (installing.CreatingLogsOpened, removing.ExistingLogsOpened));
        Assert.Equal(["plan ", "do 1", "do 2", "do 3"], log);
        never.Set();
    }

    [Fact]
    public async Task ALockThatCannotBeTakenAtAllNeverFailsTheInstall()
    {
        List<string> log = [];
        RecordingLog support = new();
        Env env = new() { LockThrows = new IOException("the lock file cannot be made"), Log = support };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, Job(log)));
        Assert.Empty(log);
        Assert.Equal(["refused Unexpected"], support.Lines);
    }

    [Fact]
    public async Task BeingToldToStopWhileWaitingForTheLockRunsNothing()
    {
        List<string> log = [];
        using CancellationTokenSource stop = new();
        stop.Cancel();
        Env env = new() { BusyLooks = int.MaxValue };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, Job(log), cancel: stop.Token));
        Assert.Empty(log);
        Assert.Equal(1, env.LockLooks);
    }

    [Fact]
    public async Task AFileThatIsHeldLeavesTheJobToTheAppsOwnButtonAndTheInstallGoesOn()
    {
        List<string> log = [];
        Env env = new() { InUse = true, Log = new RecordingLog() };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, Job(log)));   // never fails the install
        Assert.Empty(log);
        Assert.Equal(0, env.LockLooks);
        Assert.Contains(nameof(SupportRefusal.FilesInUse), Assert.Single(env.Log.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AHelperWhoseAppGivesNoSuchJobRefusesTheArgument()
    {
        Env env = new();
        Assert.Equal(ElevatedHost.Refused, await RunAsync(Install(), env, job: null));
        Assert.Equal(ElevatedHost.Refused, await RunAsync(Install(Me), env, job: null));
        Assert.Equal(0, env.LockLooks);
        Assert.Equal(0, env.CreatingLogsOpened);
    }

    [Fact]
    public async Task OnlyTheSystemMayStartItNotEvenAnAdministrator()
    {
        foreach (string? account in new[] { Me, Stranger, "S-1-5-19", "S-1-5-20", "S-1-5-32-544", null })
        {
            List<string> log = [];
            Env env = new() { UserSid = account };
            Assert.Equal(ElevatedHost.Refused, await RunAsync(Install(Me), env, Job(log)));
            Assert.Empty(log);
            Assert.Equal((0, 0), (env.LockLooks, env.CreatingLogsOpened));   // nothing is written anywhere either
        }
    }

    [Theory]
    [InlineData("no-path")]
    [InlineData("relative-path")]
    [InlineData("folder-others-can-change")]
    [InlineData("not-administrator")]
    public async Task ItDoesNothingAndWritesNothingUnlessItIsTheInstalledHelperWithAdministratorRights(string what)
    {
        Env env = new();
        switch (what)
        {
            case "no-path":
                env.SelfPath = null;
                break;
            case "relative-path":
                env.SelfPath = @"Fake\Fake.Elevated.exe";
                break;
            case "folder-others-can-change":
                env.Problem = "others can change this folder";
                break;
            default:
                env.IsAdministrator = false;
                break;
        }
        List<string> log = [];
        Assert.Equal(ElevatedHost.Refused, await RunAsync(Install(), env, Job(log)));
        Assert.Empty(log);
        Assert.Empty(env.Folders);
        Assert.Equal((0, 0), (env.LockLooks, env.CreatingLogsOpened));
    }

    [Fact]
    public async Task ItWaitsForAnotherHelperToFinishThenRuns()
    {
        List<string> log = [];
        List<TimeSpan> waits = [];
        Env env = new() { BusyLooks = 5 };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, Job(log, waits: waits)));
        Assert.Equal(["plan ", "do 1", "do 2", "do 3"], log);
        Assert.Equal(5, waits.Count);
        Assert.All(waits, w => Assert.Equal(ElevatedInstallJob.LockLook, w));
        Assert.Equal(1, env.LocksReleased);
    }

    [Fact]
    public async Task AHelperThatIsStillAtWorkAfterTheWaitIsNotInterruptedAndTheInstallGoesOn()
    {
        List<string> log = [];
        List<TimeSpan> waits = [];
        RecordingLog support = new();
        Env env = new() { BusyLooks = int.MaxValue, Log = support };
        ElevatedInstallJob job = Job(log, waits: waits);
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, job));
        Assert.Empty(log);
        Assert.Equal(["refused Busy"], support.Lines);
        Assert.True(support.Closed);
        Assert.True(waits.Aggregate(TimeSpan.Zero, (a, b) => a + b) <= job.LockWait);   // the wait has an end
        Assert.True(waits.Count > 100);
    }

    [Fact]
    public async Task ASlowRunIsCarriedThroughAndNeverPutBackPartWay()
    {
        List<string> log = [];
        Clock clock = new();
        RecordingLog support = new();
        // every step is slow, and the lock was waited for first: the steps done are never undone for the time they took
        ElevatedInstallJob job = Job(log, clock: clock, during: _ => clock.Now += TimeSpan.FromMinutes(2));
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), new Env { Log = support, BusyLooks = 100 }, job));
        Assert.Equal(["plan ", "do 1", "do 2", "do 3"], log);
        Assert.Equal("end Worked 0 None", support.Lines[^1]);
    }

    [Fact]
    public async Task TheLogIsMadeWhenThePersonKeepsOneAndNamesTheRun()
    {
        List<string> log = [];
        RecordingLog support = new();
        Env env = new() { Log = support };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, Job(log)));
        Assert.Equal((1, 0), (env.CreatingLogsOpened, env.ExistingLogsOpened));
        Assert.Equal("start Other", support.Lines[0]);   // a made-up operation of this test; the real one is on the vocabulary's list
        Assert.Equal("end Worked 0 None", support.Lines[^1]);
        Assert.True(support.Closed);
    }

    [Fact]
    public async Task NothingIsWrittenWhenThePersonKeepsNoLog()
    {
        List<string> log = [];
        Env env = new() { Log = new RecordingLog() };
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), env, Job(log, keepsLog: false)));
        Assert.Equal(0, env.CreatingLogsOpened);
        Assert.Empty(env.Log.Lines);
        Assert.Equal(["plan ", "do 1", "do 2", "do 3"], log);

        Env unknown = new() { Log = new RecordingLog() };
        ElevatedInstallJob job = new(_ => new Op(log), () => throw new IOException("the settings cannot be read"));
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), unknown, job));
        Assert.Equal(0, unknown.CreatingLogsOpened);   // not known: nothing is written on a guess
    }

    [Fact]
    public async Task WhateverTheOperationMeetsTheInstallIsNeverFailed()
    {
        foreach (Exception thrown in new Exception[] { new ArgumentException("not understood"),
            new InvalidOperationException("odd records"), new UnauthorizedAccessException("no") })
        {
            RecordingLog support = new();
            Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), new Env { Log = support }, Job([], planThrows: thrown)));
            Assert.StartsWith("end ", support.Lines[^1], StringComparison.Ordinal);
        }
        RecordingLog failed = new();
        ElevatedInstallJob job = Job([], during: n => { if (n == 2) { throw new IOException("a step failed"); } });
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), new Env { Log = failed }, job));
        Assert.Contains("undo 1", failed.Lines);
        Assert.Equal("end PutBack 0 None", failed.Lines[^1]);

        RecordingLog noOperation = new();
        ElevatedInstallJob broken = new(_ => throw new InvalidOperationException("the operation could not be made"), () => true);
        Assert.Equal(ElevatedHost.Worked, await RunAsync(Install(), new Env { Log = noOperation }, broken));
        Assert.Equal(["refused Unexpected"], noOperation.Lines);
        Assert.True(noOperation.Closed);
    }

    [Fact]
    public async Task TheRemovalsArgumentStillRunsTheRemovalAndNeverTheInstallsJob()
    {
        List<string> ready = [], removed = [];
        ElevatedUninstallJob uninstall = new(_ => new Op(removed), () => true);
        Assert.Equal(ElevatedHost.Worked, await RunAsync([ElevatedUninstallJob.Argument], new Env(), Job(ready), uninstall: uninstall));
        Assert.Empty(ready);
        Assert.NotEmpty(removed);
    }

    [Fact]
    public void TheOperationAndItsStepsAreNamedInTheLog()
    {
        Assert.Equal(SupportOp.SnowflakeInstall, SupportVocabulary.OpOf(SupportVocabulary.InstallOperationName));
        Assert.Equal(SupportStep.KeepStop, SupportVocabulary.StepOf("Keeping sharing as you left it"));
        Assert.Equal(SupportStep.SetWhoMayStart, SupportVocabulary.StepOf("Setting who may start and stop it"));
        Assert.Equal(SupportStep.LeaveStopped, SupportVocabulary.StepOf("Leaving it stopped until you start it"));
        Assert.Equal(SupportStep.MakeReady, SupportVocabulary.StepOf("Getting it ready to start"));
        Assert.Equal(SupportStep.ClearLeftService, SupportVocabulary.StepOf("Clearing the sharing left in Windows"));
        Assert.Equal(SupportStep.RepairSettings, SupportVocabulary.StepOf("Repairing the settings"));
        Assert.Equal(SupportStep.ResetSettings, SupportVocabulary.StepOf("Resetting the settings"));
        Assert.Equal(SupportStep.SwitchOn, SupportVocabulary.StepOf("Switching sharing on"));
        foreach (SupportStep step in new[] { SupportStep.KeepStop, SupportStep.SetWhoMayStart, SupportStep.LeaveStopped,
            SupportStep.MakeReady, SupportStep.ClearLeftService, SupportStep.RepairSettings,
            SupportStep.ResetSettings, SupportStep.SwitchOn })
        {
            Assert.Equal(step, SupportVocabulary.StepOf(SupportVocabulary.SentenceOf(step)));
        }
    }
}
