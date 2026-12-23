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
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Sgc.Shell;

/// <summary>
/// The one place that decides how a window sits on the screen it is on. There is one of these to a window; the text size's
/// growth (<see cref="TextScale.GrowsProperty"/>) and <see cref="ScrollAccess.FitToScreen"/> both go through it, so the two can never disagree.
/// </summary>
/// <remarks>
/// <para>
/// THE RULE. The usable area is the area of the screen the window is on (its own monitor, found from its handle; the main screen's only until it has one).
/// Every time that area may have changed, in this order:
/// </para>
/// <list type="number">
/// <item><description><b>Size.</b> A window that grows with the text size works out its Width, Height, MinWidth and MinHeight from the size it was designed at, held to 92% of the area.
/// This is the only place a window's own size is set, and it never moves the window.</description></item>
/// <item><description><b>Limit.</b> MaxHeight and MaxWidth are the area's height and width, both ways (a bigger screen raises them again), never below the window's own minimums, and
/// never above a maximum the window was designed with. The window is never taller or wider than the screen it is on, whatever size was asked for. A maximised window has only the maximum it was designed with: Windows fits it to
/// the screen itself, with its frame beyond the edges.</description></item>
/// <item><description><b>Place.</b> A window that is visible and partly outside the area is moved up or left, just far enough that all a person sees of it is in: its invisible borders
/// (<see cref="HiddenBorder"/>) may reach past the edge, so a window flush against it stays there, except that one kept in front ends before a taskbar that hides at the right or the bottom (<see cref="HiddenTaskbar"/>). One that is not on the area at
/// its top left (deliberately out of sight) is left alone, and so is a maximised one: the place it goes back to is the person's, and it is held to the screen when it does.</description></item>
/// </list>
/// <para>
/// Where Size and Limit disagree, Limit wins (the window is the smaller of the two); Place never changes a size. The area may have changed when the window has a handle,
/// when it moves to another screen, when its DPI changes (and again when Windows' own DPI message is done), when the display settings or the taskbar change, when the text
/// size changes, when it grows after it opens, when the person lets go of a drag, when it is shown again after being minimised, and when it is loaded.
/// </para>
/// <para>
/// While the person drags or sizes the window, and while it is minimised, nothing is resized or moved (a window changing size under the hand that holds it is the worst
/// of both); what changed meanwhile is applied when they let go or it is shown again. The Size runs only when the text size or the area changed: letting go after a
/// resize of their own runs the Limit and the Place only, so a size they chose (up to the whole screen) is never taken back to the 92% held for the text size. The
/// rectangle Windows suggests for a DPI change is not a size the person chose either: the Size after it works from the design, not from it, while the window keeps that size; a
/// size the person chose before the DPI change is taken as theirs before the rectangle replaces it, and one they make after it is theirs too.
/// </para>
/// <para>
/// A drag is known to have begun from Windows' WM_ENTERSIZEMOVE and to have ended from its WM_EXITSIZEMOVE. If the end is ever missed, the window would never be fitted again;
/// so each time a fit is asked for during a drag, Windows is asked whether a move or size loop still holds the window (its own record, which a keyboard move has too, unlike the
/// mouse button), and one that has ended is let go of then. Clearing the mark when the window changes state or loses the focus would not do: dragging a maximised window
/// out of its maximum changes its state inside the move, and another window can take the focus mid-drag.
/// </para>
/// </remarks>
internal sealed class ScreenFollower
{
    private const int EnterSizeMove = 0x0231;
    private const int ExitSizeMove = 0x0232;

    private static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached("Follower", typeof(ScreenFollower), typeof(ScreenFollower));

    private readonly Window _window;
    private double _ownMaxHeight;
    private double _ownMaxWidth;
    private double _setMaxHeight = double.NaN;
    private double _setMaxWidth = double.NaN;
    private readonly PropertyChangedEventHandler _parametersChanged;
    private readonly EventHandler _displaysChanged;
    private Action<Rect, Size?>? _size;
    private Action<Size, Size?>? _note;
    private bool _limits;
    private Rect? _last;
    private bool _busy;
    private bool _moving;
    private bool _maximised;   // the last state that was not minimised
    private bool _normal;      // the state before this one
    private bool _pending;   // a change that needs the Size arrived while the window could not be fitted (the person holds it, or it is minimised): it is applied when it can be
    private bool _listening;
    private int _fitsToCome;   // fits a DPI change has queued
    private Action? _whenFitted;   // what waits for those fits
    private (double Left, double Top) _put;   // where the window was then, or where a fit has put it since
    private Size? _suggested;   // the size WPF gave the window from the rectangle Windows suggested for a DPI change, until the next Size: a window still that size was not sized by the person
    private HwndSource? _source;

    private ScreenFollower(Window window)
    {
        _window = window;
        (_ownMaxHeight, _ownMaxWidth) = (window.MaxHeight, window.MaxWidth);   // what the window was designed with; a maximum set later by its own code replaces this
        (_normal, _maximised) = (window.WindowState == WindowState.Normal, window.WindowState == WindowState.Maximized);
        _parametersChanged = OnParameterChanged;
        _displaysChanged = (_, _) => Later(force: false);   // a new resolution is a new area; one that leaves the area as it was changes nothing (and must not take back a size the person chose)
        window.SourceInitialized += OnSourceInitialized;
        window.Loaded += (_, _) => Settle();
        window.LocationChanged += (_, _) => Refit(force: false);   // another screen: another area (a move within one screen changes nothing)
        window.DpiChanged += (_, _) => OnDpiChanged();
        window.StateChanged += (_, _) => OnStateChanged();   // shown again: what could not be done while it was away
        window.SizeChanged += (_, e) => { if (e.HeightChanged || e.WidthChanged) { Settle(); } };
        window.Closed += OnClosed;
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) { OnSourceInitialized(window, EventArgs.Empty); }
    }

    /// <summary>The follower of a window (made, and given the window's own maximums to respect, the first time it is asked for).</summary>
    /// <param name="window">The window.</param>
    internal static ScreenFollower Of(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.GetValue(OfProperty) is ScreenFollower have) { return have; }
        ScreenFollower made = new(window);
        window.SetValue(OfProperty, made);
        return made;
    }

    /// <summary>Whether this window is following Windows' screen settings now (until it is closed): for the tests, which check that nothing outlives a window.</summary>
    internal bool IsListening => _listening;

    /// <summary>Raised when the person lets go of the window after moving or sizing it, once it has been fitted to its screen.</summary>
    internal event Action? Dropped;

    /// <summary>Whether a DPI change has queued a fit that has not run yet, so the window's size may still change.</summary>
    internal bool IsSettling => _fitsToCome > 0;

    /// <summary>Runs <paramref name="then"/> once those fits are done, unless anything but a fit has moved the window by then, or the person holds it again.</summary>
    /// <param name="then">What to run. It replaces one that still waits.</param>
    internal void WhenFitted(Action then)
    {
        _whenFitted = then;
        _put = (_window.Left, _window.Top);
    }

    /// <summary>Holds the window to its screen: the Limit and the Place of the rule.</summary>
    internal void Limit()
    {
        _limits = true;
        Refit(force: true);
    }

    /// <summary>Holds the window to its screen, calling <paramref name="size"/> with the usable area now and whenever it may change.</summary>
    /// <param name="size">Sets the size from the area. A non-null second argument is the size WPF took from Windows' DPI-change rectangle; a width or height still at it is worked out from the design.</param>
    /// <param name="note">
    /// Records the given size as the person's if they chose it (it differs from the last Size and from the suggestion). Called before each Size, while the old screen's limits still apply;
    /// before a DPI change replaces the size; and on maximise or minimise, with the restore size. Not called while maximised or minimised.
    /// </param>
    internal void Grow(Action<Rect, Size?> size, Action<Size, Size?> note)
    {
        _size = size;
        _note = note;
        _limits = true;
        Refit(force: true);
    }

    /// <summary>The size WPF gave the window from the rectangle Windows suggested for a DPI change, while no Size has run since: not a size anyone chose.</summary>
    internal Size? Suggested => _suggested;

    /// <summary>Whether the window is maximised, or was when it was minimised.</summary>
    internal bool WasMaximised => _maximised;

    /// <summary>Has the size the window has now taken as the person's, if it is one they chose.</summary>
    private void Note()
    {
        if (_window.WindowState == WindowState.Normal) { _note?.Invoke(new Size(_window.Width, _window.Height), _suggested); }
    }

    /// <summary>Applies the rule if the screen the window is on is not the one it was last applied for (or <paramref name="force"/>).</summary>
    /// <param name="force">True to apply it whatever the area was.</param>
    internal void Refit(bool force)
    {
        if (_busy) { return; }   // our own change of size or place raises the events that lead here
        if (DragEndedUnseen())
        {
            _pending |= force;
            LetGo();
            return;
        }
        if (Away())
        {
            _pending |= force;   // a move to another screen is found again, by its area, when the person lets go
            return;
        }
        Rect area = ScrollAccess.WorkAreaOf(_window);
        if (!force && _last == area) { return; }
        Fit(area, size: true);
    }

    /// <summary>True while the person drags or sizes the window, or while it is minimised (its position is on no screen, so its screen is Windows' guess).</summary>
    private bool Away() => _moving || _window.WindowState == WindowState.Minimized;

    /// <summary>True if the window is marked as dragged but no move or size loop holds it, so WM_EXITSIZEMOVE was missed. Asked only when a fit is wanted, so it never ends a live mouse or keyboard drag.</summary>
    private bool DragEndedUnseen() => _moving && !s_held(_window);

    /// <summary>Whether the window's thread is in a move or size loop for this window. True when that cannot be told, so the drag waits for its own end.</summary>
    internal static bool HeldByWindows(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) { return false; }   // no window for Windows to hold
        uint thread = NativeMethods.GetWindowThreadProcessId(handle, out _);
        GuiThreadInfo info = new() { Size = Marshal.SizeOf<GuiThreadInfo>() };
        if (thread == 0 || !NativeMethods.GetGUIThreadInfo(thread, ref info)) { return true; }
        return (info.Flags & InMoveSize) != 0 && (info.MoveSize == handle || info.MoveSize == IntPtr.Zero);
    }

    [ThreadStatic]
    private static Func<Window, bool>? s_heldOverride;

    private static Func<Window, bool> s_held => s_heldOverride ?? HeldByWindows;

    /// <summary>For the tests: whether Windows holds a window in a move loop is answered by <paramref name="held"/> on this thread until the returned object is disposed.</summary>
    /// <param name="held">The answer.</param>
    internal static IDisposable UseHeld(Func<Window, bool> held)
    {
        Func<Window, bool>? before = s_heldOverride;
        s_heldOverride = held;
        return new Undo(() => s_heldOverride = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    private const uint InMoveSize = 0x2;   // GUI_INMOVESIZE

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size;
        public uint Flags;
        public IntPtr Active;
        public IntPtr Focus;
        public IntPtr Capture;
        public IntPtr MenuOwner;
        public IntPtr MoveSize;
        public IntPtr Caret;
        public int CaretLeft;
        public int CaretTop;
        public int CaretRight;
        public int CaretBottom;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    }

    /// <summary>The rule for <paramref name="area"/>; the Size only when <paramref name="size"/> (the text size or the area changed), so a size the person chose is not taken back.</summary>
    private void Fit(Rect area, bool size)
    {
        _last = area;
        _pending = false;
        _busy = true;
        try
        {
            if (size) { Note(); }   // under the old limit: a size that it cut is not the person's
            if (_limits) { Limit(area, raiseOnly: true); }   // a bigger screen first: the size asked for below must not be cut by the old, smaller limit (the window would take the cut size as its own)
            if (size)
            {
                _size?.Invoke(area, _suggested);
                _suggested = null;   // the Size has worked from it: any size after this one is someone's choice again
            }
            if (_limits) { Limit(area, raiseOnly: false); }
            if (_limits) { Place(area); }
        }
        finally { _busy = false; }
    }

    private void Place(Rect area)
    {
        if (!_window.IsVisible) { return; }
        bool there = _put == (_window.Left, _window.Top);
        ScrollAccess.KeepInView(_window, _window.WindowState == WindowState.Normal ? ScrollAccess.RoomIn(_window, area) : area);
        if (there) { _put = (_window.Left, _window.Top); }
    }

    /// <summary>
    /// After a state change, runs any pending Size, then Limit and Place, since content may have grown while away (a Learn more opened by a poll, a message).
    /// It does not end a drag: dragging out of maximised changes state mid-move, and a fit would resize under the person's hand.
    /// A window leaving maximised is fitted after Windows' message; until then WPF still reports the whole screen's size and Place would push it to the corner.
    /// </summary>
    private void OnStateChanged()
    {
        bool left = _normal && _window.WindowState != WindowState.Normal;
        _normal = _window.WindowState == WindowState.Normal;
        if (left && _window.RestoreBounds is { IsEmpty: false } before) { _note?.Invoke(before.Size, _suggested); }   // the last look at a size they chose: from now on the window has the screen's
        if (_window.WindowState == WindowState.Minimized) { return; }
        bool back = _maximised && _window.WindowState == WindowState.Normal;
        _maximised = _window.WindowState == WindowState.Maximized;
        if (!back) { Fitted(); }
        else if (!_window.Dispatcher.HasShutdownStarted) { _ = _window.Dispatcher.InvokeAsync(Fitted); }

        void Fitted()
        {
            Refit(force: _pending);
            Settle();
        }
    }

    /// <summary>The Limit and the Place, for a window whose size changed on its own (content that grew): the Size is the text's business, not the content's.</summary>
    private void Settle()
    {
        if (_busy || !_limits) { return; }
        if (DragEndedUnseen())
        {
            LetGo();
            return;
        }
        if (Away()) { return; }
        Rect area = ScrollAccess.WorkAreaOf(_window);
        _busy = true;
        try
        {
            Limit(area, raiseOnly: false);
            Place(area);
        }
        finally { _busy = false; }
    }

    private void Limit(Rect area, bool raiseOnly)
    {
        // a maximum that anyone else has set since (the window's own code) is the window's own from then on, as the sizes the text size works from are
        if (_window.MaxHeight != _setMaxHeight) { _ownMaxHeight = _window.MaxHeight; }
        if (_window.MaxWidth != _setMaxWidth) { _ownMaxWidth = _window.MaxWidth; }
        // Windows itself fits a maximised window to its screen, with its frame beyond the edges: held to the area, its content would stop a frame's width short of the right and the bottom
        bool whole = _window.WindowState == WindowState.Maximized;
        double height = whole ? _ownMaxHeight : Math.Max(_window.MinHeight, Math.Min(_ownMaxHeight, area.Height));
        double width = whole ? _ownMaxWidth : Math.Max(_window.MinWidth, Math.Min(_ownMaxWidth, area.Width));
        if (_window.MaxHeight != height && (!raiseOnly || height > _window.MaxHeight)) { _window.MaxHeight = height; }
        if (_window.MaxWidth != width && (!raiseOnly || width > _window.MaxWidth)) { _window.MaxWidth = width; }
        (_setMaxHeight, _setMaxWidth) = (_window.MaxHeight, _window.MaxWidth);
    }

    /// <summary>
    /// The DPI changed: the window is fitted now, and once more when Windows' own message is done, because WPF sets the rectangle Windows suggested in that message and the size
    /// from the rule must be the last. First, a size the person chose (a resize they let go of, which the Size has not seen yet) is taken as theirs while the window still has it.
    /// The rectangle is Windows' guess, not the person's choice: the size it gave the window is noted when the message is done, and the Size after it works from the design
    /// for as long as the window keeps that size, so a resize of their own after it (still in the same drag) is theirs again.
    /// </summary>
    private void OnDpiChanged()
    {
        if (!_busy) { Note(); }
        Refit(force: true);
        if (_window.Dispatcher.HasShutdownStarted) { return; }
        _fitsToCome++;
        _ = _window.Dispatcher.InvokeAsync(() =>
        {
            _fitsToCome--;
            _suggested = new Size(_window.Width, _window.Height);   // what WPF set from Windows' rectangle, now that the message is done
            Refit(force: true);
            if (_fitsToCome > 0 || _whenFitted is not { } then) { return; }
            _whenFitted = null;
            if (!_moving && _put == (_window.Left, _window.Top)) { then(); }
        });
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (_listening) { return; }
        _listening = true;
        // the window has a handle, so it will be closed: what is held beyond the window is let go of then
        SystemParameters.StaticPropertyChanged += _parametersChanged;
        SystemEvents.DisplaySettingsChanged += _displaysChanged;
        _source = HwndSource.FromHwnd(new WindowInteropHelper(_window).Handle);   // by the handle: a window that was given one early (EnsureHandle) is not in it until it is shown
        _source?.AddHook(Hook);
        Refit(force: false);   // the screen the window is really on, which may not be the main one
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _window.Closed -= OnClosed;
        _window.SourceInitialized -= OnSourceInitialized;
        SystemParameters.StaticPropertyChanged -= _parametersChanged;
        SystemEvents.DisplaySettingsChanged -= _displaysChanged;
        _source?.RemoveHook(Hook);
        _source = null;
        _listening = false;
        _size = null;
    }

    private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == EnterSizeMove) { _moving = true; }
        else if (message == ExitSizeMove)
        {
            LetGo();
            Dropped?.Invoke();
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// The person let go of the window after dragging or sizing it: it is held to its screen and put in view now, not while they hold it. The Size is worked out again only if
    /// something that decides it changed meanwhile (the screen it is now on has another usable area, or the text size or DPI changed), never to take back a size they chose.
    /// </summary>
    internal void LetGo()
    {
        _moving = false;
        if (_window.WindowState == WindowState.Minimized || _busy) { return; }
        Rect area = ScrollAccess.WorkAreaOf(_window);
        Fit(area, size: _pending || _last != area);
    }

    private void OnParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.WorkArea)) { Later(force: false); }   // the taskbar moved, grew or hid
    }

    // these arrive on any thread, or in the middle of Windows' own message: the window is fitted from its own thread
    private void Later(bool force)
    {
        if (_window.Dispatcher.HasShutdownStarted) { return; }
        _ = _window.Dispatcher.InvokeAsync(() => Refit(force));
    }
}
