// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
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

    [Fact]
    public void TheBreathStopsWhileTheSessionIsLockedOrDisconnectedAndStartsWhenItIsBack() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window window, Border halo, ScaleTransform scale) = Shown();
        try
        {
            Assert.True(scale.HasAnimatedProperties);
            BrandMotion.SessionChanged(halo, Microsoft.Win32.SessionSwitchReason.SessionLock);
            Assert.False(scale.HasAnimatedProperties || halo.HasAnimatedProperties, "it breathes with the PC locked");
            Assert.Empty(BrandMotion.Clocks(halo));
            BrandMotion.SessionChanged(halo, Microsoft.Win32.SessionSwitchReason.SessionLogon);   // another person logging on is not the unlock
            Assert.False(scale.HasAnimatedProperties);
            BrandMotion.SessionChanged(halo, Microsoft.Win32.SessionSwitchReason.SessionUnlock);
            Assert.True(scale.HasAnimatedProperties && halo.HasAnimatedProperties, "it does not start again when the PC is unlocked");
            BrandMotion.SessionChanged(halo, Microsoft.Win32.SessionSwitchReason.RemoteDisconnect);
            Assert.False(scale.HasAnimatedProperties);
            BrandMotion.SessionChanged(halo, Microsoft.Win32.SessionSwitchReason.RemoteConnect);
            Assert.True(scale.HasAnimatedProperties);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void AnElementThatLeavesItsWindowOrItsWindowClosesTakesItsClocksAndListenersWithIt() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        int listeners = MotionListeners().Length;
        (Window window, Border halo, ScaleTransform scale) = Shown();
        AnimationClock[] running = BrandMotion.Clocks(halo);
        Assert.Equal(listeners + 1, MotionListeners().Length);
        window.Close();
        Assert.True(Sta.Until(() => MotionListeners().Length == listeners), "it listens to Windows after its window has gone");   // the element is told it is unloaded when WPF next runs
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
}
