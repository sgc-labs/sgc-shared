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
using Microsoft.Win32;

namespace Sgc.Core;

/// <summary>
/// Whether an app starts when the person signs in to Windows (issue sgc-labs/PuddleJumper#35): one value in the person's own Run key, never the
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

    /// <summary>Turns it on for the program at <paramref name="exePath"/> (also pointing a value that is already there at it, and clearing Windows' off switch for it), or off, with nothing left of it: Windows' switch goes too, so an off from before does not outlive the app.</summary>
    public void Set(bool on, string exePath)
    {
        if (on)
        {
            string command = CommandFor(exePath);   // before anything is touched: a bad path changes nothing
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true))
            {
                key.SetValue(_valueName, command, RegistryValueKind.String);
            }
        }
        else
        {
            using RegistryKey? existing = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true);
            existing?.DeleteValue(_valueName, throwOnMissingValue: false);
        }
        using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(_approvedPath, writable: true);
        approved?.DeleteValue(_valueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// Takes the value called <paramref name="valueName"/> away from every account whose registry is loaded under <paramref name="users"/> (HKEY_USERS: the
    /// accounts signed in at that moment, the one removing the app among them), but only where it starts exactly the program at <paramref name="exePath"/>
    /// (the quoted path at its start, compared after both are made full paths, with no regard to capitals), and with it Windows' Startup apps switch of the
    /// same name when it is what Windows writes there (binary, 12 bytes; anything else of that name stays). For the removal of an app that runs as the system, which has no account of its own to clear (issue sgc-labs/Chappaai#310). A value naming any other
    /// program, a value of another kind and every other value are left alone; an account whose keys cannot be opened is passed over. Never throws.
    /// </summary>
    /// <returns>How many accounts had it taken away.</returns>
    public static int RemoveFromLoadedAccounts(string valueName, string exePath, RegistryKey users, string keyPath = RunKeyPath, string approvedKeyPath = ApprovedKeyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);
        ArgumentNullException.ThrowIfNull(users);
        if (string.IsNullOrWhiteSpace(exePath) || !Path.IsPathFullyQualified(exePath)) { return 0; }
        string target;
        try { target = Path.GetFullPath(exePath); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return 0; }
        string[] accounts;
        try { accounts = users.GetSubKeyNames(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return 0; }
        int removed = 0;
        foreach (string account in accounts)
        {
            if (account.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase)) { continue; }   // an account's file types, not its own keys
            try
            {
                using RegistryKey? run = users.OpenSubKey(account + @"\" + keyPath, writable: true);
                if (run is null || run.GetValueKind(valueName) is not (RegistryValueKind.String or RegistryValueKind.ExpandString)) { continue; }
                if (!StartsProgram(run.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string, target)) { continue; }
                run.DeleteValue(valueName, throwOnMissingValue: false);
                removed++;
                using RegistryKey? approved = users.OpenSubKey(account + @"\" + approvedKeyPath, writable: true);
                if (IsWindowsSwitch(approved, valueName)) { approved!.DeleteValue(valueName, throwOnMissingValue: false); }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                // GetValueKind throws IOException for a value that is not there; a hive being unloaded or a key the system may not write: passed over
            }
        }
        return removed;
    }

    /// <summary>The length of the value Windows' Startup apps switch writes: a flag byte, three bytes, then the time it was switched (eight bytes).</summary>
    private const int SwitchLength = 12;

    /// <summary>True when the value is what Windows' Startup apps switch writes (binary, <see cref="SwitchLength"/> bytes): anything else of that name is not touched.</summary>
    private static bool IsWindowsSwitch(RegistryKey? approved, string valueName)
    {
        if (approved is null) { return false; }
        try { return approved.GetValueKind(valueName) == RegistryValueKind.Binary && approved.GetValue(valueName) is byte[] { Length: SwitchLength }; }
        catch (IOException) { return false; }   // not there
    }

    /// <summary>True when <paramref name="command"/> starts with the quoted full path <paramref name="target"/>, as <see cref="CommandFor"/> writes it.</summary>
    private static bool StartsProgram(string? command, string target)
    {
        if (command is null || command.Length < 2 || command[0] != '"') { return false; }
        int end = command.IndexOf('"', 1);
        if (end < 0 || (end + 1 < command.Length && command[end + 1] != ' ')) { return false; }
        string program = command[1..end];
        if (!Path.IsPathFullyQualified(program)) { return false; }
        try { return string.Equals(Path.GetFullPath(program), target, StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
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
