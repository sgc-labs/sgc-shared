// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Sgc.Shell;

/// <summary>
/// The one place that decides how a window sits on the screen it is on (issues #254, #266 and #269). There is one of these to a window; the text size's
/// growth (<see cref="TextScale.GrowsProperty"/>) and <see cref="ScrollAccess.FitToScreen"/> both go through it, so the two can never disagree.
/// </summary>
/// <remarks>
/// <para>
/// THE RULE. The usable area is the area of the screen the window is on (its own monitor, found from its handle; the main screen's only until it has one).
/// Every time that area may have changed, in this order:
/// </para>
/// <list type="number">
/// <item><description><b>Size.</b> A window that grows with the text size works out its Width, Height and MinHeight from the size it was designed at, held to 92% of the area.
/// This is the only place a window's own size is set, and it never moves the window.</description></item>
/// <item><description><b>Limit.</b> MaxHeight and MaxWidth are the area's height and width, both ways (a bigger screen raises them again), never below the window's own minimums, and
/// never above a maximum the window was designed with. The window is never taller or wider than the screen it is on, whatever size was asked for.</description></item>
/// <item><description><b>Place.</b> A window that is visible and partly outside the area is moved up or left, just far enough that all of it is in. One that is not on the area at
/// its top left (deliberately out of sight) is left alone.</description></item>
/// </list>
/// <para>
/// Where Size and Limit disagree, Limit wins (the window is the smaller of the two); Place never changes a size. The area may have changed when the window has a handle,
/// when it moves to another screen, when its DPI changes (and again when Windows' own DPI message is done), when the display settings or the taskbar change, when the text
/// size changes, when it grows after it opens, when the person lets go of a drag, when it is shown again after being minimised, and when it is loaded.
/// </para>
/// <para>
/// While the person drags or sizes the window, and while it is minimised, nothing is resized or moved (a window changing size under the hand that holds it is the worst
/// of both); what changed meanwhile is applied when they let go or it is shown again. The Size runs only when the text size or the area changed: letting go after a
/// resize of their own runs the Limit and the Place only, so a size they chose (up to the whole screen) is never taken back to the 92% held for the text size.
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
    private Action<Rect>? _size;
    private bool _limits;
    private Rect? _last;
    private bool _busy;
    private bool _moving;
    private bool _pending;   // a change that needs the Size arrived while the window could not be fitted (the person holds it, or it is minimised): it is applied when it can be
    private bool _listening;
    private HwndSource? _source;

    private ScreenFollower(Window window)
    {
        _window = window;
        (_ownMaxHeight, _ownMaxWidth) = (window.MaxHeight, window.MaxWidth);   // what the window was designed with; a maximum set later by its own code replaces this
        _parametersChanged = OnParameterChanged;
        _displaysChanged = (_, _) => Later(force: true);
        window.SourceInitialized += OnSourceInitialized;
        window.Loaded += (_, _) => Settle();
        window.LocationChanged += (_, _) => Refit(force: false);   // another screen: another area (a move within one screen changes nothing)
        window.DpiChanged += (_, _) => { Refit(force: true); Later(force: true); };   // and once more when Windows' own message is done: WPF sets its suggested rectangle in that message, and the size we set must be the last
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

    /// <summary>Holds the window to its screen: the Limit and the Place of the rule.</summary>
    internal void Limit()
    {
        _limits = true;
        Refit(force: true);
    }

    /// <summary>Holds the window to its screen, with <paramref name="size"/> the Size of the rule (called with the usable area, now and each time it may have changed).</summary>
    /// <param name="size">Sets the window's size from the area.</param>
    internal void Grow(Action<Rect> size)
    {
        _size = size;
        _limits = true;
        Refit(force: true);
    }

    /// <summary>Applies the rule if the screen the window is on is not the one it was last applied for (or <paramref name="force"/>).</summary>
    /// <param name="force">True to apply it whatever the area was.</param>
    internal void Refit(bool force)
    {
        if (_busy) { return; }   // our own change of size or place raises the events that lead here
        if (Away())
        {
            _pending |= force;   // a move to another screen is found again, by its area, when the person lets go
            return;
        }
        Rect area = ScrollAccess.WorkAreaOf(_window);
        if (!force && _last == area) { return; }
        Fit(area, size: true);
    }

    /// <summary>
    /// Whether the window cannot be fitted now: the person is dragging or sizing it (nothing is resized or moved under their hand), or it is minimised (it sits at
    /// a place that is on no screen, and the screen it is "on" is Windows' guess).
    /// </summary>
    private bool Away() => _moving || _window.WindowState == WindowState.Minimized;

    /// <summary>The rule for <paramref name="area"/>; the Size only when <paramref name="size"/> (the text size or the area changed), so a size the person chose is not taken back.</summary>
    private void Fit(Rect area, bool size)
    {
        _last = area;
        _pending = false;
        _busy = true;
        try
        {
            if (_limits) { Limit(area, raiseOnly: true); }   // a bigger screen first: the size asked for below must not be cut by the old, smaller limit (the window would take the cut size as its own)
            if (size) { _size?.Invoke(area); }
            if (_limits) { Limit(area, raiseOnly: false); }
            if (_limits && _window.IsVisible) { ScrollAccess.KeepInView(_window, area); }
        }
        finally { _busy = false; }
    }

    /// <summary>
    /// The window is shown again after being minimised (or changed state otherwise): a Size that was pending is done, and the Limit and the Place are done for what the window holds now,
    /// because its content may have grown while it was away (a Learn more opened by a poll, a message) and nothing else would fit it then. (A drag is not ended here: dragging a maximised
    /// window out of its maximum changes its state inside the move, and a fit then would resize the window under the person's hand.)
    /// </summary>
    private void OnStateChanged()
    {
        if (_window.WindowState == WindowState.Minimized) { return; }
        Refit(force: _pending);
        Settle();
    }

    /// <summary>The Limit and the Place, for a window whose size changed on its own (content that grew): the Size is the text's business, not the content's.</summary>
    private void Settle()
    {
        if (_busy || !_limits || Away()) { return; }
        Rect area = ScrollAccess.WorkAreaOf(_window);
        _busy = true;
        try
        {
            Limit(area, raiseOnly: false);
            if (_window.IsVisible) { ScrollAccess.KeepInView(_window, area); }
        }
        finally { _busy = false; }
    }

    private void Limit(Rect area, bool raiseOnly)
    {
        // a maximum that anyone else has set since (the window's own code) is the window's own from then on, as the sizes the text size works from are
        if (_window.MaxHeight != _setMaxHeight) { _ownMaxHeight = _window.MaxHeight; }
        if (_window.MaxWidth != _setMaxWidth) { _ownMaxWidth = _window.MaxWidth; }
        double height = Math.Max(_window.MinHeight, Math.Min(_ownMaxHeight, area.Height));
        double width = Math.Max(_window.MinWidth, Math.Min(_ownMaxWidth, area.Width));
        if (_window.MaxHeight != height && (!raiseOnly || height > _window.MaxHeight)) { _window.MaxHeight = height; }
        if (_window.MaxWidth != width && (!raiseOnly || width > _window.MaxWidth)) { _window.MaxWidth = width; }
        (_setMaxHeight, _setMaxWidth) = (_window.MaxHeight, _window.MaxWidth);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (_listening) { return; }
        _listening = true;
        // the window has a handle, so it will be closed: what is held beyond the window is let go of then
        SystemParameters.StaticPropertyChanged += _parametersChanged;
        SystemEvents.DisplaySettingsChanged += _displaysChanged;
        _source = PresentationSource.FromVisual(_window) as HwndSource;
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
        else if (message == ExitSizeMove) { LetGo(); }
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

    /// <summary>For the tests: the person is dragging the window (nothing is resized or moved under their hand) or not.</summary>
    /// <param name="moving">True while dragging.</param>
    internal void Drag(bool moving) => _moving = moving;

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
