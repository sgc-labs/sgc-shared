// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core.Tests;

/// <summary>
/// A folder of the test's own, directly under the user's profile folder (a known folder, never an
/// environment variable), removed when disposed. Not under AppData: a packaged host (such as the Claude
/// desktop app) redirects AppData\Local to a package folder, which the code under test rightly calls a link. Links inside it are removed as links, so what
/// they point to is never touched.
/// </summary>
internal sealed class TestFolder : IDisposable
{
    static TestFolder()
    {
        // A run that was killed leaves its folder behind; a day is far longer than any run, so nothing live is touched.
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // (the old name of the library, Midway-Core-Tests-*, is swept too, so a PC that ran the older tests is left clean)
        foreach (string stale in new[] { "Sgc-Core-Tests-*", "Midway-Core-Tests-*" }.SelectMany(pattern => Directory.EnumerateDirectories(profile, pattern)))
        {
            try
            {
                if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(stale) > TimeSpan.FromDays(1)) { Remove(new DirectoryInfo(stale)); }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Not ours to remove (left by an elevated run): the next run, or the owner, can.
            }
        }
    }

    public TestFolder()
    {
        Path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Sgc-Core-Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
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

    private static void Remove(DirectoryInfo directory)
    {
        foreach (FileSystemInfo entry in directory.EnumerateFileSystemInfos())
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                if (entry is DirectoryInfo) { Directory.Delete(entry.FullName, recursive: false); }
                else { entry.Attributes = FileAttributes.Normal; entry.Delete(); }
            }
            else if (entry is DirectoryInfo child) { Remove(child); }
            else { entry.Attributes = FileAttributes.Normal; entry.Delete(); }
        }
        directory.Attributes = FileAttributes.Directory;
        directory.Delete();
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
        if (!NativeMethods.DeviceIoControl(handle, 0x000900A4, buffer, (uint)buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))   // FSCTL_SET_REPARSE_POINT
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

    /// <summary>A second name for an existing file.</summary>
    public static void MakeHardLink(string newName, string existing)
    {
        if (!NativeMethods.CreateHardLinkW(newName, existing, IntPtr.Zero)) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, uint inputLength, IntPtr output, uint outputLength, out uint returned, IntPtr overlapped);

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
