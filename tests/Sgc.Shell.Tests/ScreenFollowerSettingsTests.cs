// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using static Sgc.Shell.Tests.FollowedWindows;

namespace Sgc.Shell.Tests;

/// <summary><see cref="ScreenFollower"/> when Windows' own settings change: the DPI, the display, the taskbar.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ScreenFollowerSettingsTests
{
    [Fact]
    public void ADpiChangeRefitsTheWindowToTheAreaInItsNewUnits() => Sta.Run(() =>
    {
        // the same screen is 1366 units wide at 100% and 911 at 150%
        Rect area = new(-10000, -10000, 1366, 728);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        Window w = new DpiProbe
        {
            Width = 1300,
            Height = 700,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = area.Left,
            Top = area.Top,
            ShowActivated = false
        };
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(1366, w.MaxWidth);
        // the person moved it to a 150% screen: the DPI changed
        area = ScrollAccess.WorkInUnits(0, 0, 1366, 728, new Matrix(1 / 1.5, 0, 0, 1 / 1.5, -10000, -10000));
        ((DpiProbe)w).Say();
        w.UpdateLayout();
        Assert.Equal(910.6666666666666, w.MaxWidth, 3);
        Assert.Equal(485.3333333333333, w.MaxHeight, 3);
        Assert.True(w.ActualWidth <= w.MaxWidth + 0.5 && w.ActualHeight <= w.MaxHeight + 0.5, $"{w.ActualWidth} x {w.ActualHeight}");
        w.Close();
    });

    [Fact]
    public void ASizeWindowsOwnDpiMessageSetsAfterTheDpiChangedEventDoesNotLeaveTheWindowOffTheRule() => Sta.Run(() =>
    {
        // WPF raises DpiChanged in the middle of WM_DPICHANGED and then sets the rectangle Windows suggested:
        // the size we set in the event must not be the last word
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => Big);
        using IDisposable text = TextScale.Force(225);
        DpiProbe w = new()
        {
            Width = 480,
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Big.Left + 50,
            Top = Big.Top,
            ShowActivated = false
        };
        TextScale.SetGrows(w, true);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        w.AfterTheEvent = () => w.Height = 1030;   // the suggested rectangle: taller than the 92% held for the text size, within the screen
        w.Say();
        w.UpdateLayout();
        Assert.Equal(1030, w.Height, 0.5);   // as WPF left it, for now
        // a whole number of pixels at 100% (942.5 is 943, half a pixel off), so half a pixel is within it; and then the rule's, from the
        // design and not from the suggestion, once Windows' message is done
        Assert.True(Sta.Until(() => Math.Abs(w.Height - (580 * TextScale.GrowthFor(2.25))) <= 0.5001, TimeSpan.FromSeconds(5)),
            $"Height is {w.Height}");
        w.Close();
    });

    [RealScreenFact]
    public void TheWindowsUsableAreaComesFromTheScreenItsHandleIsOnNotFromAMadeUpOne() => Sta.Run(() =>
    {
        // no injected area: the real answer, on a real window, at the corner of the main screen
        Window w = new()
        {
            Width = 300,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 50,
            Top = 50,
            ShowActivated = false
        };
        Assert.Null(ScrollAccess.OnScreenWorkArea(w));   // no handle yet: no screen of its own
        w.Show();
        w.UpdateLayout();
        Rect? real = ScrollAccess.OnScreenWorkArea(w);
        Assert.NotNull(real);
        Rect main = SystemParameters.WorkArea;
        Assert.Equal(main.Left, real.Value.Left, 1);
        Assert.Equal(main.Top, real.Value.Top, 1);
        Assert.Equal(main.Width, real.Value.Width, 1);
        Assert.Equal(main.Height, real.Value.Height, 1);
        Assert.Equal(real.Value, ScrollAccess.WorkAreaOf(w));
        // and a window held to it by the follower, with nothing injected, is never taller or wider than the real area
        Window x = Designed(60, 60);
        ScrollAccess.FitToScreen(x);
        x.Show();
        x.UpdateLayout();
        Assert.True(x.MaxHeight <= main.Height + 1 && x.MaxWidth <= main.Width + 1, $"{x.MaxWidth} x {x.MaxHeight} on {main}");
        Assert.Equal(main.Height, x.MaxHeight, 1);
        w.Close();
        x.Close();
    });

    [Fact]
    public void WindowsChangingTheDisplaySettingsRefitsTheWindowThroughTheRealSubscription() => Sta.Run(() =>
    {
        Rect area = new(-10000, -10000, 1000, 700);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        Window w = Designed(area.Left, area.Top + 20);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(700, w.MaxHeight);
        Assert.True(SubscribedToDisplaySettings() >= 1, "the window listens for the display settings");
        area = new Rect(-10000, -10000, 900, 600);   // the resolution was lowered
        RaiseDisplaySettingsChanged();
        Assert.True(Sta.Until(() => w.MaxHeight is 600 && w.MaxWidth is 900, TimeSpan.FromSeconds(5)), $"{w.MaxWidth} x {w.MaxHeight}");
        w.UpdateLayout();
        AssertInside(w, area, "resolution lowered");
        w.Close();
    });

    private static object DisplaySettingsKey() =>
        typeof(Microsoft.Win32.SystemEvents).GetField("s_onDisplaySettingsChangedEvent",
            BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    private static int SubscribedToDisplaySettings()
    {
        object handlers = typeof(Microsoft.Win32.SystemEvents).GetField("s_handlers",
            BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        return ((System.Collections.IDictionary)handlers)[DisplaySettingsKey()] is System.Collections.IList list ? list.Count : 0;
    }

    private static void RaiseDisplaySettingsChanged()
    {
        MethodInfo raise = typeof(Microsoft.Win32.SystemEvents).GetMethod("RaiseEvent", BindingFlags.NonPublic | BindingFlags.Static,
            [typeof(object), typeof(object[])])!;
        // what SystemEvents does when Windows says WM_DISPLAYCHANGE
        _ = raise.Invoke(null, [DisplaySettingsKey(), new object?[] { null, EventArgs.Empty }]);
    }

    [Fact]
    public void TheTaskbarMovingRefitsTheWindowThroughTheRealSubscription() => Sta.Run(() =>
    {
        Rect area = new(-10000, -10000, 1000, 700);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        Window w = Designed(area.Left, area.Top + 20);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(700, w.MaxHeight);
        area = new Rect(-10000, -10000, 1000, 640);   // the taskbar grew: 60 units less
        Delegate mine = Assert.Single(Subscribers(), d => ReferenceEquals(d.Target, ScreenFollower.Of(w)));
        _ = mine.DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.WorkArea)));
        Assert.True(Sta.Until(() => w.MaxHeight is 640, TimeSpan.FromSeconds(5)), $"MaxHeight is {w.MaxHeight}");
        w.UpdateLayout();
        AssertInside(w, area, "taskbar grew");
        area = new Rect(-10000, -10000, 1000, 500);
        // anything else about the system is not its business
        _ = mine.DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
        _ = Sta.Until(() => w.MaxHeight is not 640, TimeSpan.FromMilliseconds(300));   // gives it the time it would take
        Assert.Equal(640, w.MaxHeight);
        w.Close();
    });

    [Fact]
    public void TheRectangleWindowsSuggestsForADpiChangeIsNotTakenForASizeThePersonChose() => Sta.Run(() =>
    {
        // At 225% on the laptop panel at 125% the window is held to 92% of it; then its display scaling is lowered to 100%, so the same
        // panel has more room in units. WPF puts back the size the window had in units (Windows' suggestion) after the event: that is no
        // one's choice, and the window takes the size the rule gives the new room
        Rect area = Small;
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        IDisposable text = TextScale.Force(225);
        DpiProbe w = new()
        {
            Width = 480,
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Small.Left + 50,
            Top = Small.Top,
            ShowActivated = false
        };
        TextScale.SetGrows(w, true);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(Small.Height * 0.92, w.Height, 0.5);
        (double height, double width) = (w.Height, w.Width);
        area = new Rect(Small.Left, Small.Top, 1366, 728);   // 100%: the 1366 by 728 panel is 1366 by 728 units
        w.AfterTheEvent = () => (w.Height, w.Width) = (height, width);
        w.Say();
        Assert.True(Sta.Until(() => Math.Abs(w.Height - (728 * 0.92)) <= 0.5001, TimeSpan.FromSeconds(5)),
            $"Height is {w.Height}, not the {728 * 0.92} the rule gives: Windows' suggestion was taken for the person's size");
        text.Dispose();
        w.UpdateLayout();
        Assert.Equal(580, w.Height, 0.5);   // and the size it was designed at survived it: back at 100% the window is that size
        Assert.Equal(480, w.Width, 0.5);
        w.Close();
    });

    [Fact]
    public void DisplaySettingsThatLeaveTheAreaAsItWasDoNotTakeBackAResizeThePersonMade() => Sta.Run(() =>
    {
        // Windows says the display settings changed (another screen was plugged in, a refresh rate changed),
        // and the area of the screen the window is on is the same
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        using IDisposable text = TextScale.Force(225);
        Window w = Designed(Big.Left + 100, Big.Top);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        using (Hold hold = new(w))
        {
            w.Height = Big.Height;   // the person makes it as tall as the screen
            hold.LetGo();
        }
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.Height, 0.5);
        RaiseDisplaySettingsChanged();
        _ = Sta.Until(() => Math.Abs(w.Height - Big.Height) > 0.5, TimeSpan.FromMilliseconds(500));   // gives it the time it would take
        Assert.Equal(Big.Height, w.Height, 0.5);   // not taken back to the 92% held for the text size
        w.Close();
    });
}
