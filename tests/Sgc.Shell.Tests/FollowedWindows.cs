// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Sgc.Shell.Tests;

/// <summary>Windows and made-up screens for the tests of <see cref="ScreenFollower"/>, and the messages Windows sends while a person moves
/// one.</summary>
internal static class FollowedWindows
{
    /// <summary>The main screen: 1920 by 1040 usable, at 100%, at the far corner.</summary>
    internal static readonly Rect Big = new(-10000, -10000, 1920, 1040);

    /// <summary>A second screen to its right: a 1366 by 728 laptop panel at 125%, so 1093 by 582 units, beginning where Big ends.</summary>
    internal static readonly Rect Small = ScrollAccess.WorkInUnits(2400, 0, 2400 + 1366, 728,
        new Matrix(1 / 1.25, 0, 0, 1 / 1.25, -10000, -10000));

    /// <summary>Which of the two screens the window is on: the one its left edge is in.</summary>
    internal static Rect? ScreenOf(Window window) => window.Left >= Small.Left ? Small : Big;

    internal static Window Designed(double left, double top, double maxHeight = double.PositiveInfinity)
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

    internal static void AssertInside(Window w, Rect area, string when)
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

    internal const int EnterSizeMove = 0x0231;
    internal const int ExitSizeMove = 0x0232;

    internal static IntPtr HandleOf(Window w) => new WindowInteropHelper(w).Handle;

    /// <summary>
    /// Acts as the person holding the window: sends WM_ENTERSIZEMOVE and has Windows report that a move loop holds it,
    /// which only a real loop does and a test cannot be in. <see cref="LetGo"/> sends WM_EXITSIZEMOVE.
    /// </summary>
    internal sealed class Hold : IDisposable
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

    internal static class NativeMethods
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
    internal struct Client
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    internal sealed class DpiProbe : Window
    {
        internal Action? AfterTheEvent { get; set; }

        internal void Say()
        {
            OnDpiChanged(new DpiScale(1, 1), new DpiScale(1.5, 1.5));
            AfterTheEvent?.Invoke();   // what WPF does once the event has been raised: it sets the rectangle Windows suggested
        }
    }

    internal static Delegate[] Subscribers() =>
        ((Delegate?)typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged),
            BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null))?.GetInvocationList()
        ?? [];

    /// <summary>A window with Maximise, held to the screen unless <paramref name="held"/> is false, and what it holds: a page that fills
    /// it.</summary>
    internal static (Window Window, Border Page) Resizable(WindowState state = WindowState.Normal, bool held = true)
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
}
