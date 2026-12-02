// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;

namespace Midway.Core;

/// <summary>
/// Whether an app starts when the person signs in to Windows (issue #170): one value in the person's own Run key, never the
/// whole PC's, so it needs no administrator and affects nobody else. It is off until the person turns it on.
/// </summary>
public sealed class StartWithWindows
{
    /// <summary>The key Windows reads at sign-in.</summary>
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>The argument that starts the app hidden in the tray instead of showing its window.</summary>
    public const string TrayArgument = "--tray";

    private readonly string _valueName;
    private readonly string _keyPath;

    /// <summary>Makes the switch for the app called <paramref name="valueName"/>; <paramref name="keyPath"/> is the Run key (another key only in tests).</summary>
    public StartWithWindows(string valueName, string keyPath = RunKeyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPath);
        (_valueName, _keyPath) = (valueName, keyPath);
    }

    /// <summary>The command Windows runs at sign-in for the program at <paramref name="exePath"/>: quoted, then the tray argument.</summary>
    public static string CommandFor(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        return "\"" + exePath + "\" " + TrayArgument;
    }

    /// <summary>True when the person has it on (a value is there, whatever program it names).</summary>
    public bool IsOn()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_keyPath);
        return key?.GetValue(_valueName) is not null;
    }

    /// <summary>Turns it on for the program at <paramref name="exePath"/> (also pointing a value that is already there at it), or off.</summary>
    public void Set(bool on, string exePath)
    {
        if (on)
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true);
            key.SetValue(_valueName, CommandFor(exePath), RegistryValueKind.String);
            return;
        }
        using RegistryKey? existing = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true);
        existing?.DeleteValue(_valueName, throwOnMissingValue: false);
    }

    /// <summary>If it is on, points it at the program now running, so an update or a move does not leave it starting nothing.</summary>
    public void Refresh(string exePath)
    {
        if (IsOn()) { Set(on: true, exePath); }
    }
}
