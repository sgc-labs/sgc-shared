// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Midway.Core;

/// <summary>
/// Whether the account the app runs as can give its own approval when Windows asks for administrator rights, read from the process's token. An
/// administrator (the usual home account) can: Windows asks "Yes or no". A standard account cannot: Windows asks for another administrator's name
/// and password, and the helper then runs as that other account, which the helper refuses (it acts only for the account that started it, and the
/// pipe lets only that account connect). Saying so before the prompt is kinder than a prompt that ends in "did not answer".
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
