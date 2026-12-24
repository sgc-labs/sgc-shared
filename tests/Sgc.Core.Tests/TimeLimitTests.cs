// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Sgc.Core.Tests;

/// <summary>A call that may block, given a time limit, and the permissions read that sizes its buffer again when they grow.</summary>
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
        Assert.False(TimeLimit.TryRun(() =>
        {
            neverAnswers.Wait(TimeSpan.FromSeconds(20));
            return 1;
        }, TimeSpan.FromMilliseconds(200), CancellationToken.None, out int result));
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(10), $"waited {took.Elapsed} for a call that was given 200 ms");
        Assert.Equal(0, result);
        neverAnswers.Set();
    }

    [Fact]
    public void AnErrorThrownInTimeIsThrownAsItselfNotWrapped()
    {
        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() =>
            TimeLimit.TryRun<int>(() => throw new InvalidOperationException("the service manager said no"), TimeSpan.FromSeconds(30),
                CancellationToken.None, out _));
        Assert.Equal("the service manager said no", thrown.Message);
    }

    [Fact]
    public void ACancelledWaitThrowsAndLeavesTheCallRunning()
    {
        using ManualResetEventSlim release = new();
        using CancellationTokenSource cancel = new();
        cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => TimeLimit.TryRun(() =>
        {
            release.Wait(TimeSpan.FromSeconds(20));
            return 1;
        }, TimeSpan.FromSeconds(30), cancel.Token, out _));
        release.Set();
    }

    [Fact]
    public void AnErrorThrownAfterTheTimeRanOutIsObserved()
    {
        // An unobserved late error reaches TaskScheduler.UnobservedTaskException when the task is collected.
        // The unwatched control task proves a collection ran, so an uncollected late task cannot pass unseen.
        bool unobserved = false, control = false;
        void Seen(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            if (e.Exception.InnerExceptions.Any(x => x.Message == "late, after the time ran out (TimeLimitTests)")) { unobserved = true; }
            if (e.Exception.InnerExceptions.Any(x => x.Message == "the unwatched control (TimeLimitTests)")) { control = true; }
        }
        TaskScheduler.UnobservedTaskException += Seen;
        try
        {
            using ManualResetEventSlim release = new();
            using ManualResetEventSlim thrown = new();
            RunOutOfTime(release, thrown);
            release.Set();
            Assert.True(thrown.Wait(TimeSpan.FromSeconds(30)), "the late call never finished");
            StartUnwatched();
            for (int round = 0, after = 0; round < 300 && after < 3; round++)
            {
                Thread.Sleep(100);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                if (control) { after++; }   // a few more rounds, so the late task, which ended first, is surely collected too
            }
            Assert.True(control,
                "the unwatched control was never reported, so this run could not tell whether the late error was observed");
            Assert.False(unobserved, "an error thrown after the time ran out was left unobserved");
        }
        finally { TaskScheduler.UnobservedTaskException -= Seen; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StartUnwatched()
    {
        using ManualResetEventSlim ended = new();
        _ = Task.Run(() =>
        {
            try { throw new InvalidOperationException("the unwatched control (TimeLimitTests)"); }
            finally { ended.Set(); }
        });
        ended.Wait(TimeSpan.FromSeconds(30));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]   // so no local keeps the task alive for the collection above
    private static void RunOutOfTime(ManualResetEventSlim release, ManualResetEventSlim thrown) =>
        Assert.False(TimeLimit.TryRun<int>(() =>
        {
            release.Wait(TimeSpan.FromSeconds(20));
            try { throw new InvalidOperationException("late, after the time ran out (TimeLimitTests)"); }
            finally { thrown.Set(); }
        }, TimeSpan.FromMilliseconds(100), CancellationToken.None, out _));

    private static SafeFs.SecurityRead Fake(params (bool ok, uint needed, int error)[] calls) => Fake(new int[1], calls);

    /// <summary>A fake read that answers the calls in order and counts them in <paramref name="made"/>[0].</summary>
    private static SafeFs.SecurityRead Fake(int[] made, params (bool ok, uint needed, int error)[] calls)
    {
        return (byte[]? buffer, uint length, out uint needed) =>
        {
            (bool ok, uint want, int error) = calls[made[0]++];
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
        var calls = Enumerable.Repeat((false, 20u, 122), (SafeFs.SecurityReadTries + 1) * 2).ToArray();
        int[] made = new int[1];
        IOException e = Assert.Throws<IOException>(() => SafeFs.ReadSecurity(Fake(made, calls)));
        Assert.Equal(122, Assert.IsType<Win32Exception>(e.InnerException).NativeErrorCode);
        Assert.Equal(3, SafeFs.SecurityReadTries);
        Assert.Equal(SafeFs.SecurityReadTries * 2, made[0]);   // each try sizes, then reads: not one fewer, not one more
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
