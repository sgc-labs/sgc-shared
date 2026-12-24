// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// Tests that <see cref="ScreenFollower"/> keeps a window on its screen when shown and whenever the screen, its DPI or its usable area
/// changes. The screens are made-up areas far from any real one, so moved windows are never seen and results do not depend on the PC.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ScreenFollowerTests
{
    /// <summary>The main screen: 1920 by 1040 usable, at 100%, at the far corner.</summary>
    private static readonly Rect Big = new(-10000, -10000, 1920, 1040);

    /// <summary>A second screen to its right: a 1366 by 728 laptop panel at 125%, so 1093 by 582 units, beginning where Big ends.</summary>
    private static readonly Rect Small = ScrollAccess.WorkInUnits(2400, 0, 2400 + 1366, 728,
        new Matrix(1 / 1.25, 0, 0, 1 / 1.25, -10000, -10000));

    /// <summary>Which of the two screens the window is on: the one its left edge is in.</summary>
    private static Rect? ScreenOf(Window window) => window.Left >= Small.Left ? Small : Big;

    private static Window Designed(double left, double top, double maxHeight = double.PositiveInfinity)
    {
        // like the main window: a size it was designed at, a minimum, text that grows it; a scroll area above a button at its foot
        Button footer = new() { Content = "Close", Height = 30 };
        ScrollViewer scroll = new()
        {
            Content = new Border { Height = 2000, Width = 100 },
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Grid grid = new();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(footer, 1);
        grid.Children.Add(scroll);
        grid.Children.Add(footer);
        Window w = new()
        {
            Content = grid,
            Width = 480,
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            ResizeMode = ResizeMode.CanResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Left = left,
            Top = top,
            MaxHeight = maxHeight,   // before the window follows the screen: what it is designed with is what it is made with
        };
        TextScale.SetGrows(w, true);
        return w;
    }

    private static void AssertInside(Window w, Rect area, string when)
    {
        w.UpdateLayout();
        Assert.True(w.ActualHeight <= area.Height + 0.5, $"{when}: {w.ActualHeight} tall on a screen {area.Height} tall");
        Assert.True(w.ActualWidth <= area.Width + 0.5, $"{when}: {w.ActualWidth} wide on a screen {area.Width} wide");
        Rect seen = SeenFrame.Of(w);
        Assert.True(seen.Top >= area.Top - 0.5 && seen.Bottom <= area.Bottom + 0.5,
            $"{when}: top {seen.Top}, bottom {seen.Bottom}, on a screen {area.Top} to {area.Bottom}");
        Assert.True(seen.Left >= area.Left - 0.5 && seen.Right <= area.Right + 0.5,
            $"{when}: left {seen.Left}, right {seen.Right}, on a screen {area.Left} to {area.Right}");
    }

    // ---- the person's hand: Windows' own messages for a move ----

    private const int EnterSizeMove = 0x0231;
    private const int ExitSizeMove = 0x0232;

    private static IntPtr HandleOf(Window w) => new WindowInteropHelper(w).Handle;

    /// <summary>
    /// Acts as the person holding the window: sends WM_ENTERSIZEMOVE and has Windows report that a move loop holds it,
    /// which only a real loop does and a test cannot be in. <see cref="LetGo"/> sends WM_EXITSIZEMOVE.
    /// </summary>
    private sealed class Hold : IDisposable
    {
        private readonly Window _window;
        private readonly IDisposable _held;

        internal Hold(Window window)
        {
            _window = window;
            _held = ScreenFollower.UseHeld(w => ReferenceEquals(w, window));
            _ = NativeMethods.SendMessageW(HandleOf(window), EnterSizeMove, IntPtr.Zero, IntPtr.Zero);
        }

        internal void LetGo() => _ = NativeMethods.SendMessageW(HandleOf(_window), ExitSizeMove, IntPtr.Zero, IntPtr.Zero);

        public void Dispose() => _held.Dispose();
    }

    /// <summary>
    /// Runs Windows' keyboard move loop (Alt+Space, Move; no mouse button down) on the window's thread: <paramref name="inside"/> runs
    /// while the loop holds the window, then Enter ends it. Hidden desktop only:
    /// a keyboard move puts the pointer on the window, which would take the person's mouse.
    /// </summary>
    private static void InARealMoveLoop(Window w, Action inside)
    {
        const int SysCommand = 0x0112, Move = 0xF010, KeyDown = 0x0100, Return = 0x0D, CancelMode = 0x001F;
        IntPtr handle = HandleOf(w);
        ExceptionDispatchInfo? failure = null;
        bool ran = false;
        DispatcherTimer during = new() { Interval = TimeSpan.FromMilliseconds(200) };
        during.Tick += (_, _) =>
        {
            during.Stop();
            try { inside(); }
            catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }
            ran = true;
            _ = NativeMethods.PostMessageW(handle, KeyDown, Return, IntPtr.Zero);
        };
        // a loop the key did not end is ended anyway, and the test fails below
        DispatcherTimer rescue = new() { Interval = TimeSpan.FromSeconds(30) };
        rescue.Tick += (_, _) =>
        {
            rescue.Stop();
            _ = NativeMethods.SendMessageW(handle, CancelMode, IntPtr.Zero, IntPtr.Zero);
        };
        during.Start();
        rescue.Start();
        _ = NativeMethods.SendMessageW(handle, SysCommand, Move, IntPtr.Zero);   // returns when the loop ends
        during.Stop();
        rescue.Stop();
        failure?.Throw();
        Assert.True(ran, "Windows' move loop ended before anything ran inside it");
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetClientRect(IntPtr window, out Client client);
    }

    /// <summary>A window's inside, in device pixels from its own corner.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Client
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    // ---- the screen in the window's own units ----

    [Theory]
    [InlineData(1.0, 0, 0, 1920, 1040, 0, 0, 1920, 1040)]
    [InlineData(1.25, 0, 0, 1366, 728, 0, 0, 1092.8, 582.4)]   // a 768 laptop panel at 125%
    [InlineData(1.5, 0, 0, 1920, 1032, 0, 0, 1280, 688)]
    // a screen to the right of the main one, at 150%: where its units begin is scaled too
    [InlineData(1.5, 1920, 0, 3286, 728, 1280, 0, 2190.6666666666665, 485.3333333333333)]
    [InlineData(1.25, -1366, 0, 0, 728, -1092.8, 0, 0, 582.4)]   // a screen to the left of the main one, at negative pixels
    public void AScreensUsableAreaIsGivenInTheWindowsOwnUnitsAtAnyDpi(double scale, int left, int top, int right, int bottom, double x,
        double y, double right2, double bottom2)
    {
        Rect units = ScrollAccess.WorkInUnits(left, top, right, bottom, new Matrix(1 / scale, 0, 0, 1 / scale, 0, 0));
        Assert.Equal(x, units.Left, 6);
        Assert.Equal(y, units.Top, 6);
        Assert.Equal(right2, units.Right, 6);
        Assert.Equal(bottom2, units.Bottom, 6);
    }

    [Fact]
    public void TheSecondScreenOfTheTestsIsSmallerThanTheMainOneInUnitsAndBesideIt()
    {
        Assert.Equal(1092.8, Small.Width, 3);
        Assert.Equal(582.4, Small.Height, 3);
        // 2400 pixels at 125% is 1920 units, from the corner
        Assert.True(Small.Left > Big.Left + Big.Width - 1, "it begins to the right of the main screen");
    }

    // ---- from the moment it is shown ----

    [Fact]
    public void TheWindowIsHeldToItsOwnScreenBeforeItIsFirstDrawnNotOnlyAtItsFirstSizeChange() => Sta.Run(() =>
    {
        // the answer is the second screen's only once the window has a handle, as Windows' is; before it the main screen's
        using IDisposable area = ScrollAccess.UseWorkArea(w => new System.Windows.Interop.WindowInteropHelper(w).Handle == IntPtr.Zero
            ? null
            : Small);
        Window w = Designed(Small.Left + 50, Small.Top + 10);
        ScrollAccess.FitToScreen(w);
        double atHandle = double.NaN;
        w.SourceInitialized += (_, _) => atHandle = w.MaxHeight;   // after the follower's own, which was made first
        double atFirstDraw = double.NaN;
        w.ContentRendered += (_, _) => atFirstDraw = w.MaxHeight;
        w.Show();
        Assert.True(Sta.Until(() => w.IsLoaded && !double.IsNaN(atFirstDraw)));
        Assert.Equal(Small.Height, atHandle, 3);
        Assert.Equal(Small.Height, atFirstDraw, 3);
        Assert.Equal(Small.Width, w.MaxWidth, 3);   // wider than the screen is never allowed either
        AssertInside(w, Small, "shown");
        w.Close();
    });

    // ---- when it moves, the DPI changes or the taskbar changes ----

    /// <summary>A window as big as its content, like a dialog, put somewhere before it is shown.</summary>
    private static Window AsBigAsItsContent(double left, double top, SizeToContent sized = SizeToContent.WidthAndHeight)
    {
        Window w = new()
        {
            Content = new Border { Width = 300, Height = 200 },
            SizeToContent = sized,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Left = left,
            Top = top,
        };
        if (sized == SizeToContent.Height) { w.Width = 400; }
        ScrollAccess.FitToScreen(w);
        return w;
    }

    // Windows places it on whole pixels
    private static bool At(Window w, double left, double top) => Math.Abs(w.Left - left) <= 1 && Math.Abs(w.Top - top) <= 1;

    private static string Where(Window w, Rect screen) =>
        $"{w.Left - screen.Left:0.#},{w.Top - screen.Top:0.#} ({w.ActualWidth:0.#} x {w.ActualHeight:0.#})";

    /// <summary>The size such a window comes to, measured in the middle of a screen.</summary>
    private static Size Natural(SizeToContent sized)
    {
        Window w = AsBigAsItsContent(Big.Left + 700, Big.Top + 400, sized);
        w.Show();
        Looks.Settle(w);
        Size size = new(w.ActualWidth, w.ActualHeight);
        w.Close();
        return size;
    }

    // sgc-shared#272: before its content is measured, such a window is as big as Windows made it or as its screen lets it be.
    // That is not its size, and it is not moved for it
    [Theory]
    [InlineData(SizeToContent.Height, false, 500, -10)]          // low, with 10 units to spare below it
    [InlineData(SizeToContent.WidthAndHeight, false, 500, -10)]
    [InlineData(SizeToContent.WidthAndHeight, false, -10, 300)]  // near the right edge
    [InlineData(SizeToContent.WidthAndHeight, false, -10, -10)]  // and in the corner
    [InlineData(SizeToContent.Height, true, 200, -10)]           // the same on the second, smaller screen
    [InlineData(SizeToContent.WidthAndHeight, true, -10, -10)]
    [InlineData(SizeToContent.Manual, false, -10, -10)]          // one with a size of its own
    public void PutWhereItFitsBeforeItIsShownAWindowOpensWhereItWasPut(SizeToContent sized, bool second,
        double across, double down) => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Rect screen = second ? Small : Big;
        Size size = sized == SizeToContent.Manual ? new Size(320, 240) : Natural(sized);
        // below zero: so far from the right or lower edge
        double left = across < 0 ? screen.Right - size.Width + across : screen.Left + across;
        double top = down < 0 ? screen.Bottom - size.Height + down : screen.Top + down;
        Window w = AsBigAsItsContent(left, top, sized);
        if (sized == SizeToContent.Manual) { (w.Width, w.Height) = (size.Width, size.Height); }
        List<string> moved = [];
        w.LocationChanged += (_, _) => { if (!At(w, left, top)) { moved.Add(Where(w, screen)); } };
        w.Show();
        Looks.Settle(w);
        Assert.True(At(w, left, top),
            $"put at {left - screen.Left:0.#},{top - screen.Top:0.#} of {screen.Width:0} x {screen.Height:0}, it opened at "
                + $"{Where(w, screen)}; on the way: {string.Join(" | ", moved)}");
        Assert.Empty(moved);   // nor moved away and back
        Assert.Equal(size.Width, w.ActualWidth, 1.0);
        Assert.Equal(size.Height, w.ActualHeight, 1.0);
        w.Close();
    });

    // and one that does not fit where it was put is moved up and left just far enough, with its own size and before a person sees it
    [Theory]
    [InlineData(SizeToContent.Height, false)]
    [InlineData(SizeToContent.WidthAndHeight, false)]
    [InlineData(SizeToContent.WidthAndHeight, true)]
    public void PutWhereItDoesNotFitItIsMovedJustFarEnoughAndOnlyOnce(SizeToContent sized, bool second) => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Rect screen = second ? Small : Big;
        Size size = Natural(sized);
        Window w = AsBigAsItsContent(screen.Right - 100, screen.Bottom - 60, sized);
        double left = screen.Right - size.Width, top = screen.Bottom - size.Height;
        List<string> moved = [];
        w.LocationChanged += (_, _) => { if (w.Top < top - 1 || w.Left < left - 1) { moved.Add(Where(w, screen)); } };
        w.Show();
        Rect seen = SeenFrame.Of(w);
        // the edge a person sees meets the screen's
        (left, top) = (left + w.Left + w.ActualWidth - seen.Right, top + w.Top + w.ActualHeight - seen.Bottom);
        Assert.True(At(w, left, top),
            $"when Show returned it was at {Where(w, screen)}, not {left - screen.Left:0.#},{top - screen.Top:0.#}");
        Looks.Settle(w);
        Assert.True(At(w, left, top), $"it opened at {Where(w, screen)}, not {left - screen.Left:0.#},{top - screen.Top:0.#}");
        Assert.Empty(moved);   // never further than it needed
        w.Close();
    });

    [Fact]
    public void AWindowDraggedToASmallerScreenIsHeldToItAndRaisedAgainOnTheBiggerOne() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(100);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.MaxHeight);
        Assert.Equal(580, w.ActualHeight, 0.5);   // at 100% the window is the size it was designed at

        w.Top = Small.Top + 10;
        w.Left = Small.Left + 40;   // moved onto the laptop panel: a real move, which raises the window's own LocationChanged
        w.UpdateLayout();
        Assert.Equal(Small.Height, w.MaxHeight, 3);
        Assert.Equal(Small.Width, w.MaxWidth, 3);
        AssertInside(w, Small, "on the small screen");   // 580 tall on a screen 582 tall

        w.Left = Big.Left + 100;   // and back
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.MaxHeight);   // raised again: it is not stuck at the small screen's
        Assert.Equal(Big.Width, w.MaxWidth);
        w.Close();
    });

    [Fact]
    public void ATextSizeThatFilledTheBigScreenIsHeldToTheSmallOneAndComesBackWhenTheWindowDoes() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(225);
        double growth = TextScale.GrowthFor(2.25);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(580 * growth, w.Height, 0.5);   // 942 of the 957 the big screen allows
        AssertInside(w, Big, "big");

        w.Top = Small.Top;
        w.Left = Small.Left + 40;
        w.UpdateLayout();
        Assert.Equal(Small.Height * 0.92, w.Height, 0.5);   // held to 92% of the screen it is on now
        AssertInside(w, Small, "small");

        w.Left = Big.Left + 100;
        w.UpdateLayout();
        Assert.Equal(580 * growth, w.Height, 0.5);   // raised again, not left small, and from the designed size, not the held one
        Assert.Equal(480 * growth, w.Width, 0.5);
        AssertInside(w, Big, "big again");
        w.Close();
    });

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

    private sealed class DpiProbe : Window
    {
        internal Action? AfterTheEvent { get; set; }

        internal void Say()
        {
            OnDpiChanged(new DpiScale(1, 1), new DpiScale(1.5, 1.5));
            AfterTheEvent?.Invoke();   // what WPF does once the event has been raised: it sets the rectangle Windows suggested
        }
    }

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
        Assert.True(Sta.Until(() => w.MaxHeight == 600 && w.MaxWidth == 900, TimeSpan.FromSeconds(5)), $"{w.MaxWidth} x {w.MaxHeight}");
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
        Assert.True(Sta.Until(() => w.MaxHeight == 640, TimeSpan.FromSeconds(5)), $"MaxHeight is {w.MaxHeight}");
        w.UpdateLayout();
        AssertInside(w, area, "taskbar grew");
        area = new Rect(-10000, -10000, 1000, 500);
        // anything else about the system is not its business
        _ = mine.DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
        _ = Sta.Until(() => w.MaxHeight != 640, TimeSpan.FromMilliseconds(300));   // gives it the time it would take
        Assert.Equal(640, w.MaxHeight);
        w.Close();
    });

    private static Delegate[] Subscribers() =>
        ((Delegate?)typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged),
            BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null))?.GetInvocationList()
        ?? [];

    // ---- nothing is resized or moved under the person's hand ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // the app asked for the window's handle before it was shown
    public void WhileThePersonDragsTheWindowIsNeitherResizedNorMovedAndWhenTheyLetGoItIsFittedToTheScreenItIsOn(bool handleFirst) =>
        Sta.Run(() =>
        {
            using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
            using IDisposable text = TextScale.Force(225);
            Window w = Designed(Big.Left + 100, Big.Top + 100);
            ScrollAccess.FitToScreen(w);
            if (handleFirst) { _ = new WindowInteropHelper(w).EnsureHandle(); }
            w.Show();
            w.UpdateLayout();
            (double height, double width) = (w.Height, w.Width);
            using Hold hold = new(w);
            w.Left = Small.Left + 40;   // dragged onto the smaller screen, so that the area under it changes while they hold it
            w.Top = Small.Bottom - 100;
            w.UpdateLayout();
            Assert.Equal(Big.Height, w.MaxHeight, 3);   // the limit, the size and the place all wait
            Assert.Equal(height, w.Height, 3);
            Assert.Equal(width, w.Width, 3);
            Assert.Equal(Small.Bottom - 100, w.Top, 0.5);
            hold.LetGo();
            w.UpdateLayout();
            Assert.Equal(Small.Height, w.MaxHeight, 3);
            Assert.Equal(Small.Height * 0.92, w.Height, 0.5);   // the size for the screen it is on now
            AssertInside(w, Small, "let go");
            w.Close();
        });

    [Fact]
    public void AResizeThePersonMakesIsNotTakenBackWhenTheyLetGoAtALargeTextSize() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(225);
        Window w = Designed(Big.Left + 100, Big.Top);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.True(w.Height < Big.Height * 0.93, "it opens at the 92% held for the text size");
        using (Hold hold = new(w))
        {
            // the bottom edge dragged to the foot of the screen: the window allows it (its maximum is the whole area)
            w.Height = Big.Height;
            w.UpdateLayout();
            hold.LetGo();
        }
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.Height, 0.5);   // as they left it, not snapped back to 92%
        AssertInside(w, Big, "after their resize");
        using (Hold hold = new(w))   // and dragging the enlarged window about the same screen by its title bar changes nothing either
        {
            w.Left += 200;
            hold.LetGo();
        }
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.Height, 0.5);
        w.Close();
    });

    [Fact]
    public void ATextSizeChangeAfterThePersonsResizeStillSizesTheWindowForTheNewText() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Window w = Designed(Big.Left + 100, Big.Top);
        ScrollAccess.FitToScreen(w);
        using (TextScale.Force(100))
        {
            w.Show();
            w.UpdateLayout();
            using (Hold hold = new(w))
            {
                w.Height = 700;
                hold.LetGo();
            }
            w.UpdateLayout();
            Assert.Equal(700, w.Height, 0.5);
            using (TextScale.Force(150))
            {
                // the Size still runs when the text size changed, from the size the person chose
                Assert.Equal(700 * TextScale.GrowthFor(1.5), w.Height, 0.5);
            }
        }
        w.Close();
    });

    [Fact]
    public void AMinimisedWindowIsNotFittedAndIsWhenItIsShownAgain() => Sta.Run(() =>
    {
        Rect screen = Big;
        using IDisposable area = ScrollAccess.UseWorkArea(_ => screen);
        using IDisposable text = TextScale.Force(225);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        double height = w.Height;
        w.WindowState = WindowState.Minimized;
        Assert.True(Sta.Until(() => w.WindowState == WindowState.Minimized));
        screen = Small;   // Windows reports another screen for a window that sits at -32000: nothing is done for it
        ScreenFollower.Of(w).Refit(force: true);
        ScreenFollower.Of(w).LetGo();
        Assert.Equal(Big.Height, w.MaxHeight, 3);
        // a minimised window reports the height of its title bar as its own: that is not a size to work from
        Assert.Equal(height, w.RestoreBounds.Height, 0.5);
        w.WindowState = WindowState.Normal;
        Assert.True(Sta.Until(() => w.WindowState == WindowState.Normal && w.MaxHeight < Big.Height, TimeSpan.FromSeconds(5)),
            $"MaxHeight is {w.MaxHeight}");
        Assert.Equal(Small.Height * 0.92, w.Height, 0.5);   // what could not be done while it was away is done now
        w.Close();
    });

    [Fact]
    public void AWindowThatGrewByItsContentWhileMinimisedIsHeldToItsScreenAndPutInViewWhenItIsShownAgain() => Sta.Run(() =>
    {
        // only the content changed (a Learn more opened by a poll, a message), not the screen or text size,
        // so no Size is pending and the area is the same
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        Border content = new() { Height = 300, Width = 400 };
        Window w = new()
        {
            Content = content,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Left = Big.Left + 100,
            Top = Big.Bottom - 340,   // low on the screen: it fits now, and will not when it grows
        };
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.True(w.Top + w.ActualHeight <= Big.Bottom + 0.5, "it fits to begin with");
        w.WindowState = WindowState.Minimized;
        Assert.True(Sta.Until(() => w.WindowState == WindowState.Minimized));
        content.Height = 700;
        w.UpdateLayout();
        w.WindowState = WindowState.Normal;
        Assert.True(Sta.Until(() => w.WindowState == WindowState.Normal));
        Assert.True(Sta.Until(() =>
        {
            w.UpdateLayout();
            return SeenFrame.Of(w).Bottom <= Big.Bottom + 0.5 && w.ActualHeight >= 700 - 0.5;
        }, TimeSpan.FromSeconds(5)),
            $"top {w.Top}, height {w.ActualHeight}, screen bottom {Big.Bottom}: it hangs below the screen's edge");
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

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    public void AResizeThePersonMadeIsKeptWhenTheyDragTheWindowToAScreenWithAnotherDpi(int percent) => Sta.Run(() =>
    {
        // The person widens the window and lets go (a resize of their own runs no Size, so the follower has not taken it yet); then they
        // drag it to a screen at another DPI. The DPI changes inside the drag, WPF puts back Windows' suggestion (the same width in units),
        // and the Size runs when they let go: it must work from their width
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        using IDisposable text = TextScale.Force(percent);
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
        Assert.Equal(480 * TextScale.GrowthFor(percent / 100.0), w.Width, 0.5);
        using (Hold hold = new(w))
        {
            w.Width = 700;   // the right edge dragged out
            hold.LetGo();
        }
        w.UpdateLayout();
        Assert.Equal(700, w.Width, 0.5);
        using (Hold hold = new(w))   // and the window dragged by its title bar onto a screen at another DPI
        {
            w.AfterTheEvent = () => w.Width = 700;   // Windows' suggestion keeps the width it had in units
            w.Say();
            Looks.Settle(w);   // what is queued after Windows' message runs, while the window is still held
            Assert.Equal(700, w.Width, 0.5);   // nothing under the hand
            hold.LetGo();
        }
        Looks.Settle(w);
        Assert.Equal(700, w.Width, 0.5);   // their width, not the 480 the window was designed at
        w.Close();
    });

    [Fact]
    public void AResizeThePersonMadeIsKeptWhenTheDisplayScaleChangesWithoutADrag() => Sta.Run(() =>
    {
        // The display scale is changed in Windows' settings after the person widened the window: the DPI change arrives with no drag, and
        // the Size in the event and the one after Windows' message both work from their width
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        using IDisposable text = TextScale.Force(100);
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
        using (Hold hold = new(w))
        {
            w.Width = 700;
            hold.LetGo();
        }
        w.UpdateLayout();
        double inTheEvent = double.NaN;
        w.AfterTheEvent = () =>
        {
            inTheEvent = w.Width;   // what the Size in the event left
            w.Width = 700;   // Windows' suggestion
        };
        w.Say();
        Looks.Settle(w);
        Assert.Equal(700, inTheEvent, 0.5);
        Assert.Equal(700, w.Width, 0.5);
        w.Close();
    });

    [Fact]
    public void AResizeThePersonMakesAfterWindowsSuggestionInTheSameDragIsTheirs() => Sta.Run(() =>
    {
        // Only the size WPF set from Windows' rectangle is not the person's. The DPI changes mid edge-resize (the edge crossed onto another
        // DPI), WPF sets the suggestion, they keep dragging, and the height they let go at is theirs
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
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
        Assert.Equal(580 * TextScale.GrowthFor(2.25), w.Height, 0.5);
        using (Hold hold = new(w))
        {
            w.AfterTheEvent = () => w.Height = 900;   // Windows' suggestion
            w.Say();
            Looks.Settle(w);
            w.Height = 800;   // and the person goes on dragging the edge
            hold.LetGo();
        }
        Looks.Settle(w);
        Assert.Equal(800, w.Height, 0.5);   // theirs, not the rule's 942 from the design
        using (TextScale.Force(100))
        {
            Assert.Equal(800 / TextScale.GrowthFor(2.25), w.Height, 0.5);   // and it is the size the window is designed at from now on
        }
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

    [HiddenDesktopFact]
    public void InsideWindowsOwnMoveLoopNothingIsResizedEvenWithNoMouseButtonDownAndWhenTheLoopEndsTheWindowIsFitted() => Sta.Run(() =>
    {
        // the real path: Windows' keyboard move loop sends WM_ENTERSIZEMOVE and WM_EXITSIZEMOVE
        // and reports that it holds the window while running
        Assert.True(HiddenDesktop.IsHere, "a real move loop runs only on the hidden desktop: see InARealMoveLoop");
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        Window w = Designed(Big.Left + 100, Big.Top + 50);
        ScrollAccess.FitToScreen(w);
        using IDisposable text = TextScale.Force(100);
        w.Show();
        w.UpdateLayout();
        Assert.False(ScreenFollower.HeldByWindows(w), "no move loop holds a window that is not being moved");
        bool heldInside = false;
        double heightInside = double.NaN;
        IDisposable? bigger = null;
        InARealMoveLoop(w, () =>
        {
            heldInside = ScreenFollower.HeldByWindows(w);
            bigger = TextScale.Force(150);   // the text size changes while the window is held: nothing is done under the hand
            w.UpdateLayout();
            heightInside = w.Height;
        });
        using (bigger)
        {
            Assert.True(heldInside, "Windows' move loop holds the window, keyboard or mouse");
            Assert.Equal(580, heightInside, 0.5);
            Assert.False(ScreenFollower.HeldByWindows(w));
            w.UpdateLayout();
            // done when the loop ended (where: the keyboard move brings a window that is on no screen onto one)
            Assert.Equal(580 * TextScale.GrowthFor(1.5), w.Height, 0.5);
        }
        w.Close();
    });

    [HiddenDesktopFact]
    public void ADragWhoseEndNeverReachedTheWindowIsLetGoOfAtTheNextFitOnceWindowsNoLongerHoldsIt() => Sta.Run(() =>
    {
        // The WM_EXITSIZEMOVE of a real move loop is lost before the follower sees it;
        // the window must not stop following its screen for good
        Assert.True(HiddenDesktop.IsHere, "a real move loop runs only on the hidden desktop: see InARealMoveLoop");
        Rect screen = Big;   // whatever the keyboard move does with the window's place (it brings a window that is on no screen onto one)
        using IDisposable area = ScrollAccess.UseWorkArea(_ => screen);
        Window w = Designed(Big.Left + 100, Big.Top + 50);
        ScrollAccess.FitToScreen(w);
        using IDisposable text = TextScale.Force(100);
        w.Show();
        w.UpdateLayout();
        int lost = 0;
        HwndSource source = HwndSource.FromHwnd(HandleOf(w));
        HwndSourceHook swallow = (IntPtr _, int message, IntPtr _, IntPtr _, ref bool handled) =>
        {
            // added after the follower's own hook, so asked first: the follower never hears it
            if (message == ExitSizeMove)
            {
                lost++;
                handled = true;
            }
            return IntPtr.Zero;
        };
        source.AddHook(swallow);
        InARealMoveLoop(w, () => { });
        source.RemoveHook(swallow);
        Assert.Equal(1, lost);
        using (TextScale.Force(150))   // the next thing that asks for a fit
        {
            w.UpdateLayout();
            Assert.Equal(580 * TextScale.GrowthFor(1.5), w.Height, 0.5);
        }
        screen = Small;   // and it goes on following its screen after that: moved onto the small one
        w.Left = Small.Left + 40;
        w.Top = Small.Top;
        w.UpdateLayout();
        Assert.Equal(Small.Height, w.MaxHeight, 3);
        AssertInside(w, Small, "moved to the small screen after the lost end of a drag");
        w.Close();
    });

    [Fact]
    public void ADragThatIsStillGoingOnIsNotEndedWhenAFitIsAskedFor() => Sta.Run(() =>
    {
        // the guard asks Windows, not the window's state or focus (a maximised window
        // dragged out of its maximum changes state inside the move)
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(225);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        double height = w.Height;
        using Hold hold = new(w);
        w.Left = Small.Left + 40;
        w.Top = Small.Bottom - 100;
        ScreenFollower.Of(w).Refit(force: true);
        using (TextScale.Force(150)) { w.UpdateLayout(); }
        w.UpdateLayout();
        Assert.Equal(height, w.Height, 0.5);   // nothing under the hand
        Assert.Equal(Small.Bottom - 100, w.Top, 0.5);
        hold.LetGo();
        w.UpdateLayout();
        AssertInside(w, Small, "let go");
        w.Close();
    });

    [TwoScreensFact]
    public void OnASecondScreenTheUsableAreaIsThatScreensNotTheMainOnes() => Sta.Run(() =>
    {
        // On the main screen the answer is the same as the fallback's,
        // so only a second screen shows that the handle's own screen is the one asked for
        TwoScreensFactAttribute.Screen second = TwoScreensFactAttribute.Second();
        Window w = new()
        {
            Width = 300,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -30000,
            Top = -30000,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        w.Show();
        w.UpdateLayout();
        Assert.True(TwoScreensFactAttribute.PutAt(w, second.Work.X + 20, second.Work.Y + 20),
            "the window could not be put on the second screen");
        Assert.True(Sta.Until(() => ScrollAccess.OnScreenWorkArea(w) is { } r && !r.IsEmpty), "no area");
        Rect units = ScrollAccess.OnScreenWorkArea(w)!.Value;
        Matrix toDevice = PresentationSource.FromVisual(w)!.CompositionTarget!.TransformToDevice;
        Rect pixels = new(toDevice.Transform(units.TopLeft), toDevice.Transform(units.BottomRight));
        Assert.Equal(second.Work.X, pixels.X, 1);
        Assert.Equal(second.Work.Y, pixels.Y, 1);
        Assert.Equal(second.Work.Width, pixels.Width, 1);
        Assert.Equal(second.Work.Height, pixels.Height, 1);
        Assert.NotEqual(SystemParameters.WorkArea, units);   // and not the main screen's
        w.Close();
    });

    // ---- maximised: Windows fits the window, not the follower ----

    /// <summary>A window with Maximise, held to the screen unless <paramref name="held"/> is false, and what it holds: a page that fills
    /// it.</summary>
    private static (Window Window, Border Page) Resizable(WindowState state = WindowState.Normal, bool held = true)
    {
        Border page = new();
        Window w = new()
        {
            Content = page,
            Width = 420,
            Height = 376,
            MinWidth = 200,
            MinHeight = 200,
            Left = 200,
            Top = 100,
            WindowStartupLocation = WindowStartupLocation.Manual,
            WindowState = state,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        if (held) { ScrollAccess.FitToScreen(w); }
        return (w, page);
    }

    /// <summary>The window's page reaches every edge of its inside, to the pixel.</summary>
    private static void AssertFilled(Window w, Border page, string when)
    {
        _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(300));   // Windows' messages, and what they posted
        w.UpdateLayout();
        Assert.True(NativeMethods.GetClientRect(HandleOf(w), out Client inside));
        Point corner = page.PointToScreen(new Point(page.ActualWidth, page.ActualHeight)), start = page.PointToScreen(new Point(0, 0));
        string seen =
            $"{when}: page {corner - start}, inside {inside.Right} x {inside.Bottom}, at {VisualTreeHelper.GetDpi(w).DpiScaleX:P0}";
        Assert.True(inside.Right > 0
            && Math.Abs(inside.Right - (corner.X - start.X)) <= 1.01
            && Math.Abs(inside.Bottom - (corner.Y - start.Y)) <= 1.01, seen);
    }

    [HiddenDesktopFact]
    public void AMaximisedWindowIsFilledToItsEdgesOnEveryScreenAndHeldToItsScreenAgainAfterwards() => Sta.Run(() =>
    {
        foreach (bool second in (bool[])(new TwoScreensFactAttribute().Skip is null ? [false, true] : [false]))
        {
            string on = second ? "second screen" : "main screen";
            (Window w, Border page) = Resizable();
            w.Show();
            try
            {
                if (second)
                {
                    Rect work = TwoScreensFactAttribute.Second().Work;
                    Assert.True(TwoScreensFactAttribute.PutAt(w, work.X + 100, work.Y + 100));
                }
                AssertFilled(w, page, $"{on}, opened");
                Size before = new(w.ActualWidth, w.ActualHeight);
                w.WindowState = WindowState.Maximized;
                AssertFilled(w, page, $"{on}, maximised");
                w.WindowState = WindowState.Minimized;
                w.WindowState = WindowState.Maximized;
                AssertFilled(w, page, $"{on}, minimised and back");
                w.WindowState = WindowState.Normal;
                AssertFilled(w, page, $"{on}, restored");
                Assert.Equal(before, new Size(w.ActualWidth, w.ActualHeight));
                Rect area = ScrollAccess.WorkAreaOf(w);
                Assert.Equal((area.Width, area.Height), (w.MaxWidth, w.MaxHeight));
            }
            finally { w.Close(); }
        }
    });

    [HiddenDesktopFact]
    public void AWindowThatOpensMaximisedIsFilledToo() => Sta.Run(() =>
    {
        (Window w, Border page) = Resizable(WindowState.Maximized);   // as one that was maximised when it was last closed
        w.ShowActivated = true;   // WPF opens no maximised window without it
        w.Show();
        try
        {
            AssertFilled(w, page, "opened maximised");
            using (TextScale.Force(225)) { AssertFilled(w, page, "text at 225%"); }
        }
        finally { w.Close(); }
    });

    [HiddenDesktopFact(RealScreen = true)]
    public void AMaximisedWindowIsAsLargeAsWindowsMakesOne() => Sta.Run(() =>
    {
        // beside a window that nothing holds; also with the whole screen as the usable area,
        // as where the taskbar hides itself (Windows' own area stays the PC's)
        Rect screen = new(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        (Point Start, Point Foot) plain = Maximised(held: false);
        Assert.Equal(plain, Maximised(held: true));
        using (ScrollAccess.UseWorkArea(_ => screen)) { Assert.Equal(plain, Maximised(held: true)); }

        static (Point Start, Point Foot) Maximised(bool held)
        {
            (Window w, Border page) = Resizable(held: held);
            w.Show();
            try
            {
                w.WindowState = WindowState.Maximized;
                AssertFilled(w, page, held ? "held, maximised" : "not held, maximised");
                return (page.PointToScreen(new Point(0, 0)), page.PointToScreen(new Point(page.ActualWidth, page.ActualHeight)));
            }
            finally { w.Close(); }
        }
    });

    // ---- the maximum the window was designed with ----

    [Fact]
    public void AMaximumTheWindowWasDesignedWithIsNeverRaisedByABiggerScreen() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Window w = Designed(Big.Left, Big.Top, maxHeight: 500);
        ScrollAccess.FitToScreen(w);
        w.Show();
        Assert.Equal(500, w.MaxHeight);
        w.Left = Small.Left;
        w.UpdateLayout();
        Assert.Equal(500, w.MaxHeight);   // the small screen is 582 tall
        w.MaxHeight = 400;   // and one the window's own code sets later is its own from then on
        w.Left = Big.Left;
        w.UpdateLayout();
        Assert.Equal(400, w.MaxHeight);
        w.MaxHeight = 700;   // more than the small screen has: the screen holds it, once it is on it
        w.Left = Small.Left;
        w.UpdateLayout();
        Assert.Equal(Small.Height, w.MaxHeight, 3);
        w.Close();
    });

    // ---- one sequence: the text size, the content and the screen ----

    [Fact]
    public void TheTextSizeTheContentAndTheScreenChangingInOneSequenceNeverLeaveTheWindowOffItsScreenOrWithItsButtonCutOff() =>
        Sta.Run(() =>
        {
            // Size (text size) and Place (content, screen) both act on this fixed-size window, like the main one;
            // after every step it must be inside its screen
            using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
            Window w = Designed(Big.Left + 100, Big.Top + 700);   // low on the big screen
            ScrollAccess.FitToScreen(w);
            Button footer = (Button)((Grid)w.Content).Children[1];
            ScrollViewer scroll = (ScrollViewer)((Grid)w.Content).Children[0];
            void Check(Rect screen, string when)
            {
                AssertInside(w, screen, when);
                Rect foot = footer.TransformToAncestor(w).TransformBounds(new Rect(footer.RenderSize));
                Assert.True(footer.IsVisible && foot.Bottom <= w.RenderSize.Height + 0.5, $"{when}: the button is cut off");
            }
            using (TextScale.Force(100))
            {
                w.Show();
                Check(Big, "opened low");   // 580 tall from 700 down on 1040: pulled up when it is first drawn
                using (TextScale.Force(225))
                {
                    Check(Big, "225% on the big screen");
                    // the content shrinks: a window of a fixed size does not follow it (one as tall as its content does, in the next test)
                    ((Border)scroll.Content).Height = 40;
                    Check(Big, "225% with less content");
                    using (Hold hold = new(w))   // dragged across, and dropped low on the small screen
                    {
                        w.Left = Small.Left + 30;
                        w.Top = Small.Bottom - 150;
                        hold.LetGo();
                    }
                    Check(Small, "225% on the small screen, dropped low");
                    Assert.Equal(Small.Height * 0.92, w.Height, 0.5);
                    using (TextScale.Force(150))
                    {
                        Check(Small, "150% on the small screen");
                        w.Left = Big.Left + 10;
                        Check(Big, "150% back on the big screen");
                        // raised again, from the design, not from what the small screen cut it to
                        Assert.Equal(580 * TextScale.GrowthFor(1.5), w.Height, 0.5);
                    }
                }
                Assert.Equal(580, w.Height, 0.5);   // 100% is the design again, whichever screen it passed over
                Check(Big, "100% again");
            }
            w.Close();
        });

    [Fact]
    public void AWindowAsTallAsItsContentFollowsTheTextSizeItsContentAndTheScreenInOneSequence() => Sta.Run(() =>
    {
        // The windows that both grow with the text and are held to the screen (About, Settings, the setup notice, the confirm and progress
        // windows) are as tall as what they hold. Here the text size widens it, a Learn more makes it taller after it is placed,
        // and it is dragged to a smaller screen, in one sequence
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Border content = new() { Height = 300, Width = 100 };
        Button footer = new() { Content = "Close", Height = 30 };
        ScrollViewer scroll = new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid grid = new();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(footer, 1);
        grid.Children.Add(scroll);
        grid.Children.Add(footer);
        Window w = new()
        {
            Content = grid,
            Width = 480,
            MinWidth = 380,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            ShowInTaskbar = false,
            Left = Big.Left + 100,
            Top = Big.Bottom - 450,   // low on the big screen: it fits when it opens, and will not when it grows
        };
        TextScale.SetGrows(w, true);
        ScrollAccess.FitToScreen(w);
        double chrome = double.NaN;   // all but the content: the title bar, the frame and the button
        void Check(Rect screen, string when)
        {
            Looks.Settle(w);
            AssertInside(w, screen, when);
            Rect foot = footer.TransformToAncestor(w).TransformBounds(new Rect(footer.RenderSize));
            Assert.True(footer.IsVisible && foot.Bottom <= w.RenderSize.Height + 0.5, $"{when}: the button is cut off");
            // as tall as what it holds, and never taller than the screen
            Assert.Equal(Math.Min(content.Height + chrome, screen.Height), w.ActualHeight, 1.0);
        }
        using (TextScale.Force(100))
        {
            w.Show();
            Looks.Settle(w);
            chrome = w.ActualHeight - content.Height;
            Check(Big, "opened low at 100%");
            using (TextScale.Force(150))
            {
                Check(Big, "150% on the big screen");
                Assert.Equal(480 * TextScale.GrowthFor(1.5), w.Width, 0.5);
                double top = w.Top;
                content.Height = 700;   // a Learn more opened: it grows past the foot of the screen
                Check(Big, "grown at 150% on the big screen");
                Assert.True(w.Top < top - 100, $"it was not moved up to keep its foot on the screen (top {w.Top}, was {top})");
                using (Hold hold = new(w))   // dragged to the smaller screen and dropped low on it
                {
                    w.Left = Small.Left + 30;
                    w.Top = Small.Bottom - 120;
                    hold.LetGo();
                }
                Check(Small, "dropped low on the small screen, held to it");
                Assert.Equal(Small.Height, w.MaxHeight, 3);
                content.Height = 150;   // the Learn more closed
                Check(Small, "shrunk on the small screen");
                w.Top = Small.Bottom - w.ActualHeight - 10;   // put low on the same screen
                double low = w.Top;
                content.Height = 450;   // and opened again
                Check(Small, "grown again on the small screen");
                Assert.True(w.Top < low - 100, $"it was not moved up on the small screen (top {w.Top}, was {low})");
                using (TextScale.Force(225))
                {
                    Check(Small, "225% on the small screen");
                    Assert.Equal(480 * TextScale.GrowthFor(2.25), w.Width, 0.5);
                    w.Left = Big.Left + 10;   // back to the big screen
                    Check(Big, "225% back on the big screen");
                    Assert.Equal(Big.Height, w.MaxHeight, 3);   // raised again
                    content.Height = 1500;   // more than any screen holds
                    Check(Big, "taller than the big screen at 225%");
                    Assert.Equal(Big.Bottom, SeenFrame.Of(w).Bottom, 0.5);
                }
            }
            Check(Big, "100% again");
            Assert.Equal(480, w.Width, 0.5);
        }
        w.Close();
    });

    // ---- nothing outlives the window ----

    [Fact]
    public void AWindowThatClosesLetsGoOfWindowsSettingsAndOneThatFollowsAgainDoesNotPileUp() => Sta.Run(() =>
    {
        int before = Subscribers().Count(d => d.Target is ScreenFollower);
        for (int i = 0; i < 5; i++)
        {
            Window w = Designed(Big.Left, Big.Top);
            using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
            ScrollAccess.FitToScreen(w);
            w.Show();
            ScreenFollower follower = ScreenFollower.Of(w);
            Assert.True(follower.IsListening);
            Assert.Equal(before + 1, Subscribers().Count(d => d.Target is ScreenFollower));
            w.Close();
            Assert.False(follower.IsListening);
            Assert.Equal(before, Subscribers().Count(d => d.Target is ScreenFollower));
        }
    });

    [Fact]
    public void AWindowThatWasNeverShownHoldsNothingBeyondItself() => Sta.Run(() =>
    {
        int before = Subscribers().Length;
        Window w = Designed(Big.Left, Big.Top);
        ScrollAccess.FitToScreen(w);
        // it is listening to Windows only once it has a handle, so only once it will be closed
        Assert.Equal(before, Subscribers().Length);
        Assert.False(ScreenFollower.Of(w).IsListening);
    });
}
