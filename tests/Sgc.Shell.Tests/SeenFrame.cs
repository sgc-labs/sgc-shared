// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>The part of an open window that a person sees, in WPF units: a window has invisible borders at its left, right and bottom, and those may reach past the edge of a screen. Asked of Windows here, not of the code under test.</summary>
internal static class SeenFrame
{
    /// <summary>The seen frame of an open window; the whole window while it has no handle.</summary>
    internal static Rect Of(Window window)
    {
        double scale = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        Thickness border = Borders(window);
        return new Rect(
            new Point(window.Left + (border.Left / scale), window.Top + (border.Top / scale)),
            new Point(window.Left + window.ActualWidth - (border.Right / scale), window.Top + window.ActualHeight - (border.Bottom / scale)));
    }

    /// <summary>Its invisible borders in device pixels.</summary>
    internal static Thickness Borders(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) { return default; }
        Assert.True(NativeMethods.GetWindowRect(handle, out Placement.PixelRect all));
        Assert.Equal(0, NativeMethods.DwmGetWindowAttribute(handle, 9, out Placement.PixelRect seen, Marshal.SizeOf<Placement.PixelRect>()));   // DWMWA_EXTENDED_FRAME_BOUNDS
        return new Thickness(seen.Left - all.Left, seen.Top - all.Top, all.Right - seen.Right, all.Bottom - seen.Bottom);
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out Placement.PixelRect rect);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Placement.PixelRect value, int size);
    }
}

/// <summary>What <see cref="HiddenBorder"/> says of real windows.</summary>
[Collection("TextScale")]
[Trait("Tier", "Window")]
public sealed class HiddenBorderTests
{
    [Theory]
    [InlineData(ResizeMode.CanResize)]
    [InlineData(ResizeMode.CanMinimize)]
    [InlineData(ResizeMode.NoResize)]
    public void AWindowsInvisibleBordersAreAtItsSidesAndBottomBeforeAndAfterItIsShown(ResizeMode sizes) => Sta.Run(() =>
    {
        Window w = new() { ResizeMode = sizes, Width = 300, Height = 200, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = 0 };
        IntPtr handle = new WindowInteropHelper(w).EnsureHandle();
        HiddenBorder made = HiddenBorder.Of(handle);
        w.Show();
        w.UpdateLayout();
        Thickness border = SeenFrame.Borders(w);
        Assert.Equal((border.Left, border.Top, border.Right, border.Bottom), ((double)made.Left, (double)made.Top, (double)made.Right, (double)made.Bottom));
        Assert.Equal(made, HiddenBorder.Of(handle));
        Assert.True(border is { Left: > 1, Top: 0, Right: > 1, Bottom: > 1 }, $"{border}");
        w.Close();
    });
}
