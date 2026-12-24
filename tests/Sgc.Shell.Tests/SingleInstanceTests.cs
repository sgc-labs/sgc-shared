// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Security.Principal;
using Sgc.Core;
using Sgc.Shell;

namespace Sgc.Shell.Tests;

/// <summary>One copy at a time, a second copy waking the first one's window, and the app's setup asking the first copy to close.</summary>
public sealed class SingleInstanceTests
{
    // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(45);

    private static string Name() => "SGCLabsTest" + Guid.NewGuid().ToString("N");

    [Fact]
    public void TheFirstCopyGetsTheLockAndASecondGetsNoneAndWakesTheFirst()
    {
        string name = Name();
        using ManualResetEventSlim woken = new();
        using SingleInstance? first = SingleInstance.TryAcquire(name, woken.Set);
        Assert.NotNull(first);
        Assert.False(woken.IsSet);
        Assert.Null(SingleInstance.TryAcquire(name, () => { }));   // the second copy: no lock
        Assert.True(woken.Wait(Late), "the first copy was asked to show itself");
    }

    [Fact]
    public void ASecondCopyPassesOnItsRightToComeForwardBeforeItWakesTheFirst()
    {
        string name = Name();
        using ManualResetEventSlim woken = new();
        List<bool> passed = [];
        SingleInstance.AllowForTest = process =>
        {
            Assert.Equal(uint.MaxValue, process);                      // any program: the first copy's own process is not known
            passed.Add(woken.Wait(TimeSpan.FromMilliseconds(200)));
            return true;
        };
        try
        {
            using SingleInstance? first = SingleInstance.TryAcquire(name, woken.Set);
            Assert.NotNull(first);
            Assert.Empty(passed);                                      // the first copy passes nothing on
            Assert.Null(SingleInstance.TryAcquire(name, () => { }));
            Assert.False(Assert.Single(passed), "the first copy was woken before it could come forward");
            Assert.True(woken.Wait(Late));
        }
        finally { SingleInstance.AllowForTest = null; }
    }

    [Fact]
    public void AskingTwiceWakesTheFirstTwice()
    {
        string name = Name();
        using SemaphoreSlim woken = new(0);
        using SingleInstance? first = SingleInstance.TryAcquire(name, () => woken.Release());
        Assert.NotNull(first);
        Assert.Null(SingleInstance.TryAcquire(name, () => { }));
        Assert.True(woken.Wait(Late));
        Assert.Null(SingleInstance.TryAcquire(name, () => { }));
        Assert.True(woken.Wait(Late));
    }

    [Fact]
    public void ASecondCopyThatArrivesBeforeTheFirstListensStillWakesIt()
    {
        string name = Name();
        using ManualResetEventSlim woken = new();
        bool secondGotNone = false;
        using SingleInstance? first = SingleInstance.TryAcquire(name, woken.Set, onCloseRequested: null, locked: () =>
        {
            // the lock is taken and the first copy is not listening yet: the second copy comes now, on a thread of its own
            Thread second = new(() => secondGotNone = SingleInstance.TryAcquire(name, () => { }) is null);
            second.Start();
            Assert.True(second.Join(Late));
        });
        Assert.NotNull(first);
        Assert.True(secondGotNone);
        Assert.True(woken.Wait(Late), "the signal waited for the first copy to listen");
    }

    [Fact]
    public void AfterTheFirstCopyEndsANewOneGetsTheLock()
    {
        string name = Name();
        SingleInstance? first = SingleInstance.TryAcquire(name, () => { });
        Assert.NotNull(first);
        first.Dispose();
        first.Dispose();   // twice is harmless
        using SingleInstance? again = SingleInstance.TryAcquire(name, () => { });
        Assert.NotNull(again);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LettingGoWaitsForAnAnswerThatIsStillRunning(bool close)
    {
        string name = Name();
        using ManualResetEventSlim running = new(), goOn = new();
        bool answered = false;
        void Answer()
        {
            running.Set();
            _ = goOn.Wait(Late);
            Thread.Sleep(50);
            answered = true;
        }
        SingleInstance? first = null;
        using ManualResetEventSlim letGo = new();
        Thread owner = new(() =>
        {
            first = SingleInstance.TryAcquire(name, close ? () => { } : Answer, close ? Answer : () => { });
            _ = running.Wait(Late);
            first!.Dispose();
            letGo.Set();
        });
        owner.Start();
        Assert.True(SpinWait.SpinUntil(() => first is not null, Late));
        using IDisposable? sent = close ? new AppCloseSignal(name).Send() : null;
        if (!close) { Assert.Null(SingleInstance.TryAcquire(name, () => { })); }
        Assert.True(running.Wait(Late));
        Assert.False(letGo.Wait(TimeSpan.FromMilliseconds(300)), "it let go while an answer was running");
        goOn.Set();
        Assert.True(owner.Join(Late));
        Assert.True(answered);
    }

    [Fact]
    public void ACopyThatLetsGoWhileAnotherStillHasTheLockOpenLeavesItFreeForTheNext()
    {
        // a copy handing over to a new version lets go while a second copy,
        // between opening the lock and giving up, still has it open (the hand-over)
        string name = Name();
        SingleInstance? first = SingleInstance.TryAcquire(name, () => { });
        Assert.NotNull(first);
        using Mutex lingering = Mutex.OpenExisting(@"Local\" + name);
        first.Dispose();
        SingleInstance? next = null;
        // the next copy: another thread, as the lock's owner is a thread
        Thread other = new(() => next = SingleInstance.TryAcquire(name, () => { }));
        other.Start();
        Assert.True(other.Join(Late));
        Assert.NotNull(next);
        Thread release = new(() => next!.Dispose());
        release.Start();
        Assert.True(release.Join(Late));
    }

    [Fact]
    public void DifferentAppsDoNotBlockEachOther()
    {
        using SingleInstance? a = SingleInstance.TryAcquire(Name(), () => { });
        using SingleInstance? b = SingleInstance.TryAcquire(Name(), () => { });
        Assert.NotNull(a);
        Assert.NotNull(b);
    }

    [Fact]
    public void ANameThatIsEmptyIsRefused()
    {
        Assert.Throws<ArgumentException>(() => SingleInstance.TryAcquire("", () => { }));
        Assert.Throws<ArgumentNullException>(() => SingleInstance.TryAcquire("x", null!));
        Assert.Throws<ArgumentNullException>(() => SingleInstance.TryAcquire("x", () => { }, null!));
    }

    [Fact]
    public void TheCopyHoldingTheLockClosesWhenItsSetupAsksAndTheRequestIsClearedOnceWithdrawn()
    {
        string name = Name();
        using ManualResetEventSlim closed = new();
        using ManualResetEventSlim shown = new();
        using SingleInstance? first = SingleInstance.TryAcquire(name, shown.Set, closed.Set);
        Assert.NotNull(first);
        IDisposable? sent = new AppCloseSignal(name).Send();
        Assert.NotNull(sent);
        Assert.True(closed.Wait(Late), "the copy was asked to close");
        Assert.False(shown.IsSet);   // a close request is not a show request
        sent.Dispose();
        using EventWaitHandle signal = EventWaitHandle.OpenExisting(AppCloseSignal.EventName(name));
        Assert.False(signal.WaitOne(0));   // nothing is left for a copy that starts later
    }

    [Fact]
    public void NoRequestIsSentWhereNoCopyListensForIt()
    {
        string name = Name();
        Assert.Null(new AppCloseSignal(name).Send());   // no copy at all
        using (SingleInstance? deaf = SingleInstance.TryAcquire(name, () => { }))
        {
            Assert.NotNull(deaf);
            Assert.Null(new AppCloseSignal(name).Send());   // a copy that does not listen for it
        }
        SingleInstance? first = SingleInstance.TryAcquire(name, () => { }, () => { });
        Assert.NotNull(first);
        first.Dispose();
        Assert.Null(new AppCloseSignal(name).Send());   // a copy that has ended
        Assert.Null(new AppCloseSignal(string.Empty).Send());
    }

    [Fact]
    public void ACopyThatCouldNotOpenTheLockRunsButNeverListens()
    {
        string name = Name();
        MutexSecurity shut = new();
        shut.AddAccessRule(new MutexAccessRule(WindowsIdentity.GetCurrent().User!, MutexRights.FullControl, AccessControlType.Deny));
        // another account's lock, which this one may not open
        using Mutex other = MutexAcl.Create(false, @"Local\" + name, out bool made, shut);
        Assert.True(made);
        using ManualResetEventSlim closed = new();
        using SingleInstance? unlocked = SingleInstance.TryAcquire(name, () => { }, closed.Set);
        Assert.NotNull(unlocked);   // it runs, as before
        Assert.Null(new AppCloseSignal(name).Send());   // but makes no close signal: it holds no lock, so its setup ends it instead
        Assert.False(closed.IsSet);
    }

    [Fact]
    public void ASecondCopyNeverListensSoOnlyTheFirstAnswers()
    {
        string name = Name();
        using ManualResetEventSlim closed = new();
        using SingleInstance? first = SingleInstance.TryAcquire(name, () => { });   // the first copy does not listen for it
        Assert.NotNull(first);
        Assert.Null(SingleInstance.TryAcquire(name, () => { }, closed.Set));   // the second copy: no lock, and no signal made
        Assert.Null(new AppCloseSignal(name).Send());
        Assert.False(closed.IsSet);
    }

    [Fact]
    public void ARequestLeftFromBeforeTheCopyListenedDoesNotCloseItButANewOneDoes()
    {
        string name = Name();
        using ManualResetEventSlim closed = new();
        // made and set before the copy starts
        using EventWaitHandle left = new(true, EventResetMode.AutoReset, AppCloseSignal.EventName(name));
        using SingleInstance? first = SingleInstance.TryAcquire(name, () => { }, closed.Set);
        Assert.NotNull(first);
        Assert.False(closed.Wait(TimeSpan.FromSeconds(1)));   // the old request was cleared, not answered
        using IDisposable? sent = new AppCloseSignal(name).Send();
        Assert.NotNull(sent);
        Assert.True(closed.Wait(Late), "a request sent while it runs closes it");
    }
}