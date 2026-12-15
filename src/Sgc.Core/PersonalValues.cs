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
/// The values an app keeps in a person's own part of the registry, such as a choice made in setup or Settings: one key and the names in it. A complete removal of the
/// app takes exactly these away (<see cref="ElevatedUninstallJob"/>, issue sgc-labs/sgc-shared#122); nothing else under the key is touched.
/// </summary>
public sealed class PersonalValues
{
    private readonly string[] _names;

    /// <summary>Names the values <paramref name="names"/> in the key at <paramref name="keyPath"/>, below a person's own part of the registry.</summary>
    /// <param name="keyPath">The key, at least two deep below <c>Software</c> (<c>Software\Maker\App</c>): the key and the one above it are taken away too once they are empty.</param>
    /// <param name="names">The values.</param>
    public PersonalValues(string keyPath, params string[] names)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPath);
        ArgumentNullException.ThrowIfNull(names);
        string[] parts = keyPath.Split('\\');
        if (parts.Length < 3 || parts.Any(string.IsNullOrWhiteSpace) || !parts[0].Equals("Software", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The key must be an app's own, such as Software\\Maker\\App.", nameof(keyPath));
        }
        if (names.Length == 0 || names.Any(string.IsNullOrWhiteSpace)) { throw new ArgumentException("Every value needs a name.", nameof(names)); }
        (KeyPath, _names) = (keyPath, [.. names]);
    }

    /// <summary>The key.</summary>
    public string KeyPath { get; }

    /// <summary>The values' names.</summary>
    public IReadOnlyList<string> Names => _names;

    /// <summary>
    /// Takes the values away from every account whose registry is loaded under <paramref name="users"/> (HKEY_USERS: the accounts signed in at that moment), then the
    /// key and the one above it where nothing is left in them. Every other value and key stays; an account whose keys cannot be opened is passed over. Never throws.
    /// </summary>
    /// <returns>How many accounts had any of them taken away.</returns>
    public int RemoveFromLoadedAccounts(RegistryKey users)
    {
        ArgumentNullException.ThrowIfNull(users);
        string[] accounts;
        try { accounts = users.GetSubKeyNames(); }
        catch (Exception e) when (Refused(e)) { return 0; }
        int removed = 0;
        foreach (string account in accounts)
        {
            if (account.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase)) { continue; }   // an account's file types, not its own keys
            try
            {
                bool any = false;
                using (RegistryKey? key = users.OpenSubKey(account + @"\" + KeyPath, writable: true))
                {
                    if (key is null) { continue; }
                    foreach (string name in _names)
                    {
                        if (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is null) { continue; }
                        key.DeleteValue(name, throwOnMissingValue: false);
                        any = true;
                    }
                }
                if (any) { removed++; }
                if (RemoveIfEmpty(users, account + @"\" + KeyPath)) { _ = RemoveIfEmpty(users, account + @"\" + KeyPath[..KeyPath.LastIndexOf('\\')]); }
            }
            catch (Exception e) when (Refused(e)) { /* a hive being unloaded or a key the system may not write: passed over */ }
        }
        return removed;
    }

    private static bool RemoveIfEmpty(RegistryKey users, string path)
    {
        using (RegistryKey? key = users.OpenSubKey(path))
        {
            if (key is null || key.ValueCount > 0 || key.SubKeyCount > 0) { return false; }
        }
        users.DeleteSubKey(path, throwOnMissingSubKey: false);   // refuses a key with keys in it; a value written since the look above goes with it
        return true;
    }

    private static bool Refused(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or InvalidOperationException;
}
