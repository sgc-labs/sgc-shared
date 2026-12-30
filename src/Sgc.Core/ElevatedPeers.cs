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
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>The program at the other end of the elevated helper's pipe, as Windows knows it.</summary>
/// <param name="UserSid">The account it runs as; may be empty from <see cref="IPipePeers.ClientOf"/>.</param>
/// <param name="ImagePath">The full path of its file.</param>
public sealed record ElevatedPeer(string UserSid, string ImagePath);

/// <summary>Who is at the other end of a pipe; a test answers as it likes.</summary>
public interface IPipePeers
{
    /// <summary>The program that made the pipe (the app), seen from the helper's end; null when it cannot be told.</summary>
    ElevatedPeer? ServerOf(NamedPipeClientStream client);

    /// <summary>The program that connected to the pipe, seen from the app's end; null when it cannot be told.</summary>
    ElevatedPeer? ClientOf(NamedPipeServerStream server);

    /// <summary>The process id of the program that connected to the pipe; null when Windows will not say.</summary>
    int? ClientProcessId(NamedPipeServerStream server) => null;

    /// <summary>
    /// True when Windows says <paramref name="parentId"/> started <paramref name="processId"/> and is still the same process (it began
    /// first). False when Windows will not say.
    /// </summary>
    bool IsStartedBy(int processId, int parentId) => false;
}

/// <summary>What the helper requires of the program that made its pipe (docs/elevated-helper.md).</summary>
public interface IElevatedPeerRule
{
    /// <summary>The only account a request's <c>userSid</c> may name: the one that started the helper.</summary>
    string UserSid { get; }

    /// <summary>Null when the program at the other end is the app; otherwise why not.</summary>
    string? Problem(NamedPipeClientStream pipe);
}

/// <summary>
/// Accepts a pipe only when the app itself made it: <c>appExeName</c> in the helper's administrator-only folder, running as the helper's
/// account. Anything else is refused before a request is read, so no other program of the person's, and no other in that folder, can ask
/// the helper for anything.
/// </summary>
/// <param name="appFolder">The helper's own folder, already checked to be administrator-only.</param>
/// <param name="userSid">The account the helper runs as.</param>
public sealed partial class AppPeerRule(string appFolder, string appExeName, string userSid, IPipePeers peers) : IElevatedPeerRule
{
    public string UserSid => userSid;

    public string? Problem(NamedPipeClientStream pipe)
    {
        ArgumentNullException.ThrowIfNull(pipe);
        if (peers.ServerOf(pipe) is not { } app) { return "the program that made the pipe could not be identified"; }
        if (!string.Equals(app.UserSid, userSid, StringComparison.OrdinalIgnoreCase))
        {
            return "the pipe was not made by the account that started the helper";
        }
        string? folder = Path.GetDirectoryName(app.ImagePath);
        if (folder is null
            || !string.Equals(Path.TrimEndingDirectorySeparator(folder), Path.TrimEndingDirectorySeparator(appFolder),
                StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFileName(app.ImagePath), appExeName, StringComparison.OrdinalIgnoreCase))
        {
            return "the pipe was not made by the app of this install";
        }
        return null;
    }

    /// <summary>A plain file name ending in .exe: no folder, no stream, no wildcard.</summary>
    public static bool IsPlainExeName(string? name) =>
        name is { Length: > 4 and <= 100 } && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && name.AsSpan().IndexOfAny(NotInAFileName) < 0 && !name.Any(char.IsControl) && name.Trim() == name;

    private static readonly System.Buffers.SearchValues<char> NotInAFileName = System.Buffers.SearchValues.Create("\\/:*?\"<>|");

    /// <summary>A domain controller can be slow or away.</summary>
    internal static readonly TimeSpan LookupWithin = TimeSpan.FromSeconds(5);

    /// <summary>
    /// True for a local, Microsoft or domain account (S-1-5-21 and four numbers) that Windows knows as a user's: a group, an alias or a
    /// computer can have a SID of that shape too. The lookup can ask a domain controller, so after five seconds it counts as not known.
    /// </summary>
    public static bool IsRealUser(string? sid) => IsRealUser(sid, Translates, LookupWithin);

    internal static bool IsRealUser(string? sid, Func<string, bool> translates, TimeSpan within)
    {
        if (!HasUserSidShape(sid)) { return false; }
        try { return TimeLimit.TryRun(() => translates(sid), within, CancellationToken.None, out bool known) && known; }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }   // the lookup itself failed: not known
    }

    private const int SidTypeUser = 1;      // SID_NAME_USE (Microsoft Learn, "SID_NAME_USE enumeration"; LookupAccountSidW's peUse)
    private const int MostName = 1024;      // room for any account or domain name; a name that does not fit counts as not known

    /// <summary>Windows has an account for the SID and says it is a user's (Microsoft Learn, "LookupAccountSidW function").</summary>
    private static bool Translates(string sid)
    {
        byte[] binary;
        try
        {
            SecurityIdentifier id = new(sid);
            binary = new byte[id.BinaryLength];
            id.GetBinaryForm(binary, 0);
        }
        catch (Exception e) when (e is ArgumentException or SystemException) { return false; }
        char[] name = new char[MostName], domain = new char[MostName];
        uint nameLength = MostName, domainLength = MostName;
        // false for a SID Windows has no account for (ERROR_NONE_MAPPED), and for a group, an alias, a computer or a deleted account
        return AccountLookup.LookupAccountSidW(null, binary, name, ref nameLength, domain, ref domainLength, out int use)
            && use == SidTypeUser;
    }

    /// <summary>
    /// True when the SID is written exactly as Windows writes it. Windows would read one with noughts in front of a number as the same
    /// account, and later comparisons would not.
    /// </summary>
    public static bool IsSpeltAsWindowsSpellsIt(string? sid)
    {
        if (sid is null) { return false; }
        try { return string.Equals(new SecurityIdentifier(sid).Value, sid, StringComparison.Ordinal); }
        catch (Exception e) when (e is ArgumentException or SystemException) { return false; }
    }

    /// <summary>
    /// True when the account has a session at this PC now (at the screen, by remote desktop, or switched away from). An account whose
    /// password was only typed into Windows' approval prompt has none, nor has the hidden account that approves under administrator
    /// protection. Windows is asked (Microsoft Learn, "WTSEnumerateSessionsW function" and "WTSQuerySessionInformationW function"); not
    /// known within five seconds is false.
    /// </summary>
    public static bool IsSignedIn(string? sid) => IsSignedIn(sid, SessionAccounts, LookupWithin);

    internal static bool IsSignedIn(string? sid, Func<IReadOnlyList<string>> sessionAccounts, TimeSpan within)
    {
        if (!HasUserSidShape(sid)) { return false; }
        try
        {
            return TimeLimit.TryRun(() => sessionAccounts()
                .Any(account => string.Equals(account, sid, StringComparison.OrdinalIgnoreCase)), within,
                    CancellationToken.None, out bool found)
                && found;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }   // the sessions could not be read: not known
    }

    // WTS_INFO_CLASS: WTSUserName, WTSDomainName (Microsoft Learn, "WTS_INFO_CLASS enumeration")
    private const int SessionUserName = 5, SessionDomainName = 7;

    /// <summary>
    /// The SID of every account a person is signed in with. The services' own session and a sign-in screen have no user name.
    /// </summary>
    internal static List<string> SessionAccounts()
    {
        List<string> accounts = [];
        if (!Sessions.WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out IntPtr list, out uint count)) { return accounts; }
        try
        {
            int size = Marshal.SizeOf<Sessions.Info>();
            for (int i = 0; i < count; i++)
            {
                uint id = (uint)Marshal.ReadInt32(list, i * size);   // WTS_SESSION_INFOW.SessionId, its first member
                string? user = SessionText(id, SessionUserName), domain = SessionText(id, SessionDomainName);
                if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(domain)) { continue; }
                try { accounts.Add(((SecurityIdentifier)new NTAccount(domain, user).Translate(typeof(SecurityIdentifier))).Value); }
                // Windows has no account by that name now: nobody the helper can name
                catch (Exception e) when (e is IdentityNotMappedException or SystemException) { }
            }
        }
        finally { Sessions.WTSFreeMemory(list); }
        return accounts;
    }

    private static string? SessionText(uint session, int what)
    {
        if (!Sessions.WTSQuerySessionInformationW(IntPtr.Zero, session, what, out IntPtr text, out _)) { return null; }
        try { return Marshal.PtrToStringUni(text); }
        finally { Sessions.WTSFreeMemory(text); }
    }

    private static class Sessions
    {
        /// <summary>WTS_SESSION_INFOW (Microsoft Learn): only its size is used, to step through the list.</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct Info
        {
            internal uint SessionId;
            internal IntPtr WinStationName;
            internal int State;
        }

        // a null server handle is WTS_CURRENT_SERVER_HANDLE: this PC
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WTSEnumerateSessionsW(IntPtr server, uint reserved, uint version, out IntPtr sessions, out uint count);

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WTSQuerySessionInformationW(IntPtr server, uint session, int what, out IntPtr text, out uint bytes);

        [DllImport("wtsapi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern void WTSFreeMemory(IntPtr memory);
    }

    private static class AccountLookup
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool LookupAccountSidW(string? systemName, byte[] sid, [Out] char[] name, ref uint nameLength,
            [Out] char[] domain, ref uint domainLength, out int use);
    }

    /// <summary>
    /// The first half of <see cref="IsRealUser(string?)"/>: S-1-5-21 and four numbers. The app asks it of its own account before Windows'
    /// approval prompt, so nobody gets a prompt for an account the helper would refuse.
    /// </summary>
    public static bool HasUserSidShape([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? sid) =>
        sid is not null && UserSidShape().IsMatch(sid);

    [GeneratedRegex(@"^S-1-5-21(-[0-9]{1,10}){4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UserSidShape();
}

public sealed class WindowsPipePeers : IPipePeers
{
    private const uint QueryLimitedInformation = 0x1000, TokenQuery = 0x8;
    private const int MostPath = 32768;

    public ElevatedPeer? ServerOf(NamedPipeClientStream client)
    {
        ArgumentNullException.ThrowIfNull(client);
        return NativeMethods.GetNamedPipeServerProcessId(client.SafePipeHandle, out uint pid) ? Describe(pid, needUser: true) : null;
    }

    public ElevatedPeer? ClientOf(NamedPipeServerStream server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return NativeMethods.GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid) ? Describe(pid, needUser: false) : null;
    }

    public int? ClientProcessId(NamedPipeServerStream server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return NativeMethods.GetNamedPipeClientProcessId(server.SafePipeHandle, out uint pid) && pid <= int.MaxValue ? (int)pid : null;
    }

    public bool IsStartedBy(int processId, int parentId)
    {
        using SafeProcessHandle process = NativeMethods.OpenProcess(QueryLimitedInformation, false, (uint)processId);
        using SafeProcessHandle parent = NativeMethods.OpenProcess(QueryLimitedInformation, false, (uint)parentId);
        if (process.IsInvalid || parent.IsInvalid) { return false; }
        // Opened by id here and again in ClientOf; both are one process only if the id was not reused in between (see
        // ElevatedLauncher.IsTheHelper). The parent's id cannot be reused: the caller holds that process open.
        return NativeMethods.NtQueryInformationProcess(process, 0, out NativeMethods.ProcessBasicInformation basic,
            Marshal.SizeOf<NativeMethods.ProcessBasicInformation>(), out _) == 0
            && NativeMethods.GetProcessTimes(parent, out long parentBegan, out _, out _, out _)
            && NativeMethods.GetProcessTimes(process, out long began, out _, out _, out _)
            && IsChild(basic.ParentId, began, parentId, parentBegan);
    }

    /// <summary>
    /// Windows keeps only the parent's id and reuses ids once a process is gone, so the parent must also be the older process.
    /// </summary>
    internal static bool IsChild(long namedParent, long began, int parentId, long parentBegan) =>
        namedParent == parentId && parentBegan <= began;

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

    /// <summary>
    /// Read from its token. The app runs as the helper's own account, whose token the helper can always read; one that cannot be read gives
    /// null, and the peer check fails closed.
    /// </summary>
    private static string? UserOf(SafeProcessHandle process) => TokenUser(process);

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

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct ProcessBasicInformation
        {
            public nint ExitStatus, Peb, Affinity, Priority, ProcessId, ParentId;
        }

        [DllImport("ntdll.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int NtQueryInformationProcess(SafeProcessHandle process, int kind,
            out ProcessBasicInformation information, int size, out int returned);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetProcessTimes(SafeProcessHandle process, out long began, out long ended,
            out long kernel, out long user);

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

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    }
}
