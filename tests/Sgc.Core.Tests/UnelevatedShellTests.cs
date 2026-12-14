// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// The family's one way to start something as the person signed in (sgc-labs/PuddleJumper#183): elevated, only through the desktop's shell, never with the
/// caller's rights; on a single-threaded worker, waited on no longer than the shared wait; a program in its own folder; a result for every way it can end.
/// </summary>
public sealed class UnelevatedShellTests
{
    private const string Program = @"C:\Program Files\Sample App\current\SampleApp.exe";

    /// <summary>A stand-in desktop shell that writes down what it was asked, on which kind of thread, and can be missing, refuse or hang.</summary>
    private sealed class FakeDesktop : IDesktopShell
    {
        public readonly object Shell = new();
        public bool Missing { get; init; }
        public Exception? Refuses { get; init; }
        public ManualResetEventSlim? HoldFind { get; init; }
        public ManualResetEventSlim? HoldExecute { get; init; }
        public ConcurrentQueue<string> Calls { get; } = new();

        public object? Find()
        {
            Calls.Enqueue("find " + Thread.CurrentThread.GetApartmentState());
            HoldFind?.Wait(TimeSpan.FromSeconds(30));
            return Missing ? null : Shell;
        }

        public void AllowForeground(object shell) => Calls.Enqueue("allow " + (shell == Shell));

        public void Execute(object shell, string file, string arguments, string directory, bool unseen)
        {
            Calls.Enqueue($"execute {file}|{arguments}|{directory}" + (unseen ? "|unseen" : string.Empty));
            HoldExecute?.Wait(TimeSpan.FromSeconds(30));
            if (Refuses is { } e) { throw e; }
        }

        public void Release(object shell) => Calls.Enqueue("release");
    }

    private sealed class FakePlain
    {
        public ConcurrentQueue<string> Calls { get; } = new();
        public Exception? Throws { get; init; }

        public void Start(string file, string arguments, string directory)
        {
            Calls.Enqueue($"plain {file}|{arguments}|{directory} {Thread.CurrentThread.GetApartmentState()}");
            if (Throws is { } e) { throw e; }
        }
    }

    private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);

    [Fact]
    public void ElevatedItGoesOnlyThroughTheDesktopsShellOnASingleThreadedWorkerAndLetsItComeToTheFront()
    {
        FakeDesktop desktop = new();
        FakePlain plain = new();
        ShellStartResult result = UnelevatedShell.Start(Program, "--hello", null, elevated: true, desktop, plain.Start, Long);
        Assert.Equal(ShellStartOutcome.Started, result.Outcome);
        Assert.True(result.Started);
        // the right to come to the front is passed before the start, and the shell is let go of after it
        Assert.Equal(["find STA", "allow True", $@"execute {Program}|--hello|C:\Program Files\Sample App\current", "release"], desktop.Calls);
        Assert.Empty(plain.Calls);
    }

    [Fact]
    public void NotElevatedItIsAnOrdinaryStartWithThisProcesssOwnUnelevatedToken()
    {
        FakeDesktop desktop = new();
        FakePlain plain = new();
        ShellStartResult result = UnelevatedShell.Start(Program, "", null, elevated: false, desktop, plain.Start, Long);
        Assert.Equal(ShellStartOutcome.Started, result.Outcome);
        Assert.Equal([$@"plain {Program}||C:\Program Files\Sample App\current STA"], plain.Calls);
        Assert.Empty(desktop.Calls);
    }

    [Fact]
    public void ATokenWindowsWillNotDescribeCountsAsElevated()
    {
        Assert.True(UnelevatedShell.MustUseDesktop(null));
        Assert.True(UnelevatedShell.MustUseDesktop(new ProcessToken(ProcessToken.TypeFull, true)));
        Assert.True(UnelevatedShell.MustUseDesktop(new ProcessToken(ProcessToken.TypeDefault, true)));   // the built-in Administrator, or User Account Control off
        Assert.False(UnelevatedShell.MustUseDesktop(new ProcessToken(ProcessToken.TypeLimited, false)));
        Assert.False(UnelevatedShell.MustUseDesktop(new ProcessToken(ProcessToken.TypeDefault, false)));   // a standard account
    }

    [Fact]
    public void WithNoDesktopShellNothingIsStartedAndNeverWithTheCallersRights()
    {
        FakeDesktop desktop = new() { Missing = true };
        FakePlain plain = new();
        ShellStartResult result = UnelevatedShell.Start(Program, "", null, elevated: true, desktop, plain.Start, Long);
        Assert.Equal(ShellStartOutcome.NoDesktopShell, result.Outcome);
        Assert.False(result.Started);
        Assert.Equal(["find STA"], desktop.Calls);
        Assert.Empty(plain.Calls);
    }

    [Theory]
    [InlineData(typeof(COMException))]
    [InlineData(typeof(System.Reflection.TargetInvocationException))]
    [InlineData(typeof(InvalidCastException))]
    [InlineData(typeof(MissingMethodException))]
    public void AShellThatRefusesIsANoAndNothingElseIsTried(Type refusal)
    {
#pragma warning disable CA2201   // the shell's no, as COM gives it
        Exception e = refusal == typeof(System.Reflection.TargetInvocationException) ? new System.Reflection.TargetInvocationException(new COMException("no"))
            : (Exception)Activator.CreateInstance(refusal, "no")!;
#pragma warning restore CA2201
        FakeDesktop desktop = new() { Refuses = e };
        FakePlain plain = new();
        ShellStartResult result = UnelevatedShell.Start(Program, "", null, elevated: true, desktop, plain.Start, Long);
        Assert.Equal(ShellStartOutcome.Refused, result.Outcome);
        Assert.Contains(refusal.Name, result.Detail, StringComparison.Ordinal);
        Assert.Equal("release", desktop.Calls.Last());   // let go of, even after a no
        Assert.Empty(plain.Calls);
    }

    [Fact]
    public void AnOrdinaryStartThatFailsIsANo()
    {
        FakePlain plain = new() { Throws = new System.ComponentModel.Win32Exception(2) };
        ShellStartResult result = UnelevatedShell.Start(Program, "", null, elevated: false, new FakeDesktop(), plain.Start, Long);
        Assert.Equal(ShellStartOutcome.Refused, result.Outcome);
    }

    [Fact]
    public void AShellThatDoesNotAnswerBeforeTheHandOverIsNoAnswerAndNeverStartsLate()
    {
        using ManualResetEventSlim hold = new(false);
        FakeDesktop desktop = new() { HoldFind = hold };
        ShellStartResult result = UnelevatedShell.Start(Program, "", null, elevated: true, desktop, new FakePlain().Start, TimeSpan.FromMilliseconds(200));
        Assert.Equal(ShellStartOutcome.NoAnswer, result.Outcome);
        Assert.False(result.Started);
        hold.Set();   // the shell answers after the caller stopped waiting: the start it was told would not happen does not
        Assert.True(SpinWait.SpinUntil(() => desktop.Calls.Contains("release"), TimeSpan.FromSeconds(10)));
        Assert.DoesNotContain(desktop.Calls, c => c.StartsWith("execute", StringComparison.Ordinal));
    }

    [Fact]
    public void AStartHandedOverThatHasNotComeBackIsTimedOutNotAFailure()
    {
        using ManualResetEventSlim hold = new(false);
        FakeDesktop desktop = new() { HoldExecute = hold };
        ShellStartResult result = UnelevatedShell.Start(Program, "", null, elevated: true, desktop, new FakePlain().Start, TimeSpan.FromMilliseconds(200));
        Assert.Equal(ShellStartOutcome.TimedOut, result.Outcome);   // it may still start: the result does not say it did not
        Assert.Contains("may still start", result.Detail, StringComparison.Ordinal);
        hold.Set();
        Assert.True(SpinWait.SpinUntil(() => desktop.Calls.Contains("release"), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void TheWaitIsTheFamilysOneTenSeconds() => Assert.Equal(TimeSpan.FromSeconds(10), UnelevatedShell.Wait);

    [Theory]
    [InlineData(Program, null, @"C:\Program Files\Sample App\current")]   // a program starts in its own folder
    [InlineData(Program, @"D:\Elsewhere", @"D:\Elsewhere")]   // unless the caller names one
    [InlineData("https://www.example.org/page", null, "")]   // a web page has no folder
    [InlineData("ms-settings:appsfeatures", null, "")]   // nor a Settings page
    [InlineData("SampleApp.exe", null, "")]   // nor a name that is not a full path
    [InlineData("", null, "")]
    public void AProgramStartsInItsOwnFolderAndAPageInNone(string target, string? given, string folder) =>
        Assert.Equal(folder, UnelevatedShell.DirectoryFor(target, given));

    [Fact]
    public void TheWorkingFolderReachesTheShell()
    {
        FakeDesktop desktop = new();
        _ = UnelevatedShell.Start("ms-settings:windowsupdate", "", null, elevated: true, desktop, new FakePlain().Start, Long);
        Assert.Contains("execute ms-settings:windowsupdate||", desktop.Calls);
    }

    [Fact]
    public void ThisProcesssTokenCanBeRead()
    {
        ProcessToken? token = ProcessToken.OfThisProcess();
        Assert.NotNull(token);
        Assert.InRange(token.Value.ElevationType, ProcessToken.TypeDefault, ProcessToken.TypeLimited);
        Assert.False(token.Value.ElevationType == ProcessToken.TypeLimited && token.Value.Elevated);   // the person's own half is never elevated
    }

    [Fact]
    public void OnlySOkFromTheShellCountsAsStarted()
    {
        DesktopShell.ThrowUnlessStarted(0);
        Assert.Throws<InvalidOperationException>(() => DesktopShell.ThrowUnlessStarted(1));   // S_FALSE: the shell did not start it
        Assert.Throws<InvalidOperationException>(() => DesktopShell.ThrowUnlessStarted(unchecked((int)0x80004005)));
    }

    [Fact]
    public void AStartWithNoWindowGoesTheSameWayAndAsksForNothingToComeToTheFront()
    {
        FakeDesktop desktop = new();
        FakePlain plain = new();
        ShellStartResult result = UnelevatedShell.Start(Program, "--save", null, elevated: true, desktop, plain.Start, Long, unseen: true);
        Assert.Equal(ShellStartOutcome.Started, result.Outcome);
        Assert.Equal(["find STA", $@"execute {Program}|--save|C:\Program Files\Sample App\current|unseen", "release"], desktop.Calls);
        Assert.Empty(plain.Calls);
    }

    // an ordinary start cannot promise to show nothing: asking it to is a mistake in the caller
    [Fact]
    public void AStartWithNoWindowNeedsTheDesktopShell() =>
        Assert.Throws<ArgumentException>(() => UnelevatedShell.Start(Program, "--save", null, elevated: false, new FakeDesktop(), new FakePlain().Start, Long, unseen: true));

    [Fact]
    public void TheRealDesktopShellIsFoundWhenExplorerRuns()
    {
        if (System.Diagnostics.Process.GetProcessesByName("explorer").Length == 0) { return; }   // a session with no desktop shell (a build server's)
        string? found = null;
        Thread sta = new(() =>
        {
            // the real chain, up to the shell object
            object? shell = DesktopShell.Instance.Find();
            found = shell is DesktopShell.IShellDispatch2 ? "shell" : "none";
            if (shell is not null) { DesktopShell.Instance.Release(shell); }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        Assert.True(sta.Join(TimeSpan.FromSeconds(30)));
        Assert.Equal("shell", found);
        // and it takes a start: rundll32 with nothing to run ends at once and shows nothing
        ShellStartResult result = UnelevatedShell.ThroughDesktop(Path.Combine(Environment.SystemDirectory, "rundll32.exe"), "", "");
        Assert.Equal(ShellStartOutcome.Started, result.Outcome);
        // and one asked for with no window
        Assert.Equal(ShellStartOutcome.Started, UnelevatedShell.ThroughDesktopUnseen(Path.Combine(Environment.SystemDirectory, "rundll32.exe"), "").Outcome);
    }
}
