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
/// Tells from the process token whether the app's account can approve its own elevation. An administrator gets a Yes/No prompt; a standard
/// account must enter another administrator's credentials, and the helper refuses to run as that account (it acts only for the account that
/// started it, and only that account may connect to the pipe). Saying so before the prompt beats a prompt that ends in "did not answer".
/// Administrator protection ends the same way, so it is read here too (<see cref="AdministratorProtectionOn()"/>).
/// </summary>
public static class WindowsElevation
{
    /// <summary>False for a standard account, whose token is neither elevated nor the limited half of an administrator's pair.
    /// True otherwise, including when Windows will not say (the prompt then decides).</summary>
    public static bool CanApproveItself() => CanApproveItself(ElevationOfThisProcess);

    /// <summary>The rule alone: the token's elevation type (1 default, 2 full, 3 limited) and whether it is elevated; null when Windows would not say.</summary>
    internal static bool CanApproveItself((int Type, bool Elevated)? token) =>
        token is not { } t || new ProcessToken(t.Type, t.Elevated).CanApproveItself;

    /// <summary>
    /// True when Windows' administrator protection is on: approval runs the elevated program as a separate system-managed account
    /// (<c>ADMIN_</c> plus the person's name), which the helper refuses, so the app is told "did not finish". Reads <c>TypeOfAdminApprovalMode</c> = 2,
    /// the policy Windows reads (set by Group Policy, device management or the Windows Security switch). A change shows here at once but
    /// reaches Windows only after a restart. False when the value is missing or unreadable (the prompt then decides).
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

    // the family's one reader of the token (ProcessToken), in the form the rule above takes
    private static (int Type, bool Elevated)? ElevationOfThisProcess => ProcessToken.OfThisProcess() is { } token ? (token.ElevationType, token.Elevated) : null;
}
