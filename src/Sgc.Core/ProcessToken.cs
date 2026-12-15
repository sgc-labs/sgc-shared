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
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>
/// The two facts of a process's access token that say whether it has administrator rights (Microsoft Learn, TOKEN_INFORMATION_CLASS: TokenElevationType and
/// TokenElevation). The family's one reader of them (<see cref="OfThisProcess"/>): <see cref="WindowsElevation"/>, <see cref="UnelevatedShell"/> and an app's own
/// start all ask it. Compiled into the setup's .NET Framework 4.8 build as source, so it holds no tuple (System.ValueTuple is not in .NET Framework 4.6.2's mscorlib).
/// </summary>
/// <param name="ElevationType">
/// TokenElevationType: 1 default (no split token: User Account Control off, the built-in Administrator, or a standard account), 2 full (an administrator's
/// elevated half), 3 limited (the person's own half of an administrator's pair).
/// </param>
/// <param name="Elevated">TokenElevation's TokenIsElevated: whether the token has administrator rights now.</param>
public readonly record struct ProcessToken(int ElevationType, bool Elevated)
{
    /// <summary>TokenElevationTypeDefault: the token is not split.</summary>
    public const int TypeDefault = 1;

    /// <summary>TokenElevationTypeFull: an administrator's elevated half.</summary>
    public const int TypeFull = 2;

    /// <summary>TokenElevationTypeLimited: the person's own, unelevated half.</summary>
    public const int TypeLimited = 3;

    private const int TokenElevationTypeClass = 18, TokenElevationClass = 20;
    private const uint TokenQuery = 0x8;

    /// <summary>
    /// False for a standard account: only a token that is not split and not elevated has no administrator rights to give. An administrator who is not elevated has
    /// the limited token, so this is true and Windows asks yes or no. The setup window asks it too, so it is here and not with <c>WindowsElevation</c>.
    /// </summary>
    public bool CanApproveItself => ElevationType != TypeDefault || Elevated;

    /// <summary>This process's token, or null when Windows would not say. Never throws.</summary>
    public static ProcessToken? OfThisProcess()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out SafeAccessTokenHandle token)) { return null; }
        using (token)
        {
            if (!QueryInt(token, TokenElevationTypeClass, out int type) || !QueryInt(token, TokenElevationClass, out int elevated)) { return null; }
            return new ProcessToken(type, elevated != 0);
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
