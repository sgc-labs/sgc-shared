// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>When the breath runs and how often it draws (#258).</summary>
public sealed class BrandMotionTests
{
    private static (Window Window, Border Halo, ScaleTransform Scale) Shown()
    {
        Border halo = new() { Width = 40, Height = 40 };
        BrandMotion.SetBreathe(halo, true);
        Window window = new() { Content = halo, Width = 200, Height = 200, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000, ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        return (window, halo, Assert.IsType<ScaleTransform>(halo.RenderTransform));
    }

    [Fact]
    public void TheBreathStopsWhileItsWindowIsMinimisedAndStartsAgainWhenItIsBack() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);   // Windows allows motion, whatever this PC says
        (Window window, Border halo, ScaleTransform scale) = Shown();
        try
        {
            Assert.True(scale.HasAnimatedProperties && halo.HasAnimatedProperties, "it breathes while the window is shown");
            window.WindowState = WindowState.Minimized;
            Assert.True(window.IsVisible, "WPF still calls a minimised window visible: this is the case that needs its own check");
            Assert.True(Sta.Until(() => !scale.HasAnimatedProperties && !halo.HasAnimatedProperties), "it stops while the window is minimised");
            Assert.Equal(1.0, halo.Opacity);   // back to the steady drawing, not stopped half faded
            window.WindowState = WindowState.Normal;
            Assert.True(Sta.Until(() => scale.HasAnimatedProperties && halo.HasAnimatedProperties), "and breathes again when it is restored");
            window.Hide();
            Assert.False(scale.HasAnimatedProperties || halo.HasAnimatedProperties, "it stops when the window is hidden");
            window.Show();
            Assert.True(scale.HasAnimatedProperties, "and starts when it is shown");
        }
        finally { window.Close(); }
    });

    [Fact]
    public void TheBreathDoesNotListenForTheWindowAfterItIsTurnedOffOrTheElementLeaves() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window window, Border halo, ScaleTransform scale) = Shown();
        try
        {
            BrandMotion.SetBreathe(halo, false);
            Assert.False(scale.HasAnimatedProperties);
            window.WindowState = WindowState.Minimized;
            window.WindowState = WindowState.Normal;
            Assert.True(Sta.Until(() => window.WindowState == WindowState.Normal));
            Assert.False(scale.HasAnimatedProperties, "a window that is restored does not start what was turned off");
        }
        finally { window.Close(); }
    });

    [Fact]
    public void TheBreathStandsStillWhenWindowsAsksForStillness() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        (Window window, _, ScaleTransform scale) = Shown();
        try { Assert.False(scale.HasAnimatedProperties); }
        finally { window.Close(); }
    });

    [Fact]
    public void EveryClockTheBreathRunsIsDrawnAtALowFrameRateAndIsTheOneThatMovesTheElement() => Sta.Run(() =>
    {
        foreach ((double from, double to) in new[] { (1.0, BrandMotion.Swell), (1.0, BrandMotion.Faint) })
        {
            DoubleAnimation cycle = BrandMotion.Cycle(from, to);
            Assert.Equal(BrandMotion.FramesPerSecond, Timeline.GetDesiredFrameRate(cycle));
            Assert.InRange(BrandMotion.FramesPerSecond, 10, 30);   // slow enough to save the work, fast enough for a 5 second breath to look smooth
            Assert.Equal(RepeatBehavior.Forever, cycle.RepeatBehavior);
            Assert.True(cycle.AutoReverse);
        }
        // and the clocks a breathing element really runs: the ones WPF ticks, not a record of what was asked
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window window, Border halo, ScaleTransform scale) = Shown();
        try
        {
            AnimationClock[] running = BrandMotion.Clocks(halo);
            Assert.Equal(3, running.Length);   // scale across, scale down and opacity
            Assert.All(running, c =>
            {
                Assert.Equal(ClockState.Active, c.CurrentState);
                Assert.Equal(BrandMotion.FramesPerSecond, Timeline.GetDesiredFrameRate(c.Timeline));   // the rate WPF ticks this clock at
            });
            // they are what moves the element: the halo swells and fades as the clocks run
            Assert.True(Sta.Until(() => scale.ScaleX > 1.01 && scale.ScaleY > 1.01 && halo.Opacity < 0.98), $"it does not move: scale {scale.ScaleX}, opacity {halo.Opacity}");
            Assert.InRange(scale.ScaleX, 1.0, BrandMotion.Swell + 0.0001);
            Assert.InRange(halo.Opacity, BrandMotion.Faint - 0.0001, 1.0);
            // and how often WPF really moves them: each tick of a running clock gives it a new time, counted here over two seconds
            int ticks = 0;
            EventHandler tick = (_, _) => ticks++;
            running[0].CurrentTimeInvalidated += tick;
            DateTime from = DateTime.UtcNow;
            _ = Sta.Until(() => false, TimeSpan.FromSeconds(2));
            running[0].CurrentTimeInvalidated -= tick;
            double perSecond = ticks / (DateTime.UtcNow - from).TotalSeconds;
            Assert.InRange(perSecond, 2, BrandMotion.FramesPerSecond * 1.25);   // at about the breath's rate (a busy PC draws fewer, never more), not at WPF's 60 (32 a second on the hidden test desktop without the setting)
            window.WindowState = WindowState.Minimized;
            Assert.True(Sta.Until(() => BrandMotion.Clocks(halo).Length == 0), "none while minimised");
            Assert.True(Sta.Until(() => running.All(c => c.CurrentState != ClockState.Active)), "the clocks are still ticking for nobody");   // out of WPF's timing tree, at its next tick
            Assert.Equal(1.0, scale.ScaleX);
            Assert.Equal(1.0, halo.Opacity);
        }
        finally { window.Close(); }
    });

    private static Delegate[] MotionListeners() =>
        ((Delegate?)typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null))?.GetInvocationList()
            .Where(d => d.Target?.GetType().DeclaringType == typeof(BrandMotion)).ToArray() ?? [];

    [Fact]
    public void AskingAgainWhileTheAnswerIsTheSameLeavesTheBreathGoingAndDoesNotBeginItAgain() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window window, Border halo, ScaleTransform scale) = Shown();
        try
        {
            AnimationClock[] before = BrandMotion.Clocks(halo);
            Assert.True(Sta.Until(() => scale.ScaleX > 1.02), $"it did not get going ({scale.ScaleX})");   // well into the first swell, so a restart would be a visible jump back to 1
            double was = scale.ScaleX;
            // Windows says its animation setting changed (or the window went from normal to maximised): the same answer, asked again, through the real subscriptions
            foreach (Delegate d in MotionListeners()) { _ = d.DynamicInvoke(null, new System.ComponentModel.PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation))); }
            _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(200));   // the asking is done on the dispatcher
            AnimationClock[] after = BrandMotion.Clocks(halo);
            Assert.Equal(3, after.Length);
            for (int i = 0; i < 3; i++) { Assert.Same(before[i], after[i]); }   // the same clocks, going on
            Assert.True(scale.ScaleX >= was - 0.001 || scale.ScaleX > 1.01, $"it jumped back from {was} to {scale.ScaleX}");
            // while it really stops and starts again with new ones
            window.WindowState = WindowState.Minimized;
            Assert.True(Sta.Until(() => BrandMotion.Clocks(halo).Length == 0));
            window.WindowState = WindowState.Normal;
            Assert.True(Sta.Until(() => BrandMotion.Clocks(halo).Length == 3));
            Assert.NotSame(before[0], BrandMotion.Clocks(halo)[0]);
        }
        finally { window.Close(); }
    });

    // ---- the session locked or disconnected, through Windows' real subscription (#272) ----

    private static object SessionSwitchKey() => typeof(SystemEvents).GetField("s_onSessionSwitchEvent", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    /// <summary>The breath's own handlers among those <see cref="SystemEvents.SessionSwitch"/> calls.</summary>
    private static int SessionSubscriptions()
    {
        object handlers = typeof(SystemEvents).GetField("s_handlers", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        if (((System.Collections.IDictionary)handlers)[SessionSwitchKey()] is not System.Collections.IList list) { return 0; }
        return list.Cast<object>().Count(info => info.GetType().GetField("_delegate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(info) is Delegate d && d.Method.DeclaringType == typeof(BrandMotion));
    }

    /// <summary>What SystemEvents does when Windows sends WM_WTSSESSION_CHANGE.</summary>
    private static void Switch(SessionSwitchReason reason)
    {
        MethodInfo raise = typeof(SystemEvents).GetMethod("RaiseEvent", BindingFlags.NonPublic | BindingFlags.Static, [typeof(object), typeof(object[])])!;
        _ = raise.Invoke(null, [SessionSwitchKey(), new object?[] { null, new SessionSwitchEventArgs(reason) }]);
    }

    /// <summary>Unlocked and connected again, whatever a test left.</summary>
    private static void Back()
    {
        Switch(SessionSwitchReason.SessionUnlock);
        Switch(SessionSwitchReason.ConsoleConnect);
    }

    private static bool Breathing(Border halo, ScaleTransform scale) => scale.HasAnimatedProperties && halo.HasAnimatedProperties;

    private static bool StaysStill(Border halo, ScaleTransform scale) => !Sta.Until(() => scale.HasAnimatedProperties || halo.HasAnimatedProperties, TimeSpan.FromMilliseconds(300));

    [Fact]
    public void TheBreathStopsWhileTheSessionIsLockedOrDisconnectedAndStartsWhenItIsBack() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window window, Border halo, ScaleTransform scale) = Shown();
        try
        {
            Assert.Equal(1, SessionSubscriptions());   // one for the whole app, however many elements breathe
            Assert.True(Breathing(halo, scale));
            Switch(SessionSwitchReason.SessionLock);
            Assert.True(Sta.Until(() => !scale.HasAnimatedProperties && !halo.HasAnimatedProperties), "it breathes with the PC locked");
            Assert.Empty(BrandMotion.Clocks(halo));
            Assert.Equal(1.0, halo.Opacity);
            Switch(SessionSwitchReason.SessionLogon);   // another person logging on is not the unlock
            Assert.True(StaysStill(halo, scale), "someone else logging on started it");
            Switch(SessionSwitchReason.SessionUnlock);
            Assert.True(Sta.Until(() => Breathing(halo, scale)), "it does not start again when the PC is unlocked");
            Switch(SessionSwitchReason.RemoteDisconnect);
            Assert.True(Sta.Until(() => !scale.HasAnimatedProperties), "it breathes for a Remote Desktop that has gone");
            Switch(SessionSwitchReason.RemoteConnect);
            Assert.True(Sta.Until(() => Breathing(halo, scale)), "it does not start again when Remote Desktop is back");
        }
        finally
        {
            Back();
            window.Close();
        }
    });

    [Fact]
    public void WhatStartsTheBreathWhileThePcIsLockedLeavesItStillUntilThePcIsUnlocked() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window window, Border halo, ScaleTransform scale) = Shown();
        try
        {
            Switch(SessionSwitchReason.SessionLock);
            Assert.True(Sta.Until(() => !scale.HasAnimatedProperties));
            // the window's status went from good to something else and back while the PC is locked (a network that drops for a moment): the breath is turned off and on
            BrandMotion.SetBreathe(halo, false);
            BrandMotion.SetBreathe(halo, true);
            Assert.True(StaysStill(halo, scale), "turning it on again while the PC is locked started it");
            // the element is taken out of its window and put back (loaded again)
            window.Content = null;
            Assert.True(Sta.Until(() => !halo.IsLoaded));
            window.Content = halo;
            Assert.True(Sta.Until(() => halo.IsLoaded));
            Assert.True(StaysStill(halo, scale), "loading it again while the PC is locked started it");
            // the screen is switched away and back (fast user switching, or a console reconnect): connected again, but still locked
            Switch(SessionSwitchReason.ConsoleDisconnect);
            Switch(SessionSwitchReason.ConsoleConnect);
            Switch(SessionSwitchReason.RemoteConnect);
            Assert.True(StaysStill(halo, scale), "a reconnect without an unlock started it");
            Switch(SessionSwitchReason.SessionUnlock);
            Assert.True(Sta.Until(() => Breathing(halo, scale)), "it does not start when the PC is unlocked");
            // and the other way round: unlocked is not enough while nobody is connected
            Switch(SessionSwitchReason.ConsoleDisconnect);
            Switch(SessionSwitchReason.SessionUnlock);
            Assert.True(Sta.Until(() => !scale.HasAnimatedProperties), "it breathes with nobody connected");
            Switch(SessionSwitchReason.ConsoleConnect);
            Assert.True(Sta.Until(() => Breathing(halo, scale)));
        }
        finally
        {
            Back();
            window.Close();
        }
    });

    [Fact]
    public void AnElementThatFirstBreathesWhileThePcIsAlreadyLockedStaysStill() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        Func<bool?> was = BrandMotion.LockedReader;
        try
        {
            // the app starts following the session while it is locked (started, or updated and started again, with nobody at the PC): Windows is asked
            BrandMotion.LockedReader = () => true;
            BrandMotion.WatchSessionAgain();
            Assert.Equal(1, SessionSubscriptions());
            (Window window, Border halo, ScaleTransform scale) = Shown();
            try
            {
                Assert.True(StaysStill(halo, scale), "it breathes on a PC that was locked before it started");
                Switch(SessionSwitchReason.SessionUnlock);
                Assert.True(Sta.Until(() => Breathing(halo, scale)));
            }
            finally { window.Close(); }
            BrandMotion.LockedReader = () => null;   // Windows cannot say: taken as unlocked, so the breath is not lost for good
            BrandMotion.WatchSessionAgain();
            (window, halo, scale) = Shown();
            try { Assert.True(Breathing(halo, scale)); }
            finally { window.Close(); }
        }
        finally
        {
            BrandMotion.LockedReader = was;
            BrandMotion.WatchSessionAgain();
            Back();
        }
    });

    [Fact]
    public void WindowsCanBeAskedWhetherThisSessionIsLocked() => Sta.Run(() =>
    {
        // the real question, as the app asks it when it starts: it does not throw, and on a PC someone is signed in to it has an answer
        bool? locked = BrandMotion.ReadLockedFromWindows();
        if (Environment.GetEnvironmentVariable("CI") is null) { Assert.NotNull(locked); }
    });

    [Fact]
    public void AnElementThatLeavesItsWindowOrItsWindowClosesTakesItsClocksAndListenersWithIt() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        int listeners = MotionListeners().Length;
        (Window window, Border halo, ScaleTransform scale) = Shown();
        AnimationClock[] running = BrandMotion.Clocks(halo);
        int told = BrandMotion.SessionListeners;
        Assert.Equal(listeners + 1, MotionListeners().Length);
        window.Close();
        Assert.True(Sta.Until(() => MotionListeners().Length == listeners), "it listens to Windows after its window has gone");   // the element is told it is unloaded when WPF next runs
        Assert.Equal(told - 1, BrandMotion.SessionListeners);   // nor is it told when the PC is locked
        Assert.Equal(1, SessionSubscriptions());
        Assert.Empty(BrandMotion.Clocks(halo));
        Assert.True(Sta.Until(() => running.All(c => c.CurrentState != ClockState.Active)), "its clocks tick on");
        Assert.False(scale.HasAnimatedProperties);
    });

    [Fact]
    public void AnElementPutInAnotherWindowFollowsThatWindowNotTheOneItWasIn() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window first, Border halo, ScaleTransform scale) = Shown();
        Window second = new() { Width = 200, Height = 200, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -4000, ShowActivated = false };
        try
        {
            first.Content = null;
            second.Content = halo;
            second.Show();
            second.UpdateLayout();
            Assert.True(Sta.Until(() => halo.IsLoaded && scale.HasAnimatedProperties), "it does not breathe in its new window");
            first.WindowState = WindowState.Minimized;   // the window it left: nothing to do with it any more
            _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(200));
            Assert.True(scale.HasAnimatedProperties, "it stopped for a window it is no longer in");
            second.WindowState = WindowState.Minimized;
            Assert.True(Sta.Until(() => !scale.HasAnimatedProperties), "it did not stop for the window it is in");
        }
        finally
        {
            first.Close();
            second.Close();
        }
    });

    [Fact]
    public void AnElementMovedStraightFromOneOpenWindowToAnotherFollowsTheOneItIsIn() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window first, Border halo, ScaleTransform scale) = Shown();
        Window second = new() { Width = 200, Height = 200, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -4000, ShowActivated = false };
        second.Show();
        List<string> told = [];
        halo.Loaded += (_, _) => told.Add("Loaded");
        halo.Unloaded += (_, _) => told.Add("Unloaded");
        try
        {
            first.Content = null;
            second.Content = halo;   // both windows open, in one go: WPF tells the element it was unloaded, then loaded, and it listens to the new window then
            Assert.True(Sta.Until(() => told.Count == 2 && halo.IsLoaded && scale.HasAnimatedProperties), $"told {string.Join(", ", told)}");
            Assert.Equal(["Unloaded", "Loaded"], told);
            first.WindowState = WindowState.Minimized;   // the window it left
            Assert.False(Sta.Until(() => !scale.HasAnimatedProperties, TimeSpan.FromMilliseconds(300)), "it stopped for a window it is no longer in");
            first.WindowState = WindowState.Normal;
            second.WindowState = WindowState.Minimized;
            Assert.True(Sta.Until(() => !scale.HasAnimatedProperties), "it did not stop for the window it is in");
        }
        finally
        {
            first.Close();
            second.Close();
        }
    });
}
