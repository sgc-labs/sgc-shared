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
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Sgc.Shell;

/// <summary>
/// Tells the app when Windows' theme, high contrast or scaling may have changed while it runs, so the tray icons are drawn again.
/// It calls back at once and once more a second later: the system's colours settle a moment after the message that says they
/// changed.
/// </summary>
public sealed class LookWatcher : IDisposable
{
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(1);

    private readonly Dispatcher _dispatcher;
    private readonly Action _changed;
    private readonly DispatcherTimer _again;
    private readonly UserPreferenceChangedEventHandler _preference;
    private readonly EventHandler _display;
    private readonly System.ComponentModel.PropertyChangedEventHandler _parameter;
    private bool _disposed;

    /// <summary>Starts listening; <paramref name="changed"/> is called on <paramref name="dispatcher"/>'s thread.</summary>
    /// <param name="dispatcher">The thread the call-back is made on.</param>
    /// <param name="changed">What to do when the look may have changed.</param>
    public LookWatcher(Dispatcher dispatcher, Action changed)
    {
        (_dispatcher, _changed) = (dispatcher, changed);
        _again = new DispatcherTimer(Settling, DispatcherPriority.Normal, (_, _) => Settled(), dispatcher) { IsEnabled = false };
        _preference = (_, _) => Raise();
        _display = (_, _) => Raise();
        _parameter = (_, e) => { if (e.PropertyName == nameof(SystemParameters.HighContrast)) { Raise(); } };
        SystemEvents.UserPreferenceChanged += _preference;
        SystemEvents.DisplaySettingsChanged += _display;
        SystemParameters.StaticPropertyChanged += _parameter;
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        SystemEvents.UserPreferenceChanged -= _preference;
        SystemEvents.DisplaySettingsChanged -= _display;
        SystemParameters.StaticPropertyChanged -= _parameter;
        _again.Stop();
    }

    private void Raise()
    {
        if (_disposed) { return; }
        _ = _dispatcher.InvokeAsync(() =>
        {
            if (_disposed) { return; }
            _changed();
            _again.Stop();
            _again.Start();
        });
    }

    private void Settled()
    {
        _again.Stop();
        if (!_disposed) { _changed(); }
    }
}
