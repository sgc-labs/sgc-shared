// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core.Tests;

/// <summary>Whether the debug right is on, as Windows' own tokens say it.</summary>
internal static class Rights
{
    private const int TokenPrivileges = 3, EntrySize = 12;
    private const uint On = 2;

    /// <summary>Whether this thread has a token of its own, apart from the process's.</summary>
    internal static bool ThreadHasItsOwn()
    {
        using WindowsIdentity? own = WindowsIdentity.GetCurrent(ifImpersonating: true);
        return own is not null;
    }

    internal static bool DebugIsOn(bool ofThread)
    {
        if (!ofThread)
        {
            using SafeAccessTokenHandle process = OpenOwn();
            return IsOn(process);
        }
        using WindowsIdentity own = WindowsIdentity.GetCurrent(ifImpersonating: true)!;
        return IsOn(own.AccessToken);
    }

    /// <summary>Switches it off for this process.</summary>
    internal static void SwitchDebugOff() => SwitchDebug(0);

    /// <summary>Switches it on for this process, as .NET does.</summary>
    internal static void SwitchDebugOn() => SwitchDebug(On);

    private static void SwitchDebug(uint attributes)
    {
        Privilege debug = new() { Count = 1, Luid = DebugLuid(), Attributes = attributes };
        using SafeAccessTokenHandle token = OpenOwn();
        if (!AdjustTokenPrivileges(token, false, ref debug, 0, IntPtr.Zero, IntPtr.Zero)) { throw new Win32Exception(); }
    }

    private static SafeAccessTokenHandle OpenOwn() =>
        OpenProcessToken(GetCurrentProcess(), 0x0028, out SafeAccessTokenHandle token) ? token : throw new Win32Exception();

    private static long DebugLuid() =>
        LookupPrivilegeValueW(null, "SeDebugPrivilege", out long luid) ? luid : throw new Win32Exception();

    private static bool IsOn(SafeAccessTokenHandle token)
    {
        _ = GetTokenInformation(token, TokenPrivileges, null, 0, out int size);
        byte[] list = new byte[size];
        if (!GetTokenInformation(token, TokenPrivileges, list, size, out _)) { throw new Win32Exception(); }
        long debug = DebugLuid();
        for (int at = sizeof(int); at + EntrySize <= size; at += EntrySize)
        {
            if (BitConverter.ToInt64(list, at) == debug) { return (BitConverter.ToUInt32(list, at + 8) & On) != 0; }
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Privilege
    {
        internal uint Count;
        internal long Luid;
        internal uint Attributes;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValueW(string? system, string name, out long luid);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool disableAll,
        ref Privilege privileges, uint length, IntPtr previous, IntPtr returned);

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int kind, byte[]? list, int size, out int needed);
}
