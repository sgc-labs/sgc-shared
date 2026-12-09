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
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>
/// Whether the account the app runs as can give its own approval when Windows asks for administrator rights, read from the process's token. An
/// administrator (the usual home account) can: Windows asks "Yes or no". A standard account cannot: Windows asks for another administrator's name
/// and password, and the helper then runs as that other account, which the helper refuses (it acts only for the account that started it, and the
/// pipe lets only that account connect). Saying so before the prompt is kinder than a prompt that ends in "did not answer". Windows' administrator protection
/// ends the same way for an administrator, so it is read here too (<see cref="AdministratorProtectionOn()"/>).
/// </summary>
public static class WindowsElevation
{
    private const int TokenElevationType = 18, TokenElevation = 20;
    private const int TypeDefault = 1;   // 2 is a full token and 3 the limited half of an administrator's pair: both can approve for themselves
    private const uint TokenQuery = 0x8;

    /// <summary>
    /// False when the app's account is a standard account (no administrator rights to give: its token is neither elevated nor the limited half of an
    /// administrator's pair). True for an administrator, for an elevated process, and whenever Windows will not say (the prompt is then left to decide).
    /// </summary>
    public static bool CanApproveItself() => CanApproveItself(ElevationOfThisProcess);

    /// <summary>The rule alone: the token's elevation type (1 default, 2 full, 3 limited) and whether it is elevated; null when Windows would not say.</summary>
    internal static bool CanApproveItself((int Type, bool Elevated)? token) =>
        token is not { } t || t.Type != TypeDefault || t.Elevated;   // only a default (unsplit) token that is not elevated is a standard account

    /// <summary>
    /// True when Windows' administrator protection is set for this PC (sgc-labs/PuddleJumper#5): approval then runs the elevated program as a separate, system-managed
    /// account (<c>ADMIN_</c> and the person's name), which the helper refuses because it acts only for the account that started it. Seen on Windows 11 26H2, build
    /// 26300.9974: the prompt asked for the password, the program ran as that account and the app was told "did not finish". Read from the policy Windows itself reads
    /// (<c>TypeOfAdminApprovalMode</c> = 2, written by Group Policy, by device management and by the Windows Security switch), so a change takes effect here at once,
    /// while Windows takes it up only after a restart; false when the value is missing or cannot be read (the prompt is then left to decide).
    /// </summary>
    public static bool AdministratorProtectionOn() => AdministratorProtectionOn(ReadTypeOfAdminApprovalMode());

    /// <summary>The rule alone: the policy's value, or null when it is missing or could not be read.</summary>
    internal static bool AdministratorProtectionOn(int? typeOfAdminApprovalMode) => typeOfAdminApprovalMode == AdminApprovalModeWithAdministratorProtection;

    private const int AdminApprovalModeWithAdministratorProtection = 2;   // 1 is the classic admin approval mode

    private static int? ReadTypeOfAdminApprovalMode()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", writable: false);
            return key?.GetValue("TypeOfAdminApprovalMode") is int value ? value : null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static (int Type, bool Elevated)? ElevationOfThisProcess
    {
        get
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out SafeAccessTokenHandle token)) { return null; }
            using (token)
            {
                if (!QueryInt(token, TokenElevationType, out int type) || !QueryInt(token, TokenElevation, out int elevated)) { return null; }
                return (type, elevated != 0);
            }
        }
    }

    private static bool QueryInt(SafeAccessTokenHandle token, int information, out int value)
    {
        IntPtr buffer = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            if (!GetTokenInformation(token, information, buffer, sizeof(int), out _)) { value = 0; return false; }
            value = Marshal.ReadInt32(buffer);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int information, IntPtr buffer, int length, out int needed);
}
