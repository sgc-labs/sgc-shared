// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A window that grows after it opens (a "Learn more" is opened, a progress window ends) is moved up, not left with its buttons below the screen.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class ScrollAccessTests
{
    /// <summary>A screen that is not there (so that the test shows nothing): 1000 wide, 600 tall, its top left at the far corner where windows are kept out of sight.</summary>
    private static readonly Rect Screen = new(-10000, -10000, 1000, 600);

    private static Window Shown(double top, double height)
    {
        Border content = new() { Height = height };
        Window w = new() { Content = content, Width = 300, SizeToContent = SizeToContent.Height, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, Left = -10000, Top = top };
        w.Show();
        w.UpdateLayout();
        return w;
    }

    [Fact]
    public void AWindowThatRunsOffTheBottomIsMovedUpUntilItsBottomIsOnTheScreen() => Sta.Run(() =>
    {
        Window w = Shown(Screen.Top + 500, 300);       // 100 of it is below the usable area
        double height = w.ActualHeight;
        ScrollAccess.KeepInView(w, Screen);
        Assert.Equal(Screen.Bottom - height, w.Top, 0.5);
        Assert.True(w.Top + w.ActualHeight <= Screen.Bottom + 0.5);
        w.Close();
    });

    [Fact]
    public void AWindowThatFitsIsLeftWhereItIs() => Sta.Run(() =>
    {
        Window w = Shown(Screen.Top + 100, 300);
        ScrollAccess.KeepInView(w, Screen);
        Assert.Equal(Screen.Top + 100, w.Top, 0.5);
        w.Close();
    });

    [Fact]
    public void AWindowTallerThanTheScreenSitsAtItsTopSoItsFirstPartIsSeen() => Sta.Run(() =>
    {
        Window w = Shown(Screen.Top + 300, 800);
        ScrollAccess.KeepInView(w, Screen);
        Assert.Equal(Screen.Top, w.Top, 0.5);
        w.Close();
    });

    [Fact]
    public void AWindowThatIsNotOnTheScreenAtAllIsLeftAloneSoOneKeptOutOfSightStaysThere() => Sta.Run(() =>
    {
        Window w = Shown(-10000 - 2000, 300);           // above the screen
        ScrollAccess.KeepInView(w, Screen);
        Assert.Equal(-12000, w.Top, 0.5);
        Window below = Shown(Screen.Bottom + 50, 300);   // below it
        ScrollAccess.KeepInView(below, Screen);
        Assert.Equal(Screen.Bottom + 50, below.Top, 0.5);
        w.Close();
        below.Close();
    });

    [Fact]
    public void AWindowThatGrowsAfterItOpensIsKeptInViewByFitToScreen() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Screen);
        Border content = new() { Height = 200 };
        Window w = new() { Content = content, Width = 300, SizeToContent = SizeToContent.Height, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, Left = -10000, Top = Screen.Top + 350 };
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(Screen.Top + 350, w.Top, 0.5);      // 200 tall from 350 on a screen 600 tall: it fits
        content.Height = 450;                            // it grows, as a window does when a "Learn more" is opened
        w.UpdateLayout();
        Assert.True(w.Top + w.ActualHeight <= Screen.Bottom + 0.5, "the bottom is " + (w.Top + w.ActualHeight) + " on a screen that ends at " + Screen.Bottom);
        Assert.True(w.Top >= Screen.Top - 0.5);
        w.Close();
    });
}
