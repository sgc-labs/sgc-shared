// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Threading;
using Xunit;

namespace Sgc.Shell.Tests;

/// <summary>Tests <see cref="TrayIconKeeper"/> with an icon that Windows takes or refuses as the test says.</summary>
[Trait("Tier", "Window")]
public sealed class TrayIconKeeperTests
{
    private sealed class Rig : IDisposable
    {
        public readonly ManualClock Clock = new();
        public readonly List<string> Failed = [];
        public bool Refused = true;
        public bool There;
        public int Tries;
        public int Missing;
        public nint Bar = 7;
        public bool Hangs;
        public readonly TrayIconKeeper Keeper;

        public Rig()
        {
            Keeper = new TrayIconKeeper(Add, () => There,
                e => Failed.Add(e.Message)) { Clock = Clock, OnUi = act => act(), Taskbar = () => Bar, Answers = _ => !Hangs };
            Keeper.Missing += () => Missing++;
        }

        public void Wait(TimeSpan time)
        {
            for (TimeSpan gone = TimeSpan.Zero; gone < time; gone += TimeSpan.FromSeconds(1)) { Clock.Advance(TimeSpan.FromSeconds(1)); }
        }

        public void Dispose() => Keeper.Dispose();

        private void Add()
        {
            Tries++;
            if (Refused) { throw new InvalidOperationException("refused " + Tries); }
            There = true;
        }
    }

    [Fact]
    public void AnIconThatWindowsTakesIsAddedOnce()
    {
        using Rig rig = new() { Refused = false };
        Assert.False(rig.Keeper.IsThere);
        rig.Keeper.Put();
        Assert.True(rig.Keeper.IsThere);
        rig.Wait(TimeSpan.FromMinutes(5));
        Assert.Equal((1, 0), (rig.Tries, rig.Missing));
        Assert.Empty(rig.Failed);
    }

    [Fact]
    public void ARefusedIconIsTriedAgainUntilItIsThereAndTheErrorIsToldOnce()
    {
        using Rig rig = new();
        rig.Keeper.Put();
        Assert.False(rig.Keeper.IsThere);
        rig.Wait(TimeSpan.FromSeconds(10));
        Assert.Equal(3, rig.Tries);
        rig.Refused = false;
        rig.Wait(TimeSpan.FromSeconds(5));
        Assert.True(rig.Keeper.IsThere);
        rig.Wait(TimeSpan.FromMinutes(5));
        Assert.Equal((4, 0), (rig.Tries, rig.Missing));
        Assert.Equal(["refused 1"], rig.Failed);
    }

    [Fact]
    public void ANewTaskbarGetsTheIconAtOnce()
    {
        using Rig rig = new();
        rig.Keeper.Put();
        rig.Refused = false;
        rig.Keeper.Put();
        Assert.True(rig.Keeper.IsThere);
        Assert.Equal((2, 1), (rig.Tries, rig.Clock.Set));   // the try that was waiting is gone
    }

    [Fact]
    public void AfterAMinuteItSaysOnceThatTheIconIsMissingAndGoesOnTryingMoreSlowly()
    {
        using Rig rig = new();
        rig.Keeper.Put();
        rig.Wait(TimeSpan.FromSeconds(59));
        Assert.Equal(0, rig.Missing);
        rig.Wait(TimeSpan.FromSeconds(1));
        Assert.Equal((1, 13), (rig.Missing, rig.Tries));
        rig.Wait(TimeSpan.FromMinutes(2));
        Assert.Equal((1, 17), (rig.Missing, rig.Tries));
        rig.Refused = false;
        rig.Wait(TimeSpan.FromSeconds(30));
        Assert.True(rig.Keeper.IsThere);
    }

    [Fact]
    public void AnIconLostWithTheTaskbarIsANewWait()
    {
        using Rig rig = new();
        rig.Keeper.Put();
        rig.Wait(TimeSpan.FromMinutes(2));
        rig.Refused = false;
        rig.Keeper.Put();
        rig.Refused = true;
        rig.Bar = 8;
        rig.Keeper.Put();                        // Windows says there is a new taskbar, and it refuses
        Assert.Equal((1, 2), (rig.Missing, rig.Failed.Count));
        rig.Wait(TimeSpan.FromSeconds(60));
        Assert.Equal(2, rig.Missing);
    }

    [Fact]
    public void AnIconInATaskbarThatIsGoneIsMissedAndPutInTheNewOneWithNoWordFromWindows()
    {
        using Rig rig = new() { Refused = false };
        rig.Keeper.Put();
        rig.Bar = 0;
        Assert.False(rig.Keeper.IsThere);        // though the library still has it as added
        rig.Wait(TimeSpan.FromSeconds(89));
        Assert.Equal(0, rig.Missing);
        rig.Wait(TimeSpan.FromSeconds(1));
        Assert.Equal((1, 1), (rig.Missing, rig.Tries));
        Assert.Equal(["There is no taskbar."], rig.Failed);
        rig.Bar = 8;
        rig.Wait(TimeSpan.FromSeconds(30));
        Assert.True(rig.Keeper.IsThere);
        Assert.Equal(2, rig.Tries);
        rig.Bar = 9;
        rig.Wait(TimeSpan.FromSeconds(30));
        Assert.Equal((3, 1), (rig.Tries, rig.Missing));
    }

    [Fact]
    public void ATaskbarThatHangsIsNotAskedToTakeTheIcon()
    {
        using Rig rig = new() { Refused = false, Hangs = true };
        rig.Keeper.Put();
        Assert.Equal(0, rig.Tries);
        Assert.Equal(["The taskbar does not answer."], rig.Failed);
        rig.Hangs = false;
        rig.Wait(TimeSpan.FromSeconds(5));
        Assert.True(rig.Keeper.IsThere);
    }

    [Fact]
    public void AfterDisposeNothingIsTried()
    {
        using Rig rig = new();
        rig.Keeper.Put();
        rig.Keeper.Dispose();
        rig.Keeper.Put();
        rig.Wait(TimeSpan.FromMinutes(2));
        Assert.Equal((1, 0), (rig.Tries, rig.Missing));
        rig.There = true;
        Assert.False(rig.Keeper.IsThere);
    }

    [Fact]
    public void TheNextTryIsMadeOnTheThreadThatMadeTheKeeper() => Sta.Run(() =>
    {
        int here = Environment.CurrentManagedThreadId;
        List<int> on = [];
        DispatcherFrame frame = new();
        using TrayIconKeeper keeper = new(
            () =>
            {
                on.Add(Environment.CurrentManagedThreadId);
                if (on.Count == 1) { throw new InvalidOperationException(); }
                frame.Continue = false;
            },
            () => on.Count > 1, _ => { }) { Taskbar = () => 7, Answers = _ => true };
        keeper.Put();
        Dispatcher.PushFrame(frame);             // the real wait, five seconds
        Assert.Equal([here, here], on);
    });
}
