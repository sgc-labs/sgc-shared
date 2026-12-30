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
using System.Windows.Interop;
using System.Windows.Media;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell;

/// <summary>
/// Makes a window dropped near another window of the family, or near an edge of its screen, move itself flush against it (DESIGN_SYSTEM.md
/// section 5). Set <c>shell:WindowSnap.Snaps="True"</c> in XAML beside <c>Placement.Remembers</c>. Nothing is resized, and dragging one
/// window never moves another. While it is in hand and near, a line stands on the two edges that will meet (<see cref="EdgeLines"/>).
/// </summary>
/// <remarks>
/// The snap runs once, when the person lets go of a move by mouse or keyboard, after <see cref="ScreenFollower"/> has fitted the window to
/// its screen. Alt held while letting go turns it off for that drop (Shift and Ctrl belong to FancyZones). Left alone: a window that
/// Windows Snap or FancyZones placed, one that was sized, one that was put back with Esc, and one that is maximised.
/// <para>The family is known by a window property each of these windows carries, which any program may read or copy. A copied mark gains
/// only that a window of ours lines up beside it.</para>
/// </remarks>
public static class WindowSnap
{
    /// <summary>Whether the window snaps, and other windows of the family snap to it.</summary>
    public static readonly DependencyProperty SnapsProperty = DependencyProperty.RegisterAttached(
        "Snaps", typeof(bool), typeof(WindowSnap), new PropertyMetadata(false, OnSnapsChanged));

    /// <summary>How near an edge must be, in device-independent pixels.</summary>
    internal const double Reach = 20;

    /// <summary>The mark. Every version of every app must use this same name to be seen by the others.</summary>
    internal const string Mark = "SgcLabs.Window";

    private const int AltKey = 0x12;   // VK_MENU
    private const int SystemCommand = 0x0112;   // WM_SYSCOMMAND
    private const int KeyMenu = 0xF100;   // SC_KEYMENU
    private const long WasDown = 0x40000000;   // of a key message: the key was down before it
    private const int Cloaked = 14;   // DWMWA_CLOAKED
    private const int ExtendedStyle = -20;   // GWL_EXSTYLE
    private const int Layered = 0x80000;   // WS_EX_LAYERED
    private const int Transparent = 0x20;   // WS_EX_TRANSPARENT
    private const uint NearestScreen = 2;   // MONITOR_DEFAULTTONEAREST

    private static readonly DependencyProperty WatcherProperty = DependencyProperty.RegisterAttached("Watcher",
        typeof(Watcher), typeof(WindowSnap));

    [ThreadStatic]
    private static Func<IntPtr, PixelRect?>? s_testArea;

    [ThreadStatic]
    private static Func<bool>? s_testOffKey;

    [ThreadStatic]
    private static Func<bool>? s_testArranged;

    /// <summary>Turns snapping on or off for a window.</summary>
    /// <param name="element">The window.</param>
    /// <param name="value">True to turn it on.</param>
    public static void SetSnaps(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(SnapsProperty, value);
    }

    /// <summary>Whether the window snaps.</summary>
    /// <param name="element">The window.</param>
    public static bool GetSnaps(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(SnapsProperty);
    }

    /// <summary>
    /// For the tests: answers for the screen, the off key and Windows Snap on this thread until the returned object is disposed.
    /// </summary>
    /// <param name="areaOf">The usable area in device pixels, from the window's handle.</param>
    /// <param name="offKey">Whether the off key is held.</param>
    /// <param name="arranged">Whether Windows Snap placed the window.</param>
    internal static IDisposable UseScreen(Func<IntPtr, PixelRect?> areaOf, Func<bool> offKey, Func<bool> arranged)
    {
        (Func<IntPtr, PixelRect?>? area, Func<bool>? key, Func<bool>? placed) = (s_testArea, s_testOffKey, s_testArranged);
        (s_testArea, s_testOffKey, s_testArranged) = (areaOf, offKey, arranged);
        return new Undo(() => (s_testArea, s_testOffKey, s_testArranged) = (area, key, placed));
    }

    /// <summary>
    /// Where a window belongs that was dropped at <paramref name="dropped"/>: the same rectangle if nothing is near. Every rectangle is a
    /// visible frame in device pixels.
    /// </summary>
    /// <remarks>
    /// Sideways and up or down are decided apart, each by the nearest edge within reach: the screen's, or a neighbour's that faces the
    /// window. Beside a neighbour the tops line up if they are close, and above or below one the left sides do, before a screen edge is
    /// looked at. No move takes the window further out of the usable area than it was.
    /// </remarks>
    /// <param name="dropped">The window's frame.</param>
    /// <param name="area">The usable area of its screen.</param>
    /// <param name="neighbours">The frames of the family's other windows on that screen.</param>
    /// <param name="reach">How near an edge must be, in device pixels.</param>
    internal static PixelRect Settle(PixelRect dropped, PixelRect area, IReadOnlyList<PixelRect> neighbours, int reach)
    {
        Line across = new(dropped.Left, dropped.Right), down = new(dropped.Top, dropped.Bottom);
        Line wide = new(area.Left, area.Right), high = new(area.Top, area.Bottom);
        (int? beside, PixelRect? next) = Meet(across, wide, neighbours, reach, n => new Line(n.Left, n.Right),
            n => Shared(down, new Line(n.Top, n.Bottom)));
        (int? stacked, PixelRect? over) = Meet(down, high, neighbours, reach, n => new Line(n.Top, n.Bottom),
            n => Shared(across, new Line(n.Left, n.Right)));
        int right = beside ?? (over is { } o ? LineUp(across, o.Left, wide, reach) : null) ?? ToEdge(across, wide, reach) ?? 0;
        int lower = stacked ?? (next is { } b ? LineUp(down, b.Top, high, reach) : null) ?? ToEdge(down, high, reach) ?? 0;
        return dropped.At(dropped.Left + right, dropped.Top + lower);
    }

    /// <summary>A side of the window in hand.</summary>
    internal enum Side { Left, Top, Right, Bottom }

    /// <summary>Two edges that will meet.</summary>
    /// <param name="Side">The side of the window in hand.</param>
    /// <param name="With">The frame of the window it meets there, or null for the edge of the screen.</param>
    internal readonly record struct Meeting(Side Side, PixelRect? With);

    /// <summary>The side of a neighbour that this side comes against.</summary>
    internal static Side Facing(Side side) => (Side)(((int)side + 2) % 4);

    /// <summary>Which edges meet once a window is at <paramref name="place"/>, where <see cref="Settle"/> put it.</summary>
    internal static IReadOnlyList<Meeting> Meetings(PixelRect place, PixelRect area, IReadOnlyList<PixelRect> neighbours)
    {
        List<Meeting> found = [];
        foreach (Side side in (Side[])[Side.Left, Side.Top, Side.Right, Side.Bottom])
        {
            bool sideways = side is Side.Left or Side.Right;
            List<PixelRect> met = [.. neighbours.Where(n => EdgeOf(n, Facing(side)) == EdgeOf(place, side)
                && Shared(Beside(place), Beside(n)) > 0)];
            if (met.Count > 0) { found.Add(new Meeting(side, met[0])); }
            else if (EdgeOf(area, side) == EdgeOf(place, side)) { found.Add(new Meeting(side, null)); }

            Line Beside(PixelRect of) => sideways ? new Line(of.Top, of.Bottom) : new Line(of.Left, of.Right);
        }
        return found;
    }

    private static int EdgeOf(PixelRect of, Side side) => side switch
    {
        Side.Left => of.Left,
        Side.Top => of.Top,
        Side.Right => of.Right,
        _ => of.Bottom,
    };

    /// <summary>For the tests: where the lines on show for this window are.</summary>
    internal static IEnumerable<PixelRect> LinesOf(Window window) => (window.GetValue(WatcherProperty) as Watcher)?.Lines ?? [];

    /// <summary>
    /// Whether Windows Snap or FancyZones placed the window. Windows says so of its own (IsWindowArranged, Windows 10 version 1903 and
    /// later); FancyZones marks a window in a zone with one of two properties (PowerToys, FancyZonesWindowProperties.cpp). FancyZones
    /// mostly places the window after the snap, and its place stays; the marks count when it was first. One it left behind as it was closed
    /// keeps this window from snapping until the window is opened again.
    /// </summary>
    /// <param name="window">The window's handle.</param>
    internal static bool PlacedByOthers(IntPtr window) => IsArranged(window)
        || NativeMethods.GetProp(window, "FancyZones_zones") != 0 || NativeMethods.GetProp(window, "FancyZones_zones_max128") != 0;

    /// <summary>
    /// The visible frames of the family's other windows that a person can see on the same screen: not minimised, hidden, maximised, on
    /// another virtual desktop, or wholly behind one other window. In Windows' order, front to back.
    /// </summary>
    /// <param name="window">The window they are beside.</param>
    internal static IReadOnlyList<PixelRect> Neighbours(IntPtr window)
    {
        List<PixelRect> found = [], inFront = [];
        IntPtr screen = NativeMethods.MonitorFromWindow(window, NearestScreen);
        NativeMethods.EachWindow each = (other, _) =>
        {
            if (other == window || !NativeMethods.IsWindowVisible(other) || NativeMethods.IsIconic(other) || IsCloaked(other)
                || Outer(other) is not { } outer)
            {
                return true;
            }
            PixelRect seen = Seen(outer, HiddenBorder.Of(other));
            if (NativeMethods.GetProp(other, Mark) != 0
                && !NativeMethods.IsZoomed(other)
                && NativeMethods.MonitorFromWindow(other, NearestScreen) == screen
                && !inFront.Exists(front => front.Left <= seen.Left
                    && front.Top <= seen.Top
                    && front.Right >= seen.Right
                    && front.Bottom >= seen.Bottom))
            {
                found.Add(seen);
            }
            // one that may be seen through hides nothing
            if ((NativeMethods.GetWindowLong(other, ExtendedStyle) & (Layered | Transparent)) == 0) { inFront.Add(seen); }
            return true;
        };
        _ = NativeMethods.EnumWindows(each, 0);
        GC.KeepAlive(each);
        return found;
    }

    /// <summary>The usable area of the screen a window is on, or of the nearest one when it is on none.</summary>
    /// <param name="window">The window.</param>
    internal static PixelRect? UsableArea(IntPtr window) =>
        s_testArea is { } test ? test(window) : Outer(window) is { } outer ? Placement.NearestArea(outer) : null;

    /// <summary>The frame of a window that a person sees, in device pixels.</summary>
    /// <param name="window">The window.</param>
    internal static PixelRect? SeenFrame(IntPtr window) => Outer(window) is { } outer ? Seen(outer, HiddenBorder.Of(window)) : null;

    private static void OnSnapsChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Window window) { return; }
        if (window.GetValue(WatcherProperty) is not Watcher watcher)
        {
            watcher = new Watcher(window);
            window.SetValue(WatcherProperty, watcher);
        }
        watcher.Turn((bool)e.NewValue);
    }

    /// <summary>
    /// The nearest move that brings an edge of the window against the facing edge of a neighbour, and that neighbour; none when the
    /// screen's own edge is nearer.
    /// </summary>
    private static (int? Move, PixelRect? Neighbour) Meet(Line mine, Line room, IReadOnlyList<PixelRect> neighbours, int reach,
        Func<PixelRect, Line> along, Func<PixelRect, int> shared)
    {
        (int? best, PixelRect? with) = (null, null);
        foreach (PixelRect each in neighbours)
        {
            if (shared(each) <= reach) { continue; }   // they do not face each other: only their corners are near
            Line its = along(each);
            foreach (int move in (int[])[its.End - mine.Start, its.Start - mine.End])
            {
                if (Math.Abs(move) <= reach && Stays(mine, room, move) && (best is null || Math.Abs(move) < Math.Abs(best.Value)))
                {
                    (best, with) = (move, each);
                }
            }
        }
        return ToEdge(mine, room, reach) is { } edge && best is { } found && Math.Abs(edge) < Math.Abs(found) ? (null, null) : (best, with);
    }

    private static int? LineUp(Line mine, int start, Line room, int reach)
    {
        int move = start - mine.Start;
        return Math.Abs(move) <= reach && Stays(mine, room, move) ? move : null;
    }

    private static int? ToEdge(Line mine, Line room, int reach)
    {
        int start = room.Start - mine.Start, end = room.End - mine.End;
        int nearest = Math.Abs(end) < Math.Abs(start) ? end : start;
        return Math.Abs(nearest) <= reach && Stays(mine, room, nearest) ? nearest : null;
    }

    /// <summary>Whether a move leaves no more of the window outside the usable area than there was.</summary>
    private static bool Stays(Line mine, Line room, int move)
    {
        return Outside(mine.Start + move, mine.End + move) <= Outside(mine.Start, mine.End);

        int Outside(int start, int end) => Math.Max(0, room.Start - start) + Math.Max(0, end - room.End);
    }

    private static int Shared(Line one, Line other) => Math.Min(one.End, other.End) - Math.Max(one.Start, other.Start);

    private static PixelRect? AreaOf(IntPtr window) => Outer(window) is { } outer ? Placement.UsableAreaOf(outer) : null;

    private static PixelRect? Outer(IntPtr window) => NativeMethods.GetWindowRect(window, out PixelRect rect) && rect.IsSane ? rect : null;

    private static PixelRect Seen(PixelRect outer,
        HiddenBorder border) =>
            new(outer.Left + border.Left, outer.Top + border.Top, outer.Right - border.Right, outer.Bottom - border.Bottom);

    // the key's state as of the message being handled (Microsoft Learn, GetKeyState), so a key let go of just after the drop still counts
    private static bool OffKeyHeld() => s_testOffKey?.Invoke() ?? NativeMethods.GetKeyState(AltKey) < 0;

    private static bool IsArranged(IntPtr window)
    {
        try { return s_testArranged?.Invoke() ?? NativeMethods.IsWindowArranged(window); }
        catch (EntryPointNotFoundException) { return false; }   // an older Windows 10
    }

    private static bool IsCloaked(IntPtr window) =>
        NativeMethods.DwmGetWindowAttribute(window, Cloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>One side of a rectangle, from its start to its end.</summary>
    private readonly record struct Line(int Start, int End);

    /// <summary>Watches one window for the end of a move, and keeps the mark on it.</summary>
    private sealed class Watcher
    {
        private const int EnterSizeMove = 0x0231;
        private const int Moving = 0x0216;

        private readonly Window _window;
        private readonly EdgeLines _lines;
        private HwndSource? _source;
        private IntPtr _handle;
        private bool _on;
        private bool _endingAlt;   // Windows is being told that the Alt of a drop was let go of
        // the person has moved the window since they took hold of it: sizing it sends another message, and a click on the title bar none
        private bool _carried;
        private PixelRect _taken;   // where it was when they took hold of it
        private (IntPtr Screen, IReadOnlyList<PixelRect> Frames)? _near;   // looked for once for each screen it is carried over

        internal Watcher(Window window)
        {
            _window = window;
            _lines = new EdgeLines(window);
            window.SourceInitialized += (_, _) => Attach();
            window.Closed += (_, _) => Detach();
            window.IsVisibleChanged += (_, _) =>
            {
                if (!window.IsVisible) { _lines.End(); }
            };
            ScreenFollower.Of(window).Dropped += OnDropped;
            Attach();
        }

        internal IEnumerable<PixelRect> Lines => _lines.Places;

        internal void Turn(bool on)
        {
            _on = on;
            if (!on) { _lines.End(); }
            if (_handle == IntPtr.Zero) { return; }
            if (on) { _ = NativeMethods.SetProp(_handle, Mark, 1); }
            else { _ = NativeMethods.RemoveProp(_handle, Mark); }
        }

        private void Attach()
        {
            // by the handle: a window that was given one early (EnsureHandle) is not in its source until it is shown
            if (_source is not null) { return; }
            IntPtr handle = new WindowInteropHelper(_window).Handle;
            if (handle == IntPtr.Zero || HwndSource.FromHwnd(handle) is not { } source) { return; }
            (_source, _handle) = (source, handle);
            source.AddHook(Hook);
            Turn(_on);
        }

        private void Detach()
        {
            // before the window is gone (Microsoft Learn, SetProp)
            if (_handle != IntPtr.Zero) { _ = NativeMethods.RemoveProp(_handle, Mark); }
            _source?.RemoveHook(Hook);
            _lines.End();
            ComponentDispatcher.ThreadFilterMessage -= KeepAltQuiet;
            (_source, _handle, _on) = (null, IntPtr.Zero, false);
        }

        private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == EnterSizeMove) { (_carried, _taken, _near) = (false, Outer(window) ?? default, null); }
            else if (message == Moving)
            {
                _carried = true;
                ShowLines(Marshal.PtrToStructure<PixelRect>(lParam));   // where it is about to be (Microsoft Learn, WM_MOVING)
            }
            else if (_endingAlt && message == SystemCommand && (wParam.ToInt64() & 0xFFF0) == KeyMenu) { handled = true; }
            return IntPtr.Zero;
        }

        private double Scale => VisualTreeHelper.GetDpi(_window).DpiScaleX;

        /// <summary>A line where the window meets something if let go of at <paramref name="outer"/>, and none elsewhere.</summary>
        private void ShowLines(PixelRect outer)
        {
            PixelRect seen = Seen(outer, HiddenBorder.Of(_handle));
            if (!_on || !_window.IsVisible || OffKeyHeld() || _window.WindowState != WindowState.Normal || PlacedByOthers(_handle)
                || (s_testArea ?? AreaOf)(_handle) is not { } area)
            {
                _lines.LetGo(seen);
                return;
            }
            IntPtr screen = NativeMethods.MonitorFromWindow(_handle, NearestScreen);
            if (_near?.Screen != screen) { _near = (screen, Neighbours(_handle)); }
            IReadOnlyList<PixelRect> near = _near.Value.Frames;
            PixelRect place = Settle(seen, area, near, (int)Math.Round(Reach * Scale));
            _lines.Show(seen, area, Meetings(place, area, near), Scale);
        }

        private void OnDropped()
        {
            Drop();
            _lines.LetGo(SeenFrame(_handle));
        }

        private void Drop()
        {
            bool carried = _carried;
            _carried = false;
            if (!_on || !carried) { return; }
            if (OffKeyHeld())
            {
                ComponentDispatcher.ThreadFilterMessage -= KeepAltQuiet;
                ComponentDispatcher.ThreadFilterMessage += KeepAltQuiet;
                return;
            }
            // where it was: put back with Esc
            if (Outer(_handle) is not { } now || (now.Left == _taken.Left && now.Top == _taken.Top)) { return; }
            // dropped as it came onto a screen of another scale, its size is still to be set. FancyZones marks a window only after placing
            // it, so one that something else has moved by then is left alone
            ScreenFollower follower = ScreenFollower.Of(_window);
            if (follower.IsSettling) { follower.WhenFitted(() => { if (_on) { Snap(); } }); }
            else { Snap(); }
        }

        /// <summary>
        /// Alt was for the drop: letting go of it afterwards must not open the window's menu or show the access keys. WPF is not told of
        /// it. Windows is, or it would take the next Alt for the end of this one, and the menu it then asks for (WM_SYSCOMMAND, SC_KEYMENU)
        /// is refused. After a click in between, WPF may show no access keys for the next press.
        /// </summary>
        private void KeepAltQuiet(ref MSG message, ref bool handled)
        {
            if (message.message is not (>= 0x0100 and <= 0x0105) || message.wParam != AltKey) { return; }   // WM_KEYDOWN to WM_SYSKEYUP
            bool ours = message.hwnd == _handle, up = message.message is 0x0101 or 0x0105;
            if (ours && !up && (message.lParam.ToInt64() & WasDown) != 0)
            {
                handled = true;
                return;
            }
            ComponentDispatcher.ThreadFilterMessage -= KeepAltQuiet;
            if (!ours || !up || handled) { return; }
            handled = true;
            _endingAlt = true;
            try { _ = NativeMethods.DefWindowProcW(_handle, message.message, message.wParam, message.lParam); }
            finally { _endingAlt = false; }
        }

        private void Snap()
        {
            if (_window.WindowState != WindowState.Normal || !_window.IsVisible || PlacedByOthers(_handle)) { return; }
            if (Outer(_handle) is not { } outer || (s_testArea ?? AreaOf)(_handle) is not { } area) { return; }
            HiddenBorder border = HiddenBorder.Of(_handle);
            PixelRect seen = Seen(outer, border);
            PixelRect place = Settle(seen, area, Neighbours(_handle), (int)Math.Round(Reach * Scale));
            if (place != seen) { Placement.MoveTo(_handle, outer.At(place.Left - border.Left, place.Top - border.Top)); }
        }
    }

    private static class NativeMethods
    {
        internal delegate bool EachWindow(IntPtr window, IntPtr data);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr DefWindowProcW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnumWindows(EachWindow each, IntPtr data);

        [DllImport("user32.dll", EntryPoint = "SetPropW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetProp(IntPtr window, string name, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "GetPropW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetProp(IntPtr window, string name);

        [DllImport("user32.dll", EntryPoint = "RemovePropW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr RemoveProp(IntPtr window, string name);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out PixelRect rect);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsZoomed(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowArranged(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern short GetKeyState(int key);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    }
}
