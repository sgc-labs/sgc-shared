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
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Sgc.Shell.Design;

/// <summary>What a window's title bar stands over: the bar takes its colour.</summary>
public enum BarOver
{
    /// <summary>The page.</summary>
    Page,

    /// <summary>The picture (<see cref="RingPicture"/>), in a main window and in setup.</summary>
    Picture,

    /// <summary>About's band, which is dark in the light set too.</summary>
    Band,
}

/// <summary>
/// The family's own title bar (DESIGN_SYSTEM.md section 5): the app's mark, the window's title, the <see cref="MoveWindowButton"/>, Minimise and Close, in the place of Windows' own. Windows
/// still moves, snaps, minimises and closes the window, opens its menu and draws its shadow and its round corners: only what is seen in the bar is ours
/// (<see cref="WindowChrome"/>).
/// </summary>
public sealed class WindowBar : Grid
{
    /// <summary>The most the marks and buttons grow with the text: they stand in a title bar.</summary>
    internal const double MostGrowth = 1.5;

    private const double Room = 32, ButtonWidth = 46, MarkSize = 16, Line = 16, RoundLine = 12;

    /// <summary>A window's bar, which the window's template puts at its top.</summary>
    public static readonly DependencyProperty BarProperty =
        DependencyProperty.RegisterAttached("Bar", typeof(WindowBar), typeof(WindowBar), new PropertyMetadata(null));

    /// <summary>How far a maximised window reaches beyond its screen, which its template keeps its content out of.</summary>
    public static readonly DependencyProperty BeyondProperty =
        DependencyProperty.RegisterAttached("Beyond", typeof(Thickness), typeof(WindowBar), new PropertyMetadata(default(Thickness)));

    /// <summary>Whether the pointer is on a title bar button that Windows itself watches (<see cref="Watch"/>): WPF then does not know that it is.</summary>
    public static readonly DependencyProperty PointedAtProperty =
        DependencyProperty.RegisterAttached("PointedAt", typeof(bool), typeof(WindowBar), new PropertyMetadata(false));

    /// <summary>Whether the page that touches the bar is scrolled, so that something of it is out of sight under the bar.</summary>
    public static readonly DependencyProperty ScrolledProperty =
        DependencyProperty.RegisterAttached("Scrolled", typeof(bool), typeof(WindowBar), new PropertyMetadata(false));

    /// <summary>The colour of a title bar button's sign.</summary>
    public static readonly DependencyProperty InkProperty = Colour("Ink");

    /// <summary>The same while another window is in use.</summary>
    public static readonly DependencyProperty QuietInkProperty = Colour("QuietInk");

    /// <summary>The same with the pointer on the button, pressed, or with its menu open.</summary>
    public static readonly DependencyProperty LitInkProperty = Colour("LitInk");

    /// <summary>The colour of the keyboard's ring in it.</summary>
    public static readonly DependencyProperty RingInkProperty = Colour("RingInk");

    private static DependencyProperty Colour(string name) => DependencyProperty.RegisterAttached(name, typeof(Brush), typeof(WindowBar), new PropertyMetadata(null));

    private static readonly DependencyProperty GrowthProperty =
        DependencyProperty.Register("Growth", typeof(double), typeof(WindowBar), new PropertyMetadata(0.0, static (d, _) => ((WindowBar)d).Grow()));

    private static readonly DependencyProperty EdgeProperty =
        DependencyProperty.Register("Edge", typeof(Thickness), typeof(WindowBar), new PropertyMetadata(default(Thickness), static (d, _) => ((WindowBar)d).Fit()));

    private readonly Window _window;
    private readonly WindowChrome _chrome;
    private readonly Image _mark;
    private readonly Border _tile;
    private readonly TextBlock _name;
    private readonly List<CaptionButton> _buttons = [];
    private bool[] _hides = new bool[4];   // the edges of the screen (left, top, right, bottom) where a taskbar hides, for a maximised window

    private readonly Func<ImageSource> _draw;

    private readonly BarOver _over;

    private WindowBar(Window window, Func<ImageSource> mark, bool moves, BarOver over)
    {
        (_window, _draw, _over) = (window, mark, over);
        bool sizes = window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        _chrome = new WindowChrome
        {
            // One pixel at the bottom is what keeps Windows' shadow and round corners. It is under the window's own background, and at the top Windows' buttons would show
            // for a moment while the window is drawn.
            GlassFrameThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = default,
            UseAeroCaptionButtons = false,
            ResizeBorderThickness = sizes ? SystemParameters.WindowResizeBorderThickness : default,
        };

        SetResourceReference(BackgroundProperty, over switch { BarOver.Band => "Brand.Header", BarOver.Picture => "Brand.TitleBarSky", _ => "Brand.TitleBar" });
        foreach (GridLength width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) { ColumnDefinitions.Add(new ColumnDefinition { Width = width }); }

        _mark = new Unread { Source = mark() };
        _tile = new Border { Child = _mark, CornerRadius = new CornerRadius(3), Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        if (over != BarOver.Band)
        {
            _tile.SetResourceReference(Border.BackgroundProperty, "Brand.TitleBarTile");
            _tile.SetResourceReference(Border.PaddingProperty, "Brand.TitleBarTileEdge");
        }
        _ = Children.Add(_tile);

        _name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        _name.SetResourceReference(StyleProperty, "Brand.Style.Text.Caption");
        _ = _name.SetBinding(TextBlock.TextProperty, new Binding(nameof(Window.Title)) { Source = window });
        SetColumn(_name, 1);
        _ = Children.Add(_name);

        StackPanel right = new() { Orientation = Orientation.Horizontal };
        SetColumn(right, 2);
        _ = Children.Add(right);
#if NET
        if (moves) { _ = right.Children.Add(Dressed(new MoveWindowButton())); }   // setup, the one net48 program, has no such button
#endif
        if (window.ResizeMode != ResizeMode.NoResize) { Put(right, CaptionPart.Minimise); }
        if (sizes) { Put(right, CaptionPart.Maximise); }
        Put(right, CaptionPart.Close);

        TextScale.Follow(this, GrowthProperty);
        window.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) => Scroll(e.OriginalSource as ScrollViewer)));
        window.Activated += (_, _) => Lit();
        window.Deactivated += (_, _) => Lit();
        window.StateChanged += (_, _) => Fit();
        window.DpiChanged += (_, _) => Fit();
        _ = SetBinding(EdgeProperty, new Binding(nameof(Control.BorderThickness)) { Source = window });   // high contrast has a wider one
        Lit();
    }

    /// <summary>Gives the window the family's title bar. Call it once, before the window is shown, when its <see cref="Window.ResizeMode"/> is set.</summary>
    /// <param name="window">The window. Its <see cref="Window.Title"/> is the name in the bar.</param>
    /// <param name="mark">The app's mark, for a dark surface.</param>
    /// <param name="moves">Whether the bar has the button that sends the window to a corner: not in a question, the progress window or setup.</param>
    /// <param name="over">What the bar stands over.</param>
    public static void Give(Window window, ImageSource mark, bool moves = true, BarOver over = BarOver.Page)
    {
        ArgumentNullException.ThrowIfNull(mark);
        Give(window, () => mark, moves, over);
    }

    /// <summary>The same with a mark that is made again when Windows' theme or high contrast changes while the window is open.</summary>
    /// <param name="window">The window. Its <see cref="Window.Title"/> is the name in the bar.</param>
    /// <param name="mark">Makes the app's mark for the colours now, on the window's thread.</param>
    /// <param name="moves">Whether the bar has the button that sends the window to a corner: not in a question, the progress window or setup.</param>
    /// <param name="over">What the bar stands over.</param>
    public static void Give(Window window, Func<ImageSource> mark, bool moves = true, BarOver over = BarOver.Page)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(mark);
        if (GetBar(window) is not null) { throw new InvalidOperationException("The window has the family's title bar already."); }
        WindowBar bar = new(window, mark, moves, over);
        window.SetValue(BarProperty, bar);
        window.SetResourceReference(Control.TemplateProperty, "Brand.Template.Window.OwnBar");
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
        {
            WindowChrome.SetWindowChrome(window, bar._chrome);
            bar.Begin(before: null);
            return;
        }
        Size before = default;
        window.SourceInitialized += (_, _) => before = new Size(window.ActualWidth, window.ActualHeight);   // asked for before the chrome's own, which takes Windows' caption away then and there
        WindowChrome.SetWindowChrome(window, bar._chrome);
        window.SourceInitialized += (_, _) => bar.Begin(before);
    }

    /// <summary>What needs the window's handle. Windows' edge is in the brand's colour: without it a dark window is white for a moment before its first picture.</summary>
    /// <param name="before">The window's size before the chrome, or null for one that was on screen already.</param>
    private void Begin(Size? before)
    {
        void Colour() => BrandTitleBar.Apply(_window, () => BrandWindow.Mode, hideTitle: false, _over);
        Colour();
        IDisposable following = BrandTheme.FollowWhile(null, _ => { Colour(); _mark.Source = _draw(); });   // Windows' own colour in high contrast, also when it is switched while the window is open
        _window.Closed += (_, _) => following.Dispose();
        HwndSource.FromHwnd(new WindowInteropHelper(_window).Handle).AddHook(Watch);   // after the chrome's own, so it is asked first
        if (before is { } size) { PlaceAgain(size); }
    }

    /// <summary>
    /// WPF has worked out the window's place by now, with Windows' own caption and borders still counted. One that is as big as its content has just lost them to the chrome: put in the
    /// middle, it would stand too high by half of that. And one held to the screen's size keeps its size, so nothing asks for its edges to be looked at again.
    /// </summary>
    /// <param name="before">Its size before the chrome.</param>
    private void PlaceAgain(Size before)
    {
        if (_window.WindowStartupLocation != WindowStartupLocation.Manual && _window.SizeToContent != SizeToContent.Manual)
        {
            double narrower = before.Width - _window.ActualWidth, lower = before.Height - _window.ActualHeight;
            if (narrower > 0) { _window.Left += narrower / 2; }
            if (lower > 0) { _window.Top += lower / 2; }
        }
#if NET
        else { Placement.PutBack(_window); }   // setup remembers no place
#endif
        ScreenFollower.Of(_window).Refit(force: true);
    }

    /// <summary>Whether the page under the window's bar is scrolled.</summary>
    public static bool GetScrolled(DependencyObject window) => (bool)(window ?? throw new ArgumentNullException(nameof(window))).GetValue(ScrolledProperty);

    /// <summary>The colour of a title bar button's sign.</summary>
    public static Brush? GetInk(DependencyObject button) => Of(button, InkProperty);

    /// <summary>The colour of a title bar button's sign.</summary>
    public static void SetInk(DependencyObject button, Brush? value) => Put(button, InkProperty, value);

    /// <summary>The same while another window is in use.</summary>
    public static Brush? GetQuietInk(DependencyObject button) => Of(button, QuietInkProperty);

    /// <summary>The same while another window is in use.</summary>
    public static void SetQuietInk(DependencyObject button, Brush? value) => Put(button, QuietInkProperty, value);

    /// <summary>The same on a lit button.</summary>
    public static Brush? GetLitInk(DependencyObject button) => Of(button, LitInkProperty);

    /// <summary>The same on a lit button.</summary>
    public static void SetLitInk(DependencyObject button, Brush? value) => Put(button, LitInkProperty, value);

    /// <summary>The colour of the keyboard's ring in it.</summary>
    public static Brush? GetRingInk(DependencyObject button) => Of(button, RingInkProperty);

    /// <summary>The colour of the keyboard's ring in it.</summary>
    public static void SetRingInk(DependencyObject button, Brush? value) => Put(button, RingInkProperty, value);

    private static Brush? Of(DependencyObject button, DependencyProperty colour) => (Brush?)(button ?? throw new ArgumentNullException(nameof(button))).GetValue(colour);

    private static void Put(DependencyObject button, DependencyProperty colour, Brush? value) => (button ?? throw new ArgumentNullException(nameof(button))).SetValue(colour, value);

    /// <summary>Whether the pointer is on a button that Windows itself watches.</summary>
    public static bool GetPointedAt(DependencyObject button) => (bool)(button ?? throw new ArgumentNullException(nameof(button))).GetValue(PointedAtProperty);

    /// <summary>The window's bar, or null when it has Windows' own.</summary>
    public static WindowBar? GetBar(DependencyObject window) => (WindowBar?)(window ?? throw new ArgumentNullException(nameof(window))).GetValue(BarProperty);

    /// <summary>How far the window reaches beyond its screen now.</summary>
    public static Thickness GetBeyond(DependencyObject window) => (Thickness)(window ?? throw new ArgumentNullException(nameof(window))).GetValue(BeyondProperty);

    /// <summary>How high the bar is: it follows the text size.</summary>
    internal double Tall => Math.Max(Room, (Line * Growth) + RoundLine);

    private double Growth => Math.Max(1, (double)GetValue(GrowthProperty));

    private void Put(StackPanel into, CaptionPart part)
    {
        CaptionButton button = Dressed(new CaptionButton(_window, part));
        _buttons.Add(button);
        _ = into.Children.Add(button);
    }

    /// <summary>Over the band a button takes the band's colours. Close keeps its own on the red (<see cref="CaptionButton"/>).</summary>
    private T Dressed<T>(T button) where T : Button
    {
        if (_over != BarOver.Band) { return button; }
        button.SetResourceReference(InkProperty, "Brand.HeaderText");
        button.SetResourceReference(QuietInkProperty, "Brand.HeaderInactive");
        button.SetResourceReference(RingInkProperty, "Brand.FocusOnHeader");
        if (button is CaptionButton { Part: CaptionPart.Close }) { return button; }
        button.SetResourceReference(LitInkProperty, "Brand.OnHeaderButton");
        button.SetResourceReference(BrandMotion.HoverFillProperty, "Brand.HeaderButtonHover");
        button.SetResourceReference(BrandMotion.PressFillProperty, "Brand.HeaderButtonPressed");
        return button;
    }

    /// <summary>A line marks the bar off while the page that touches it is scrolled: they are one colour in the light set. A list further down, or a menu's, is no such page.</summary>
    private void Scroll(ScrollViewer? area)
    {
        if (area is null || !_window.IsAncestorOf(area) || Math.Abs(area.TranslatePoint(default, this).Y - ActualHeight) > 1.5) { return; }
        _window.SetValue(ScrolledProperty, area.VerticalOffset > 0);
    }

    private void Grow()
    {
        double shapes = Math.Min(Growth, MostGrowth);
        Height = Tall;
        (_tile.Width, _tile.Height, _tile.CornerRadius) = (MarkSize * shapes, MarkSize * shapes, new CornerRadius(3 * shapes));
        foreach (CaptionButton button in _buttons) { button.MinWidth = ButtonWidth * shapes; }
        Fit();
    }

    /// <summary>
    /// The part of the window that moves it is as high as the bar. And a maximised window is a frame's width larger than its screen on every side, where Windows would have its own frame: the
    /// content is moved in by that much, or the bar's top row would be cut off. Where a taskbar hides, the window's inside ends before the edge already (<see cref="LeaveRoom"/>).
    /// </summary>
    private void Fit()
    {
        bool full = _window.WindowState == WindowState.Maximized;
        Thickness frame = full ? FrameBeyond() : default;
        (int left, int right) = _window.FlowDirection == FlowDirection.RightToLeft ? (2, 0) : (0, 2);   // a margin is mirrored there, the screen is not
        _window.SetValue(BeyondProperty, full ? new Thickness(_hides[left] ? 0 : frame.Left, _hides[1] ? 0 : frame.Top, _hides[right] ? 0 : frame.Right, _hides[3] ? 0 : frame.Bottom) : frame);
        double above = frame.Top + (full && _hides[1] ? HiddenTaskbar.Room / VisualTreeHelper.GetDpi(_window).DpiScaleY : 0);
        _chrome.CaptionHeight = Math.Max(0, Tall + _window.BorderThickness.Top + above - _chrome.ResizeBorderThickness.Top);
    }

    /// <summary>
    /// Leaves the room a taskbar needs at an edge where it hides itself (<see cref="HiddenTaskbar"/>). Windows takes a window whose inside covers the whole screen for a full screen one, and the
    /// taskbar would not come back for the pointer.
    /// </summary>
    private bool LeaveRoom(IntPtr place)
    {
        HiddenTaskbar.Box inside = Marshal.PtrToStructure<HiddenTaskbar.Box>(place);
        NativeMethods.Screen screen = new() { Size = Marshal.SizeOf<NativeMethods.Screen>() };
        if (!NativeMethods.GetMonitorInfo(NativeMethods.MonitorFromRect(ref inside, 2), ref screen)) { return false; }   // 2: the nearest screen
        HiddenTaskbar.Box whole = HiddenTaskbar.HidesAt is null ? screen.Whole : screen.Usable;
        _hides = HiddenTaskbar.Edges(whole, inside);
        if (!Array.Exists(_hides, static hides => hides)) { return false; }
        inside = HiddenTaskbar.Clear(whole, inside, _hides);
        Marshal.StructureToPtr(inside, place, false);
        return true;
    }

    /// <summary>
    /// Windows 11 shows its window layouts over a Maximise button only when the window says that the pointer is on one (Microsoft Learn, "Support snap layouts for desktop apps"). Windows then keeps
    /// the mouse for itself there, so the button is lit, pressed and clicked from here.
    /// </summary>
    private IntPtr Watch(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message == 0x0112 && ((long)w & 0xFFF0) == 0xF020 && InTheTaskbar(_window) is { } owner)   // WM_SYSCOMMAND, SC_MINIMIZE: from the button and from Windows' own menu
        {
            owner.WindowState = WindowState.Minimized;
            handled = true;
            return IntPtr.Zero;
        }
        if (_buttons.Find(static b => b.Part == CaptionPart.Maximise) is not { } button) { return IntPtr.Zero; }
        bool onIt = w == (IntPtr)MaximiseButton;
        switch (message)
        {
            case 0x0083 when NativeMethods.IsZoomed(window) && LeaveRoom(l):   // WM_NCCALCSIZE
                handled = true;
                return w == IntPtr.Zero ? IntPtr.Zero : (IntPtr)0x300;   // WVR_REDRAW, as the chrome itself answers
            case 0x0005:   // WM_SIZE: a taskbar may have begun or stopped hiding while the window stays maximised
                Fit();
                break;
            case 0x0084 when EdgeAt(window, l) is > 0 and int edge:   // WM_NCHITTEST
                handled = true;
                return (IntPtr)edge;
            case 0x0084 when button.IsUnder(l):
                handled = true;
                return (IntPtr)MaximiseButton;
            case 0x00A0:   // WM_NCMOUSEMOVE
                if (onIt && !GetPointedAt(button))
                {
                    NativeMethods.Track track = new() { Size = Marshal.SizeOf<NativeMethods.Track>(), Flags = 0x12, Window = window };   // TME_LEAVE, TME_NONCLIENT
                    _ = NativeMethods.TrackMouseEvent(ref track);
                }
                button.Show(pointedAt: onIt, held: button.IsPressed && onIt);
                break;
            case 0x02A2:   // WM_NCMOUSELEAVE
                button.Show(pointedAt: false, held: false);
                break;
            case 0x00A1 or 0x00A3 when onIt:   // WM_NCLBUTTONDOWN, and the second press of a double click
                button.Show(pointedAt: true, held: true);
                handled = true;   // or Windows would draw a button of its own over ours
                break;
            case 0x00A2 when onIt:   // WM_NCLBUTTONUP
                bool chosen = button.IsPressed;
                button.Show(pointedAt: true, held: false);
                handled = true;
                if (chosen) { button.Choose(); }
                break;
            default: break;
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// The window to minimise in place of one that has no button in the taskbar: its owner, or the owner's. By itself such a window would become a small stub over the taskbar. Windows hides
    /// a window whose owner is minimised and shows it again with it (Microsoft Learn, "Window Features"). Null where the window has a button of its own, or no owner that is seen.
    /// </summary>
    private static Window? InTheTaskbar(Window window)
    {
        if (window.ShowInTaskbar) { return null; }
        Window? owner = window.Owner;
        while (owner is { ShowInTaskbar: false, Owner: { } above }) { owner = above; }
        return owner is { IsVisible: true } ? owner : null;
    }

    private const int MaximiseButton = 9;   // HTMAXBUTTON

    /// <summary>
    /// Which edge or corner of the window sizes it at a point beside or in the bar, as Windows names it (HTTOP and so on), or 0. The chrome says so everywhere but over a button, and the
    /// buttons are in the top right corner.
    /// </summary>
    private int EdgeAt(IntPtr window, IntPtr place)
    {
        if (NativeMethods.IsZoomed(window) || !NativeMethods.GetWindowRect(window, out HiddenTaskbar.Box box)) { return 0; }
        DpiScale dpi = VisualTreeHelper.GetDpi(_window);
        Thickness edge = _chrome.ResizeBorderThickness;
        (int x, int y) = PlaceOf(place);
        if (x < box.Left || x >= box.Right || y < box.Top || y >= box.Top + (Tall * dpi.DpiScaleY)) { return 0; }
        bool left = x < box.Left + (edge.Left * dpi.DpiScaleX), right = x >= box.Right - (edge.Right * dpi.DpiScaleX);
        return y < box.Top + (edge.Top * dpi.DpiScaleY) ? (left ? 13 : right ? 14 : 12) : left ? 10 : right ? 11 : 0;   // HTTOPLEFT, HTTOPRIGHT, HTTOP, HTLEFT, HTRIGHT
    }

    /// <summary>The point of the screen in a mouse message, in pixels.</summary>
    internal static (int X, int Y) PlaceOf(IntPtr place)
    {
        int at = unchecked((int)place.ToInt64());
        return ((short)at, (short)(at >> 16));
    }

    private Thickness FrameBeyond()
    {
        uint dpi = (uint)VisualTreeHelper.GetDpi(_window).PixelsPerInchX;
        int padded = NativeMethods.GetSystemMetricsForDpi(PaddedBorder, dpi);
        double across = (NativeMethods.GetSystemMetricsForDpi(SizeFrameAcross, dpi) + padded) * 96.0 / dpi, down = (NativeMethods.GetSystemMetricsForDpi(SizeFrameDown, dpi) + padded) * 96.0 / dpi;
        return new Thickness(across, down, across, down);
    }

    /// <summary>The bar of a window that is not in use is quieter, as Windows' own is; not in high contrast, where the colours are Windows' own.</summary>
    private void Lit()
    {
        bool active = _window.IsActive;
        _name.SetResourceReference(TextBlock.ForegroundProperty, (_over == BarOver.Band, active) switch
        {
            (true, true) => "Brand.HeaderText",
            (true, false) => "Brand.HeaderMuted",
            (false, true) => "Brand.TitleBarText",
            _ => "Brand.TitleBarMuted",
        });
        if (active) { _tile.Opacity = 1; }
        else { _tile.SetResourceReference(OpacityProperty, "Brand.HeaderMarkInactive"); }
    }

    private const int SizeFrameAcross = 32, SizeFrameDown = 33, PaddedBorder = 92;   // SM_CXSIZEFRAME, SM_CYSIZEFRAME, SM_CXPADDEDBORDER

    /// <summary>A picture a screen reader is not told of: the name beside it says it.</summary>
    private sealed class Unread : Image
    {
        protected override AutomationPeer? OnCreateAutomationPeer() => null;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetSystemMetricsForDpi(int index, uint dpi);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out HiddenTaskbar.Box place);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TrackMouseEvent(ref Track track);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsZoomed(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr MonitorFromRect(ref HiddenTaskbar.Box place, int flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetMonitorInfo(IntPtr monitor, ref Screen info);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Screen
        {
            internal int Size;
            internal HiddenTaskbar.Box Whole, Usable;
            internal int Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Track
        {
            internal int Size, Flags;
            internal IntPtr Window;
            internal int HoverTime;
        }
    }
}

/// <summary>What one of Windows' three buttons does.</summary>
internal enum CaptionPart
{
    /// <summary>Puts the window on the taskbar.</summary>
    Minimise,

    /// <summary>Makes the window as large as its screen, or its own size again.</summary>
    Maximise,

    /// <summary>Closes the window.</summary>
    Close,
}

/// <summary>
/// Minimise, Maximise or Close in the family's title bar. The keyboard does not stop on it, as it does not on Windows' own (Alt+Space and Alt+F4 are the keyboard's way); a screen reader and voice
/// control find it by its name.
/// </summary>
internal sealed class CaptionButton : Button
{
    private readonly Window _window;
    private readonly CaptionPart _part;
    private readonly CaptionSign _sign;

    internal CaptionButton(Window window, CaptionPart part)
    {
        (_window, _part) = (window, part);
        SetResourceReference(StyleProperty, "Brand.Style.Button.TitleBar");
        if (part == CaptionPart.Close)
        {
            SetResourceReference(BrandMotion.HoverFillProperty, "Brand.HeaderCloseHover");
            SetResourceReference(BrandMotion.PressFillProperty, "Brand.HeaderClosePressed");
            SetResourceReference(WindowBar.LitInkProperty, "Brand.OnTitleBarClose");
        }
        (Focusable, IsTabStop) = (false, false);
        Content = _sign = new CaptionSign(part);
        WindowChrome.SetIsHitTestVisibleInChrome(this, true);
        window.StateChanged += (_, _) => Named();
        Named();
    }

    /// <summary>What the button does.</summary>
    internal CaptionPart Part => _part;

    /// <summary>Whether a point of the screen, as a mouse message gives it, is on the button.</summary>
    internal bool IsUnder(IntPtr place)
    {
        if (!IsVisible || PresentationSource.FromVisual(this) is null) { return false; }
        (int x, int y) = WindowBar.PlaceOf(place);
        return new Rect(PointToScreen(default), PointToScreen(new Point(ActualWidth, ActualHeight))) is var box && x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom;
    }

    /// <summary>Lights and presses the button, for the mouse that Windows keeps for itself.</summary>
    internal void Show(bool pointedAt, bool held)
    {
        SetValue(WindowBar.PointedAtProperty, pointedAt);
        IsPressed = held;
    }

    /// <summary>Does what a click does.</summary>
    internal void Choose() => OnClick();

    /// <inheritdoc />
    protected override void OnClick()
    {
        base.OnClick();
        switch (_part)
        {
            case CaptionPart.Minimise: SystemCommands.MinimizeWindow(_window); break;
            case CaptionPart.Maximise when _window.WindowState == WindowState.Maximized: SystemCommands.RestoreWindow(_window); break;
            case CaptionPart.Maximise: SystemCommands.MaximizeWindow(_window); break;
            default: SystemCommands.CloseWindow(_window); break;
        }
    }

    private void Named()
    {
        bool full = _window.WindowState == WindowState.Maximized;
        AutomationProperties.SetName(this, _part switch
        {
            CaptionPart.Minimise => "Minimise",
            CaptionPart.Maximise => full ? "Restore" : "Maximise",
            _ => "Close",
        });
        _sign.Full = full;
    }
}

/// <summary>
/// A small drawing in a title bar button, in the colour of the words beside it. Its line is whole pixels wide at every scale, so it is sharp, and as thin as Windows' own signs. It grows with
/// the text up to <see cref="WindowBar.MostGrowth"/>. It says nothing to a screen reader: the button or the menu row it is in has the words.
/// </summary>
internal abstract class PixelSign : FrameworkElement
{
    private static readonly DependencyProperty InkProperty =
        TextElement.ForegroundProperty.AddOwner(typeof(PixelSign), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty GrowthProperty =
        DependencyProperty.Register("Growth", typeof(double), typeof(PixelSign), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly double _width, _height;

    protected PixelSign(double width, double height)
    {
        (_width, _height) = (width, height);
        TextScale.Follow(this, GrowthProperty);
    }

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>A length of the drawing in whole pixels, one at least.</summary>
    protected double Pixels(double length) =>
        Math.Max(1, Math.Round(length * Dpi * Math.Min((double)GetValue(GrowthProperty), WindowBar.MostGrowth), MidpointRounding.AwayFromZero));

    /// <inheritdoc />
    protected override AutomationPeer? OnCreateAutomationPeer() => null;

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(Pixels(_width) / Dpi, Pixels(_height) / Dpi);

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        double dpi = Dpi, width = Pixels(_width), height = Pixels(_height);
        // from here on one unit is one pixel, and the drawing starts at nought
        drawingContext.PushTransform(new MatrixTransform(1 / dpi, 0, 0, 1 / dpi, Math.Round(((ActualWidth * dpi) - width) / 2) / dpi, Math.Round(((ActualHeight * dpi) - height) / 2) / dpi));
        Draw(drawingContext, (Brush)GetValue(InkProperty), width, height, Math.Max(1, Math.Floor(dpi)));
        drawingContext.Pop();
    }

    /// <summary>Draws it, in pixels.</summary>
    protected abstract void Draw(DrawingContext on, Brush ink, double width, double height, double line);
}

/// <summary>The sign of Minimise, Maximise, Restore or Close, to the measure of Windows' own: 10 wide and 10 high.</summary>
internal sealed class CaptionSign : PixelSign
{
    private readonly CaptionPart _part;
    private bool _full;

    internal CaptionSign(CaptionPart part) : base(10, 10) => _part = part;

    /// <summary>Whether the window is maximised: Maximise is then Restore.</summary>
    internal bool Full
    {
        get => _full;
        set
        {
            _full = value;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void Draw(DrawingContext on, Brush ink, double width, double height, double line)
    {
        Pen pen = new(ink, line);
        double half = line / 2;
        switch (_part)
        {
            case CaptionPart.Minimise:
                on.DrawRectangle(ink, null, new Rect(0, Math.Floor((height - line) / 2), width, line));
                break;
            case CaptionPart.Maximise when !Full:
                on.DrawRoundedRectangle(null, pen, new Rect(half, half, width - line, height - line), line, line);
                break;
            case CaptionPart.Maximise:
                double back = Pixels(2);   // how much the window behind shows, above and to the right
                on.DrawRoundedRectangle(null, pen, new Rect(half, back + half, width - back - line, height - back - line), line, line);
                on.DrawRectangle(ink, null, new Rect(back, 0, width - back, line));
                on.DrawRectangle(ink, null, new Rect(width - line, 0, line, height - back));
                break;
            default:
                Pen slanting = new(ink, line) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
                on.DrawLine(slanting, new Point(half, half), new Point(width - half, height - half));
                on.DrawLine(slanting, new Point(width - half, half), new Point(half, height - half));
                break;
        }
    }
}
