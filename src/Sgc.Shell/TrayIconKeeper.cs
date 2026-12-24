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
using System.Windows.Threading;

namespace Sgc.Shell;

/// <summary>
/// Puts an app's icon in the tray and keeps trying while Windows does not take it: there is no taskbar yet, or it is too busy to answer.
/// Puts it back when the taskbar it was in is gone. Use it on the UI thread.
/// </summary>
public sealed class TrayIconKeeper : IDisposable
{
    /// <summary>How long after a failed try the next one is made, during the first <see cref="Patience"/>.</summary>
    internal static readonly TimeSpan Soon = TimeSpan.FromSeconds(5);

    /// <summary>The same after that, and how often it looks whether the taskbar is still the one the icon was added to.</summary>
    internal static readonly TimeSpan Later = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long the icon may be missing before <see cref="Missing"/>: enough for a slow sign-in, and short enough for a person who waits
    /// for the app.
    /// </summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);

    private readonly Action _add;
    private readonly Func<bool> _there;
    private readonly Action<Exception> _failed;
    private ITimer? _next;
    private nint _bar;   // the taskbar the icon was added to, 0 for none
    private long? _missingSince;
    private bool _told;
    private bool _saidMissing;
    private bool _disposed;

    /// <summary>Makes the keeper; nothing is tried until <see cref="Put"/>.</summary>
    /// <param name="add">Adds the icon, again if it was in a taskbar that is gone. It may throw.</param>
    /// <param name="there">Whether the tray library has it as added.</param>
    /// <param name="failed">Told why a try failed, once until the icon is there.</param>
    public TrayIconKeeper(Action add, Func<bool> there, Action<Exception> failed)
    {
        (_add, _there, _failed) = (add, there, failed);
        Dispatcher ui = Dispatcher.CurrentDispatcher;
        OnUi = act => _ = ui.BeginInvoke(act);
    }

    /// <summary>The clock; a test's own in a test.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>Runs something on the UI thread.</summary>
    internal Action<Action> OnUi { get; set; }

    /// <summary>The taskbar now, 0 for none.</summary>
    internal Func<nint> Taskbar { get; set; } = () => NativeMethods.FindWindowW("Shell_TrayWnd", null);

    /// <summary>Whether a taskbar answers. Adding an icon to one that hangs would hold up the window.</summary>
    // WM_NULL, SMTO_ABORTIFHUNG, 1 s
    internal Func<nint, bool> Answers { get; set; } = bar => NativeMethods.SendMessageTimeoutW(bar, 0, 0, 0, 2, 1000, out _) != 0;

    /// <summary>Raised once when the icon has been missing for <see cref="Patience"/>. The tries go on.</summary>
    public event Action? Missing;

    /// <summary>Whether the icon is in the tray.</summary>
    public bool IsThere => !_disposed && _bar != 0 && _there() && Taskbar() == _bar;

    /// <summary>
    /// Adds the icon now, or keeps trying. Call it to start, and again when Windows says the taskbar was made (<c>TaskbarCreated</c>).
    /// Never throws what the add throws.
    /// </summary>
    public void Put()
    {
        if (_disposed) { return; }
        _next?.Dispose();
        _next = null;
        if (IsThere)
        {
            Again(Later);
            return;
        }
        nint bar = Taskbar();
        _bar = 0;
        try
        {
            if (bar == 0) { throw new InvalidOperationException("There is no taskbar."); }
            if (!Answers(bar)) { throw new TimeoutException("The taskbar does not answer."); }
            _add();
            _bar = bar;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!_told)
            {
                _told = true;
                _failed(e);
            }
        }
        if (IsThere)
        {
            (_missingSince, _told, _saidMissing) = (null, false, false);
            Again(Later);
            return;
        }
        long since = _missingSince ??= Clock.GetTimestamp();
        bool longGone = Clock.GetElapsedTime(since) >= Patience;
        Again(longGone ? Later : Soon);
        if (longGone && !_saidMissing)
        {
            _saidMissing = true;
            Missing?.Invoke();
        }
    }

    /// <summary>Stops trying. The icon stays the app's to take away.</summary>
    public void Dispose()
    {
        _disposed = true;
        _next?.Dispose();
        _next = null;
    }

    private void Again(TimeSpan after) => _next = Clock.CreateTimer(_ => OnUi(Put), null, after, Timeout.InfiniteTimeSpan);

    private static class NativeMethods
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint FindWindowW(string type, string? title);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint SendMessageTimeoutW(nint window, uint message, nint w, nint l, uint how,
            uint milliseconds, out nint result);
    }
}
