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
using System.Runtime.InteropServices;

namespace Sgc.Core;

public static partial class SafeFs
{
    /// <summary>
    /// Turns on the Backup, Restore and TakeOwnership privileges, so permissions can be read and set on things the account has no entry
    /// for.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The process is not elevated.</exception>
    public static void EnablePrivileges() => Privileges.On();

    private static readonly string[] PrivilegeNames = ["SeBackupPrivilege", "SeRestorePrivilege", "SeTakeOwnershipPrivilege"];
    private static readonly PrivilegeSwitch Privileges = new(SetPrivileges);

    /// <summary>
    /// Turns the privileges of <see cref="EnablePrivileges"/> off until the returned scope is disposed. A program started inside the scope
    /// (sc.exe, netsh.exe) gets a token without them, so it cannot skip permission checks. Scopes may overlap, on any threads: the last
    /// one to close turns them back on. Does nothing if they were never on.
    /// </summary>
    public static IDisposable WithoutPrivileges() => Privileges.Off();

    private static void SetPrivileges(bool enable)
    {
        if (!NativeMethods.OpenProcessToken(NativeMethods.GetCurrentProcess(), 0x28, out IntPtr token))   // ADJUST_PRIVILEGES | QUERY
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        try
        {
            foreach (string name in PrivilegeNames)
            {
                if (!NativeMethods.LookupPrivilegeValueW(null, name, out long luid))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                // SE_PRIVILEGE_ENABLED, or off
                NativeMethods.TokenPrivileges privileges = new()
                {
                    Count = 1,
                    LuidLow = (uint)(luid & 0xffffffff),
                    LuidHigh = (int)(luid >> 32),
                    Attributes = enable ? 2u : 0u
                };
                bool adjusted = NativeMethods.AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
                int error = Marshal.GetLastWin32Error();
                if (!adjusted || error != 0)   // 1300: the token does not hold it
                {
                    throw new UnauthorizedAccessException($"Cannot {(enable ? "enable" : "disable")} {name}: this needs administrator "
                        + "rights (is the process elevated?).");
                }
            }
        }
        finally
        {
            _ = NativeMethods.CloseHandle(token);
        }
    }
}
