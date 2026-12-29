// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace Sgc.Core.Tests;

/// <summary>
/// A folder of the test's own, in the one folder all tests share, ".sgc-tests" in the user's profile (a known folder, never an
/// environment variable), removed when disposed. Not under AppData: a packaged (MSIX) host
/// redirects AppData\Local to a package folder, which the code under test rightly calls a link. Links inside it are removed as links, so
/// what they point to is never touched.
/// </summary>
/// <remarks>
/// Its name is the run's own and a number. While the run goes on it holds a file with its name and ".running", which Windows deletes when
/// the run ends, however it ends. So a folder without that file was left by a run that was stopped,
/// or by a test that failed with a file in it still open, and the next run removes it.
/// </remarks>
internal sealed class TestFolder : IDisposable
{
    private const string RunningEnd = ".running";
    private static readonly string Shared = System.IO.Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".sgc-tests");
    private static readonly string Run = Guid.NewGuid().ToString("N")[..12];
    private static readonly FileStream Running = Begin();   // never closed by us
    private static int _made;

    public TestFolder()
    {
        Assert.False(Running.SafeFileHandle.IsClosed);
        Path = System.IO.Path.Join(Shared, Run + "-" + Interlocked.Increment(ref _made).ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(Path);
    }

    private static FileStream Begin()
    {
        Directory.CreateDirectory(Shared);
        RemoveLeftovers(Shared);
        return MarkRunning(Shared, Run);
    }

    /// <summary>Says that a run goes on, for as long as the file is open. Comes before the run's first folder.</summary>
    internal static FileStream MarkRunning(string shared, string run) =>
        new(System.IO.Path.Join(shared, run + RunningEnd), FileMode.CreateNew, FileAccess.Write, FileShare.None,
            1, FileOptions.DeleteOnClose);

    /// <summary>Removes the folders of runs that go on no longer.</summary>
    internal static void RemoveLeftovers(string shared)
    {
        foreach (string file in Directory.GetFiles(shared, "*" + RunningEnd))
        {
            Try(() => File.Delete(file));   // left when the PC itself stopped; one that is held stays
        }
        foreach (DirectoryInfo folder in new DirectoryInfo(shared).GetDirectories())
        {
            if (Regex.Match(folder.Name, "^([0-9a-f]{12})-[0-9]+$") is { Success: true } name
                && !File.Exists(System.IO.Path.Join(shared, name.Groups[1].Value + RunningEnd)))
            {
                Try(() => Remove(folder));
            }
        }

        static void Try(Action remove)
        {
            try { remove(); }
            // in use, removed by another run just now, or left by an elevated run: another time
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The folder's full path.</summary>
    public string Path { get; }

    /// <summary>Path of a name (or a relative path) inside the folder.</summary>
    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    /// <summary>A new folder inside this one.</summary>
    public string MakeDirectory(params string[] parts)
    {
        string path = Combine(parts);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A new file inside this one, with text in it.</summary>
    public string MakeFile(string name, string text = "x")
    {
        string path = Combine(name);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(Path)) { Remove(new DirectoryInfo(Path)); }
    }

    private static void Remove(FileSystemInfo entry)
    {
        if (entry is not DirectoryInfo folder)
        {
            entry.Attributes = FileAttributes.Normal;
            entry.Delete();
            return;
        }
        if ((folder.Attributes & FileAttributes.ReparsePoint) == 0)
        {
            foreach (FileSystemInfo inside in folder.GetFileSystemInfos()) { Remove(inside); }
            folder.Attributes = FileAttributes.Directory;
        }
        Directory.Delete(folder.FullName, recursive: false);   // a link goes as a link
    }
}

/// <summary>What the test process is allowed to do, and links made without any help from the code under test.</summary>
internal static class Host
{
    public static readonly bool IsElevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>True when this account may make symbolic links (elevated, or Developer Mode).</summary>
    public static readonly bool CanMakeSymbolicLinks = ProbeSymbolicLinks();

    /// <summary>The current user's SID, as text.</summary>
    public static string CurrentUserSid => WindowsIdentity.GetCurrent().User!.Value;

    /// <summary>
    /// The SID of whoever is signed in to this process's session, from the sign-in screen's own record of it; null where there is none.
    /// Windows does not document that record, so only a test reads it: it is a second source to hold the documented calls against.
    /// </summary>
    public static readonly string? SessionAccount = ReadSessionAccount();

    private static string? ReadSessionAccount()
    {
        using System.Diagnostics.Process me = System.Diagnostics.Process.GetCurrentProcess();
        using RegistryKey? session =
            Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI\SessionData\"
                + me.SessionId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return session?.GetValue("LoggedOnUserSID") as string is { Length: > 0 } sid ? sid : null;
    }

    private static bool ProbeSymbolicLinks()
    {
        using TestFolder folder = new();
        try
        {
            File.CreateSymbolicLink(folder.Combine("link"), folder.MakeFile("target"));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A junction at <paramref name="link"/> pointing at <paramref name="target"/>.</summary>
    public static void MakeJunction(string link, string target)
    {
        Directory.CreateDirectory(link);
        byte[] substitute = Encoding.Unicode.GetBytes(@"\??\" + System.IO.Path.GetFullPath(target).TrimEnd('\\'));
        byte[] print = Encoding.Unicode.GetBytes(System.IO.Path.GetFullPath(target).TrimEnd('\\'));
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream))
        {
            writer.Write(0xA0000003u);                                   // IO_REPARSE_TAG_MOUNT_POINT
            writer.Write((ushort)(8 + substitute.Length + 2 + print.Length + 2));
            writer.Write((ushort)0);
            writer.Write((ushort)0);                                     // substitute name offset
            writer.Write((ushort)substitute.Length);
            writer.Write((ushort)(substitute.Length + 2));               // print name offset
            writer.Write((ushort)print.Length);
            writer.Write(substitute);
            writer.Write((ushort)0);
            writer.Write(print);
            writer.Write((ushort)0);
        }
        byte[] buffer = stream.ToArray();
        using SafeFileHandle handle = NativeMethods.CreateFileW(link, 0x40000000, 0, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
        // FSCTL_SET_REPARSE_POINT
        if (!NativeMethods.DeviceIoControl(handle, 0x000900A4, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    /// <summary>Gives an existing file a reparse tag no Windows program uses,
    /// through a handle that asks for nothing but its attributes.</summary>
    public static void SetReparseTag(string path)
    {
        // FILE_WRITE_ATTRIBUTES
        using SafeFileHandle handle = NativeMethods.CreateFileW(path, 0x00000100, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
        // REPARSE_GUID_DATA_BUFFER: tag, length, reserved, GUID, 4 bytes of data
        byte[] buffer = new byte[28];
        BitConverter.TryWriteBytes(buffer, 0x00001234u);
        buffer[4] = 4;
        Guid.NewGuid().TryWriteBytes(buffer.AsSpan(8));
        if (!NativeMethods.DeviceIoControl(handle, 0x000900A4, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    /// <summary>The 8.3 short form of an existing path, or the same path when the volume makes no short names.</summary>
    public static string ShortPath(string path)
    {
        char[] buffer = new char[1024];
        uint length = NativeMethods.GetShortPathNameW(path, buffer, (uint)buffer.Length);
        if (length == 0 || length >= buffer.Length) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
        return new string(buffer, 0, (int)length);
    }

    /// <summary>Holds a batch oplock on a file until disposed, answering no one who opens it meanwhile,
    /// as any account may with a file of its own.</summary>
    /// <param name="readHandle">A read and handle oplock through a handle that may only look at the file: opens get by it, a delete or a
    /// rename does not.</param>
    /// <param name="lookOnly">The batch oplock through a handle that may only look at the file, the most every account has on the helper's
    /// lock.</param>
    /// <param name="alone">The read and handle oplock through a handle that shares the file or folder with no one, so that an open would be
    /// refused for that too. A file is held for reading and writing, as the helper holds its locks.</param>
    public static IDisposable HoldOplock(string path, bool readHandle = false, bool lookOnly = false,
        bool alone = false) => new OplockHolder(path, readHandle, lookOnly, alone);

    /// <summary>Asks from a thread of its own that stays until the end:
    /// Windows takes a pending request away with the thread that made it.</summary>
    private sealed class OplockHolder : IDisposable
    {
        private readonly ManualResetEventSlim _held = new(), _letGo = new();
        private readonly Thread _thread;
        private int _error;

        public OplockHolder(string path, bool readHandle, bool lookOnly, bool alone)
        {
            _thread = new Thread(() => Hold(path, readHandle, lookOnly, alone)) { IsBackground = true };
            _thread.Start();
            _held.Wait();
            if (_error != 0) { throw new Win32Exception(_error); }
        }

        private void Hold(string path, bool readHandle, bool lookOnly, bool alone)
        {
            const uint ReadWrite = 0xC0000000, Read = 0x80000000, LookOnly = 0x00120080, Overlapped = 0x40000000,
                RequestBatchOplock = 0x00090008, RequestOplock = 0x00090240;
            const int AnswerBytes = 32;
            const int IoPending = 997;
            // never freed: Windows writes to it when the oplock ends
            IntPtr overlapped = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
            Marshal.StructureToPtr(new NativeOverlapped(), overlapped, false);
            IntPtr answer = Marshal.AllocHGlobal(AnswerBytes);   // never freed, for the same reason
            // REQUEST_OPLOCK_INPUT_BUFFER: version 1, 12 bytes, cache read and handle, a request
            byte[] ask = [1, 0, 12, 0, 3, 0, 0, 0, 1, 0, 0, 0];
            uint access = alone && Directory.Exists(path) ? Read : !alone && (readHandle || lookOnly) ? LookOnly : ReadWrite;
            using SafeFileHandle handle = NativeMethods.CreateFileW(path, access, alone ? 0u : 7u, IntPtr.Zero, 3,
                Overlapped | 0x02000000, IntPtr.Zero);
            int error = Marshal.GetLastWin32Error();
            if (!handle.IsInvalid)
            {
                bool done = readHandle
                    ? NativeMethods.DeviceIoControl(handle, RequestOplock, ask, (uint)ask.Length, answer, AnswerBytes, out _, overlapped)
                    : NativeMethods.DeviceIoControl(handle, RequestBatchOplock, [], 0, IntPtr.Zero, 0, out _, overlapped);
                error = Marshal.GetLastWin32Error();
                if (!done && error == IoPending) { error = 0; }   // granted: the request stays open until the oplock ends
            }
            _error = error;
            _held.Set();
            if (error == 0) { _letGo.Wait(); }
        }

        public void Dispose()
        {
            _letGo.Set();
            _thread.Join();
        }
    }

    /// <summary>Runs something as this account without its administrator rights, as any ordinary account.</summary>
    public static T WithoutAdministratorRights<T>(Func<T> run)
    {
        const uint DisableMaxPrivilege = 0x1;
        byte[] administrators = new byte[SecurityIdentifier.MaxBinaryLength];
        new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).GetBinaryForm(administrators, 0);
        GCHandle pin = GCHandle.Alloc(administrators, GCHandleType.Pinned);
        try
        {
            using WindowsIdentity me = WindowsIdentity.GetCurrent(TokenAccessLevels.MaximumAllowed);
            NativeMethods.SidAndAttributes[] off = [new() { Sid = pin.AddrOfPinnedObject() }];
            if (!NativeMethods.CreateRestrictedToken(me.AccessToken, DisableMaxPrivilege, 1, off, 0, IntPtr.Zero, 0, IntPtr.Zero,
                out SafeAccessTokenHandle token))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            using (token) { return WindowsIdentity.RunImpersonated(token, run); }
        }
        finally
        {
            pin.Free();
        }
    }

    /// <summary>A second name for an existing file.</summary>
    public static void MakeHardLink(string newName, string existing)
    {
        if (!NativeMethods.CreateHardLinkW(newName, existing, IntPtr.Zero)) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct SidAndAttributes
        {
            public IntPtr Sid;
            public uint Attributes;
        }

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateRestrictedToken(SafeAccessTokenHandle token, uint flags, uint offCount, SidAndAttributes[] off,
            uint privilegeCount, IntPtr privileges,
            uint restrictCount, IntPtr restrict, out SafeAccessTokenHandle made);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, uint inputLength, IntPtr output,
            uint outputLength, out uint returned, IntPtr overlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetShortPathNameW(string path, [Out] char[] buffer, uint length);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateHardLinkW(string newName, string existing, IntPtr security);
    }
}

/// <summary>A test that needs an elevated process; it is skipped (and says so) otherwise.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ElevatedFactAttribute : FactAttribute
{
    public ElevatedFactAttribute()
    {
        if (!Host.IsElevated) { Skip = "needs an elevated (administrator) process"; }
    }
}

/// <summary>A test that needs somebody signed in to this process's session;
/// skipped where Windows has no record of one (a service's session, a container).</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SignedInFactAttribute : FactAttribute
{
    public SignedInFactAttribute()
    {
        if (Host.SessionAccount is null) { Skip = "needs a session somebody is signed in to"; }
    }
}

/// <summary>A test of what happens without elevation; skipped when the process is elevated.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class NotElevatedFactAttribute : FactAttribute
{
    public NotElevatedFactAttribute()
    {
        if (Host.IsElevated) { Skip = "needs a process that is not elevated"; }
    }
}

/// <summary>A test that makes symbolic links; skipped when this account may not.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SymlinkFactAttribute : FactAttribute
{
    public SymlinkFactAttribute()
    {
        if (!Host.CanMakeSymbolicLinks) { Skip = "this account may not make symbolic links (needs elevation or Developer Mode)"; }
    }
}
