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
/// Whether the app's account can approve its own elevation. A standard account must enter another administrator's credentials, and the
/// helper acts only for the account that started it. Saying so before the prompt beats a prompt that ends in "did not answer".
/// Administrator protection ends the same way.
/// </summary>
public static class WindowsElevation
{
    /// <summary>False for a standard account. True when Windows will not say: the prompt then decides.</summary>
    public static bool CanApproveItself() => CanApproveItself(ProcessToken.OfThisProcess());

    /// <param name="token">Null when Windows would not say. No tuple: the setup's .NET Framework build takes this file, and .NET Framework
    /// 4.6.2 has no <c>ValueTuple</c>.</param>
    internal static bool CanApproveItself(ProcessToken? token) => token is not { } t || t.CanApproveItself;

    /// <summary>
    /// With Windows' administrator protection on, approval runs the elevated program as a separate system-managed account (<c>ADMIN_</c>
    /// plus the person's name), which the helper refuses. A change shows here at once but reaches Windows only after a restart. False when
    /// the value is missing or unreadable: the prompt then decides.
    /// </summary>
    public static bool AdministratorProtectionOn() => AdministratorProtectionOn(ReadTypeOfAdminApprovalMode());

    /// <param name="typeOfAdminApprovalMode">The policy's value; null when it is missing or could not be read.</param>
    internal static bool AdministratorProtectionOn(int? typeOfAdminApprovalMode) =>
        typeOfAdminApprovalMode == AdminApprovalModeWithAdministratorProtection;

    private const int AdminApprovalModeWithAdministratorProtection = 2;   // 1 is the classic admin approval mode

    private static int? ReadTypeOfAdminApprovalMode()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System",
                writable: false);
            return key?.GetValue("TypeOfAdminApprovalMode") is int value ? value : null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return null;
        }
    }
}
