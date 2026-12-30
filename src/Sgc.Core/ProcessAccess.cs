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
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>
/// The debug right, with which an administrator opens another account's processes, on this thread only and until this is disposed. No
/// program started meanwhile gets it: a new process gets the process's rights, not the thread's. Without administrator rights it stays
/// off. Dispose it on the same thread, and never hold two.
/// </summary>
internal sealed class DebugRight : IDisposable
{
    private const uint TokenQuery = 0x0008, TokenAdjust = 0x0020;
    private const int SecurityImpersonation = 2, Enabled = 2;

    private readonly bool _impersonating;

    public DebugRight()
    {
        _impersonating = NativeMethods.ImpersonateSelf(SecurityImpersonation);
        if (!_impersonating) { return; }
        IntPtr thread = NativeMethods.GetCurrentThread();
        if (!NativeMethods.OpenThreadToken(thread, TokenQuery | TokenAdjust, true, out SafeAccessTokenHandle token)) { return; }
        using (token) { Switch(token, Enabled); }
    }

    public void Dispose()
    {
        // a thread that cannot give it up must not go on
        if (_impersonating && !NativeMethods.RevertToSelf()) { Environment.FailFast("The debug right could not be given up."); }
    }

    /// <summary>
    /// Switches it off for the whole process, where .NET has switched it on: its first look at any process does, waiting for a started one
    /// included. A <see cref="DebugRight"/> works afterwards, as the right is still held.
    /// </summary>
    internal static void OffForTheProcess()
    {
        // tidiness, not a safeguard: whoever runs here could switch it on again, so a failure stops nothing
        IntPtr own = NativeMethods.GetCurrentProcess();
        if (!NativeMethods.OpenProcessToken(own, TokenQuery | TokenAdjust, out SafeAccessTokenHandle token)) { return; }
        using (token) { Switch(token, 0); }
    }

    private static void Switch(SafeAccessTokenHandle token, uint attributes)
    {
        if (!NativeMethods.LookupPrivilegeValueW(null, "SeDebugPrivilege", out long luid)) { return; }
        NativeMethods.TokenPrivilege debug = new() { Count = 1, LuidLow = (uint)luid, LuidHigh = (int)(luid >> 32), Attributes = attributes };
        // one that is not held is no failure here: what cannot be opened is seen as such
        _ = NativeMethods.AdjustTokenPrivileges(token, false, ref debug, 0, IntPtr.Zero, IntPtr.Zero);
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct TokenPrivilege
        {
            internal uint Count, LuidLow;
            internal int LuidHigh;
            internal uint Attributes;
        }

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ImpersonateSelf(int level);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RevertToSelf();

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenThreadToken(IntPtr thread, uint access, [MarshalAs(UnmanagedType.Bool)] bool asSelf,
            out SafeAccessTokenHandle token);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool LookupPrivilegeValueW(string? system, string name, out long luid);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool disableAll,
            ref TokenPrivilege privileges, uint length, IntPtr previous, IntPtr returned);
    }
}

/// <summary>
/// The numbers of this PC's processes. .NET's own lists (<c>Process.GetProcesses</c>, and even a process's <c>SessionId</c>) switch the
/// debug right on for the whole process and leave it on, and every program started later would have it.
/// </summary>
internal static class ProcessIds
{
    private const int FirstRoom = 1024;

    /// <summary>This process's number.</summary>
    internal static int Own { get; } = (int)NativeMethods.GetCurrentProcessId();

    /// <summary>The session this process runs in, or null when Windows does not say.</summary>
    internal static int? OwnSession { get; } =
        NativeMethods.ProcessIdToSessionId((uint)Own, out uint session) ? (int)session : null;

    /// <summary>Every process but this one and Windows' own two.</summary>
    internal static IReadOnlyList<int> Others()
    {
        for (int room = FirstRoom; ; room *= 2)
        {
            uint[] ids = new uint[room];
            if (!NativeMethods.K32EnumProcesses(ids, (uint)(room * sizeof(uint)), out uint bytes)) { throw new Win32Exception(); }
            int count = (int)(bytes / sizeof(uint));
            if (count == room) { continue; }   // there may be more
            return [.. ids.Take(count).Select(id => (int)id).Where(id => id > 4 && id != Own)];
        }
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool K32EnumProcesses([Out] uint[] ids, uint size, out uint needed);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetCurrentProcessId();

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
    }
}
