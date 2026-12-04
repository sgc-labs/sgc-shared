// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>The program at the other end of the elevated helper's pipe, as Windows knows it.</summary>
/// <param name="UserSid">The account the program runs as (a SID).</param>
/// <param name="ImagePath">The full path of the program's file.</param>
public sealed record ElevatedPeer(string UserSid, string ImagePath);

/// <summary>Who is at the other end of a pipe. The real one asks Windows; a test says what it likes.</summary>
public interface IPipePeers
{
    /// <summary>The program that made the pipe (the app), seen from the helper's end; null when it cannot be told.</summary>
    ElevatedPeer? ServerOf(NamedPipeClientStream client);

    /// <summary>The program that connected to the pipe (the helper), seen from the app's end; null when it cannot be told. The account is empty when Windows would not say.</summary>
    ElevatedPeer? ClientOf(NamedPipeServerStream server);

    /// <summary>The process id of the program that connected to the pipe, seen from the app's end; null when Windows will not say (and by default).</summary>
    int? ClientProcessId(NamedPipeServerStream server) => null;

    /// <summary>True when Windows says the process <paramref name="processId"/> was started by the process <paramref name="parentId"/>, which is still the same process (it began first). False when Windows will not say (and by default).</summary>
    bool IsStartedBy(int processId, int parentId) => false;
}

/// <summary>What the helper requires of the program that made its pipe, and of the account a request names (docs/elevated-helper.md).</summary>
public interface IElevatedPeerRule
{
    /// <summary>The only account a request's <c>userSid</c> may name: the one the app runs as, which is the one that started the helper.</summary>
    string UserSid { get; }

    /// <summary>Null when the program at the other end of the pipe is the app; otherwise why not.</summary>
    string? Problem(NamedPipeClientStream pipe);
}

/// <summary>
/// The rule in the real helper: the pipe was made by the app itself (the one program file, named by <c>appExeName</c>, in the helper's own
/// administrator-only folder) running as the account the helper runs as. Anything else is refused before a request is read, so a program of
/// the person's that is not the app, and any other program that happens to be in the same folder, cannot ask the helper for anything.
/// </summary>
/// <param name="appFolder">The helper's own folder (already checked to be administrator-only).</param>
/// <param name="appExeName">The app's file name (for example <c>PuddleJumper.App.exe</c>): the only program in <paramref name="appFolder"/> that is the app.</param>
/// <param name="userSid">The account the helper runs as.</param>
/// <param name="peers">Who is at the other end of a pipe.</param>
public sealed partial class AppPeerRule(string appFolder, string appExeName, string userSid, IPipePeers peers) : IElevatedPeerRule
{
    /// <inheritdoc />
    public string UserSid => userSid;

    /// <inheritdoc />
    public string? Problem(NamedPipeClientStream pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        if (peers.ServerOf(pipe) is not { } app) { return "the program that made the pipe could not be identified"; }
        if (!string.Equals(app.UserSid, userSid, StringComparison.OrdinalIgnoreCase)) { return "the pipe was not made by the account that started the helper"; }
        string? folder = Path.GetDirectoryName(app.ImagePath);
        if (folder is null || !string.Equals(Path.TrimEndingDirectorySeparator(folder), Path.TrimEndingDirectorySeparator(appFolder), StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFileName(app.ImagePath), appExeName, StringComparison.OrdinalIgnoreCase))
        {
            return "the pipe was not made by the app of this install";
        }
        return null;
    }

    /// <summary>True when the name is a plain file name ending in .exe (no folder, no stream, no wildcard).</summary>
    public static bool IsPlainExeName(string? name) =>
        name is { Length: > 4 and <= 100 } && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && name.AsSpan().IndexOfAny(NotInAFileName) < 0 && !name.Any(char.IsControl) && name.Trim() == name;

    private static readonly System.Buffers.SearchValues<char> NotInAFileName = System.Buffers.SearchValues.Create("\\/:*?\"<>|");

    /// <summary>How long Windows has to say whether an account is known by name before the helper gives up on it: a domain controller can be slow or away.</summary>
    internal static readonly TimeSpan LookupWithin = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The account is a real person's: a local or Microsoft or domain account (S-1-5-21 and four numbers) that Windows knows by name. The lookup
    /// can ask a domain controller, which may not answer, so it is given five seconds and then counts as not known.
    /// </summary>
    public static bool IsRealUser(string? sid) => IsRealUser(sid, Translates, LookupWithin);

    internal static bool IsRealUser(string? sid, Func<string, bool> translates, TimeSpan within)
    {
        if (sid is null || !UserSidShape().IsMatch(sid)) { return false; }
        Task<bool> lookup = Task.Run(() => translates(sid));
        try { return lookup.Wait(within) && lookup.Result; }
        catch (AggregateException) { return false; }   // the lookup itself failed: not known
    }

    private static bool Translates(string sid)
    {
        try { return new SecurityIdentifier(sid).Translate(typeof(NTAccount)) is not null; }
        catch (Exception e) when (e is IdentityNotMappedException or SystemException) { return false; }   // a SID Windows has no account for
    }

    [GeneratedRegex(@"^S-1-5-21(-[0-9]{1,10}){4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UserSidShape();
}

/// <summary>Asks Windows who is at the other end of a pipe (its process, the program's file and the account it runs as).</summary>
public sealed class WindowsPipePeers : IPipePeers
{
    private const uint QueryLimitedInformation = 0x1000, TokenQuery = 0x8, TokenAdjustPrivileges = 0x20;
    private const int MostPath = 32768;

    /// <inheritdoc />
    public ElevatedPeer? ServerOf(NamedPipeClientStream client)
    {
        ArgumentNullException.ThrowIfNull(client);
        return NativeMethods.GetNamedPipeServerProcessId(client.SafePipeHandle, out uint pid) ? Describe(pid, needUser: true) : null;
    }

    /// <inheritdoc />
    public ElevatedPeer? ClientOf(NamedPipeServerStream server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return NativeMethods.GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid) ? Describe(pid, needUser: false) : null;
    }

    /// <inheritdoc />
    public int? ClientProcessId(NamedPipeServerStream server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return NativeMethods.GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid) && pid <= int.MaxValue ? (int)pid : null;
    }

    /// <inheritdoc />
    public bool IsStartedBy(int processId, int parentId)
    {
        using SafeProcessHandle process = NativeMethods.OpenProcess(QueryLimitedInformation, false, (uint)processId);
        using SafeProcessHandle parent = NativeMethods.OpenProcess(QueryLimitedInformation, false, (uint)parentId);
        if (process.IsInvalid || parent.IsInvalid) { return false; }
        // The client is opened by its id here, and again in ClientOf: the two looks are at one process only if its id has not been given out again in
        // between (ElevatedLauncher.IsTheHelper says what that could lead to). The parent's id cannot be: the caller holds that process open.
        return NativeMethods.NtQueryInformationProcess(process, 0, out NativeMethods.ProcessBasicInformation basic, Marshal.SizeOf<NativeMethods.ProcessBasicInformation>(), out _) == 0
            && NativeMethods.GetProcessTimes(parent, out long parentBegan, out _, out _, out _)
            && NativeMethods.GetProcessTimes(process, out long began, out _, out _, out _)
            && IsChild(basic.ParentId, began, parentId, parentBegan);
    }

    /// <summary>
    /// True when a process that names <paramref name="namedParent"/> as its parent and began at <paramref name="began"/> is a child of the process
    /// <paramref name="parentId"/> that began at <paramref name="parentBegan"/>. Windows keeps only the parent's id, and an id is given out again once
    /// its process is gone, so the parent must also be the older of the two.
    /// </summary>
    internal static bool IsChild(long namedParent, long began, int parentId, long parentBegan) => namedParent == parentId && parentBegan <= began;

    private static ElevatedPeer? Describe(uint pid, bool needUser)
    {
        using SafeProcessHandle process = NativeMethods.OpenProcess(QueryLimitedInformation, false, pid);
        if (process.IsInvalid) { return null; }
        char[] path = new char[MostPath];
        uint size = (uint)path.Length;
        if (!NativeMethods.QueryFullProcessImageNameW(process, 0, path, ref size) || size == 0 || size > MostPath) { return null; }
        string sid = string.Empty;
        if (needUser)
        {
            sid = UserOf(process) ?? string.Empty;
            if (sid.Length == 0) { return null; }
        }
        return new ElevatedPeer(sid, new string(path, 0, (int)size));
    }

    /// <summary>The account a process runs as, from its token. An elevated helper may need its debug privilege switched on for a moment to read another account's token; it is switched off again.</summary>
    private static string? UserOf(SafeProcessHandle process)
    {
        string? sid = TokenUser(process);
        if (sid is not null) { return sid; }
        bool changed = SetDebugPrivilege(true);
        try { return changed ? TokenUser(process) : null; }
        finally { if (changed) { _ = SetDebugPrivilege(false); } }
    }

    private static string? TokenUser(SafeProcessHandle process)
    {
        if (!NativeMethods.OpenProcessToken(process, TokenQuery, out SafeAccessTokenHandle token)) { return null; }
        using (token)
        {
            try
            {
                using WindowsIdentity identity = new(token.DangerousGetHandle());
                return identity.User?.Value;
            }
            catch (Exception e) when (e is ArgumentException or UnauthorizedAccessException or Win32Exception or SystemException)
            {
                return null;
            }
        }
    }

    private static bool SetDebugPrivilege(bool on)
    {
        if (!NativeMethods.OpenProcessToken(NativeMethods.GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out SafeAccessTokenHandle token)) { return false; }
        using (token)
        {
            if (!NativeMethods.LookupPrivilegeValueW(null, "SeDebugPrivilege", out long luid)) { return false; }
            NativeMethods.TokenPrivileges privileges = new() { Count = 1, LuidLow = (uint)(luid & 0xffffffff), LuidHigh = (int)(luid >> 32), Attributes = on ? 2u : 0u };
            bool adjusted = NativeMethods.AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
            return adjusted && Marshal.GetLastWin32Error() == 0;   // 1300: the token does not hold it
        }
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        internal struct TokenPrivileges
        {
            public uint Count, LuidLow;
            public int LuidHigh;
            public uint Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct ProcessBasicInformation
        {
            public nint ExitStatus, Peb, Affinity, Priority, ProcessId, ParentId;
        }

        [DllImport("ntdll.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int NtQueryInformationProcess(SafeProcessHandle process, int kind, out ProcessBasicInformation information, int size, out int returned);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetProcessTimes(SafeProcessHandle process, out long began, out long ended, out long kernel, out long user);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, [Out] char[] name, ref uint size);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true, EntryPoint = "OpenProcessToken")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool LookupPrivilegeValueW(string? system, string name, out long luid);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TokenPrivileges state, uint length, IntPtr previous, IntPtr returned);
    }
}
