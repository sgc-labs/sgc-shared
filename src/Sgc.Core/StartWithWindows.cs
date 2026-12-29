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
using System.IO;
using Microsoft.Win32;

namespace Sgc.Core;

/// <summary>
/// Starts an app at Windows sign-in with one value in the current user's Run key, so it needs no administrator and affects no other
/// account.
/// </summary>
/// <remarks>The Startup apps switch in Task Manager and Settings is a binary value of the same name under StartupApproved\Run; an odd first
/// byte means switched off. <see cref="IsOn"/> treats that as off, so the app never shows a tick Windows ignores, and turning on clears
/// it.</remarks>
public sealed class StartWithWindows
{
    /// <summary>Windows reads this key at sign-in.</summary>
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Windows' Startup apps switch keeps what the person chose here.</summary>
    public const string ApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>Starts the app hidden in the tray instead of showing its window.</summary>
    public const string TrayArgument = "--tray";

    private readonly string _valueName;
    private readonly string _keyPath;
    private readonly string _approvedPath;

    /// <summary>The key paths are Windows' own except in tests.</summary>
    public StartWithWindows(string valueName, string keyPath = RunKeyPath, string approvedKeyPath = ApprovedKeyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(approvedKeyPath);
        (_valueName, _keyPath, _approvedPath) = (valueName, keyPath, approvedKeyPath);
    }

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

    /// <summary>On and off both clear Windows' own off switch, so an old one does not outlive the app.</summary>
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
    /// Removes the Run value from every account loaded under <paramref name="users"/> (HKEY_USERS: the accounts signed in now), but only
    /// where it starts the program at <paramref name="exePath"/>. For an uninstall that runs as the system, which has no account of its own
    /// to clear. Accounts whose keys cannot be opened are skipped, and no registry link is followed. Never throws.
    /// </summary>
    /// <returns>The number of accounts the value was removed from.</returns>
    public static int RemoveFromLoadedAccounts(string valueName, string exePath, RegistryKey users, string keyPath = RunKeyPath,
        string approvedKeyPath = ApprovedKeyPath)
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
            // an account's file types, not its own keys
            if (account.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase)) { continue; }
            try
            {
                if (RemoveFrom(users, account, valueName, target, keyPath, approvedKeyPath)) { removed++; }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException
                or System.Security.SecurityException or ArgumentException)
            {
                // a hive being unloaded or a key the system may not write: passed over
            }
        }
        return removed;
    }

    /// <summary>
    /// The same for the account this process runs as, for a removal that runs with the person's own rights. Never throws.
    /// </summary>
    public static void RemoveFromThisAccount(string valueName, string exePath, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            using System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent();
            RemoveFromAccount(valueName, exePath, log, Registry.Users, me.User!.Value);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log($"start at sign-in: not removed ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary>The same for one account under <paramref name="users"/>, for the tests.</summary>
    internal static void RemoveFromAccount(string valueName, string exePath, Action<string> log, RegistryKey users,
        string account, string keyPath = RunKeyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valueName);
        try
        {
            log(RemoveFrom(users, account, valueName, Path.GetFullPath(exePath), keyPath, ApprovedKeyPath)
                ? $"start at sign-in: removed {valueName}" : $"start at sign-in: no {valueName} that starts {exePath}");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log($"start at sign-in: {valueName} not wholly removed ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary>Removes Windows' switch for it too. False when the value is not there or starts another program.</summary>
    private static bool RemoveFrom(RegistryKey users, string account, string valueName, string target,
        string keyPath, string approvedKeyPath)
    {
        using RegistryKey? run = UnlinkedKeys.Open(users, account + @"\" + keyPath);
        if (run?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string command) { return false; }
        if (run.GetValueKind(valueName) is not (RegistryValueKind.String or RegistryValueKind.ExpandString)
            || !StartsProgram(command, target))
        {
            return false;
        }
        run.DeleteValue(valueName, throwOnMissingValue: false);
        using RegistryKey? approved = UnlinkedKeys.Open(users, account + @"\" + approvedKeyPath);
        if (IsWindowsSwitch(approved, valueName)) { approved!.DeleteValue(valueName, throwOnMissingValue: false); }
        return true;
    }

    /// <summary>What Windows' Startup apps switch writes: a flag byte, three bytes, then the time it was switched (eight bytes).</summary>
    private const int SwitchLength = 12;

    /// <summary>Anything else of that name is not touched.</summary>
    private static bool IsWindowsSwitch(RegistryKey? approved, string valueName)
    {
        if (approved is null) { return false; }
        try
        {
            return approved.GetValueKind(valueName) == RegistryValueKind.Binary
                && approved.GetValue(valueName) is byte[] { Length: SwitchLength };
        }
        catch (IOException) { return false; }   // not there
    }

    /// <summary>
    /// True when the command starts with the quoted full path <paramref name="target"/>, as <see cref="CommandFor"/> writes it.
    /// </summary>
    private static bool StartsProgram(string? command, string target)
    {
        if (command is null || command.Length < 2 || command[0] != '"') { return false; }
        int end = command.IndexOf('"', 1);
        if (end < 0 || (end + 1 < command.Length && command[end + 1] != ' ')) { return false; }
        return PathText.IsSame(command.Substring(1, end - 1), target);   // the account wrote it, so nothing it names is looked at
    }

    /// <summary>
    /// If it is on, points it at the program now running, so an update or a move does not leave it starting nothing. A copy run through
    /// another host than <paramref name="programName"/> (such as dotnet.exe) is left alone.
    /// </summary>
    public void Refresh(string exePath, string programName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(programName);
        if (!string.Equals(Path.GetFileName(exePath), programName, StringComparison.OrdinalIgnoreCase)) { return; }
        if (IsOn()) { Set(on: true, exePath); }
    }
}
