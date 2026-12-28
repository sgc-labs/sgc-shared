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
/// Makes a window's text reachable from the keyboard and fit for the screen. A scroll viewer that cannot take focus moves only with a mouse
/// wheel, so keyboard-only users on a small screen could not read the rest.
/// </summary>
public static class ScrollAccess
{
    /// <summary>Whether the scroll bar lies over the content's right edge, so that a picture as wide as the window stays so.</summary>
    public static readonly DependencyProperty BarOverProperty =
        DependencyProperty.RegisterAttached("BarOver", typeof(bool), typeof(ScrollAccess), new PropertyMetadata(false));

    /// <summary>Whether the scroll bar lies over the content's right edge.</summary>
    /// <param name="viewer">The scroll viewer.</param>
    public static bool GetBarOver(DependencyObject viewer)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        return (bool)viewer.GetValue(BarOverProperty);
    }

    /// <summary>Lays the scroll bar over the content's right edge, which leaves it at least 16 free.</summary>
    /// <param name="viewer">The scroll viewer.</param>
    /// <param name="value">Over it (true) or beside it (false).</param>
    public static void SetBarOver(DependencyObject viewer, bool value)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        viewer.SetValue(BarOverProperty, value);
    }

    /// <summary>Whether a text longer than the area ends clear of what stands under it, with a line while more follows.</summary>
    public static readonly DependencyProperty FootProperty =
        DependencyProperty.RegisterAttached("Foot", typeof(bool), typeof(ScrollAccess), new PropertyMetadata(false, OnFootChanged));

    private static readonly DependencyPropertyKey s_footShown =
        DependencyProperty.RegisterAttachedReadOnly("FootShown", typeof(bool), typeof(ScrollAccess), new PropertyMetadata(false));

    private static readonly DependencyPropertyKey s_moreBelow =
        DependencyProperty.RegisterAttachedReadOnly("MoreBelow", typeof(bool), typeof(ScrollAccess), new PropertyMetadata(false));

    /// <summary>Whether the room under the text is kept now.</summary>
    public static readonly DependencyProperty FootShownProperty = s_footShown.DependencyProperty;

    /// <summary>Whether more of the text follows below.</summary>
    public static readonly DependencyProperty MoreBelowProperty = s_moreBelow.DependencyProperty;

    /// <inheritdoc cref="FootProperty"/>
    public static bool GetFoot(DependencyObject viewer) =>
        (bool)(viewer ?? throw new ArgumentNullException(nameof(viewer))).GetValue(FootProperty);

    /// <inheritdoc cref="FootProperty"/>
    public static void SetFoot(DependencyObject viewer, bool value) =>
        (viewer ?? throw new ArgumentNullException(nameof(viewer))).SetValue(FootProperty, value);

    /// <inheritdoc cref="FootShownProperty"/>
    public static bool GetFootShown(DependencyObject viewer) =>
        (bool)(viewer ?? throw new ArgumentNullException(nameof(viewer))).GetValue(FootShownProperty);

    /// <inheritdoc cref="MoreBelowProperty"/>
    public static bool GetMoreBelow(DependencyObject viewer) =>
        (bool)(viewer ?? throw new ArgumentNullException(nameof(viewer))).GetValue(MoreBelowProperty);

    private static void OnFootChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer viewer) { return; }
        viewer.ScrollChanged -= LookAtFoot;
        if ((bool)e.NewValue) { viewer.ScrollChanged += LookAtFoot; }
    }

    private static void LookAtFoot(object sender, ScrollChangedEventArgs e)
    {
        ScrollViewer viewer = (ScrollViewer)sender;
        // against the whole area, not the viewport: the foot takes from that, and would keep itself
        bool longer = NeedsScrolling(viewer.ExtentHeight - viewer.ActualHeight);
        viewer.SetValue(s_footShown, longer);
        viewer.SetValue(s_moreBelow, longer && NeedsScrolling(viewer.ScrollableHeight - viewer.VerticalOffset));
    }

    /// <summary>
    /// Lets the keyboard reach a scroll viewer exactly while there is something to scroll to, and gives it a name for a screen reader.
    /// While everything fits it is not a stop, so Tab skips it.
    /// </summary>
    /// <param name="viewer">The scroll viewer.</param>
    /// <param name="name">What a screen reader calls it, such as "About Sample App, scrolling text".</param>
    public static void KeyboardReachable(ScrollViewer viewer, string name)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        AutomationProperties.SetName(viewer, name);
        // one whose XAML says Hidden (it scrolls with keys and wheel and wants no bar) or Visible is left as it is
        bool managesBar = viewer.VerticalScrollBarVisibility == ScrollBarVisibility.Auto;
        Update(viewer, managesBar);
        viewer.ScrollChanged += (_, _) => Update(viewer, managesBar);
        viewer.SizeChanged += (_, e) =>
        {
            // A new height asks the question afresh, without the bar: a bar narrows the text, narrower text can be a line longer, and that
            // line alone would keep the bar up. ScrollChanged follows and decides. Only for a height: a viewer as wide as its content
            // changes width with the bar, and would go round for ever.
            if (managesBar && e.HeightChanged && viewer.ComputedVerticalScrollBarVisibility == Visibility.Visible)
            {
                viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            }
            else { Update(viewer, managesBar); }
        };
    }

    /// <summary>
    /// Keeps a window, unless it is maximised, no taller or wider than the usable area of its screen. If it grows after opening (a "Learn
    /// more" opens) or moves to another screen, it is moved up or left just far enough. The rule lives in <see cref="ScreenFollower"/>.
    /// </summary>
    public static void FitToScreen(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        ScreenFollower.Of(window).Limit();
    }

    /// <summary>Usable area of the window's screen in the window's own units, or the main screen's while the window is not shown.</summary>
    internal static Rect WorkAreaOf(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (s_workAreaOf is not null) { return s_workAreaOf(window) ?? SystemParameters.WorkArea; }
        if (TestScreenOf?.Invoke(window) is { } stood) { return stood; }
        return OnScreenWorkArea(window) ?? SystemParameters.WorkArea;
    }

    /// <summary>
    /// Usable area of the screen the window's handle is on, from Windows; null while it has no handle. Tests check this real answer against
    /// the screen.
    /// </summary>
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
    /// Where a window may be moved to in the usable area <paramref name="area"/>: one kept in front ends before a taskbar that hides at the
    /// right or the bottom (<see cref="HiddenTaskbar"/>). Any other may stay flush: it does not keep the taskbar in, and Windows Snap or
    /// FancyZones may have put it there. This is for a place, never for a largest size: with one below the usable area, Windows maximises a
    /// window short of the screen's edges. So a window as large as the usable area still covers that edge.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="area">The usable area in the window's units. Its screen is the one that counts: a window that has just grown may be
    /// mostly on the next one.</param>
    internal static Rect RoomIn(Window window, Rect area)
    {
        // GWL_EXSTYLE, WS_EX_TOPMOST: Windows gives it to the windows that one kept in front owns too
        const int ExtendedStyle = -20, Topmost = 0x8;
        if (s_workAreaOf is not null || TestScreenOf?.Invoke(window) is not null) { return area; }   // a made-up screen has no taskbar
        if (PresentationSource.FromVisual(window)?.CompositionTarget is not { } target) { return area; }
        if ((NativeMethods.GetWindowLong(new WindowInteropHelper(window).Handle, ExtendedStyle) & Topmost) == 0) { return area; }
        Point start = target.TransformToDevice.Transform(area.TopLeft), end = target.TransformToDevice.Transform(area.BottomRight);
        HiddenTaskbar.Box usable = new((int)Math.Round(start.X), (int)Math.Round(start.Y), (int)Math.Round(end.X), (int)Math.Round(end.Y));
        MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        // 2: the nearest screen
        if (!NativeMethods.GetMonitorInfo(NativeMethods.MonitorFromRect(ref usable, 2), ref info)) { return area; }
        HiddenTaskbar.Box free = HiddenTaskbar.Clear(info.Monitor, info.Work);
        return new Rect(area.TopLeft,
            area.BottomRight - target.TransformFromDevice.Transform(new Vector(info.Work.Right - free.Right,
                info.Work.Bottom - free.Bottom)));
    }

    /// <summary>
    /// Converts a screen's usable area from device pixels to the window's units (DIPs at its current DPI): at 125%, 1366 by 728 becomes
    /// 1093 by 582. The position is scaled too, so a screen to the right starts where the window's Left says it does.
    /// </summary>
    /// <param name="fromDevice">The window's transform from device pixels to its units.</param>
    internal static Rect WorkInUnits(int left, int top, int right, int bottom, System.Windows.Media.Matrix fromDevice)
    {
        Point topLeft = fromDevice.Transform(new Point(left, top));
        Point bottomRight = fromDevice.Transform(new Point(right, bottom));
        return new Rect(topLeft, bottomRight);
    }

    /// <summary>
    /// For the tests: where the usable area of the screen is, so that a window can be tested at the bottom of a screen that is not there.
    /// </summary>
    [ThreadStatic]
    private static Func<Window, Rect?>? s_workAreaOf;

    /// <summary>
    /// For the tests: a screen that stands in for the real one, for the windows it answers for (null for the others), set once by a test
    /// project, so that a window is not held to the small real screen of the PC the tests run on. A made-up area on this thread
    /// (<see cref="UseWorkArea"/>) is stronger than it. Null in the product.
    /// </summary>
    internal static Func<Window, Rect?>? TestScreenOf { get; set; }

    /// <summary>
    /// For the tests: whether a made-up usable area (<see cref="UseWorkArea"/>) is in use on this thread. The size a window can really
    /// reach is then that screen's, not the real one's.
    /// </summary>
    internal static bool MadeUpWorkAreaInUse => s_workAreaOf is not null;

    /// <summary>
    /// Takes the usable area of the screen from <paramref name="workAreaOf"/> on this thread until the returned object is disposed.
    /// </summary>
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
    /// The Place of the rule in <see cref="ScreenFollower"/>: moves a window up or left, if need be, so that all a person sees of it is in
    /// <paramref name="workArea"/> (in the window's own units). A window that is not on the area at its top left is out of sight on purpose
    /// and is left where it is.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="workArea">The usable area of the screen.</param>
    internal static void KeepInView(Window window, Rect workArea)
    {
        // maximised, its Left and Top are where it goes back to and its size is the screen's: the two together are no place
        if (window.WindowState != WindowState.Normal) { return; }
        Rect room = AreaWithBorders(window, workArea);
        double top = window.Top;
        double height = window.ActualHeight;
        double left = window.Left;
        double width = window.ActualWidth;
        if (double.IsNaN(top) || double.IsNaN(height) || top < room.Top - 0.5 || top >= room.Bottom) { return; }
        if (top + height > room.Bottom + 0.5) { window.Top = Math.Max(room.Top, room.Bottom - height); }
        // and the same sideways, for a window that grows wider; one that is not on the screen at its left edge is deliberately elsewhere
        if (double.IsNaN(left) || double.IsNaN(width) || left < room.Left - 0.5 || left >= room.Right) { return; }
        if (left + width > room.Right + 0.5) { window.Left = Math.Max(room.Left, room.Right - width); }
    }

    /// <summary>
    /// The usable area made larger by the window's invisible borders: where its own rectangle may be while all a person sees of it is in
    /// the area.
    /// </summary>
    private static Rect AreaWithBorders(Window window, Rect workArea)
    {
        if (PresentationSource.FromVisual(window)?.CompositionTarget is not { } target) { return workArea; }
        HiddenBorder border = HiddenBorder.Of(new WindowInteropHelper(window).Handle);
        Point topLeft = target.TransformFromDevice.Transform(new Point(border.Left, border.Top));
        Point bottomRight = target.TransformFromDevice.Transform(new Point(border.Right, border.Bottom));
        return new Rect(workArea.Left - topLeft.X, workArea.Top - topLeft.Y, workArea.Width + topLeft.X + bottomRight.X,
            workArea.Height + topLeft.Y + bottomRight.Y);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public HiddenTaskbar.Box Monitor;
        public HiddenTaskbar.Box Work;
        public int Flags;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr MonitorFromWindow(IntPtr window, int flags);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr MonitorFromRect(ref HiddenTaskbar.Box place, int flags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }

    /// <summary>
    /// How much content, in DIPs, may be out of view before a viewer counts as scrollable. Layout rounds to whole pixels, so a viewer that
    /// fits can still report a fraction of one. One unit hides at most a descender.
    /// </summary>
    internal const double ScrollTolerance = 1.0;

    /// <summary>
    /// Layout does its sums in floating point, so an overhang of exactly one unit can come out as 1.0000000000000002; this much more is
    /// still "exactly one".
    /// </summary>
    internal const double ScrollEpsilon = 0.001;

    /// <summary>
    /// Whether <paramref name="overhang"/> units of content out of view is something to scroll to: more than <see cref="ScrollTolerance"/>.
    /// </summary>
    /// <param name="overhang">The viewer's ScrollableHeight.</param>
    public static bool NeedsScrolling(double overhang) => overhang > ScrollTolerance + ScrollEpsilon;

    private static void Update(ScrollViewer viewer, bool managesBar)
    {
        bool scrolls = NeedsScrolling(viewer.ScrollableHeight);
        viewer.Focusable = scrolls;
        viewer.IsTabStop = scrolls;
        // WPF's own "Auto" draws a bar for a fraction of a pixel (the wheel still works when it is hidden)
        if (managesBar) { viewer.VerticalScrollBarVisibility = scrolls ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden; }
    }

    /// <summary>
    /// Set to true on an expander to scroll its content into view when opened: near the foot of a scrolling window it would open below the
    /// fold, unseen. <see cref="ScrollOpenedIntoView"/> says what is shown.
    /// </summary>
    public static readonly DependencyProperty RevealWhenOpenedProperty =
        DependencyProperty.RegisterAttached("RevealWhenOpened", typeof(bool), typeof(ScrollAccess),
            new PropertyMetadata(false, OnRevealChanged));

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
    /// Scrolls the viewer that holds an opened expander, once, so that what it opened is seen: the whole expander when it fits; else the
    /// text down to its last line, unless that would hide more than half of the header; else the header's top at the viewer's top, also
    /// when the text cannot be told from the rest of the expander.
    /// </summary>
    /// <remarks>
    /// Not <c>BringIntoView</c> on the expander and then on the header: the second request is worked out against a scroll position the
    /// first has set but layout has not yet applied, and takes the view back to where it was.
    /// <para>After a click or a key the keyboard stays on the header, so Enter or Space closes it again. When a screen reader or code opens
    /// it through UI Automation, the keyboard stays where the person had it, unless the scroll would take that mostly out of sight in the
    /// same viewer: then it goes to the header.</para>
    /// </remarks>
    /// <param name="expander">The expander, opened.</param>
    internal static void ScrollOpenedIntoView(Expander expander)
    {
        ArgumentNullException.ThrowIfNull(expander);
        if (!expander.IsExpanded || !expander.IsVisible) { return; }
        ScrollViewer? viewer = null;
        for (DependencyObject? up =
            System.Windows.Media.VisualTreeHelper.GetParent(expander); up is not null; up =
                System.Windows.Media.VisualTreeHelper.GetParent(up))
        {
            if (up is ScrollViewer found)
            {
                viewer = found;
                break;
            }
        }
        if (viewer?.Template?.FindName("PART_ScrollContentPresenter", viewer) is not FrameworkElement presenter) { return; }
        viewer.UpdateLayout();   // the text that was just made visible is measured, whatever has or has not run before this
        double view = viewer.ViewportHeight;
        // in the coordinates of the part of the viewer that shows the content: what is between 0 and the viewport's height is seen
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
    /// If the reveal's scroll (<paramref name="down"/> units) would mostly hide the focused element elsewhere in the same viewer (a screen
    /// reader or code opened it), moves the keyboard to the expander's header, since an out-of-sight focus is lost.
    /// </summary>
    private static void KeepTheKeyboardInSight(Expander expander, FrameworkElement presenter, double down, double view)
    {
        if (FocusManager.GetFocusedElement(FocusManager.GetFocusScope(expander)) is not FrameworkElement focused) { return; }
        if (ReferenceEquals(focused, expander)
            || focused.IsDescendantOf(expander)
            || !focused.IsDescendantOf(presenter)
            || !focused.IsVisible)
        {
            return;
        }
        Rect at = focused.TransformToAncestor(presenter).TransformBounds(new Rect(focused.RenderSize));
        at.Offset(0, -down);   // where it will be once the viewer has scrolled
        double shown = Math.Max(0, Math.Min(at.Bottom, view) - Math.Max(at.Top, 0));
        if (shown * 2 >= at.Height - ScrollEpsilon) { return; }
        if (HeaderOf(expander, expander) is not { } header) { return; }
        // Not Focus(): that gives the header the keyboard before it is the window's choice, and WPF then asks for it to be brought into
        // view, a second request that would undo the position worked out here. This also takes nothing from another window that has the
        // keyboard.
        FocusManager.SetFocusedElement(FocusManager.GetFocusScope(header), header);
    }

    /// <summary>The control in the expander's template that opens and closes it (a toggle button), if it can take the keyboard.</summary>
    private static ToggleButton? HeaderOf(Expander expander, DependencyObject parent)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is ToggleButton { Focusable: true, IsEnabled: true, IsVisible: true } found
                && ReferenceEquals(found.TemplatedParent, expander))
            {
                return found;
            }
            if (child is ContentPresenter) { continue; }   // what opened, not the header
            if (HeaderOf(expander, child) is { } deeper) { return deeper; }
        }
        return null;
    }

    /// <summary>
    /// Offset that puts the last line of fitting text at the viewer's foot, or the header's top at the viewer's top if that would hide over
    /// half the header.
    /// </summary>
    private static double ShowTheEndOfTheText(Rect whole, Rect text, double view)
    {
        double move = text.Bottom - view;
        double header = Math.Max(0, text.Top - whole.Top);   // what is above the text: the header and the space under it
        double hidden = Math.Clamp(move - whole.Top, 0, header);   // how much of it the move takes above the top
        return hidden > (header / 2) + ScrollEpsilon ? whole.Top : move;
    }

    /// <summary>
    /// Where the opened text is, in the coordinates of <paramref name="space"/>: the content itself when it is an element, else what the
    /// template shows it in; null when neither can be found.
    /// </summary>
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
