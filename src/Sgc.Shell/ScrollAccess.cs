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
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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
    /// <param name="name">What a screen reader calls it, such as "About Sample App, scrolling text".</param>
    public static void KeyboardReachable(ScrollViewer viewer, string name)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        AutomationProperties.SetName(viewer, name);
        // the scroll bar is managed only for a viewer that was given Auto; one whose XAML says Hidden (it scrolls with keys and wheel and wants no bar) or Visible is left as it is
        bool managesBar = viewer.VerticalScrollBarVisibility == ScrollBarVisibility.Auto;
        Update(viewer, managesBar);
        viewer.ScrollChanged += (_, _) => Update(viewer, managesBar);
        viewer.SizeChanged += (_, e) =>
        {
            // A new height asks the question afresh, without the bar. A bar narrows the text, narrower text can be a line longer, and that line alone would keep the bar up:
            // one that a shorter layout on the way here put up would stay on a viewer that holds all its text. Taking it away changes the width of the view, so
            // ScrollChanged follows and decides. Only for a height: a viewer as wide as its content changes width with the bar, and would go round for ever.
            if (managesBar && e.HeightChanged && viewer.ComputedVerticalScrollBarVisibility == Visibility.Visible) { viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; }
            else { Update(viewer, managesBar); }
        };
    }

    /// <summary>
    /// Keeps a window within the usable area of the screen it is on (a window that is taller or wider has its lower part, and its buttons, off the screen): never taller or
    /// wider, and moved up or left, when it grows after it opens (a "Learn more" is opened, a progress window ends) or is put on another screen, just far enough that all
    /// of it is in. The rule is written once, in <see cref="ScreenFollower"/>.
    /// </summary>
    /// <param name="window">The window.</param>
    public static void FitToScreen(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        ScreenFollower.Of(window).Limit();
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
        if (TestScreenOf?.Invoke(window) is { } stood) { return stood; }
        return OnScreenWorkArea(window) ?? SystemParameters.WorkArea;
    }

    /// <summary>The usable area of the screen the window's handle is on, from Windows, or null while it has none (for the tests, which check this real answer against the screen).</summary>
    /// <param name="window">The window.</param>
    internal static Rect? OnScreenWorkArea(Window window)
    {
        if (PresentationSource.FromVisual(window) is not { } source) { return null; }
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) { return null; }
        MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!NativeMethods.GetMonitorInfo(NativeMethods.MonitorFromWindow(handle, 2), ref info)) { return null; }   // 2: the nearest screen
        return WorkInUnits(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom, source.CompositionTarget.TransformFromDevice);
    }

    /// <summary>
    /// A screen's usable area, given in device pixels, in a window's own units (device-independent pixels at the DPI the window is on now): at 125% a
    /// 1366 by 728 area is 1093 by 582. Its position is scaled too, so a screen to the right of another begins where the window's own Left says it does.
    /// </summary>
    /// <param name="left">The left edge in pixels.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <param name="fromDevice">The window's transform from device pixels to its units.</param>
    internal static Rect WorkInUnits(int left, int top, int right, int bottom, System.Windows.Media.Matrix fromDevice)
    {
        Point topLeft = fromDevice.Transform(new Point(left, top));
        Point bottomRight = fromDevice.Transform(new Point(right, bottom));
        return new Rect(topLeft, bottomRight);
    }

    /// <summary>For the tests: where the usable area of the screen is, so that a window can be tested at the bottom of a screen that is not there.</summary>
    [ThreadStatic]
    private static Func<Window, Rect?>? s_workAreaOf;

    /// <summary>
    /// For the tests: a screen that stands in for the real one, for the windows it answers for (null for the others, which are on the real one), set once by a test project. It is
    /// what a window out of sight is on (a roomy screen, so that a window drawn whole is not held to the small real screen of the PC the tests run on), and, when the tests run on
    /// the small screen of GitHub's runner emulated (<c>SGC_EMULATE_SMALL_SCREEN=1</c>), that screen. A made-up area on this thread (<see cref="UseWorkArea"/>) is stronger than it. Null in the product.
    /// </summary>
    internal static Func<Window, Rect?>? TestScreenOf { get; set; }

    /// <summary>
    /// For the tests: whether a made-up usable area (<see cref="UseWorkArea"/>) is in use on this thread. The size a window on a made-up screen can really reach is that screen's, which is the
    /// tests' business, not the real screen's Windows limits it to (Sgc.TestSupport's ScreenLimits).
    /// </summary>
    internal static bool MadeUpWorkAreaInUse => s_workAreaOf is not null;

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

    /// <summary>
    /// The Place of the rule in <see cref="ScreenFollower"/>: moves a window up or left, if need be, so that all of it is in <paramref name="workArea"/> (in the window's own units,
    /// device-independent pixels). A window that is not on the area at its top left (one that is deliberately out of sight) is left where it is.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="workArea">The usable area of the screen.</param>
    internal static void KeepInView(Window window, Rect workArea)
    {
        if (window.WindowState != WindowState.Normal) { return; }   // maximised, its Left and Top are where it goes back to and its size is the screen's: the two together are no place
        double top = window.Top;
        double height = window.ActualHeight;
        double left = window.Left;
        double width = window.ActualWidth;
        if (double.IsNaN(top) || double.IsNaN(height) || top < workArea.Top || top >= workArea.Bottom) { return; }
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

    /// <summary>
    /// Layout does its sums in floating point, so an overhang of exactly one unit can come out as 1.0000000000000002; this much more is still "exactly one". Far smaller than anything
    /// a person could see (a thousandth of a unit), far larger than the rounding of a sum.
    /// </summary>
    internal const double ScrollEpsilon = 0.001;

    /// <summary>Whether <paramref name="overhang"/> units of content out of view is something to scroll to: more than <see cref="ScrollTolerance"/>, which itself is not.</summary>
    /// <param name="overhang">The viewer's ScrollableHeight.</param>
    public static bool NeedsScrolling(double overhang) => overhang > ScrollTolerance + ScrollEpsilon;

    private static void Update(ScrollViewer viewer, bool managesBar)
    {
        bool scrolls = NeedsScrolling(viewer.ScrollableHeight);
        viewer.Focusable = scrolls;
        viewer.IsTabStop = scrolls;
        // the scroll bar follows the same rule: WPF's own "Auto" draws one for a fraction of a pixel (the wheel still works when it is hidden)
        if (managesBar) { viewer.VerticalScrollBarVisibility = scrolls ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden; }
    }

    /// <summary>
    /// Set to true on an expander to scroll what it opens into view when it is opened: a disclosure near the foot of a scrolling window opens below the fold,
    /// where the person who pressed it (and a screen reader's focus) finds nothing new. See <see cref="ScrollOpenedIntoView"/> for exactly what is shown.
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
        _ = expander.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => ScrollOpenedIntoView(expander));
    }

    /// <summary>
    /// Scrolls the viewer that holds an opened expander so that what it opened is seen, once, by working out where it should stand and going there. What is seen: the whole of the
    /// expander, header and text, when that fits in the viewer; when it does not but the text alone does, the text down to its last line at the foot of the viewer, with as much of the
    /// header above it as is left, unless that would hide more than half of the header (the header holds the keyboard, and a focus that is mostly out of sight is lost), and then the
    /// header's top is put at the viewer's top and the end of the text may be below the fold, to be scrolled to; when the text alone is taller than the viewer, the header at the top
    /// with the first line of the text under it, and the rest by scrolling. A viewer that already shows what it should is not moved, and one that scrolls is never moved past its ends.
    /// When the text cannot be told from the rest of the expander, the header's top is put at the viewer's top, the one place that shows the header whatever the text is.
    /// </summary>
    /// <remarks>
    /// Not <c>BringIntoView</c>, which this used to call on the expander and then, with the keyboard on the header, on the header: the second request is worked out against a scroll position the
    /// first has set but layout has not yet applied, and takes the view back to where it was, so the text of a "Learn more" opened with the keyboard or a click (both leave the header focused)
    /// stayed half under the footer (issue sgc-labs/PuddleJumper#24, found on the packed 0.9.8 build). One computed position has no second request to undo it. After a click or a key the keyboard is on the header, the control
    /// that was pressed, and stays there, so Enter or Space closes it again and a screen reader goes on from it into what opened. When a screen reader or code opens it through UI
    /// Automation, the keyboard stays where the person had it, unless the scroll would take that mostly out of sight in the same viewer: then it is put on the header, where the new
    /// text begins (sgc-labs/Chappaai#270), without the request to be brought into view that WPF makes for an element given the keyboard (the position worked out here shows the header).
    /// </remarks>
    /// <param name="expander">The expander, opened.</param>
    internal static void ScrollOpenedIntoView(Expander expander)
    {
        ArgumentNullException.ThrowIfNull(expander);
        if (!expander.IsExpanded || !expander.IsVisible) { return; }
        ScrollViewer? viewer = null;
        for (DependencyObject? up = System.Windows.Media.VisualTreeHelper.GetParent(expander); up is not null; up = System.Windows.Media.VisualTreeHelper.GetParent(up))
        {
            if (up is ScrollViewer found) { viewer = found; break; }
        }
        if (viewer?.Template?.FindName("PART_ScrollContentPresenter", viewer) is not FrameworkElement presenter) { return; }
        viewer.UpdateLayout();   // the text that was just made visible is measured, whatever has or has not run before this
        double view = viewer.ViewportHeight;
        // where it stands now, in the coordinates of the part of the viewer that shows the content: what is between 0 and the viewport's height is seen
        Rect whole = expander.TransformToAncestor(presenter).TransformBounds(new Rect(expander.RenderSize));
        Rect? text = OpenedText(expander, presenter);
        // how far down to go from where it stands now (up, when it is below zero)
        double move = whole.Height <= view + ScrollEpsilon ? (whole.Bottom > view ? whole.Bottom - view : Math.Min(whole.Top, 0))
            : text is { } fits && fits.Height <= view + ScrollEpsilon ? ShowTheEndOfTheText(whole, fits, view)
            : whole.Top;
        double to = Math.Clamp(viewer.VerticalOffset + move, 0, viewer.ScrollableHeight);
        KeepTheKeyboardInSight(expander, presenter, to - viewer.VerticalOffset, viewer.ViewportHeight);
        viewer.ScrollToVerticalOffset(to);
    }

    /// <summary>
    /// When the scroll of a reveal (<paramref name="down"/> units down) would take mostly out of sight the element that has the keyboard, somewhere else in the same viewer (a screen
    /// reader or code opened the Learn more while the keyboard was elsewhere), the keyboard is put on the expander's header, where the new text begins (sgc-labs/Chappaai#270): a keyboard that is
    /// out of sight is lost. It is left where it is when it is on the header or in what opened, outside the viewer (the window's own buttons), or still at least half in sight.
    /// </summary>
    private static void KeepTheKeyboardInSight(Expander expander, FrameworkElement presenter, double down, double view)
    {
        if (FocusManager.GetFocusedElement(FocusManager.GetFocusScope(expander)) is not FrameworkElement focused) { return; }
        if (ReferenceEquals(focused, expander) || focused.IsDescendantOf(expander) || !focused.IsDescendantOf(presenter) || !focused.IsVisible) { return; }
        Rect at = focused.TransformToAncestor(presenter).TransformBounds(new Rect(focused.RenderSize));
        at.Offset(0, -down);   // where it will be once the viewer has scrolled
        double shown = Math.Max(0, Math.Min(at.Bottom, view) - Math.Max(at.Top, 0));
        if (shown * 2 >= at.Height - ScrollEpsilon) { return; }
        if (HeaderOf(expander, expander) is not { } header) { return; }
        // the window's choice of what has the keyboard, which moves the keyboard too when the window has it (and takes nothing from another window when it does not). Not Focus():
        // that gives the header the keyboard before it is the window's choice, and WPF then asks for it to be brought into view, a second request that would undo the position
        // worked out here, which shows the header (sgc-labs/PuddleJumper#24)
        FocusManager.SetFocusedElement(FocusManager.GetFocusScope(header), header);
    }

    /// <summary>The control in the expander's template that opens and closes it (a toggle button), if it can take the keyboard.</summary>
    private static ToggleButton? HeaderOf(Expander expander, DependencyObject parent)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is ToggleButton { Focusable: true, IsEnabled: true, IsVisible: true } found && ReferenceEquals(found.TemplatedParent, expander)) { return found; }
            if (child is ContentPresenter) { continue; }   // what opened, not the header
            if (HeaderOf(expander, child) is { } deeper) { return deeper; }
        }
        return null;
    }

    /// <summary>The way down that puts the last line of a text that fits at the foot of the viewer, or the header's top at the viewer's top when that would leave more than half of the header above it.</summary>
    private static double ShowTheEndOfTheText(Rect whole, Rect text, double view)
    {
        double move = text.Bottom - view;
        double header = Math.Max(0, text.Top - whole.Top);   // what is above the text: the header and the space under it
        double hidden = Math.Clamp(move - whole.Top, 0, header);   // how much of it the move takes above the top
        return hidden > (header / 2) + ScrollEpsilon ? whole.Top : move;
    }

    /// <summary>Where the opened text is, in the coordinates of <paramref name="space"/>: the content itself when it is an element, else what the template shows it in; null when neither can be found.</summary>
    private static Rect? OpenedText(Expander expander, FrameworkElement space)
    {
        FrameworkElement? shown = expander.Content as FrameworkElement ?? ContentPresenterOf(expander, expander.Content);
        if (shown is null || !shown.IsVisible || !shown.IsDescendantOf(space)) { return null; }
        return shown.TransformToAncestor(space).TransformBounds(new Rect(shown.RenderSize));
    }

    private static ContentPresenter? ContentPresenterOf(DependencyObject parent, object? content)
    {
        if (content is null) { return null; }
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is ContentPresenter found && ReferenceEquals(found.Content, content)) { return found; }
            if (ContentPresenterOf(child, content) is { } deeper) { return deeper; }
        }
        return null;
    }
}
