// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Runtime.InteropServices;

namespace Sgc.Shell;

/// <summary>
/// A window's invisible borders, there to be grabbed for sizing, but also on a window that cannot be sized: how far the rectangle Windows
/// gives (GetWindowRect) and WPF's Left, Top and size reach beyond the frame a person sees. In the units Windows gives this thread its
/// rectangle in: device pixels in the apps.
/// </summary>
internal readonly record struct HiddenBorder(int Left, int Top, int Right, int Bottom)
{
    private const int ExtendedFrameBounds = 9;   // DWMWA_EXTENDED_FRAME_BOUNDS: device pixels, whatever the window's scale
    private static readonly IntPtr EachScreensOwnScale = new(-3);   // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE

    /// <summary>
    /// None where Windows cannot tell, as on Windows 10 before the window is shown, or gives a frame that is not inside the window.
    /// </summary>
    internal static HiddenBorder Of(IntPtr window)
    {
        if (window == IntPtr.Zero
            || !NativeMethods.GetWindowRect(window, out NativeRect given)
            || !InDevicePixels(window, out NativeRect all)
            || NativeMethods.DwmGetWindowAttribute(window, ExtendedFrameBounds, out NativeRect seen, Marshal.SizeOf<NativeRect>()) != 0)
        {
            return default;
        }
        bool inside = seen.Left >= all.Left && seen.Top >= all.Top && seen.Right <= all.Right && seen.Bottom <= all.Bottom
            && seen.Right > seen.Left && seen.Bottom > seen.Top;
        if (!inside) { return default; }
        double scale = (double)(given.Right - given.Left) / (all.Right - all.Left);   // 1, except in a program that Windows scales
        return new HiddenBorder(Scaled(seen.Left - all.Left), Scaled(seen.Top - all.Top), Scaled(all.Right - seen.Right),
            Scaled(all.Bottom - seen.Bottom));

        int Scaled(int pixels) => (int)Math.Round(pixels * scale);
    }

    /// <summary>
    /// In device pixels, as the frame is: a program that Windows scales is given made-up numbers for the one and not for the other.
    /// </summary>
    private static bool InDevicePixels(IntPtr window, out NativeRect rect)
    {
        IntPtr before = IntPtr.Zero;
        try { before = NativeMethods.SetThreadDpiAwarenessContext(EachScreensOwnScale); }
        catch (EntryPointNotFoundException) { }   // a Windows before 10 version 1607: as this thread is given it
        try { return NativeMethods.GetWindowRect(window, out rect); }
        finally { if (before != IntPtr.Zero) { _ = NativeMethods.SetThreadDpiAwarenessContext(before); } }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRect value, int size);
    }
}
