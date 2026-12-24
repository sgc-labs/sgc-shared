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
using System.IO;
using Sgc.Core;

namespace Sgc.Shell;

/// <summary>An app's main window as <see cref="AppShell{TWindow}"/> uses it, so the app's start and end can be tested with no real window.</summary>
public interface IShellWindow
{
    /// <summary>Raised when the person closes the window; setting Cancel keeps it.</summary>
    event Action<CancelEventArgs>? Closing;

    /// <summary>True while the window is on screen (not hidden to the tray).</summary>
    bool IsVisible { get; }

    /// <summary>True while it is minimised.</summary>
    bool IsMinimised { get; }

    /// <summary>Shows it.</summary>
    void Show();

    /// <summary>Hides it (it stays alive, in the tray).</summary>
    void Hide();

    /// <summary>Brings it back from minimised.</summary>
    void Restore();

    /// <summary>Brings it to the front.</summary>
    void Activate();
}

/// <summary>An app's tray icon as <see cref="AppShell{TWindow}"/> uses it.</summary>
public interface IShellTray : IDisposable
{
    /// <summary>Raised when the icon has been missing for some time (<see cref="TrayIconKeeper.Missing"/>).</summary>
    event Action? Missing;

    /// <summary>Whether the icon is in the tray, so a hidden window can be brought back (<see cref="TrayIconKeeper.IsThere"/>).</summary>
    bool IsThere { get; }

    /// <summary>Says something in a notification next to the tray icon.</summary>
    void Say(string text);

    /// <summary>Draws the icons again if what they are drawn for changed (high contrast, the taskbar's theme, the scaling).</summary>
    void RefreshLook();
}

/// <summary>What <see cref="AppShell{TWindow}"/> reaches the outside through. The app passes the real ones; a test swaps each.</summary>
/// <typeparam name="TWindow">The app's main window, as the shell and the app's tray entries use it.</typeparam>
/// <param name="AcquireSingleInstance">Takes the one-copy lock, or null when another copy has it. Its first callback is to be called on the UI thread when a second copy asks this one
/// to show itself, its second when the app's setup asks it to close (<see cref="SingleInstance.TryAcquire(string, Action, Action)"/>).</param>
/// <param name="CreateWindow">Makes the main window (not shown).</param>
/// <param name="CreateTray">Makes the tray icon; its entries reach the window through the shell it is given (<see cref="AppShell{TWindow}.ShowWindow"/>, <see cref="AppShell{TWindow}.ShowWindowThen"/>, <see cref="AppShell{TWindow}.CloseApp"/>).</param>
/// <param name="WatchLook">Calls back, on the UI thread, when Windows' theme, high contrast or scaling may have changed; dispose it to stop.</param>
/// <param name="RefreshStartup">Points the start-with-Windows choice, if it is on, at this program.</param>
/// <param name="Shutdown">Ends the app.</param>
/// <param name="ClosedToTrayNote">What the person is told, in the app's own words, the first time the window is closed to the tray.</param>
public sealed record ShellParts<TWindow>(
    Func<Action, Action, IDisposable?> AcquireSingleInstance,
    Func<TWindow> CreateWindow,
    Func<AppShell<TWindow>, IShellTray> CreateTray,
    Func<Action, IDisposable> WatchLook,
    Action RefreshStartup,
    Action Shutdown,
    string ClosedToTrayNote)
    where TWindow : class, IShellWindow;

/// <summary>What <see cref="AppShell{TWindow}"/> decides that needs no shell: how the program was started, and whether a window counts as open.</summary>
public static class AppShell
{
    /// <summary>True when the program was started with the argument Windows' sign-in uses: only the tray icon, no window.</summary>
    /// <param name="args">The program's arguments.</param>
    public static bool StartsInTray(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains(StartWithWindows.TrayArgument, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether <paramref name="window"/> is on screen and not minimised (<see cref="AppShell{TWindow}.WindowOpen"/>).</summary>
    /// <param name="window">The window.</param>
    public static bool IsOpen(IShellWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return window.IsVisible && !window.IsMinimised;
    }
}

/// <summary>
/// Startup and shutdown for a family tray app, separate from its WPF application. Only one copy runs; a second shows the first one's window.
/// The window shows unless started at sign-in with <see cref="StartWithWindows.TrayArgument"/>. Closing it hides it to the tray (the person is told once).
/// Close in the tray menu, or Windows logging off, ends the app and never holds it up.
/// </summary>
public sealed class AppShell<TWindow> : IDisposable
    where TWindow : class, IShellWindow
{
    private readonly ShellParts<TWindow> _parts;
    private IDisposable? _single;
    private TWindow? _window;
    private IShellTray? _tray;
    private IDisposable? _watch;
    private bool _exiting;
    private bool _toldAboutTray;

    /// <summary>Makes the shell; nothing starts until <see cref="Start"/>.</summary>
    /// <param name="parts">What it reaches the outside through.</param>
    public AppShell(ShellParts<TWindow> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentException.ThrowIfNullOrWhiteSpace(parts.ClosedToTrayNote);
        _parts = parts;
    }

    /// <summary>True once the app is ending (closed from the tray, or Windows is logging off): closing the window then really closes it.</summary>
    public bool IsExiting => _exiting;

    /// <summary>Starts this copy. Returns false, having made nothing, when another copy is running (it is asked to show its window).</summary>
    /// <param name="args">The program's arguments.</param>
    public bool Start(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        _single = _parts.AcquireSingleInstance(ShowWindow, CloseForSetup);
        if (_single is null) { return false; }
        _window = _parts.CreateWindow();
        _window.Closing += OnClosing;
        try { _parts.RefreshStartup(); }   // if they chose it, keep it pointing at this program
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { /* not now: the choice still works as it was */ }
        try { _tray = _parts.CreateTray(this); }
        catch
        {
            _window.Show();   // with no tray, the window is the only way in
            throw;
        }
        _tray.Missing += OnTrayMissing;
        _watch = _parts.WatchLook(() => _tray?.RefreshLook());
        if (!AppShell.StartsInTray(args)) { _window.Show(); }   // started at sign-in: only the tray icon
        return true;
    }

    /// <summary>
    /// True when the window asks for the state itself, so the tray need not. A hidden or minimised window does not count (a minimised
    /// window stops its timer), so the tray keeps asking and its badge and tooltip stay true. False before the window is made.
    /// </summary>
    public bool WindowOpen => _window is { } window && AppShell.IsOpen(window);

    /// <summary>Windows is logging off or shutting down: never hold it up, so closing the window closes it.</summary>
    public void OnSessionEnding() => _exiting = true;

    /// <summary>Shows the window, restored and in front.</summary>
    public void ShowWindow()
    {
        if (_window is null) { return; }
        _window.Show();
        if (_window.IsMinimised) { _window.Restore(); }
        _window.Activate();
    }

    /// <summary>Shows the window, restored and in front, then runs <paramref name="then"/> on it, so a tray entry opens things over the window rather than over nothing.</summary>
    public void ShowWindowThen(Action<TWindow> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        ShowWindow();
        if (_window is { } window) { then(window); }
    }

    /// <summary>Says something in a notification next to the tray icon, if there is one yet.</summary>
    /// <param name="text">What to say.</param>
    public void Say(string text) => _tray?.Say(text);

    /// <summary>Ends the app (Close in the tray menu): closing the window then really closes it.</summary>
    public void CloseApp()
    {
        _exiting = true;
        _parts.Shutdown();
    }

    /// <summary>
    /// The app's setup asked it to close, to remove it or put another version in its place: ends it as <see cref="CloseApp"/> does, but the windows'
    /// places are not saved as they close (<see cref="Placement.StopSaving"/>), so no file is written after a removal has taken it away.
    /// </summary>
    private void CloseForSetup()
    {
        Placement.StopSaving();
        CloseApp();
    }

    /// <summary>
    /// Hands over to another copy of the app and ends this one. Releases the one-copy lock first, or the other copy would find it held,
    /// ask this copy to show itself and end. If the other copy fails to start, retakes the lock and carries on. If a third copy took the
    /// lock meanwhile, it was asked to show itself and this copy ends too, so no copy runs without the lock.
    /// </summary>
    /// <param name="startOther">Starts the other copy; returns true if it started.</param>
    /// <returns>True when this copy is ending: the other copy started, or another copy now holds the lock and shows the window.</returns>
    public bool HandOver(Func<bool> startOther)
    {
        ArgumentNullException.ThrowIfNull(startOther);
        _single?.Dispose();
        _single = null;
        if (!startOther())
        {
            _single = _parts.AcquireSingleInstance(ShowWindow, CloseForSetup);
            if (_single is not null) { return false; }
        }
        CloseApp();
        return true;
    }

    /// <summary>Removes the tray icon, stops watching Windows' settings and lets go of the one-copy lock.</summary>
    public void Dispose()
    {
        _watch?.Dispose();
        if (_tray is not null) { _tray.Missing -= OnTrayMissing; }
        _tray?.Dispose();
        _single?.Dispose();
        if (_window is not null) { _window.Closing -= OnClosing; }
        (_watch, _tray, _single, _window) = (null, null, null, null);
    }

    private void OnTrayMissing()
    {
        if (!_exiting && _window is { IsVisible: false } window) { window.Show(); }
    }

    private void OnClosing(CancelEventArgs closing)
    {
        if (_exiting || _window is null) { return; }
        if (_tray is not { IsThere: true })
        {
            CloseApp();   // hidden with no icon, it could not be brought back
            return;
        }
        closing.Cancel = true;
        _window.Hide();
        if (_toldAboutTray) { return; }
        _toldAboutTray = true;
        try { _tray.Say(_parts.ClosedToTrayNote); }
        catch (InvalidOperationException) { /* thrown out of here, it would close the window for good */ }
    }
}
