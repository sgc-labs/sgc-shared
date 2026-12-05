// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Sgc.Core.Tests;

/// <summary>A call that may block, given a time limit (sgc-labs/sgc-shared#30), and the permissions read that sizes its buffer again when they grow.</summary>
public sealed class TimeLimitTests
{
    [Fact]
    public void ACallThatFinishesInTimeGivesItsResult()
    {
        Assert.True(TimeLimit.TryRun(() => 42, TimeSpan.FromSeconds(30), CancellationToken.None, out int result));
        Assert.Equal(42, result);
    }

    [Fact]
    public void ACallThatDoesNotFinishInTimeGivesFalseWithoutWaitingForIt()
    {
        using ManualResetEventSlim neverAnswers = new();
        Stopwatch took = Stopwatch.StartNew();
        Assert.False(TimeLimit.TryRun(() => { neverAnswers.Wait(TimeSpan.FromSeconds(20)); return 1; }, TimeSpan.FromMilliseconds(200), CancellationToken.None, out int result));
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(10), $"waited {took.Elapsed} for a call that was given 200 ms");
        Assert.Equal(0, result);
        neverAnswers.Set();
    }

    [Fact]
    public void AnErrorThrownInTimeIsThrownAsItselfNotWrapped()
    {
        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() =>
            TimeLimit.TryRun<int>(() => throw new InvalidOperationException("the service manager said no"), TimeSpan.FromSeconds(30), CancellationToken.None, out _));
        Assert.Equal("the service manager said no", thrown.Message);
    }

    [Fact]
    public void ACancelledWaitThrowsAndLeavesTheCallRunning()
    {
        using ManualResetEventSlim release = new();
        using CancellationTokenSource cancel = new();
        cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => TimeLimit.TryRun(() => { release.Wait(TimeSpan.FromSeconds(20)); return 1; }, TimeSpan.FromSeconds(30), cancel.Token, out _));
        release.Set();
    }

    [Fact]
    public void AnErrorThrownAfterTheTimeRanOutIsObserved()
    {
        // A late error that nothing looks at would reach TaskScheduler.UnobservedTaskException when the task is collected.
        bool unobserved = false;
        void Seen(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            if (e.Exception.InnerExceptions.Any(x => x.Message == "late, after the time ran out (TimeLimitTests)")) { unobserved = true; }
        }
        TaskScheduler.UnobservedTaskException += Seen;
        try
        {
            using ManualResetEventSlim release = new();
            using ManualResetEventSlim thrown = new();
            RunOutOfTime(release, thrown);
            release.Set();
            Assert.True(thrown.Wait(TimeSpan.FromSeconds(30)), "the late call never finished");
            Thread.Sleep(200);   // the watch runs as the task ends
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            Assert.False(unobserved, "an error thrown after the time ran out was left unobserved");
        }
        finally { TaskScheduler.UnobservedTaskException -= Seen; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]   // so no local keeps the task alive for the collection above
    private static void RunOutOfTime(ManualResetEventSlim release, ManualResetEventSlim thrown) =>
        Assert.False(TimeLimit.TryRun<int>(() =>
        {
            release.Wait(TimeSpan.FromSeconds(20));
            try { throw new InvalidOperationException("late, after the time ran out (TimeLimitTests)"); }
            finally { thrown.Set(); }
        }, TimeSpan.FromMilliseconds(100), CancellationToken.None, out _));

    private static SafeFs.SecurityRead Fake(params (bool ok, uint needed, int error)[] calls)
    {
        int next = 0;
        return (byte[]? buffer, uint length, out uint needed) =>
        {
            (bool ok, uint want, int error) = calls[next++];
            needed = want;
            Marshal.SetLastPInvokeError(error);
            return ok;
        };
    }

    [Fact]
    public void PermissionsThatGrowOnceAreReadOnTheSecondTry()
    {
        byte[] read = SafeFs.ReadSecurity(Fake((false, 20, 122), (false, 0, 122), (false, 28, 122), (true, 0, 0)));
        Assert.Equal(28, read.Length);
    }

    [Fact]
    public void PermissionsThatKeepGrowingGiveUpAfterThreeTriesAndSayWhy()
    {
        var calls = Enumerable.Repeat((false, 20u, 122), SafeFs.SecurityReadTries * 2).ToArray();
        IOException e = Assert.Throws<IOException>(() => SafeFs.ReadSecurity(Fake(calls)));
        Assert.Equal(122, Assert.IsType<Win32Exception>(e.InnerException).NativeErrorCode);
    }

    [Fact]
    public void AReadThatFailsForAnotherReasonIsNotTriedAgainAndSaysWhy()
    {
        IOException sizing = Assert.Throws<IOException>(() => SafeFs.ReadSecurity(Fake((false, 0, 5))));
        Assert.Equal(5, Assert.IsType<Win32Exception>(sizing.InnerException).NativeErrorCode);
        IOException reading = Assert.Throws<IOException>(() => SafeFs.ReadSecurity(Fake((false, 20, 122), (false, 0, 6))));
        Assert.Equal(6, Assert.IsType<Win32Exception>(reading.InnerException).NativeErrorCode);
    }
}
