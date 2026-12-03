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
    public void EveryAnimationOfTheBreathIsDrawnAtALowFrameRateNotWpfsSixtyAFrame() => Sta.Run(() =>
    {
        foreach ((double from, double to) in new[] { (1.0, BrandMotion.Swell), (1.0, BrandMotion.Faint) })
        {
            DoubleAnimation cycle = BrandMotion.Cycle(from, to);
            Assert.Equal(BrandMotion.FramesPerSecond, Timeline.GetDesiredFrameRate(cycle));
            Assert.InRange(BrandMotion.FramesPerSecond, 10, 30);   // slow enough to save the work, fast enough for a 5 second breath to look smooth
            Assert.Equal(RepeatBehavior.Forever, cycle.RepeatBehavior);
            Assert.True(cycle.AutoReverse);
        }
        // and the ones a breathing element really runs, not only a freshly made one
        using IDisposable motion = MotionPreference.Force(still: false);
        (Window window, Border halo, ScaleTransform scale) = Shown();
        try
        {
            Assert.True(scale.HasAnimatedProperties);
            DoubleAnimation[] running = BrandMotion.Applied(halo);
            Assert.Equal(3, running.Length);   // scale across, scale down and opacity
            Assert.All(running, a => Assert.Equal(BrandMotion.FramesPerSecond, Timeline.GetDesiredFrameRate(a)));
            window.WindowState = WindowState.Minimized;
            Assert.True(Sta.Until(() => BrandMotion.Applied(halo).Length == 0), "none while minimised");
        }
        finally { window.Close(); }
    });
}
