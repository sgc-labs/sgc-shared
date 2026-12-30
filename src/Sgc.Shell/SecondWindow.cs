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
using static Sgc.Shell.Placement;

namespace Sgc.Shell;

/// <summary>
/// A window opened over another one of the app, such as Settings and About (DESIGN_SYSTEM.md section 5): in the middle of the window it was
/// asked from, on that window's screen, and nothing else of the app can be used until it closes.
/// </summary>
public static class SecondWindow
{
    [ThreadStatic]
    private static List<Window>? s_open;

    [ThreadStatic]
    private static Func<Window, bool?>? s_shows;

    private static readonly DependencyProperty OpeningProperty = DependencyProperty.RegisterAttached("Opening", typeof(Opening),
        typeof(SecondWindow));

    /// <summary>
    /// Opens a window over <paramref name="asker"/> and waits until it closes. Asked for while one is open, that one comes to the front
    /// instead; one asked from the open one itself opens over it.
    /// </summary>
    /// <param name="make">Makes the window. Not called when one is open.</param>
    /// <param name="asker">The window it was asked from; the app's main one when it was asked from the tray. It may be hidden.</param>
    /// <returns>What the window answered; null when it was not opened.</returns>
    public static bool? Show(Func<Window> make, Window asker)
    {
        ArgumentNullException.ThrowIfNull(make);
        ArgumentNullException.ThrowIfNull(asker);
        List<Window> open = s_open ??= [];
        if (open.Count > 0 && open[^1] != asker)
        {
            _ = BringForward();
            return null;
        }
        Window window = make();
        if (new WindowInteropHelper(asker).Handle != IntPtr.Zero) { window.Owner = asker; }
        if (!asker.IsVisible) { window.ShowInTaskbar = true; }   // no window of the app is there to find it by
        Place(window, asker);
        open.Add(window);
        try
        {
            using Others others = new(asker, window);
            return s_shows is { } shows ? shows(window) : window.ShowDialog();
        }
        finally { _ = open.Remove(window); }
    }

    /// <summary>Whether one is open.</summary>
    public static bool IsOpen => s_open is { Count: > 0 };

    /// <summary>Brings the open one to the front, or the question that is open over it. False when none is open.</summary>
    public static bool BringForward()
    {
        if (s_open is not { Count: > 0 } open) { return false; }
        Window top = open[^1];
        Restore(top);
        while (top.OwnedWindows.Cast<Window>().LastOrDefault(w => w.IsVisible) is { } over) { top = over; }
        Restore(top);
        _ = top.Activate();
        return true;
    }

    private static void Restore(Window window)
    {
        if (window.WindowState == WindowState.Minimized) { window.WindowState = WindowState.Normal; }
    }

    /// <summary>
    /// Has a window that is about to show open in the middle of <paramref name="asker"/>, all of it in view, without locking anything. With
    /// no asker on show it is the middle of the screen in use. Of what <see cref="Placement"/> remembers it keeps the size.
    /// </summary>
    /// <param name="window">The window, not shown yet.</param>
    /// <param name="asker">The window it was asked from, or null.</param>
    public static void Place(Window window, Window? asker)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        Opening opening = new(window, asker);
        window.SetValue(OpeningProperty, opening);
        window.SourceInitialized += (_, _) => opening.Start();
        window.SizeChanged += (_, _) => opening.Centre();
        window.ContentRendered += (_, _) => opening.Done = true;   // from here on it is where the person has it
    }

    /// <summary>Whether the window's place is this class's work, not <see cref="Placement"/>'s.</summary>
    internal static bool Places(Window window) => window.GetValue(OpeningProperty) is not null;

    /// <summary>Puts a window that is opening in the middle again after its size changed. False when it is no second window.</summary>
    internal static bool PutBack(Window window)
    {
        if (window.GetValue(OpeningProperty) is not Opening opening) { return false; }
        opening.Centre();
        return true;
    }

    /// <summary>For tests: opens windows with <paramref name="shows"/> in place of ShowDialog on this thread until disposed.</summary>
    internal static IDisposable UseShow(Func<Window, bool?> shows)
    {
        Func<Window, bool?>? before = s_shows;
        s_shows = shows;
        return new Undo(() => s_shows = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    private sealed class Opening(Window window, Window? asker)
    {
        private PixelRect? _over, _area;

        internal bool Done { get; set; }

        internal void Start()
        {
            IntPtr from = asker is { IsVisible: true } and not { WindowState: WindowState.Minimized }
                ? new WindowInteropHelper(asker).Handle
                : IntPtr.Zero;
            _over = RectOf(from) is { } all ? Without(all, HiddenBorder.Of(from)) : null;
            _area = _over is { } over ? AreaOf(over) : InUse();   // over a window that is out of sight on purpose it is out of sight too
            _over ??= _area;
            IntPtr handle = new WindowInteropHelper(window).Handle;
            // first onto that screen, so that the window has its scale and its limits
            if (_area is { } area && RectOf(handle) is { } made) { MoveTo(handle, made.CentredIn(area)); }
            if (SizeOf(window) is { } size) { TextScale.Reopen(window, size); }
            Centre();
        }

        internal void Centre()
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (Done || _over is not { } over || window.WindowState != WindowState.Normal || RectOf(handle) is not { } now) { return; }
            HiddenBorder border = HiddenBorder.Of(handle);
            PixelRect middle = Without(now, border).CentredIn(over);
            PixelRect place = now.At(middle.Left - border.Left, middle.Top - border.Top);
            MoveTo(handle, _area is { } area ? place.PulledInto(WithBorders(area, border)) : place);
        }

        private static PixelRect Without(PixelRect all, HiddenBorder border) =>
            new(all.Left + border.Left, all.Top + border.Top, all.Right - border.Right, all.Bottom - border.Bottom);

        /// <summary>The usable area of the screen the pointer is on, as WPF's CenterScreen takes it.</summary>
        private static PixelRect? InUse()
        {
            if (!NativeMethods.GetCursorPos(out PixelPoint at)) { at = default; }   // not told: the main screen, which holds 0,0
            return NearestArea(new PixelRect(at.X, at.Y, at.X + 1, at.Y + 1));
        }
    }

    /// <summary>
    /// The app's other windows while one is open over them: switched off (<see cref="ModalOwner"/>), and a press on one brings the open one
    /// to the front.
    /// </summary>
    private sealed class Others : IDisposable
    {
        private readonly Window _asker, _open;
        private readonly IDisposable _held;
        private readonly List<HwndSource> _hooked = [];
        private bool _disabled;

        internal Others(Window asker, Window open)
        {
            (_asker, _open) = (asker, open);
            _held = ModalOwner.Hold(asker);
            foreach (Window window in ModalOwner.Family(asker))
            {
                IntPtr handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero || HwndSource.FromHwnd(handle) is not { } source) { continue; }
                source.AddHook(OnMessage);
                _hooked.Add(source);
            }
            asker.IsVisibleChanged += OnShown;
            open.SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(open).Handle)!.AddHook(OnOpenMessage);
        }

        // ShowDialog switches off the windows that are on show as it starts, and not one that comes out of the tray meanwhile
        private void OnShown(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(bool)e.NewValue || _disabled) { return; }
            _disabled = !NativeMethods.EnableWindow(new WindowInteropHelper(_asker).Handle, false);
        }

        // Before the open one is gone, or Windows goes on to another program (Microsoft Learn, EnableWindow). Not in Closing, where a window
        // may still refuse. While its owner is minimized the open one is hidden too, but has no answer yet. ShowDialog gives the keyboard
        // back to the window that had it at the start: with the asker in the tray there was none, and Windows takes the program used last.
        private IntPtr OnOpenMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int PosChanging = 0x46, Hide = 0x80;   // WM_WINDOWPOSCHANGING, SWP_HIDEWINDOW
            if (message == PosChanging && (Marshal.PtrToStructure<WindowPos>(lParam).Flags & Hide) != 0 && _open.DialogResult is not null)
            {
                SwitchOn();
                if (NativeMethods.GetActiveWindow() == window && _asker is { IsVisible: true } and not { WindowState: WindowState.Minimized })
                {
                    _ = NativeMethods.SetActiveWindow(new WindowInteropHelper(_asker).Handle);
                }
            }
            return IntPtr.Zero;
        }

        private void SwitchOn()
        {
            if (_disabled) { _ = NativeMethods.EnableWindow(new WindowInteropHelper(_asker).Handle, true); }
            _disabled = false;
        }

        // Windows gives a window that is switched off no press, but asks it for a pointer with these two (Microsoft Learn, WM_SETCURSOR)
        private static IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int SetCursor = 0x20, Error = -2;   // WM_SETCURSOR, HTERROR
            const int Left = 0x201, Right = 0x204, Middle = 0x207, Side = 0x20B;   // WM_LBUTTONDOWN and the others
            if (message != SetCursor || (short)(lParam.ToInt64() & 0xFFFF) != Error) { return IntPtr.Zero; }
            if ((int)((lParam.ToInt64() >> 16) & 0xFFFF) is Left or Right or Middle or Side) { _ = BringForward(); }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            _asker.IsVisibleChanged -= OnShown;
            foreach (HwndSource source in _hooked.Where(s => !s.IsDisposed)) { source.RemoveHook(OnMessage); }
            SwitchOn();
            _held.Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PixelPoint(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct WindowPos(IntPtr Window, IntPtr After, int X, int Y, int Width, int Height, int Flags);

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetCursorPos(out PixelPoint point);

        // true when it was switched off before
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnableWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool enable);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetActiveWindow();

        // never takes the front from another program
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SetActiveWindow(IntPtr window);
    }
}
