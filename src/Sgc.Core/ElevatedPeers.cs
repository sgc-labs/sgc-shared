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
/// Accepts a pipe only when it was made by the app itself (<c>appExeName</c> in the helper's administrator-only folder) running as the helper's account.
/// Anything else is refused before a request is read, so no other program of the person's, and no other program in that folder, can ask the helper for anything.
/// </summary>
/// <param name="appFolder">The helper's own folder, already checked to be administrator-only.</param>
/// <param name="appExeName">The app's file name, for example <c>Sample.App.exe</c>.</param>
/// <param name="userSid">The account the helper runs as.</param>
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
    /// The account is a real person's: a local or Microsoft or domain account (S-1-5-21 and four numbers) that Windows knows as a user's account.
    /// A group, an alias or a computer can have a SID of that shape and a name too, and is not one. The lookup can ask a domain controller,
    /// which may not answer, so it is given five seconds and then counts as not known.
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
        // false for a SID Windows has no account for (ERROR_NONE_MAPPED), and for a group's, an alias's, a computer's or a deleted account's
        return AccountLookup.LookupAccountSidW(null, binary, name, ref nameLength, domain, ref domainLength, out int use) && use == SidTypeUser;
    }

    /// <summary>
    /// True when the SID is written exactly as Windows writes it (no number with noughts in front, which Windows would read as the same
    /// account): what the helper passes on is then the one spelling every later comparison uses.
    /// </summary>
    public static bool IsSpeltAsWindowsSpellsIt(string? sid)
    {
        if (sid is null) { return false; }
        try { return string.Equals(new SecurityIdentifier(sid).Value, sid, StringComparison.Ordinal); }
        catch (Exception e) when (e is ArgumentException or SystemException) { return false; }
    }

    /// <summary>
    /// True when the account is signed in at this PC now: one of Windows' sessions (the one at the screen, a remote desktop's, one a person
    /// switched away from) is that account's. An account whose password was only typed into Windows' approval prompt has no session of its
    /// own, and neither has the hidden account that approves under administrator protection; an account that is switched off cannot sign
    /// in. The sessions are asked of Windows (Microsoft Learn, "WTSEnumerateSessionsW function" and "WTSQuerySessionInformationW function",
    /// WTSUserName and WTSDomainName), within the same five seconds as the account's name; not known is false.
    /// </summary>
    public static bool IsSignedIn(string? sid) => IsSignedIn(sid, SessionAccounts, LookupWithin);

    internal static bool IsSignedIn(string? sid, Func<IReadOnlyList<string>> sessionAccounts, TimeSpan within)
    {
        if (!HasUserSidShape(sid)) { return false; }
        try
        {
            return TimeLimit.TryRun(() => sessionAccounts().Any(account => string.Equals(account, sid, StringComparison.OrdinalIgnoreCase)), within, CancellationToken.None, out bool found) && found;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }   // the sessions could not be read: not known
    }

    private const int SessionUserName = 5, SessionDomainName = 7;   // WTS_INFO_CLASS: WTSUserName, WTSDomainName (Microsoft Learn, "WTS_INFO_CLASS enumeration")

    /// <summary>The SID of the account of every session a person is signed in to. A session nobody is signed in to (the services' own, a sign-in screen) has no user name and is left out.</summary>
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
                catch (Exception e) when (e is IdentityNotMappedException or SystemException) { }   // Windows has no account by that name now: nobody the helper can name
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
        internal static extern bool LookupAccountSidW(string? systemName, byte[] sid, [Out] char[] name, ref uint nameLength, [Out] char[] domain, ref uint domainLength, out int use);
    }

    /// <summary>
    /// True when the account has the shape the helper acts for (S-1-5-21 and four numbers: a local, Microsoft or domain account), the first half of
    /// <see cref="IsRealUser(string?)"/>. The app asks it of its own account before Windows' approval prompt, so an account the helper would refuse is told so
    /// without a prompt for nothing (one rule, so the two can never differ).
    /// </summary>
    public static bool HasUserSidShape([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? sid) => sid is not null && UserSidShape().IsMatch(sid);

    [GeneratedRegex(@"^S-1-5-21(-[0-9]{1,10}){4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UserSidShape();
}

/// <summary>Asks Windows who is at the other end of a pipe (its process, the program's file and the account it runs as).</summary>
public sealed class WindowsPipePeers : IPipePeers
{
    private const uint QueryLimitedInformation = 0x1000, TokenQuery = 0x8;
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
        // The client is opened by id here and again in ClientOf; both refer to one process only if the id was not reused in between
        // (see ElevatedLauncher.IsTheHelper). The parent's id cannot be reused: the caller holds that process open.
        return NativeMethods.NtQueryInformationProcess(process, 0, out NativeMethods.ProcessBasicInformation basic, Marshal.SizeOf<NativeMethods.ProcessBasicInformation>(), out _) == 0
            && NativeMethods.GetProcessTimes(parent, out long parentBegan, out _, out _, out _)
            && NativeMethods.GetProcessTimes(process, out long began, out _, out _, out _)
            && IsChild(basic.ParentId, began, parentId, parentBegan);
    }

    /// <summary>
    /// True when <paramref name="namedParent"/> is <paramref name="parentId"/> and <paramref name="parentBegan"/> is no later than <paramref name="began"/>.
    /// Windows keeps only the parent's id and reuses ids once a process is gone, so the parent must also be the older process.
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

    /// <summary>The account a process runs as, from its token. Nothing is switched on to read it: the app runs as the helper's own account, whose token the helper can always read; a token that cannot be read as it stands (normally another account's) gives null, and the peer check fails closed.</summary>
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

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    }
}
