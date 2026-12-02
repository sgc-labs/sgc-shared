// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;

namespace Midway.Core;

/// <summary>
/// Whether an app starts when the person signs in to Windows (issue #170): one value in the person's own Run key, never the
/// whole PC's, so it needs no administrator and affects nobody else. It is off until the person turns it on.
/// </summary>
/// <remarks>
/// Windows' own Startup apps switch (Task Manager, Settings) keeps its answer apart from the Run value, in a binary value of the
/// same name under StartupApproved\Run whose first byte is odd when the person switched the app off there. An app that ignored
/// it would show a tick and never start, so <see cref="IsOn"/> counts that as off and turning it on clears the switch.
/// </remarks>
public sealed class StartWithWindows
{
    /// <summary>The key Windows reads at sign-in.</summary>
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>The key where Windows' Startup apps switch keeps what the person chose there.</summary>
    public const string ApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>The argument that starts the app hidden in the tray instead of showing its window.</summary>
    public const string TrayArgument = "--tray";

    private readonly string _valueName;
    private readonly string _keyPath;
    private readonly string _approvedPath;

    /// <summary>Makes the switch for the app called <paramref name="valueName"/>; the key paths are Windows' own except in tests.</summary>
    public StartWithWindows(string valueName, string keyPath = RunKeyPath, string approvedKeyPath = ApprovedKeyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(approvedKeyPath);
        (_valueName, _keyPath, _approvedPath) = (valueName, keyPath, approvedKeyPath);
    }

    /// <summary>The command Windows runs at sign-in for the program at <paramref name="exePath"/>: quoted, then the tray argument.</summary>
    public static string CommandFor(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        return "\"" + exePath + "\" " + TrayArgument;
    }

    /// <summary>True when a value is there (whatever program it names) and Windows' Startup apps switch has not turned it off.</summary>
    public bool IsOn()
    {
        using (RegistryKey? run = Registry.CurrentUser.OpenSubKey(_keyPath))
        {
            if (run?.GetValue(_valueName) is null) { return false; }
        }
        using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(_approvedPath);
        return !(approved?.GetValue(_valueName) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1);
    }

    /// <summary>Turns it on for the program at <paramref name="exePath"/> (also pointing a value that is already there at it, and clearing Windows' off switch for it), or off.</summary>
    public void Set(bool on, string exePath)
    {
        if (on)
        {
            string command = CommandFor(exePath);   // before anything is touched: a bad path changes nothing
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true))
            {
                key.SetValue(_valueName, command, RegistryValueKind.String);
            }
            using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(_approvedPath, writable: true);
            approved?.DeleteValue(_valueName, throwOnMissingValue: false);
            return;
        }
        using RegistryKey? existing = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true);
        existing?.DeleteValue(_valueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// If it is on, points it at the program now running, so an update or a move does not leave it starting nothing.
    /// Only a program called <paramref name="programName"/> counts: a copy run through another host (such as dotnet.exe) is left alone.
    /// </summary>
    public void Refresh(string exePath, string programName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(programName);
        if (!string.Equals(Path.GetFileName(exePath), programName, StringComparison.OrdinalIgnoreCase)) { return; }
        if (IsOn()) { Set(on: true, exePath); }
    }
}
