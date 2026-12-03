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
        window.SizeChanged += (_, e) => { if (e.HeightChanged || e.WidthChanged) { KeepInView(window); } };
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
        if (OnScreenWorkArea(window) is { } area) { KeepInView(window, area); }
    }

    /// <summary>
    /// The usable area of the screen a window is on, in the window's own units, or the main screen's while the window has none yet (it is not shown). For the
    /// code that sizes a window to the screen it is on, not to the main one.
    /// </summary>
    /// <param name="window">The window.</param>
    internal static Rect WorkAreaOf(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (s_workAreaOf is not null) { return s_workAreaOf(window) ?? SystemParameters.WorkArea; }
        return OnScreenWorkArea(window) ?? SystemParameters.WorkArea;
    }

    private static Rect? OnScreenWorkArea(Window window)
    {
        if (PresentationSource.FromVisual(window) is not { } source) { return null; }
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) { return null; }
        MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!NativeMethods.GetMonitorInfo(NativeMethods.MonitorFromWindow(handle, 2), ref info)) { return null; }   // 2: the nearest screen
        System.Windows.Media.Matrix toUnits = source.CompositionTarget.TransformFromDevice;
        Point topLeft = toUnits.Transform(new Point(info.Work.Left, info.Work.Top));
        Point bottomRight = toUnits.Transform(new Point(info.Work.Right, info.Work.Bottom));
        return new Rect(topLeft, bottomRight);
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
        double left = window.Left;
        double width = window.ActualWidth;
        if (double.IsNaN(top) || double.IsNaN(height) || top < workArea.Top || top >= workArea.Bottom) { return; }
        if (window.MaxHeight > workArea.Height) { window.MaxHeight = Math.Max(window.MinHeight, workArea.Height); }   // the screen it is on, which may be smaller than the main one
        if (top + height > workArea.Bottom + 0.5) { window.Top = Math.Max(workArea.Top, workArea.Bottom - height); }
        // and the same sideways, for a window that grows wider; one that is not on the screen at its left edge is deliberately elsewhere
        if (double.IsNaN(left) || double.IsNaN(width) || left < workArea.Left || left >= workArea.Right) { return; }
        if (left + width > workArea.Right + 0.5) { window.Left = Math.Max(workArea.Left, workArea.Right - width); }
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

    /// <summary>
    /// How much of a scroll viewer's content may be out of view before it counts as something to scroll to, in device-independent units. Layout rounds
    /// to whole pixels, so a viewer that holds everything can still report a fraction of a pixel to scroll (the main window showed a scroll bar for
    /// about 1 px at 100%); a tab stop and a scroll bar for that would be noise. A whole unit hides at most a line's descender, never a word.
    /// </summary>
    internal const double ScrollTolerance = 1.0;

    private static void Update(ScrollViewer viewer)
    {
        bool scrolls = viewer.ScrollableHeight > ScrollTolerance;
        viewer.Focusable = scrolls;
        viewer.IsTabStop = scrolls;
        // the scroll bar follows the same rule: WPF's own "Auto" draws one for a fraction of a pixel (the wheel still works when it is hidden)
        if (viewer.VerticalScrollBarVisibility is ScrollBarVisibility.Auto or ScrollBarVisibility.Hidden)
        {
            viewer.VerticalScrollBarVisibility = scrolls ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
        }
    }

    /// <summary>
    /// Set to true on an expander to bring it into view when it is opened: a disclosure near the foot of a scrolling window opens below the fold, where
    /// the person who pressed it (and a screen reader's focus) finds nothing new. The header stays in view with the first of what it holds.
    /// </summary>
    public static readonly DependencyProperty RevealWhenOpenedProperty =
        DependencyProperty.RegisterAttached("RevealWhenOpened", typeof(bool), typeof(ScrollAccess), new PropertyMetadata(false, OnRevealChanged));

    /// <summary>Whether the expander brings itself into view when opened.</summary>
    /// <param name="element">The expander.</param>
    public static bool GetRevealWhenOpened(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(RevealWhenOpenedProperty);
    }

    /// <summary>Makes the expander bring itself into view when it is opened (or not).</summary>
    /// <param name="element">The expander.</param>
    /// <param name="value">True to reveal.</param>
    public static void SetRevealWhenOpened(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(RevealWhenOpenedProperty, value);
    }

    private static void OnRevealChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Expander expander) { return; }
        expander.Expanded -= Reveal;
        if ((bool)e.NewValue) { expander.Expanded += Reveal; }
    }

    private static void Reveal(object sender, RoutedEventArgs e)
    {
        Expander expander = (Expander)sender;
        // after the content has been measured, or there is nothing yet to scroll to
        _ = expander.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => expander.BringIntoView());
    }
}
