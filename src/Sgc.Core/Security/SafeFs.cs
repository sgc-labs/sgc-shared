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
/// ChappaaiSafeFs from tools\ChappaaiAdmin.ps1: file and folder work for code that runs elevated or as a
/// service, on paths another account can change (security invariant 2). A link (junction, symbolic
/// link or mount point) is never followed: a path is opened one name at a time from the
/// drive root down, each name relative to its folder's handle, and a link at any level is refused before
/// anything beyond it is opened; everything inside is opened the same way, so swapping a name for a link after a check changes nothing. A file with more
/// than one name is refused. Permissions are read and written through the handle (Windows does not
/// spread them to anything else), and a folder can be locked before anything inside it is opened.
/// </summary>
public static partial class SafeFs
{
    private const uint ReadControl = 0x00020000, FileReadAttributes = 0x0080, Synchronize = 0x00100000;
    private const uint Meta = ReadControl | FileReadAttributes | Synchronize;
    private const uint ListDirectory = 0x0001, ReadData = 0x0001, WriteData = 0x0002 | 0x0004 | 0x0100;   // WRITE_DATA, APPEND_DATA, WRITE_ATTRIBUTES
    private const uint ShareRead = 1, ShareWrite = 2, ShareDelete = 4, ShareAll = 7;
    private const uint FileOpen = 1, FileCreate = 2;
    private const uint OptionDirectory = 0x1, OptionNonDirectory = 0x40, OptionSynchronous = 0x20, OptionBackupIntent = 0x4000, OptionReparsePoint = 0x00200000, OptionCompleteIfOplocked = 0x100;
    private const int OplockBreakInProgress = 0x108;   // an NTSTATUS
    private const string NtPathPrefix = @"\??\";   // how the native call names a path of this PC
    private const uint ObjCaseInsensitive = 0x40;
    private const uint SecurityInformation = 1 | 2 | 4;   // OWNER | GROUP | DACL
    private const uint DeleteAccess = (uint)SafeAccess.Delete;
    private const int ListBufferBytes = 65536;
    private const int MaxNameLength = 255;
    private const int MaxDepth = 64;
    private const int PathNotFound = 3, OperationAborted = 995;

    /// <summary>How often a file or folder another program holds a lock on (an oplock) is tried again, and the wait between, in milliseconds: one second in all.</summary>
    internal const int HeldTries = 20, HeldWait = 50;

    /// <summary>ERROR_OPLOCK_BREAK_IN_PROGRESS: the error of every call here that was given up after that second. What a call waits for that long is a program that holds an oplock.</summary>
    internal const int StillHeld = 742;

    /// <summary>
    /// Turns on the Backup, Restore and TakeOwnership privileges for this process, so permissions can be
    /// read and set on things the account has no entry for. Elevated processes hold them (switched off).
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The process is not elevated.</exception>
    public static void EnablePrivileges() => Privileges.On();

    private static readonly string[] PrivilegeNames = ["SeBackupPrivilege", "SeRestorePrivilege", "SeTakeOwnershipPrivilege"];
    private static readonly PrivilegeSwitch Privileges = new(SetPrivileges);

    /// <summary>
    /// Turns the three privileges <see cref="EnablePrivileges"/> turned on off until the returned scope is disposed, then back on.
    /// A program started inside the scope (sc.exe, netsh.exe) gets the process's token as it is then, so it has no backup and
    /// restore rights, which skip permission checks on anything they open. Scopes may overlap, on any threads: the privileges
    /// stay off while any is open and come back when the last one closes. Does nothing if they were never switched on.
    /// </summary>
    public static IDisposable WithoutPrivileges() => Privileges.Off();

    /// <summary>
    /// The rule for the three privileges, apart from Windows so a test can follow it: on once asked for, and held off while any scope is open.
    /// </summary>
    /// <param name="set">Switches them on (true) or off.</param>
    internal sealed class PrivilegeSwitch(Action<bool> set)
    {
        private readonly object _lock = new();
        private bool _wanted;
        private int _held;

        public void On()
        {
            lock (_lock)
            {
                if (_held == 0) { set(true); }
                _wanted = true;
            }
        }

        public IDisposable Off()
        {
            lock (_lock)
            {
                if (!_wanted) { return new Scope(null); }
                if (_held == 0) { set(false); }
                _held++;
                return new Scope(this);
            }
        }

        private void Release()
        {
            lock (_lock)
            {
                if (--_held == 0) { set(true); }
            }
        }

        private sealed class Scope(PrivilegeSwitch? owner) : IDisposable
        {
            private PrivilegeSwitch? _owner = owner;

            public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release();
        }
    }

    private static void SetPrivileges(bool enable)
    {
        if (!NativeMethods.OpenProcessToken(NativeMethods.GetCurrentProcess(), 0x28, out IntPtr token))   // ADJUST_PRIVILEGES | QUERY
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        try
        {
            foreach (string name in PrivilegeNames)
            {
                if (!NativeMethods.LookupPrivilegeValueW(null, name, out long luid)) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
                NativeMethods.TokenPrivileges privileges = new() { Count = 1, LuidLow = (uint)(luid & 0xffffffff), LuidHigh = (int)(luid >> 32), Attributes = enable ? 2u : 0u };   // SE_PRIVILEGE_ENABLED, or off
                bool adjusted = NativeMethods.AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
                int error = Marshal.GetLastWin32Error();
                if (!adjusted || error != 0)   // 1300: the token does not hold it
                {
                    throw new UnauthorizedAccessException($"Cannot {(enable ? "enable" : "disable")} {name}: this needs administrator rights (is the process elevated?).");
                }
            }
        }
        finally
        {
            _ = NativeMethods.CloseHandle(token);
        }
    }

    /// <summary>
    /// Opens a full path one name at a time, from the drive root down: each name is opened relative to the handle of the folder
    /// above it, and a link at any level is refused before anything beyond it is opened. Local drives only.
    /// </summary>
    /// <remarks>
    /// Then Windows is asked for the path of what was opened, and each name in it must be the one asked for, in any case. That catches a name that only stands
    /// for another. A name with a "~" in it is let by, because it may be the 8.3 short form of the real one: a short name is another name for the same file or folder,
    /// not a link, and some programs give a path that way. Which file it stands for is not checked here: a caller that needs one certain file compares
    /// <see cref="SafeNode.FileId"/> or <see cref="RealPath"/>. Nor is a short name always one Windows chose: Microsoft's pages differ on whether an account that may
    /// delete a file may also set its short name. A short form without a "~" is refused. On a drive with short names switched off, a path with a "~" is only found
    /// if that is the real name, or the short name of a file made before that nobody has taken off since.
    /// </remarks>
    /// <param name="path">The full path.</param>
    /// <param name="directory">True for a folder, false for a file.</param>
    /// <param name="access">What to open it for.</param>
    /// <param name="denyDelete">Keep anyone else from deleting or renaming it while it is open; they may still read and write.</param>
    /// <exception cref="UnsafePathException">A link, a hard-linked file, the wrong kind, a path off the local drives, or a name in it that is not a plain one.</exception>
    /// <exception cref="IOException">It cannot be opened (missing, or access denied).</exception>
    public static SafeNode OpenRoot(string path, bool directory, SafeAccess access = SafeAccess.None, bool denyDelete = false) =>
        OpenFromDrive(path, directory, access, denyDelete ? ShareRead | ShareWrite : ShareAll, null);

    /// <summary>
    /// Opens a drive's root for its attributes and permissions alone, to judge it and to open what is in it from there. Windows' sharing rules do not count such
    /// an open (MS-FSA, "Algorithm to Check Sharing Access"), so a program that holds the root, as one may on a drive that lets everyone change its root, cannot
    /// keep it from being opened. What is in it cannot be listed through this handle, and nothing is held by it.
    /// </summary>
    /// <param name="drive">A letter, a colon and a backslash.</param>
    /// <exception cref="ArgumentException">Not a drive's root.</exception>
    /// <exception cref="UnsafePathException">Not a local drive, or a letter that stands for a folder.</exception>
    /// <exception cref="IOException">It cannot be opened.</exception>
    public static SafeNode OpenDriveRoot(string drive)
    {
        string full = FullPath(drive);
        if (full.Length != 3 || Path.GetPathRoot(full) != full) { throw new ArgumentException($"Not a drive's root: {drive}", nameof(drive)); }
        if (NotLocalReason(full) is { } notLocal) { throw new UnsafePathException(notLocal); }
        return OpenDrive(full, true, Meta, ShareAll);
    }

    /// <summary>
    /// Opens a folder in a folder for its attributes and permissions alone, never following a link: to judge it, with <paramref name="toChange"/> to give it others, and to
    /// open by name what is in it. As for a drive's root (<see cref="OpenDriveRoot"/>), a program that holds the folder for itself alone cannot keep it from being
    /// opened so. What is in it cannot be listed through this handle, and nothing is held by it.
    /// </summary>
    /// <param name="parent">The folder it is in.</param>
    /// <param name="name">Its name there.</param>
    /// <param name="toChange">Whether <see cref="SetSecurity"/> is to be used on it.</param>
    /// <exception cref="ArgumentException">The name is not a single plain name.</exception>
    /// <exception cref="UnsafePathException">It is a link, or a file.</exception>
    /// <exception cref="IOException">It cannot be opened.</exception>
    public static SafeNode OpenFolderForPermissions(SafeNode parent, string name, bool toChange = false) =>
        Child(parent, name, wantDirectory: true, Meta | (toChange ? (uint)SafeAccess.SetSecurity : 0u), FileOpen, null);

    /// <summary>What <see cref="AdminOnly.OpenChecked"/> lets others do with the last name while it is open. A file opened to be read is shared with no
    /// writer: one who opened it before its permissions were put right could still write, and then the open is refused.</summary>
    internal static uint CheckedShare(bool directory, SafeAccess access, bool denyDelete) =>
        ShareAll & ~(denyDelete ? ShareDelete : 0u) & ~(!directory && access == SafeAccess.Read ? ShareWrite : 0u);

    /// <summary>Shared with everyone, for a look only.</summary>
    internal const uint ShareWithAll = ShareAll;

    /// <summary>
    /// The one way a path is opened (<see cref="OpenRoot"/> and every check in <see cref="AdminOnly"/> come here).
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <param name="directory">True for a folder, false for a file, null for whichever it is.</param>
    /// <param name="access">What to open the last name for.</param>
    /// <param name="lastShare">What others may do with the last name while it is open.</param>
    /// <param name="checkFolder">Given each folder above the last name (its handle and its path), the drive root first, before the next name
    /// in it is opened. A reason ends the walk there. Null to check nothing but links.</param>
    /// <exception cref="UnsafePathException">As for <see cref="OpenRoot"/>, or with the reason <paramref name="checkFolder"/> gave.</exception>
    internal static SafeNode OpenFromDrive(string path, bool? directory, SafeAccess access, uint lastShare, Func<SafeNode, string, string?>? checkFolder)
    {
        string full = FullPath(path);
        string? notLocal = NotLocalReason(full);
        if (notLocal is not null) { throw new UnsafePathException(notLocal); }
        string drive = Path.GetPathRoot(full)!;   // "C:\": a full path that is not a network or device name always starts with one
        string[] names = full[drive.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        foreach (string name in names)
        {
            // Windows drops a space or a dot at the end of a name in a path but not in a name opened on its own, so the two could be different files.
            if (!IsPlainName(name) || name[^1] is ' ' or '.') { throw new UnsafePathException($"{full} holds a name that is not a plain one; refused."); }
        }
        uint lastAccess = (uint)access | Meta | (directory == true ? ListDirectory : 0u);
        // A folder on the way is asked for its attributes only, and its permissions when they are checked. Windows lets anyone who may list the
        // folder above read its attributes (Microsoft Learn, MS-FSA, "Algorithm to Check Access to an Existing File"), so a folder this account may read
        // still opens below one it may not. Below two such folders, one in the other, it does not.
        uint folderAccess = FileReadAttributes | (checkFolder is null ? 0u : ReadControl);
        SafeNode node = names.Length == 0 ? OpenDrive(drive, directory, lastAccess, lastShare) : OpenDrive(drive, true, folderAccess, ShareAll);
        try
        {
            string at = drive;
            for (int i = 0; i < names.Length; i++)
            {
                if (checkFolder?.Invoke(node, at) is { } reason) { throw new UnsafePathException(reason); }
                bool last = i == names.Length - 1;
                at = Path.Join(at, names[i]);
                SafeNode next = last ? Accept(OpenStep(node, names[i], at, lastAccess, lastShare, OptionSynchronous), at, directory) : StepInto(node, names[i], at, folderAccess, full);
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

    /// <summary>The one open that starts from a path and not from a folder's handle, for the root of a drive. The native call, because CreateFileW has no way to ask for an answer at once.</summary>
    internal static SafeFileHandle OpenByPath(string path, uint access, uint share) =>
        NtOpen(NativeCall.OpenDrive, null, NtPathPrefix + path, access | Synchronize, FileOpen, OptionReparsePoint | OptionBackupIntent | OptionSynchronous, null, "open", share, path);

    /// <summary>A folder on the way to the last name. Its handle is only looked at and opened from, so it is not opened for waiting (OptionSynchronous needs a right the folder may not give).</summary>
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
        throw new IOException($"Cannot open {full} (error {PathNotFound}).", new Win32Exception(PathNotFound));   // what Windows says of a path through a file
    }

    private static SafeFileHandle OpenStep(SafeNode parent, string name, string at, uint access, uint share, uint options) =>
        NtOpenRelative(parent, name, access, FileOpen, OptionReparsePoint | OptionBackupIntent | options, null, "open", share, at);

    /// <summary>A second look once the last name is open (<see cref="IsSamePlace"/>).</summary>
    private static void RequireSamePlace(SafeNode node, string full, string[] names)
    {
        string? real = FinalPath(node.Handle);
        if (!IsSamePlace(real, Path.GetPathRoot(full)!, names)) { throw new UnsafePathException($"{full} leads to {real ?? "somewhere else"}; refused."); }
    }

    /// <summary>Whether Windows' own path for what was opened is the one asked for, name by name. A name asked for with "~" in it may be the short form of the real one.</summary>
    internal static bool IsSamePlace(string? real, string drive, string[] names)
    {
        if (real is null || !real.StartsWith(drive, StringComparison.OrdinalIgnoreCase)) { return false; }
        string[] realNames = real[drive.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return realNames.Length == names.Length
            && names.Zip(realNames).All(pair => pair.First.Contains('~') || string.Equals(pair.First, pair.Second, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Opens a child by name relative to its parent's handle, never following a link.</summary>
    /// <param name="exclusive">True to share it with no one: fails while anyone else has it open, and keeps others out while it is open.</param>
    /// <exception cref="ArgumentException">The name is not a single plain name.</exception>
    /// <exception cref="UnsafePathException">It is a link, a hard-linked file, or the wrong kind.</exception>
    public static SafeNode OpenChild(SafeNode parent, string name, bool directory, SafeAccess access = SafeAccess.None, bool exclusive = false) =>
        Child(parent, name, directory, (uint)access | Meta | (directory ? ListDirectory : 0u), FileOpen, null, exclusive ? 0u : ShareAll);

    /// <summary>
    /// Opens a child, never following a link, so that nobody can change, delete or rename it until this is closed. A file is opened for reading and others may
    /// read and start it too; in a folder others may still make and change files. Fails while anyone has the file open for writing.
    /// </summary>
    /// <exception cref="ArgumentException">The name is not a single plain name.</exception>
    /// <exception cref="UnsafePathException">It is a link, a hard-linked file, or the wrong kind.</exception>
    public static SafeNode HoldChild(SafeNode parent, string name, bool directory) =>
        Child(parent, name, directory, Meta | (directory ? ListDirectory : (uint)SafeAccess.Read), FileOpen, null, directory ? ShareRead | ShareWrite : ShareRead);

    /// <summary>False while a file cannot be opened for reading because it is in use; true for any other error.</summary>
    internal static bool IsFree(SafeNode folder, string name)
    {
        const int SharingViolation = 32;
        RequirePlainName(name);
        try
        {
            NtOpen(NativeCall.OpenName, Live(folder), name, Meta | ReadData, FileOpen, OptionReparsePoint | OptionBackupIntent | OptionSynchronous | OptionNonDirectory, null, "open", ShareAll, name, tries: 0).Dispose();
            return true;
        }
        catch (IOException e) { return e.InnerException is not Win32Exception { NativeErrorCode: SharingViolation or StillHeld }; }
    }

    /// <summary>The path Windows gives now for something held open, links resolved; null when it has none.</summary>
    public static string? RealPath(SafeNode node) => FinalPath(Live(node));

    /// <summary>
    /// Creates a child with its permissions set at creation, so it never exists with inherited ones.
    /// Fails if the name exists. Files are opened for reading and writing.
    /// </summary>
    /// <param name="securityDescriptor">The permissions (from <see cref="FromSddl"/>), or null to inherit them.</param>
    /// <param name="exclusive">True to share it with no one while it is open.</param>
    /// <param name="toRename">True for a file that <see cref="RenameChild(SafeNode, SafeNode, string, string, bool)"/> is to put in place through this handle.</param>
    public static SafeNode CreateChild(SafeNode parent, string name, bool directory, byte[]? securityDescriptor, bool exclusive = false, bool toRename = false) =>
        Child(parent, name, directory, Meta | (directory ? ListDirectory : (WriteData | ReadData)) | (toRename ? DeleteAccess : 0u), FileCreate, securityDescriptor, exclusive ? 0u : ShareAll);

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
                    if (name != "." && name != "..") { result.Add(new SafeEntry(name, (attributes & 0x10) != 0, (attributes & 0x400) != 0)); }
                    if (next == 0) { break; }
                    offset += next;
                }
            }
            int error = Marshal.GetLastWin32Error();
            if (error != 18) { throw new IOException($"Cannot list a folder (error {error}).", new Win32Exception(error)); }   // 18: no more files
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return result;
    }

    /// <summary>
    /// A folder's contents, and with <paramref name="includeSelf"/> the folder, deleted through handles.
    /// A link inside is deleted as a link and what it points to is never touched; read-only files go too.
    /// The folder must have been opened with <see cref="SafeAccess.Delete"/>.
    /// </summary>
    /// <remarks>
    /// Done with an explicit stack of open folders, never by calling itself, so a tree of any depth cannot overflow the stack of an elevated process,
    /// and a proxy that nests folders deeper than the old limit cannot make a removal fail for ever. A path cannot pass 32,767 characters, so no tree
    /// is deeper than about 16,000 folders; one reported deeper than <see cref="MostDeleteDepth"/> is refused as not a real folder tree.
    /// </remarks>
    /// <exception cref="IOException">The tree is more than 20,000 folders deep.</exception>
    public static void DeleteTree(SafeNode directory, bool includeSelf)
    {
        // Each open folder is on the stack with the names inside it and how many have been dealt with; a folder is marked deleted when it has no names left.
        Stack<(SafeNode Node, IReadOnlyList<SafeEntry> Entries, int Next, bool Owned)> stack = new();
        stack.Push((directory, ListChildren(directory), 0, false));
        try
        {
            while (stack.Count > 0)
            {
                (SafeNode node, IReadOnlyList<SafeEntry> entries, int next, bool owned) = stack.Pop();
                if (next < entries.Count)
                {
                    stack.Push((node, entries, next + 1, owned));
                    SafeEntry entry = entries[next];
                    if (entry.IsDirectory && !entry.IsLink)
                    {
                        if (stack.Count > MostDeleteDepth) { throw new IOException($"A folder is more than {MostDeleteDepth} levels deep; refused."); }
                        SafeNode child = Child(node, entry.Name, true, Meta | ListDirectory | DeleteAccess, FileOpen, null);
                        try { stack.Push((child, ListChildren(child), 0, true)); }   // owned: closed when it has been dealt with
                        catch
                        {
                            child.Dispose();
                            throw;
                        }
                    }
                    else
                    {
                        using SafeFileHandle handle = OpenRaw(node, entry.Name);
                        MarkDeleted(handle, entry.Name);
                    }
                    continue;
                }
                if (owned)
                {
                    try { MarkDeleted(Live(node), "the folder"); }
                    finally { node.Dispose(); }   // closing it is what removes it
                }
                else if (includeSelf) { MarkDeleted(Live(node), "the folder"); }
            }
        }
        finally
        {
            while (stack.Count > 0)
            {
                (SafeNode node, _, _, bool owned) = stack.Pop();
                if (owned) { node.Dispose(); }
            }
        }
    }

    /// <summary>The most folders <see cref="DeleteTree"/> will hold open at once.</summary>
    internal const int MostDeleteDepth = 20000;

    /// <summary>One name in a folder deleted as it is: a link is deleted as a link, a folder must be empty.</summary>
    /// <param name="parent">The folder.</param>
    /// <param name="name">The name in it.</param>
    /// <param name="evenRunning">False to refuse a program that is running. When true, one with no other name was still refused when tried (Windows 11, December 2026). Where only the classic delete works, that is so for false as well.</param>
    public static void DeleteChild(SafeNode parent, string name, bool evenRunning = true)
    {
        using SafeFileHandle handle = OpenRaw(parent, name);
        MarkDeleted(handle, name, evenRunning);
    }

    /// <summary>
    /// Renames a file to another name in the same folder in one step on disk, both names relative to the folder's handle.
    /// The file must not be a link or have other names. A file at the new name is replaced only with
    /// <paramref name="replace"/>, and is never followed if it is a link. The file is the one at that name now: for one just written, use the other
    /// <see cref="RenameChild(SafeNode, SafeNode, string, string, bool)"/>.
    /// </summary>
    /// <exception cref="IOException">Nothing was renamed: the file is missing, held by another program, or the new name is taken by a running program or while <paramref name="replace"/> is false.</exception>
    /// <exception cref="RenameNotConfirmedException">It was renamed, but what is at the new name could not be confirmed.</exception>
    public static void RenameChild(SafeNode parent, string from, string to, bool replace)
    {
        RequirePlainName(to);
        using SafeNode file = Child(parent, from, false, DeleteAccess | Meta, FileOpen, null);
        Rename(parent, file, from, to, replace);
    }

    /// <summary>
    /// Renames a file that is held open, through its own handle, so what gets the new name is the file that was written and read back through that handle and never
    /// another one put at its name since. Otherwise as the other <see cref="RenameChild(SafeNode, string, string, bool)"/>.
    /// </summary>
    /// <param name="parent">The folder.</param>
    /// <param name="file">The file, made with <c>toRename</c> (<see cref="CreateChild"/>). It stays open, and until the caller closes it a program that opens
    /// it at its new name to read, change or start it is refused, unless it shares it for reading, writing and deleting (with <c>exclusive</c>, even then): close it
    /// before anything is told to read or start it.
    /// Made with <c>exclusive</c>, nobody can have written its content meanwhile; what else an account may do to it is up to its permissions.</param>
    /// <param name="from">Its name in the folder.</param>
    /// <param name="to">Its new name there.</param>
    /// <param name="replace">Whether a file at the new name is replaced.</param>
    /// <exception cref="UnsafePathException">What is at <paramref name="from"/> is not this file. Nothing was renamed.</exception>
    /// <exception cref="IOException">Nothing was renamed: the new name is taken, in use (32, or <see cref="StillHeld"/> after about a second), or a folder or a read-only
    /// file (5, as for one in use that may be closed soon); or the file was not made for this (5).</exception>
    /// <exception cref="RenameNotConfirmedException">It was renamed, but what is at the new name could not be confirmed.</exception>
    public static void RenameChild(SafeNode parent, SafeNode file, string from, string to, bool replace)
    {
        RequirePlainName(to);
        _ = LiveFile(file);
        try
        {
            // Opened as whatever it is: a link or a folder is then refused as one.
            using SafeNode there = Accept(NtOpenRelative(parent, from, Meta, FileOpen, OptionReparsePoint | OptionBackupIntent | OptionSynchronous, null, "open"), from, false);
            if (there.FileId != file.FileId) { throw new UnsafePathException($"{from} is not the file that was written; refused."); }
        }
        catch (IOException e) when (IsNotThere(e))
        {
            throw new UnsafePathException($"{from} is no longer there; refused.", e);
        }
        Rename(parent, file, from, to, replace);
    }

    private static void Rename(SafeNode parent, SafeNode file, string from, string to, bool replace)
    {
        SafeFileHandle folder = Live(parent);
        // The new name is relative to the folder's handle (RootDirectory), so no path is looked up again:
        // a folder swapped for a link, or renamed, after opening changes nothing.
        // A file or link already at that name is replaced as it is, never followed.
        bool added = false;
        try
        {
            folder.DangerousAddRef(ref added);
            byte[] information = RenameInformation(folder.DangerousGetHandle(), to, replace);
            int error = WithoutWaiting(() => Faults.Fails(NativeCall.Rename) ? Faults.Status()
                : NativeMethods.NtSetInformationFile(file.Handle, out _, information, (uint)information.Length, 10), givesStatus: true);   // FileRenameInformation
            if (error != 0)
            {
                throw new IOException($"Cannot rename {from} (error {error}).", new Win32Exception(error));
            }
        }
        finally
        {
            if (added) { folder.DangerousRelease(); }
        }
        // What is at the new name now is the file that was moved, not something else a path could have led to.
        try
        {
            using SafeNode moved = OpenChild(parent, to, directory: false);
            if (moved.FileId == file.FileId) { return; }
        }
        catch (IOException e)
        {
            throw new RenameNotConfirmedException($"{from} was renamed to {to}, but that could not be confirmed: {e.Message}", e);
        }
        throw new RenameNotConfirmedException($"{from} was renamed to {to}, but another file is there now.");
    }

    /// <summary>What Windows is given for a rename: the declared structure, as this process lays it out, and the name written over its last field. The size is the one Windows asks for
    /// (Microsoft Learn, FILE_RENAME_INFORMATION): the whole structure and the name.</summary>
    internal static byte[] RenameInformation(IntPtr folder, string to, bool replace)
    {
        byte[] name = System.Text.Encoding.Unicode.GetBytes(to);
        NativeMethods.FileRenameInformation head = new() { ReplaceIfExists = replace ? 1u : 0u, RootDirectory = folder, FileNameLength = (uint)name.Length };
        byte[] information = new byte[Marshal.SizeOf<NativeMethods.FileRenameInformation>() + name.Length];
        MemoryMarshal.Write(information, in head);
        name.CopyTo(information, (int)Marshal.OffsetOf<NativeMethods.FileRenameInformation>(nameof(head.FileName)));
        return information;
    }

    /// <summary>The owner, group and permissions as a self-relative security descriptor.</summary>
    /// <exception cref="IOException">Windows would not give them; the inner <see cref="Win32Exception"/> says why.</exception>
    public static byte[] GetSecurity(SafeNode node)
    {
        SafeFileHandle handle = Live(node);
        return ReadSecurity((byte[]? buffer, uint length, out uint needed) =>
        {
            needed = 0;
            return !Faults.Fails(NativeCall.ReadSecurity) && NativeMethods.GetKernelObjectSecurity(handle, SecurityInformation, buffer, length, out needed);
        });
    }

    /// <summary>One GetKernelObjectSecurity call on a handle (replaceable in tests).</summary>
    internal delegate bool SecurityRead(byte[]? buffer, uint length, out uint needed);

    /// <summary>How many times the read is tried while the permissions keep growing between sizing the buffer and reading into it.</summary>
    internal const int SecurityReadTries = 3;

    /// <summary>Sizes the buffer, then reads. The permissions can change in between, so error 122 (buffer too small)
    /// sizes it again, up to <see cref="SecurityReadTries"/> tries in all.</summary>
    internal static byte[] ReadSecurity(SecurityRead read)
    {
        const int InsufficientBuffer = 122;
        for (int attempt = 1; ; attempt++)
        {
            _ = read(null, 0, out uint needed);
            if (needed == 0) { throw CannotReadSecurity(Marshal.GetLastPInvokeError()); }
            byte[] descriptor = new byte[needed];
            if (read(descriptor, needed, out _)) { return descriptor; }
            int error = Marshal.GetLastPInvokeError();
            if (error != InsufficientBuffer || attempt == SecurityReadTries) { throw CannotReadSecurity(error); }
        }
    }

    private static IOException CannotReadSecurity(int error) => new($"Cannot read permissions (error {error}).", new Win32Exception(error));

    /// <summary>Sets the owner, group and permissions. The node must have been opened with <see cref="SafeAccess.SetSecurity"/>.</summary>
    public static void SetSecurity(SafeNode node, byte[] descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (descriptor.Length < 4) { throw new ArgumentException("Not a security descriptor.", nameof(descriptor)); }
        // Windows keeps a DACL's "auto-inherited" flag (0x0400) only when the write asks for it (0x0100):
        // without this an undo is not byte-exact (measured 29 Nov 2026).
        byte[] copy = (byte[])descriptor.Clone();
        ushort control = BitConverter.ToUInt16(copy, 2);
        if ((control & 0x0400) != 0)
        {
            control |= 0x0100;
            copy[2] = (byte)(control & 0xff);
            copy[3] = (byte)(control >> 8);
        }
        SafeFileHandle handle = Live(node);
        int error = WithoutWaiting(() => !Faults.Fails(NativeCall.SetSecurity) && NativeMethods.SetKernelObjectSecurity(handle, SecurityInformation, copy) ? 0 : Marshal.GetLastWin32Error());
        if (error != 0) { throw new IOException($"Cannot set permissions (error {error}).", new Win32Exception(error)); }
    }

    /// <summary>
    /// Sets permissions on a node and everything inside it (Set-SafeTreeCore): parent first, so a folder is
    /// locked before anything inside it is opened, and each object through its own handle. A link inside is
    /// refused. The root must have been opened with <see cref="SafeAccess.SetSecurity"/>.
    /// </summary>
    /// <param name="root">The node to start from.</param>
    /// <param name="rootName">The root's path, for messages only.</param>
    /// <param name="sddlFor">The SDDL for (path relative to the root, "" for the root; is a folder).</param>
    /// <exception cref="IOException">The tree is more than 64 folders deep.</exception>
    public static void SetSecurityTree(SafeNode root, string rootName, Func<string, bool, string> sddlFor)
    {
        ArgumentNullException.ThrowIfNull(sddlFor);
        Walk(root, string.Empty, 0);

        void Walk(SafeNode node, string relative, int depth)
        {
            if (depth > MaxDepth) { throw new IOException($"A folder is more than {MaxDepth} levels deep; refused."); }
            SetSecurity(node, FromSddl(sddlFor(relative, node.IsDirectory)));
            if (!node.IsDirectory) { return; }
            foreach (SafeEntry entry in ListChildren(node))
            {
                string childRelative = relative.Length == 0 ? entry.Name : relative + "\\" + entry.Name;
                if (entry.IsLink) { throw new UnsafePathException($"{Path.Join(rootName, childRelative)} is a link; refused."); }
                using SafeNode child = Child(node, entry.Name, entry.IsDirectory, (uint)SafeAccess.SetSecurity | Meta | (entry.IsDirectory ? ListDirectory : 0u), FileOpen, null);
                Walk(child, childRelative, depth + 1);
            }
        }
    }

    /// <summary>A binary security descriptor from SDDL text.</summary>
    public static byte[] FromSddl(string sddl)
    {
        ArgumentException.ThrowIfNullOrEmpty(sddl);
        if (!NativeMethods.ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out IntPtr descriptor, out uint length))
        {
            throw new ArgumentException($"Bad SDDL {sddl}", nameof(sddl), new Win32Exception(Marshal.GetLastWin32Error()));
        }
        try
        {
            byte[] bytes = new byte[length];
            Marshal.Copy(descriptor, bytes, 0, (int)length);
            return bytes;
        }
        finally
        {
            _ = NativeMethods.LocalFree(descriptor);
        }
    }

    /// <summary>SDDL text for a binary security descriptor (owner, group and permissions).</summary>
    public static string ToSddl(byte[] descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (!NativeMethods.ConvertSecurityDescriptorToStringSecurityDescriptorW(descriptor, 1, SecurityInformation, out IntPtr text, out _))
        {
            throw new ArgumentException("Cannot convert the permissions.", nameof(descriptor), new Win32Exception(Marshal.GetLastWin32Error()));
        }
        try
        {
            return Marshal.PtrToStringUni(text) ?? string.Empty;
        }
        finally
        {
            _ = NativeMethods.LocalFree(text);
        }
    }

    /// <summary>A file's whole content through its handle; it must have been opened with <see cref="SafeAccess.Read"/> or <see cref="SafeAccess.ReadWrite"/>.</summary>
    /// <exception cref="IOException">The file is over <paramref name="maxBytes"/>.</exception>
    public static byte[] ReadAll(SafeNode file, int maxBytes)
    {
        SafeFileHandle handle = LiveFile(file);
        long length = RandomAccess.GetLength(handle);
        if (length > maxBytes) { throw new IOException($"File over {maxBytes} bytes; refused."); }
        byte[] bytes = new byte[length];
        int got = 0;
        while (got < bytes.Length)
        {
            int read = RandomAccess.Read(handle, bytes.AsSpan(got), got);
            if (read <= 0) { break; }
            got += read;
        }
        return got == bytes.Length ? bytes : bytes[..got];
    }

    /// <summary>The first bytes of a file (at most <paramref name="count"/>, fewer when the file is shorter) through its handle, however big the file is; it must have been opened with <see cref="SafeAccess.Read"/> or <see cref="SafeAccess.ReadWrite"/>.</summary>
    public static byte[] ReadHead(SafeNode file, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        SafeFileHandle handle = LiveFile(file);
        byte[] bytes = new byte[(int)Math.Min(count, RandomAccess.GetLength(handle))];
        int got = 0;
        while (got < bytes.Length)
        {
            int read = RandomAccess.Read(handle, bytes.AsSpan(got), got);
            if (read <= 0) { break; }
            got += read;
        }
        return got == bytes.Length ? bytes : bytes[..got];
    }

    /// <summary>Replaces a file's whole content through its handle and flushes it to disk; it must have been opened with <see cref="SafeAccess.ReadWrite"/>.</summary>
    public static void ReplaceAll(SafeNode file, ReadOnlySpan<byte> data)
    {
        // Overwrite, then cut to length; never empty first. A kill, power loss or full disk in between
        // leaves the new start (perhaps with the old end), not an empty or short file.
        SafeFileHandle handle = LiveFile(file);
        RandomAccess.Write(handle, data, 0);
        RandomAccess.SetLength(handle, data.Length);
        RandomAccess.FlushToDisk(handle);
    }

    /// <summary>True when the exception says what was asked for is not there (SafeFs reports "not there" as Win32 error 2 or 3).</summary>
    public static bool IsNotThere(Exception e) =>
        e is FileNotFoundException or DirectoryNotFoundException or IOException { InnerException: System.ComponentModel.Win32Exception { NativeErrorCode: 2 or 3 } };

    /// <summary>
    /// A reason when the full path is a network name (\\server\share or \\?\...) or on a mapped network drive,
    /// otherwise null. Looked at before anything opens the path, so the network is never touched for it.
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
        else if (wantDirectory is { } want && isDirectory != want) { refusal = want ? $"{what} is not a folder." : $"{what} is a folder, not a file."; }
        else if (!isDirectory && info.Links > 1) { refusal = $"{what} is hard-linked elsewhere ({info.Links} names); refused."; }
        if (refusal is not null)
        {
            handle.Dispose();
            throw new UnsafePathException(refusal);
        }
        string id = info.Volume.ToString("x8", System.Globalization.CultureInfo.InvariantCulture) + ":"
            + info.IndexHigh.ToString("x8", System.Globalization.CultureInfo.InvariantCulture) + info.IndexLow.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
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

    private static SafeNode Child(SafeNode parent, string name, bool wantDirectory, uint access, uint disposition, byte[]? descriptor, uint share = ShareAll)
    {
        uint options = OptionReparsePoint | OptionBackupIntent | OptionSynchronous | (wantDirectory ? OptionDirectory : OptionNonDirectory);
        SafeFileHandle handle = NtOpenRelative(parent, name, access, disposition, options, descriptor, disposition == FileCreate ? "create" : "open", share);
        return Accept(handle, name, wantDirectory);
    }

    /// <summary>A child opened as it is (a link itself, never its target), for deleting it.</summary>
    private static SafeFileHandle OpenRaw(SafeNode parent, string name) =>
        NtOpenRelative(parent, name, DeleteAccess | Meta, FileOpen, OptionReparsePoint | OptionBackupIntent | OptionSynchronous, null, "open to delete");

    private static SafeFileHandle NtOpenRelative(SafeNode parent, string name, uint access, uint disposition, uint options, byte[]? descriptor, string verb, uint share = ShareAll, string? at = null)
    {
        RequirePlainName(name);
        return NtOpen(NativeCall.OpenName, Live(parent), name, access, disposition, options, descriptor, verb, share, at ?? name);
    }

    private static SafeFileHandle NtOpen(NativeCall call, SafeFileHandle? parent, string name, uint access, uint disposition, uint options, byte[]? descriptor, string verb, uint share, string what, int tries = HeldTries)
    {
        bool added = false;
        IntPtr nameBuffer = Marshal.StringToHGlobalUni(name);
        IntPtr unicodeString = IntPtr.Zero;
        GCHandle pin = default;
        try
        {
            parent?.DangerousAddRef(ref added);
            NativeMethods.UnicodeString text = new() { Length = (ushort)(name.Length * 2), MaximumLength = (ushort)((name.Length * 2) + 2), Buffer = nameBuffer };
            unicodeString = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.UnicodeString>());
            Marshal.StructureToPtr(text, unicodeString, false);
            NativeMethods.ObjectAttributes attributes = new()
            {
                Length = Marshal.SizeOf<NativeMethods.ObjectAttributes>(),
                Root = parent?.DangerousGetHandle() ?? IntPtr.Zero,
                Name = unicodeString,
                Attributes = ObjCaseInsensitive,
            };
            if (descriptor is not null)
            {
                pin = GCHandle.Alloc(descriptor, GCHandleType.Pinned);
                attributes.SecurityDescriptor = pin.AddrOfPinnedObject();
            }
            // A program that holds an oplock on a file is told of the open and can make it wait for as long as it likes. This option gives an answer at
            // once instead (Microsoft Learn, NtCreateFile), so no one can keep an elevated process waiting here; the holder gets a moment to let go.
            int status;
            SafeFileHandle handle;
            for (int left = tries; ; left--)
            {
                if (Faults.Fails(call)) { (status, handle) = (Faults.Status(), new SafeFileHandle()); }
                else { status = NativeMethods.NtCreateFile(out handle, access, ref attributes, out _, IntPtr.Zero, 0, share, disposition, options | OptionCompleteIfOplocked, IntPtr.Zero, 0); }
                _ = Faults.Seen(handle);
                // a success code: only reads and writes through such a handle wait for the holder (Microsoft Learn, "Breaking Oplocks")
                if (status == OplockBreakInProgress && (access & ~Meta) == 0) { status = 0; }
                if (status != OplockBreakInProgress || left == 0) { break; }
                handle.Dispose();
                Thread.Sleep(HeldWait);
            }
            if (status != 0)
            {
                int error = NativeMethods.RtlNtStatusToDosError(status);
                handle.Dispose();
                throw new IOException($"Cannot {verb} {what} (error {error}).", new Win32Exception(error));
            }
            return handle;
        }
        finally
        {
            Marshal.FreeHGlobal(nameBuffer);
            if (unicodeString != IntPtr.Zero) { Marshal.FreeHGlobal(unicodeString); }
            if (pin.IsAllocated) { pin.Free(); }
            if (added) { parent!.DangerousRelease(); }
        }
    }

    // FileDispositionInfoEx (21) and its flags: DELETE, POSIX_SEMANTICS, IGNORE_READONLY_ATTRIBUTE (Microsoft Learn, FILE_DISPOSITION_INFORMATION_EX)
    private const int DispositionInfoEx = 21, DispositionInfo = 4;
    private const uint DispositionFlags = 0x1 | 0x2 | 0x10;
    private const uint ForceImageCheck = 0x4;   // FORCE_IMAGE_SECTION_CHECK: refused while the file is a running program
    private const int InvalidFunction = 1, NotSupported = 50, InvalidParameter = 87;

    /// <summary>
    /// Deletes the name the handle was opened by. A POSIX delete first: the name goes when this handle closes, even while another account holds a handle
    /// that may only look at the file, so the name is free and its folder can go. Where Windows or the file system does not
    /// take it (error 1, 50 or 87: an older Windows 10, or a file system such as FAT), the classic delete, which leaves the name until the last handle closes.
    /// </summary>
    private static void MarkDeleted(SafeFileHandle handle, string what, bool evenRunning = true)
    {
        int error = WithoutWaiting(() =>
        {
            uint flags = DispositionFlags | (evenRunning ? 0 : ForceImageCheck);
            return !Faults.Fails(NativeCall.Delete) && NativeMethods.SetDispositionEx(handle, DispositionInfoEx, ref flags, sizeof(uint)) ? 0 : Marshal.GetLastWin32Error();
        });
        if (error == 0) { return; }
        if (error is InvalidFunction or NotSupported or InvalidParameter)
        {
            NativeMethods.FileBasicInfo basic = new() { Attributes = 0x80 };   // NORMAL: clears read-only; zero times are left as they are
            _ = NativeMethods.SetBasicInfo(handle, 0, ref basic, (uint)Marshal.SizeOf<NativeMethods.FileBasicInfo>());
            error = WithoutWaiting(() =>
            {
                byte delete = 1;
                return !Faults.Fails(NativeCall.DeleteClassic) && NativeMethods.SetDisposition(handle, DispositionInfo, ref delete, 1) ? 0 : Marshal.GetLastWin32Error();
            });
            if (error == 0) { return; }
        }
        throw new IOException($"Cannot delete {what} (error {error}).", new Win32Exception(error));
    }

    /// <summary>The Win32 error for the NTSTATUS of a call that changes something, 0 when it did (NT_SUCCESS in ntdef.h: any status that is not negative).</summary>
    internal static int ErrorOf(int status) => status >= 0 ? 0 : NativeMethods.RtlNtStatusToDosError(status);

    /// <summary>
    /// Makes one call that deletes, renames or sets permissions. Such a call waits for a program that holds an oplock on the file, for as long as that program likes, though the
    /// open before it did not. After about a second the call is ended (Microsoft Learn, CancelSynchronousIo) and the error is <see cref="StillHeld"/>, as for an open.
    /// </summary>
    /// <param name="call">One Windows call and nothing else: ending it ends whatever this thread is waiting for. It gives 0 or the Win32 error.</param>
    /// <param name="givesStatus">It gives an NTSTATUS instead, which is made a Win32 error once the call can no longer be ended.</param>
    private static int WithoutWaiting(Func<int> call, bool givesStatus = false)
    {
        const uint ThreadTerminate = 0x0001;   // the right CancelSynchronousIo asks for; the thread is not ended
        using SafeWaitHandle thread = Faults.Fails(NativeCall.OpenThread) ? new SafeWaitHandle(IntPtr.Zero, ownsHandle: false)
            : Faults.Seen(NativeMethods.OpenThread(ThreadTerminate, false, NativeMethods.GetCurrentThreadId()));
        if (thread.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            throw new IOException($"Cannot open the thread (error {error}).", new Win32Exception(error));
        }
        Lock gate = new();
        bool over = false, ended = false;
        // Again and again until it is over: the first may come just before the call starts to wait. Never after: the next call on this thread is not this one's.
        using Timer timer = new(_ =>
        {
            lock (gate)
            {
                if (over) { return; }
                ended = true;
                _ = NativeMethods.CancelSynchronousIo(thread);
            }
        }, null, HeldTries * HeldWait, HeldWait);
        int result;
        try
        {
            result = call();
        }
        finally
        {
            lock (gate) { over = true; }
        }
        if (givesStatus) { result = ErrorOf(result); }
        return ended && result == OperationAborted ? StillHeld : result;
    }
}
