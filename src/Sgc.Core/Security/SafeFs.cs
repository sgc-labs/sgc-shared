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
/// File and folder work for code that runs elevated or as a service, on paths another account can change (security invariant 2). A path is
/// opened one name at a time from the drive root, each relative to its folder's handle, and a link (junction, symbolic link or mount point)
/// at any level is refused. So swapping a name for a link after a check changes nothing. A file with more than one name is refused.
/// <para>This file opens, makes and lists. The others are named for what they do; <c>SafeFs.Calls.cs</c> makes the calls that another
/// program could hold up.</para>
/// </summary>
public static partial class SafeFs
{
    private const uint ReadControl = 0x00020000, FileReadAttributes = 0x0080, Synchronize = 0x00100000;
    private const uint Meta = ReadControl | FileReadAttributes | Synchronize;
    // WRITE_DATA, APPEND_DATA, WRITE_ATTRIBUTES
    private const uint ListDirectory = 0x0001, ReadData = 0x0001, WriteData = 0x0002 | 0x0004 | 0x0100;
    private const uint ShareRead = 1, ShareWrite = 2, ShareDelete = 4, ShareAll = 7;
    private const uint FileOpen = 1, FileCreate = 2;
    private const uint OptionDirectory = 0x1, OptionNonDirectory = 0x40, OptionSynchronous = 0x20, OptionBackupIntent = 0x4000,
        OptionReparsePoint = 0x00200000, OptionCompleteIfOplocked = 0x100;
    private const int OplockBreakInProgress = 0x108;   // an NTSTATUS
    private const string NtPathPrefix = @"\??\";   // how the native call names a path of this PC
    private const uint ObjCaseInsensitive = 0x40;
    private const uint SecurityInformation = 1 | 2 | 4;   // OWNER | GROUP | DACL
    private const uint DeleteAccess = (uint)SafeAccess.Delete;
    private const int ListBufferBytes = 65536;
    private const int MaxNameLength = 255;
    private const int MaxDepth = 64;
    private const int PathNotFound = 3, OperationAborted = 995;

    /// <summary>
    /// Opens a full path one name at a time from the drive root, each relative to its folder's handle. A link at any level is refused.
    /// Local drives only.
    /// </summary>
    /// <remarks>
    /// Windows is then asked for the path of what was opened, and each name must be the one asked for, in any case. A name with "~" is let
    /// by, because it may be an 8.3 short name, which some programs give; one without "~" is refused. Which file it stands for is not
    /// checked: a caller that needs one certain file compares <see cref="SafeNode.FileId"/> or <see cref="RealPath"/>. A short name may not
    /// be one Windows chose: Microsoft's pages differ on whether an account that may delete a file may also set its short name.
    /// </remarks>
    /// <param name="path">The full path.</param>
    /// <param name="directory">True for a folder, false for a file.</param>
    /// <param name="access">What to open it for.</param>
    /// <param name="denyDelete">Keep anyone else from deleting or renaming it while it is open; they may still read and write.</param>
    /// <exception cref="UnsafePathException">A link, a hard-linked file, the wrong kind, a path off the local drives, or a name in it that
    /// is not a plain one.</exception>
    /// <exception cref="IOException">It cannot be opened (missing, or access denied).</exception>
    public static SafeNode OpenRoot(string path, bool directory, SafeAccess access = SafeAccess.None, bool denyDelete = false) =>
        OpenFromDrive(path, directory, access, denyDelete ? ShareRead | ShareWrite : ShareAll, null);

    /// <summary>
    /// <see cref="OpenRoot"/> for a folder's attributes and permissions alone. As with <see cref="OpenDriveRoot"/>, a program that holds the
    /// folder cannot stop it, and neither can a folder that nobody may list. The handle holds nothing.
    /// </summary>
    /// <param name="path">The folder's full path.</param>
    /// <exception cref="UnsafePathException">As for <see cref="OpenRoot"/>.</exception>
    /// <exception cref="IOException">It cannot be opened.</exception>
    public static SafeNode OpenRootForPermissions(string path)
    {
        SafeNode node = OpenFromDrive(path, null, SafeAccess.None, ShareAll, null);
        if (node.IsDirectory) { return node; }
        node.Dispose();
        throw new UnsafePathException($"{path} is not a folder; refused.");
    }

    /// <summary>
    /// Opens a drive's root for its attributes and permissions alone. Windows' sharing rules do not count such an open (MS-FSA, "Algorithm
    /// to Check Sharing Access"), so a program that holds the root cannot stop it. The handle cannot list the root, and holds nothing.
    /// </summary>
    /// <param name="drive">A letter, a colon and a backslash.</param>
    /// <exception cref="ArgumentException">Not a drive's root.</exception>
    /// <exception cref="UnsafePathException">Not a local drive, or a letter that stands for a folder.</exception>
    /// <exception cref="IOException">It cannot be opened.</exception>
    public static SafeNode OpenDriveRoot(string drive)
    {
        string full = FullPath(drive);
        if (full.Length != 3 || Path.GetPathRoot(full) != full)
        {
            throw new ArgumentException($"Not a drive's root: {drive}", nameof(drive));
        }
        if (NotLocalReason(full) is { } notLocal) { throw new UnsafePathException(notLocal); }
        return OpenDrive(full, true, Meta, ShareAll);
    }

    /// <summary>
    /// Opens a folder in a folder for its attributes and permissions alone, never following a link. As with <see cref="OpenDriveRoot"/>, a
    /// program that holds the folder cannot stop it. The handle cannot list the folder, and holds nothing.
    /// </summary>
    /// <param name="parent">The folder it is in.</param>
    /// <param name="name">Its name there.</param>
    /// <param name="toChange">Whether <see cref="SetSecurity"/> is to be used on it.</param>
    /// <exception cref="ArgumentException">The name is not a single plain name.</exception>
    /// <exception cref="UnsafePathException">It is a link, or a file.</exception>
    /// <exception cref="IOException">It cannot be opened.</exception>
    public static SafeNode OpenFolderForPermissions(SafeNode parent, string name, bool toChange = false) =>
        Child(parent, name, wantDirectory: true, Meta | (toChange ? (uint)SafeAccess.SetSecurity : 0u), FileOpen, null);

    /// <summary>
    /// What <see cref="AdminOnly.OpenChecked"/> lets others do with the last name while it is open. A file opened to be read is shared with
    /// no writer: one who opened it before its permissions were put right could still write.
    /// </summary>
    internal static uint CheckedShare(bool directory, SafeAccess access, bool denyDelete) =>
        ShareAll & ~(denyDelete ? ShareDelete : 0u) & ~(!directory && access == SafeAccess.Read ? ShareWrite : 0u);

    /// <summary>Shared with everyone, for a look only.</summary>
    internal const uint ShareWithAll = ShareAll;

    /// <summary>The one way a path is opened (<see cref="OpenRoot"/> and every check in <see cref="AdminOnly"/> come here).</summary>
    /// <param name="path">The full path.</param>
    /// <param name="directory">True for a folder, false for a file, null for either.</param>
    /// <param name="access">What to open the last name for.</param>
    /// <param name="lastShare">What others may do with the last name while it is open.</param>
    /// <param name="checkFolder">Given each folder above the last name, the drive root first, before the next name in it is opened. A
    /// reason ends the walk there. Null to check nothing but links.</param>
    /// <exception cref="UnsafePathException">As for <see cref="OpenRoot"/>, or with the reason <paramref name="checkFolder"/>
    /// gave.</exception>
    internal static SafeNode OpenFromDrive(string path, bool? directory, SafeAccess access, uint lastShare,
        Func<SafeNode, string, string?>? checkFolder)
    {
        string full = FullPath(path);
        string? notLocal = NotLocalReason(full);
        if (notLocal is not null) { throw new UnsafePathException(notLocal); }
        string drive = Path.GetPathRoot(full)!;   // "C:\": a full path that is not a network or device name always starts with one
        string[] names = full[drive.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        foreach (string name in names)
        {
            // Windows drops a space or a dot at the end of a name in a path, but not of a name opened on its own: the two could be
            // different files.
            if (!IsPlainName(name) || name[^1] is ' ' or '.')
            {
                throw new UnsafePathException($"{full} holds a name that is not a plain one; refused.");
            }
        }
        uint lastAccess = (uint)access | Meta | (directory == true ? ListDirectory : 0u);
        // Attributes only: anyone who may list the folder above can read them (MS-FSA, "Algorithm to Check Access to an Existing File"), so
        // a folder this account may read still opens below one it may not. Below two such folders it does not.
        uint folderAccess = FileReadAttributes | (checkFolder is null ? 0u : ReadControl);
        SafeNode node = names.Length == 0
            ? OpenDrive(drive, directory, lastAccess, lastShare)
            : OpenDrive(drive, true, folderAccess, ShareAll);
        try
        {
            string at = drive;
            for (int i = 0; i < names.Length; i++)
            {
                if (checkFolder?.Invoke(node, at) is { } reason) { throw new UnsafePathException(reason); }
                bool last = i == names.Length - 1;
                at = Path.Join(at, names[i]);
                SafeNode next = last
                    ? Accept(OpenStep(node, names[i], at, lastAccess, lastShare, OptionSynchronous), at, directory)
                    : StepInto(node, names[i], at, folderAccess, full);
                node.Dispose();
                node = next;
            }
            RequireSamePlace(node, full, names);
            return node;
        }
        catch
        {
            node.Dispose();
            throw;
        }
    }

    /// <summary>The full form of a path, from its text alone (<see cref="PathText.Full"/>).</summary>
    /// <exception cref="ArgumentException">Not a full path.</exception>
    internal static string FullPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return PathText.Full(path);
    }

    /// <summary>The root of a drive, by its letter. A letter that stands for a folder (made with subst) is refused.</summary>
    private static SafeNode OpenDrive(string drive, bool? directory, uint access, uint share)
    {
        SafeNode node = Accept(OpenByPath(drive, access, share), drive, directory);
        string? real = FinalPath(node.Handle);
        if (!string.Equals(real, drive, StringComparison.OrdinalIgnoreCase))
        {
            node.Dispose();
            throw new UnsafePathException($"{drive} leads to {real ?? "somewhere else"} (a substituted drive); refused.");
        }
        return node;
    }

    /// <summary>
    /// Opens a drive's root, the one open that starts from a path. The native call, because CreateFileW cannot ask for an answer at once.
    /// </summary>
    internal static SafeFileHandle OpenByPath(string path, uint access, uint share) =>
        NtOpen(NativeCall.OpenDrive, null, NtPathPrefix + path, access | Synchronize, FileOpen,
            OptionReparsePoint | OptionBackupIntent | OptionSynchronous, null, "open", share, path);

    /// <summary>
    /// A folder on the way to the last name. Not opened for waiting: OptionSynchronous needs a right the folder may not give.
    /// </summary>
    private static SafeNode StepInto(SafeNode parent, string name, string at, uint access, string full)
    {
        SafeNode node;
        try
        {
            node = Accept(OpenStep(parent, name, at, access, ShareAll, 0), at, null);
        }
        catch (UnsafePathException e)
        {
            throw new UnsafePathException($"{full} has a link above it: {e.Message}");
        }
        if (node.IsDirectory) { return node; }
        node.Dispose();
        // what Windows says of a path through a file
        throw new IOException($"Cannot open {full} (error {PathNotFound}).", new Win32Exception(PathNotFound));
    }

    private static SafeFileHandle OpenStep(SafeNode parent, string name, string at, uint access, uint share, uint options) =>
        NtOpenRelative(parent, name, access, FileOpen, OptionReparsePoint | OptionBackupIntent | options, null, "open", share, at);

    /// <summary>A second look once the last name is open (<see cref="IsSamePlace"/>).</summary>
    private static void RequireSamePlace(SafeNode node, string full, string[] names)
    {
        string? real = FinalPath(node.Handle);
        if (!IsSamePlace(real, Path.GetPathRoot(full)!, names))
        {
            throw new UnsafePathException($"{full} leads to {real ?? "somewhere else"}; refused.");
        }
    }

    /// <summary>
    /// Whether Windows' own path for what was opened is the one asked for. A name with "~" may be the short form of the real one.
    /// </summary>
    internal static bool IsSamePlace(string? real, string drive, string[] names)
    {
        if (real is null || !real.StartsWith(drive, StringComparison.OrdinalIgnoreCase)) { return false; }
        string[] realNames = real[drive.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return realNames.Length == names.Length
            && names.Zip(realNames)
                .All(pair => pair.First.Contains('~') || string.Equals(pair.First, pair.Second, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Opens a child by name relative to its parent's handle, never following a link.</summary>
    /// <param name="exclusive">Share it with no one. Fails while anyone else has it open.</param>
    /// <exception cref="ArgumentException">The name is not a single plain name.</exception>
    /// <exception cref="UnsafePathException">It is a link, a hard-linked file, or the wrong kind.</exception>
    public static SafeNode OpenChild(SafeNode parent, string name, bool directory,
        SafeAccess access = SafeAccess.None, bool exclusive = false) =>
        Child(parent, name, directory, (uint)access | Meta | (directory ? ListDirectory : 0u), FileOpen, null, exclusive ? 0u : ShareAll);

    /// <summary>
    /// Opens a file as a lock: shared with no one, and never to be read or written through this. So the holder of an oplock on it, whom
    /// Windows asks to let go first, cannot keep it from being taken.
    /// </summary>
    /// <exception cref="IOException">Someone has it open for its data (error 32), or it cannot be opened.</exception>
    /// <exception cref="UnsafePathException">It is a link, a hard-linked file, or a folder.</exception>
    internal static SafeNode OpenLock(SafeNode parent, string name) =>
        Child(parent, name, wantDirectory: false, (uint)SafeAccess.ReadWrite | Meta, FileOpen, null, share: 0u, holdOnly: true);

    /// <summary>
    /// Opens a child, never following a link, so that nobody can change, delete or rename it until this is closed. Others may read and
    /// start a file, and make and change files in a folder. Fails while anyone has the file open for writing.
    /// </summary>
    /// <exception cref="ArgumentException">The name is not a single plain name.</exception>
    /// <exception cref="UnsafePathException">It is a link, a hard-linked file, or the wrong kind.</exception>
    public static SafeNode HoldChild(SafeNode parent, string name, bool directory) =>
        Child(parent, name, directory, Meta | (directory ? ListDirectory : (uint)SafeAccess.Read), FileOpen, null,
            directory ? ShareRead | ShareWrite : ShareRead);

    /// <summary>False while a file cannot be opened for reading because it is in use; true for any other error.</summary>
    internal static bool IsFree(SafeNode folder, string name)
    {
        const int SharingViolation = 32;
        RequirePlainName(name);
        try
        {
            // never with backup intent: where the backup right is on, Windows then lets this past a program that shares the file with nobody
            NtOpen(NativeCall.OpenName, Live(folder), name, Meta | ReadData, FileOpen,
                OptionReparsePoint | OptionSynchronous | OptionNonDirectory, null, "open", ShareAll, name, tries: 0)
                .Dispose();
            return true;
        }
        catch (IOException e) { return e.InnerException is not Win32Exception { NativeErrorCode: SharingViolation or StillHeld }; }
    }

    /// <summary>The path Windows gives now for something held open, links resolved; null when it has none.</summary>
    public static string? RealPath(SafeNode node) => FinalPath(Live(node));

    /// <summary>
    /// Creates a child with its permissions set at creation, so it never exists with inherited ones. Fails if the name exists. Files are
    /// opened for reading and writing.
    /// </summary>
    /// <param name="securityDescriptor">The permissions (from <see cref="FromSddl"/>), or null to inherit them.</param>
    /// <param name="exclusive">True to share it with no one while it is open.</param>
    /// <param name="toRename">True for a file that <see cref="RenameChild(SafeNode, SafeNode, string, string, bool)"/> is to put in place
    /// through this handle.</param>
    public static SafeNode CreateChild(SafeNode parent, string name, bool directory, byte[]? securityDescriptor,
        bool exclusive = false, bool toRename = false) =>
        Child(parent, name, directory, Meta | (directory ? ListDirectory : (WriteData | ReadData)) | (toRename ? DeleteAccess : 0u),
            FileCreate, securityDescriptor, exclusive ? 0u : ShareAll);

    /// <summary>The names in a folder, each with its folder and link flags. Nothing is followed.</summary>
    public static IReadOnlyList<SafeEntry> ListChildren(SafeNode directory)
    {
        SafeFileHandle handle = Live(directory);
        if (!directory.IsDirectory) { throw new ArgumentException("Not a folder.", nameof(directory)); }
        List<SafeEntry> result = [];
        IntPtr buffer = Marshal.AllocHGlobal(ListBufferBytes);
        try
        {
            int infoClass = 11;   // FileIdBothDirectoryRestartInfo, then FileIdBothDirectoryInfo
            while (!Faults.Fails(NativeCall.List) && NativeMethods.GetFileInformationByHandleEx(handle, infoClass, buffer, ListBufferBytes))
            {
                infoClass = 10;
                int offset = 0;
                while (true)
                {
                    IntPtr entry = buffer + offset;
                    int next = Marshal.ReadInt32(entry, 0);
                    uint attributes = (uint)Marshal.ReadInt32(entry, 56);
                    int nameBytes = Marshal.ReadInt32(entry, 60);
                    string name = Marshal.PtrToStringUni(entry + 104, nameBytes / 2) ?? string.Empty;
                    if (name != "." && name != "..")
                    {
                        result.Add(new SafeEntry(name, (attributes & 0x10) != 0, (attributes & 0x400) != 0));
                    }
                    if (next == 0) { break; }
                    offset += next;
                }
            }
            int error = Marshal.GetLastWin32Error();
            // 18: no more files
            if (error != 18) { throw new IOException($"Cannot list a folder (error {error}).", new Win32Exception(error)); }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return result;
    }

    /// <summary>True when the exception says what was asked for is not there (SafeFs reports "not there" as Win32 error 2 or 3).</summary>
    public static bool IsNotThere(Exception e) =>
        e is FileNotFoundException or DirectoryNotFoundException
            or IOException { InnerException: System.ComponentModel.Win32Exception { NativeErrorCode: 2 or 3 } };

    /// <summary>
    /// A reason when the full path is a network name (\\server\share or \\?\...) or on a mapped network drive, otherwise null. Asked before
    /// anything opens the path, so the network is never touched for it.
    /// </summary>
    internal static string? NotLocalReason(string fullPath)
    {
        if (fullPath.StartsWith(@"\\", StringComparison.Ordinal)) { return $"{fullPath} is not on a local drive; refused."; }
        string? root = Path.GetPathRoot(fullPath);
        if (root is { Length: >= 2 } && char.IsAsciiLetter(root[0]) && root[1] == ':' && new DriveInfo(root).DriveType == DriveType.Network)
        {
            return $"{fullPath} is on a network drive, not a local one; refused.";
        }
        return null;
    }

    private static SafeFileHandle Live(SafeNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        ObjectDisposedException.ThrowIf(node.Handle.IsClosed, node);
        return node.Handle;
    }

    private static SafeFileHandle LiveFile(SafeNode node)
    {
        SafeFileHandle handle = Live(node);
        if (node.IsDirectory) { throw new ArgumentException("Not a file.", nameof(node)); }
        return handle;
    }

    /// <summary>Takes a freshly opened handle: refuses a link, the wrong kind, and a file with other names.</summary>
    private static SafeNode Accept(SafeFileHandle handle, string what, bool? wantDirectory)
    {
        NativeMethods.ByHandleFileInformation info = default;
        if (Faults.Fails(NativeCall.ReadKind) || !NativeMethods.GetFileInformationByHandle(handle, out info))
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new IOException($"Cannot read {what} (error {error}).", new Win32Exception(error));
        }
        bool isDirectory = (info.Attributes & 0x10) != 0;
        string? refusal = null;
        if ((info.Attributes & 0x400) != 0) { refusal = $"{what} is a link (junction or symbolic link); refused."; }
        else if (wantDirectory is { } want && isDirectory != want)
        {
            refusal = want ? $"{what} is not a folder." : $"{what} is a folder, not a file.";
        }
        else if (!isDirectory && info.Links > 1) { refusal = $"{what} is hard-linked elsewhere ({info.Links} names); refused."; }
        if (refusal is not null)
        {
            handle.Dispose();
            throw new UnsafePathException(refusal);
        }
        string id = info.Volume.ToString("x8", System.Globalization.CultureInfo.InvariantCulture) + ":"
            + info.IndexHigh.ToString("x8", System.Globalization.CultureInfo.InvariantCulture)
            + info.IndexLow.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        return new SafeNode(handle, isDirectory, info.Links, id);
    }

    private static string? FinalPath(SafeFileHandle handle)
    {
        if (Faults.Fails(NativeCall.ReadPath)) { return null; }
        char[] buffer = new char[512];
        uint length = NativeMethods.GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length >= buffer.Length)
        {
            buffer = new char[length + 1];
            length = NativeMethods.GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        }
        if (length == 0 || length >= buffer.Length) { return null; }
        string real = new(buffer, 0, (int)length);
        return real.StartsWith(@"\\?\", StringComparison.Ordinal) ? real[4..] : real;
    }

    private static void RequirePlainName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!IsPlainName(name)) { throw new ArgumentException($"Bad name: {name}", nameof(name)); }
    }

    private static bool IsPlainName(string name) =>
        name.Length is > 0 and <= MaxNameLength && name is not ("." or "..") && name.AsSpan().IndexOfAny('\\', '/', ':') < 0;

    private static SafeNode Child(SafeNode parent, string name, bool wantDirectory, uint access, uint disposition,
        byte[]? descriptor, uint share = ShareAll, bool holdOnly = false)
    {
        uint options = OptionReparsePoint | OptionBackupIntent | OptionSynchronous | (wantDirectory ? OptionDirectory : OptionNonDirectory);
        SafeFileHandle handle = NtOpenRelative(parent, name, access, disposition, options, descriptor,
            disposition == FileCreate ? "create" : "open", share, holdOnly: holdOnly);
        return Accept(handle, name, wantDirectory);
    }

    /// <summary>A child opened as it is (a link itself, never its target), for deleting it.</summary>
    private static SafeFileHandle OpenRaw(SafeNode parent, string name) =>
        NtOpenRelative(parent, name, DeleteAccess | Meta, FileOpen,
            OptionReparsePoint | OptionBackupIntent | OptionSynchronous, null, "open to delete");
}
