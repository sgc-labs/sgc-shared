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

/// <summary>An app's main window as <see cref="AppShell{TWindow}"/> uses it, so a test needs no real one.</summary>
public interface IShellWindow
{
    /// <summary>Raised when the person closes the window; setting Cancel keeps it.</summary>
    event Action<CancelEventArgs>? Closing;

    /// <summary>True while the window is on screen (not hidden to the tray).</summary>
    bool IsVisible { get; }

    bool IsMinimised { get; }

    void Show();

    /// <summary>Hides it (it stays alive, in the tray).</summary>
    void Hide();

    /// <summary>Brings it back from minimised.</summary>
    void Restore();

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

/// <summary>What <see cref="AppShell{TWindow}"/> reaches the outside through, so that a test can swap each.</summary>
/// <param name="AcquireSingleInstance">Returns null when another copy has the lock. Must call back on the UI thread: the first when a
/// second copy asks this one to show itself, the second when the app's setup asks it to close.</param>
/// <param name="WatchLook">Must call back on the UI thread, when Windows' theme, high contrast or scaling may have changed.</param>
/// <param name="RefreshStartup">Points the start-with-Windows choice, if it is on, at this program.</param>
/// <param name="ClosedToTrayNote">Shown the first time the window is closed to the tray.</param>
public sealed record ShellParts<TWindow>(
    Func<Action, Action, IDisposable?> AcquireSingleInstance,
    Func<TWindow> CreateWindow,
    Func<AppShell<TWindow>, IShellTray> CreateTray,
    Func<Action, IDisposable> WatchLook,
    Action RefreshStartup,
    Action Shutdown,
    string ClosedToTrayNote)
    where TWindow : class, IShellWindow;

/// <summary>How the program was started, and whether a window counts as open.</summary>
public static class AppShell
{
    /// <summary>Whether Windows' sign-in started the program: then only the tray icon shows.</summary>
    public static bool StartsInTray(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains(StartWithWindows.TrayArgument, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether <paramref name="window"/> is on screen and not minimised.</summary>
    public static bool IsOpen(IShellWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return window.IsVisible && !window.IsMinimised;
    }
}

/// <summary>
/// The start and end of a family tray app. Only one copy runs; a second shows the first one's window. Closing the window hides it to the
/// tray; Close in the tray menu, or Windows logging off, ends the app.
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

    /// <summary>Nothing starts until <see cref="Start"/>.</summary>
    public AppShell(ShellParts<TWindow> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentException.ThrowIfNullOrWhiteSpace(parts.ClosedToTrayNote);
        _parts = parts;
    }

    /// <summary>Once true, closing the window really closes it.</summary>
    public bool IsExiting => _exiting;

    /// <summary>False, with nothing made, when another copy is running: that one is asked to show its window.</summary>
    public bool Start(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        _single = _parts.AcquireSingleInstance(ShowWindow, CloseForSetup);
        if (_single is null) { return false; }
        _window = _parts.CreateWindow();
        _window.Closing += OnClosing;
        try { _parts.RefreshStartup(); }   // if they chose it, keep it pointing at this program
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException
            or IOException) { /* not now: the choice still works as it was */ }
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

    /// <summary>True when the window asks for the state itself. A minimised one has stopped its timer, so the tray keeps asking.</summary>
    public bool WindowOpen => _window is { } window && AppShell.IsOpen(window);

    /// <summary>
    /// The session ends (<see cref="SessionEnd"/>): never hold it up, so closing the window closes it. Not at Windows' question, which may
    /// come to nothing.
    /// </summary>
    public void OnSessionEnding() => _exiting = true;

    /// <summary>Shows the window, restored and in front, or what is open over it (<see cref="SecondWindow"/>).</summary>
    public void ShowWindow()
    {
        if (_window is null) { return; }
        _window.Show();
        if (_window.IsMinimised) { _window.Restore(); }
        if (!SecondWindow.BringForward()) { _window.Activate(); }
    }

    /// <summary>Shows the window first, so that a tray entry opens things over it rather than over nothing.</summary>
    public void ShowWindowThen(Action<TWindow> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        ShowWindow();
        if (_window is { } window) { then(window); }
    }

    /// <summary>Says something in a notification next to the tray icon, if there is one yet.</summary>
    public void Say(string text) => _tray?.Say(text);

    /// <summary>Ends the app, as Close in the tray menu does.</summary>
    public void CloseApp()
    {
        _exiting = true;
        _parts.Shutdown();
    }

    /// <summary>Saves no windows' places: a file written now could land after a removal has taken it away.</summary>
    private void CloseForSetup()
    {
        Placement.StopSaving();
        CloseApp();
    }

    /// <summary>
    /// Hands over to another copy; true when this one is ending. The lock goes first, or the other copy would find it held and end. If that
    /// copy fails to start, this one takes the lock back, or ends too when a third copy has it by then.
    /// </summary>
    /// <param name="startOther">Returns true if the other copy started.</param>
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
