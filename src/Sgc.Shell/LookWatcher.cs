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
/// Reports possible changes of Windows' theme, high contrast or scaling, at once and again a second later: system colours settle only after
/// the message.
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

    /// <summary><paramref name="changed"/> is called on <paramref name="dispatcher"/>'s thread.</summary>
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
