// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>The part of an open window that a person sees, in WPF units: a window has invisible borders at its left, right and bottom, and
/// those may reach past the edge of a screen. Asked of Windows here, not of the code under test.</summary>
internal static class SeenFrame
{
    /// <summary>The seen frame of an open window; the whole window while it has no handle.</summary>
    internal static Rect Of(Window window)
    {
        double scale = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        Thickness border = Borders(window);
        return new Rect(
            new Point(window.Left + (border.Left / scale), window.Top + (border.Top / scale)),
            new Point(window.Left + window.ActualWidth - (border.Right / scale),
                window.Top + window.ActualHeight - (border.Bottom / scale)));
    }

    /// <summary>Its invisible borders, in the units this thread is given the window's own rectangle in: Windows gives the frame in device
    /// pixels whatever the thread, so both are read that way and brought back.</summary>
    internal static Thickness Borders(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) { return default; }
        Assert.True(NativeMethods.GetWindowRect(handle, out Placement.PixelRect given));
        IntPtr before = NativeMethods.SetThreadDpiAwarenessContext(-3);   // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE
        Assert.NotEqual(0, before);
        Assert.True(NativeMethods.GetWindowRect(handle, out Placement.PixelRect all));
        Assert.NotEqual(0, NativeMethods.SetThreadDpiAwarenessContext(before));
        // DWMWA_EXTENDED_FRAME_BOUNDS
        Assert.Equal(0,
            NativeMethods.DwmGetWindowAttribute(handle, 9, out Placement.PixelRect seen, Marshal.SizeOf<Placement.PixelRect>()));
        double pixels = (double)(all.Right - all.Left) / (given.Right - given.Left);
        return new Thickness(Math.Round((seen.Left - all.Left) / pixels), Math.Round((seen.Top - all.Top) / pixels),
            Math.Round((all.Right - seen.Right) / pixels), Math.Round((all.Bottom - seen.Bottom) / pixels));
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out Placement.PixelRect rect);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Placement.PixelRect value, int size);
    }
}

/// <summary>What <see cref="HiddenBorder"/> says of real windows, and of them in a program that Windows scales: the full check runs the
/// marked classes that way once more (it differs only on a screen above 100%).</summary>
[Collection("TextScale")]
[Trait("Tier", "Window")]
[Trait("Screen", "Size")]
public sealed class HiddenBorderTests
{
    [Theory]
    [InlineData(ResizeMode.CanResize)]
    [InlineData(ResizeMode.CanMinimize)]
    [InlineData(ResizeMode.NoResize)]
    public void AWindowsInvisibleBordersAreAtItsSidesAndBottomBeforeAndAfterItIsShown(ResizeMode sizes) => Sta.Run(() =>
    {
        Window w = new()
        {
            ResizeMode = sizes,
            Width = 300,
            Height = 200,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = 0
        };
        IntPtr handle = new WindowInteropHelper(w).EnsureHandle();
        HiddenBorder made = HiddenBorder.Of(handle);
        w.Show();
        w.UpdateLayout();
        Thickness border = SeenFrame.Borders(w);
        HiddenBorder shown = HiddenBorder.Of(handle);
        Assert.Equal((border.Left, border.Top, border.Right, border.Bottom),
            ((double)shown.Left, (double)shown.Top, (double)shown.Right, (double)shown.Bottom));
        bool windows11 = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);
        Assert.True(made == shown || (!windows11 && made == default), $"{made} before, {shown} after");
        Assert.True(border is { Left: > 1, Top: 0, Right: > 1, Bottom: > 1 }, $"{border}");
        w.Close();
    });

    [Fact]
    public void ReadingThemLeavesTheThreadAsItWas() => Sta.Run(() =>
    {
        Window w = new() { Width = 300, Height = 200, ShowInTaskbar = false };
        IntPtr handle = new WindowInteropHelper(w).EnsureHandle();
        IntPtr before = SetThreadDpiAwarenessContext(-1);   // DPI_AWARENESS_CONTEXT_UNAWARE: never what the reading itself uses
        try
        {
            _ = HiddenBorder.Of(handle);
            Assert.True(AreDpiAwarenessContextsEqual(-1, GetThreadDpiAwarenessContext()));
        }
        finally { _ = SetThreadDpiAwarenessContext(before); }
        w.Close();
    });

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetThreadDpiAwarenessContext();

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AreDpiAwarenessContextsEqual(IntPtr one, IntPtr other);
}
