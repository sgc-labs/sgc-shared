// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Midway.Shell;

namespace Midway.App.Tests;

/// <summary>One copy at a time, and a second copy waking the first one's window (issue #177).</summary>
public sealed class SingleInstanceTests
{
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(45);   // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck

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
    public void AfterTheFirstCopyEndsANewOneGetsTheLock()
    {
        string name = Name();
        SingleInstance? first = SingleInstance.TryAcquire(name, () => { });
        Assert.NotNull(first);
        first.Dispose();
        using SingleInstance? again = SingleInstance.TryAcquire(name, () => { });
        Assert.NotNull(again);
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
    }
}