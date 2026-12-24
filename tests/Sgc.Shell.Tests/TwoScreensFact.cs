// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sgc.Shell.Tests;

/// <summary>
/// A test that runs only with two or more screens. On one screen, the window's screen and the main screen are
/// the same, so a test of which one is used cannot fail. Skipped with a reason otherwise.
/// </summary>
internal sealed class TwoScreensFactAttribute : FactAttribute
{
    public TwoScreensFactAttribute()
    {
        if (NativeMethods.GetSystemMetrics(MonitorCount) < 2) { Skip = "needs a second screen, and this PC has one"; }
    }

    /// <summary>The test also needs Windows' real screens, as <see cref="RealScreenFactAttribute"/> does: with the small one emulated a
    /// window is on a made-up screen, which has no taskbar.</summary>
    public bool RealScreen
    {
        get;
        init
        {
            field = value;
            if (value) { Skip ??= new RealScreenFactAttribute().Skip; }
        }
    }

    private const int MonitorCount = 80;   // SM_CMONITORS

    /// <summary>A screen: its usable area in device pixels.</summary>
    internal readonly record struct Screen(Rect Work);

    /// <summary>A screen that is not the main one.</summary>
    internal static Screen Second()
    {
        Screen? found = null;
        NativeMethods.MonitorEnum each = (IntPtr monitor, IntPtr _, IntPtr _, IntPtr _) =>
        {
            MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
            if (NativeMethods.GetMonitorInfoW(monitor, ref info) && (info.Flags & 1) == 0)   // 1: MONITORINFOF_PRIMARY
            {
                found = new Screen(new Rect(info.WorkLeft, info.WorkTop, info.WorkRight - info.WorkLeft, info.WorkBottom - info.WorkTop));
                return false;
            }
            return true;
        };
        _ = NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, each, IntPtr.Zero);
        GC.KeepAlive(each);
        return found ?? throw new InvalidOperationException("Windows counts two screens and lists no second one");
    }

    /// <summary>
    /// Has the windows of this thread drawn at each screen's own scale, as the apps' are (src/app.manifest): the test program's are not,
    /// and Windows gives such a program made-up numbers for a screen of another scale. First of all in a test, on a thread of its own
    /// (<see cref="Sta.RunOnNewThread"/>), because the thread's dispatcher keeps the way it was made.
    /// </summary>
    // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
    internal static void ScaleAsTheAppsDo() => Assert.NotEqual(0, NativeMethods.SetThreadDpiAwarenessContext(-4));

    /// <summary>Puts the window's top left at a point given in device pixels, without activating it.</summary>
    internal static bool PutAt(Window window, double x, double y)
    {
        const uint NoSize = 0x1, NoZOrder = 0x4, NoActivate = 0x10;
        return NativeMethods.SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero, (int)x, (int)y, 0, 0,
            NoSize | NoZOrder | NoActivate);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int WorkLeft;
        public int WorkTop;
        public int WorkRight;
        public int WorkBottom;
        public int Flags;
    }

    private static class NativeMethods
    {
        internal delegate bool MonitorEnum(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnum callback, IntPtr data);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
