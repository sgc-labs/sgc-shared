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
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Sgc.Shell;

/// <summary>
/// The keyboard on a tray icon (DESIGN_SYSTEM.md section 8). Windows 10 tells of Enter, Space and Shift+F10 on an icon with messages of
/// their own (Microsoft Learn, Shell_NotifyIcon), and the apps' tray package acts only on the mouse's. Windows 11 sends the mouse's for
/// Enter and Space, and opens the menu as a right click does (seen on build 26300, not documented). This takes both kinds and acts once for
/// each press: Windows 10 sends Enter twice, and the menu's message can follow a right click.
/// </summary>
/// <remarks>
/// The app hands on five events of its <c>TaskbarIcon</c>: <c>TrayLeftMouseUp</c> to <see cref="Click"/>, <c>TrayKeyboardKeySelect</c> to
/// <see cref="Select"/>, <c>TrayKeyboardContextMenu</c> to <see cref="Menu"/>, <c>TrayBalloonTipClicked</c> to <see cref="Notice"/>, and
/// <c>PreviewTrayContextMenuOpen</c>, whose event it marks handled when <see cref="MenuOpens"/> says no.
/// </remarks>
public sealed class TrayKeys
{
    /// <summary>Two messages this close together, one of them a key's and the other the mouse's, are one press.</summary>
    internal static readonly TimeSpan OnePress = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// How long after a key's message another one can still be the same key, held down: the person's own delay before Windows repeats a
    /// key, or the time between two repeats where that is longer, and a fifth more, as both vary with the keyboard (Microsoft Learn,
    /// SPI_GETKEYBOARDDELAY and SPI_GETKEYBOARDSPEED).
    /// </summary>
    /// <param name="delay">0 for about 250 ms, to 3 for about a second.</param>
    /// <param name="speed">0 for about 2.5 repeats a second, to 31 for about 30.</param>
    internal static TimeSpan Held(int delay, int speed) =>
        TimeSpan.FromMilliseconds(1.2 * Math.Max(250.0 * (delay + 1), 1000 / (2.5 + (speed * 27.5 / 31))));

    private readonly Action _act;
    private readonly Func<Guid> _icon;
    private readonly Action<System.Drawing.Point> _showMenu;
    private readonly Func<ContextMenu?> _menu;
    private readonly Func<Guid, bool> _pointerAway;
    private readonly Func<Guid, bool> _pointerOn;
    private readonly Func<string> _underPointer;
    private readonly Press _select;
    private readonly Press _open;
    private bool _byKey;

    /// <param name="act">What a click on the icon does.</param>
    /// <param name="icon">The icon's id in Windows (<c>TaskbarIcon.TrayIcon.Id</c>).</param>
    /// <param name="showMenu">Opens the menu at a point (<c>TaskbarIcon.ShowContextMenu</c>).</param>
    /// <param name="menu">The menu, once it is open.</param>
    public TrayKeys(Action act, Func<Guid> icon, Action<System.Drawing.Point> showMenu, Func<ContextMenu?> menu)
        : this(act, icon, showMenu, menu, TimeProvider.System, PointerAway,
            () => Held(SystemParameters.KeyboardDelay, SystemParameters.KeyboardSpeed)) { }

    internal TrayKeys(Action act, Func<Guid> icon, Action<System.Drawing.Point> showMenu, Func<ContextMenu?> menu, TimeProvider clock,
        Func<Guid, bool> pointerAway, Func<TimeSpan> held, Func<Guid, bool>? pointerOn = null,
        Func<string>? underPointer = null)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(icon);
        ArgumentNullException.ThrowIfNull(showMenu);
        ArgumentNullException.ThrowIfNull(menu);
        (_act, _icon, _showMenu, _menu, _pointerAway, _select, _open) = (act, icon, showMenu, menu, pointerAway,
            new Press(clock, held), new Press(clock, held));
        _pointerOn = pointerOn ?? (id => IconPointedAt(id) is not null);
        _underPointer = underPointer ?? (() => NativeMethods.GetCursorPos(out NativeMethods.Spot at) ? WindowAt(at.X, at.Y) : string.Empty);
    }

    /// <summary>The left mouse button was let go on the icon, or Windows 11 says so for a key.</summary>
    public void Click()
    {
        if (_select.IsNew(key: false)) { Act(); }
    }

    /// <summary>Windows says that Enter or Space was pressed on the icon.</summary>
    public void Select()
    {
        if (_select.IsNew(key: true)) { Act(); }
    }

    private void Act() => _select.Run(_act);

    /// <summary>
    /// Windows says that the app's notification was clicked. Windows 10 says it for a click on the icon too while one shows, and the
    /// icon's own message follows. The notification can lie over the icon, so the window under the pointer tells the two apart.
    /// </summary>
    /// <param name="act">What a click on the notification does; as a click on the icon when left out.</param>
    public void Notice(Action? act = null)
    {
        if (!_pointerOn(_icon()) || !HoldsIcons(_underPointer())) { (act ?? _act)(); }
    }

    /// <summary>
    /// Windows asks for the icon's menu: Shift+F10 or the menu key, or the end of a right click, whose menu is open by then.
    /// </summary>
    public void Menu()
    {
        // in this order: the end of a right click leaves the press the mouse's
        if (OnShow() is not null || !_open.IsNew(key: true)) { return; }
        _byKey = true;
        try { _open.Run(() => _showMenu(MenuPoint(_icon()))); }
        finally { _byKey = false; }
        TakeTheKeyboard(onTheFirstEntry: true);
    }

    /// <summary>The menu is about to open.</summary>
    /// <returns>False when it has just opened for this same press.</returns>
    public bool MenuOpens()
    {
        if (!_byKey)
        {
            if (!_open.IsNew(key: false)) { return false; }
            // a right click with no pointer on the icon is Windows 11 passing on a key
            TakeTheKeyboard(onTheFirstEntry: _pointerAway(_icon()));
        }
        // a menu that takes the keyboard from a window of the app closes as the tray package puts it in front
        if (OnShow() is null) { _ = NativeMethods.SetFocus(IntPtr.Zero); }
        return true;
    }

    /// <summary>
    /// Without the keyboard the menu ignores the arrows and Esc. After a click no entry is marked, as in Windows' own menus.
    /// Queued, as nothing in the menu can take the keyboard before it is up.
    /// </summary>
    private void TakeTheKeyboard(bool onTheFirstEntry) => _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (OnShow() is not { } menu) { return; }
        if (!onTheFirstEntry)
        {
            if (!menu.IsKeyboardFocusWithin) { _ = menu.Focus(); }   // the pointer can be on an entry by now
            return;
        }
        _ = menu.Items.OfType<MenuItem>().FirstOrDefault(entry => entry.IsEnabled && entry.Focusable && entry.IsVisible)?.Focus();
    });

    /// <summary>The menu, when it is really on the screen: one can go and leave IsOpen true.</summary>
    private ContextMenu? OnShow() => _menu() is { IsOpen: true } menu && PresentationSource.FromVisual(menu) is not null ? menu : null;

    /// <summary>Whether the pointer is known to be somewhere else than on the icon.</summary>
    private static bool PointerAway(Guid icon) =>
        PlaceOf(icon) is { } at && NativeMethods.GetCursorPos(out NativeMethods.Spot pointer)
        && (pointer.X < at.Left || pointer.X >= at.Right || pointer.Y < at.Top || pointer.Y >= at.Bottom);

    /// <summary>Whether a window of this class is the taskbar, or the box of hidden icons of Windows 10 or of Windows 11.</summary>
    private static bool HoldsIcons(string window) =>
        window is "Shell_TrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland";

    /// <summary>The class of the window seen at a place on the screen, in pixels; empty where there is none.</summary>
    internal static string WindowAt(int x, int y)
    {
        const uint Root = 2;
        char[] name = new char[256];   // the longest a class name can be
        IntPtr window = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(new() { X = x, Y = y }), Root);
        return new string(name, 0, NativeMethods.GetClassNameW(window, name, name.Length));
    }

    /// <summary>In the screen's pixels. Null when Windows does not know the icon, or names a place where the pointer is not.</summary>
    internal static Placement.PixelRect? IconPointedAt(Guid icon) =>
        PlaceOf(icon) is { } at && !PointerAway(icon) ? new(at.Left, at.Top, at.Right, at.Bottom) : null;

    /// <summary>
    /// Where the menu of an icon goes when no pointer says so: the icon's top left corner, where Windows says a key's mouse message is
    /// (Microsoft Learn, NOTIFYICONDATA), or by the clock when Windows does not know the icon. In the units the tray package takes.
    /// </summary>
    internal static System.Drawing.Point MenuPoint(Guid icon)
    {
        if (PlaceOf(icon) is not { } at)
        {
            Point corner = SystemParameters.WorkArea.BottomRight;
            return new((int)corner.X, (int)corner.Y);
        }
        using HwndSource source = new(new HwndSourceParameters());   // the scale the package itself divides a click's place by
        Point place = (source.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity)
            .Transform(new Point(at.Left, at.Top));
        return new((int)place.X, (int)place.Y);
    }

    private static NativeMethods.Rect? PlaceOf(Guid icon)
    {
        NativeMethods.Identifier which = new() { Size = (uint)Marshal.SizeOf<NativeMethods.Identifier>(), Item = icon };
        return NativeMethods.Shell_NotifyIconGetRect(ref which, out NativeMethods.Rect at) == 0 ? at : null;
    }

    /// <summary>
    /// Tells a new press from another message of the last one. Two of the mouse's are always two: a person can click that fast.
    /// </summary>
    private sealed class Press(TimeProvider clock, Func<TimeSpan> held)
    {
        private long? _last;
        private bool _lastWasKey;
        private bool _running;

        internal bool IsNew(bool key)
        {
            bool same = _last is { } last
                && (key || _lastWasKey)
                && (_running || clock.GetElapsedTime(last) < (key && _lastWasKey ? held() : OnePress));
            if (same && !key) { return false; }
            if (same && !_lastWasKey) { return false; }   // the last press stays the mouse's
            _last = clock.GetTimestamp();                  // moved on by a repeated key as well: one held down acts once
            _lastWasKey = key;
            return !same;
        }

        /// <summary>
        /// Does what the press asks for. It may take longer than <see cref="OnePress"/>: the press's second message can come while it runs,
        /// or wait until it is done.
        /// </summary>
        internal void Run(Action act)
        {
            _running = true;
            try { act(); }
            finally
            {
                _running = false;
                _last = clock.GetTimestamp();
            }
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr WindowFromPoint(Spot at);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetAncestor(IntPtr window, uint which);

        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetClassNameW(IntPtr window, [Out] char[] name, int size);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Identifier
        {
            internal uint Size;
            internal IntPtr Window;
            internal uint Id;
            internal Guid Item;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            internal int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Spot
        {
            internal int X, Y;
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetCursorPos(out Spot at);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SetFocus(IntPtr window);

        /// <returns>0 when Windows knows the icon.</returns>
        [DllImport("shell32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int Shell_NotifyIconGetRect(ref Identifier identifier, out Rect place);
    }
}
