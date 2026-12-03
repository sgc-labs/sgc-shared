// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Sgc.Shell;

/// <summary>
/// Makes a window's text reachable from the keyboard and fit for the screen. A scroll viewer that nobody can focus can only be moved
/// with a mouse wheel, so a person on a small screen, or with long sentences, who uses only the keyboard could not read the rest.
/// </summary>
public static class ScrollAccess
{
    /// <summary>
    /// Lets the keyboard reach a scroll viewer exactly while there is something to scroll to (Tab to it, then the arrow, Page and
    /// Home/End keys move it), and gives it a name for a screen reader. While everything fits it is not a stop, so Tab skips it.
    /// </summary>
    /// <param name="viewer">The scroll viewer.</param>
    /// <param name="name">What a screen reader calls it, such as "About Puddle Jumper, scrolling text".</param>
    public static void KeyboardReachable(ScrollViewer viewer, string name)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        AutomationProperties.SetName(viewer, name);
        Update(viewer);
        viewer.ScrollChanged += (_, _) => Update(viewer);
        viewer.SizeChanged += (_, _) => Update(viewer);
    }

    /// <summary>
    /// Keeps a window from being taller than the screen's usable area (a window that is, has its lower part, and its buttons, off the screen), and
    /// from running off the bottom of it when it grows after it opens (a "Learn more" is opened, a progress window ends): see <see cref="KeepInView(Window)"/>.
    /// </summary>
    /// <param name="window">The window.</param>
    public static void FitToScreen(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.MaxHeight = Math.Max(window.MinHeight, SystemParameters.WorkArea.Height);
        window.SizeChanged += (_, e) => { if (e.HeightChanged) { KeepInView(window); } };
    }

    /// <summary>
    /// Moves a window up, if need be, so that all of it is in the usable area of the screen it is on: a window that sits low on the screen and grows
    /// (it sizes itself to what it holds) would otherwise have its buttons below the bottom edge. A window that is not on any screen's usable area
    /// at its top (one that is deliberately out of sight) is left where it is.
    /// </summary>
    /// <param name="window">The window.</param>
    public static void KeepInView(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!window.IsVisible) { return; }
        if (s_workAreaOf is not null)
        {
            if (s_workAreaOf(window) is { } given) { KeepInView(window, given); }
            return;
        }
        if (PresentationSource.FromVisual(window) is not { } source) { return; }
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) { return; }
        MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!NativeMethods.GetMonitorInfo(NativeMethods.MonitorFromWindow(handle, 2), ref info)) { return; }   // 2: the nearest screen
        System.Windows.Media.Matrix toUnits = source.CompositionTarget.TransformFromDevice;
        Point topLeft = toUnits.Transform(new Point(info.Work.Left, info.Work.Top));
        Point bottomRight = toUnits.Transform(new Point(info.Work.Right, info.Work.Bottom));
        KeepInView(window, new Rect(topLeft, bottomRight));
    }

    /// <summary>For the tests: where the usable area of the screen is, so that a window can be tested at the bottom of a screen that is not there.</summary>
    [ThreadStatic]
    private static Func<Window, Rect?>? s_workAreaOf;

    /// <summary>Takes the usable area of the screen from <paramref name="workAreaOf"/> on this thread until the returned object is disposed.</summary>
    internal static IDisposable UseWorkArea(Func<Window, Rect?> workAreaOf)
    {
        Func<Window, Rect?>? before = s_workAreaOf;
        s_workAreaOf = workAreaOf;
        return new Undo(() => s_workAreaOf = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>The same for a usable area given in the window's own units (device-independent pixels).</summary>
    /// <param name="window">The window.</param>
    /// <param name="workArea">The usable area of the screen.</param>
    internal static void KeepInView(Window window, Rect workArea)
    {
        double top = window.Top;
        double height = window.ActualHeight;
        if (double.IsNaN(top) || double.IsNaN(height) || top < workArea.Top || top >= workArea.Bottom) { return; }
        if (top + height <= workArea.Bottom + 0.5) { return; }
        window.Top = Math.Max(workArea.Top, workArea.Bottom - height);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public PixelRect Monitor;
        public PixelRect Work;
        public int Flags;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr MonitorFromWindow(IntPtr window, int flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }

    private static void Update(ScrollViewer viewer)
    {
        bool scrolls = viewer.ScrollableHeight > 0;
        viewer.Focusable = scrolls;
        viewer.IsTabStop = scrolls;
    }
}
