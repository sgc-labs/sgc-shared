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

public static partial class SafeFs
{
    // FileDispositionInfoEx (21) and its flags: DELETE, POSIX_SEMANTICS, IGNORE_READONLY_ATTRIBUTE (Microsoft Learn,
    // FILE_DISPOSITION_INFORMATION_EX)
    private const int DispositionInfoEx = 21, DispositionInfo = 4;
    private const uint DispositionFlags = 0x1 | 0x2 | 0x10;
    private const uint ForceImageCheck = 0x4;   // FORCE_IMAGE_SECTION_CHECK: refused while the file is a running program
    private const int InvalidFunction = 1, NotSupported = 50, InvalidParameter = 87;

    /// <summary>
    /// Deletes a folder's contents, and with <paramref name="includeSelf"/> the folder, through handles. A link inside is deleted as a
    /// link; read-only files go too. The folder must have been opened with <see cref="SafeAccess.Delete"/>.
    /// </summary>
    /// <remarks>
    /// It never calls itself, so a deep tree cannot overflow the stack of an elevated process. A path cannot pass 32,767 characters, so no
    /// real tree is deeper than about 16,000 folders; one deeper than <see cref="MostDeleteDepth"/> is refused.
    /// </remarks>
    /// <exception cref="IOException">The tree is more than 20,000 folders deep.</exception>
    public static void DeleteTree(SafeNode directory, bool includeSelf)
    {
        // Next is how many of the folder's names have been dealt with; a folder is marked deleted when none is left.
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
                        if (stack.Count > MostDeleteDepth)
                        {
                            throw new IOException($"A folder is more than {MostDeleteDepth} levels deep; refused.");
                        }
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

    /// <summary>Deletes one name in a folder: a link is deleted as a link, a folder must be empty.</summary>
    /// <param name="parent">The folder.</param>
    /// <param name="name">The name in it.</param>
    /// <param name="evenRunning">False to refuse a program that is running. Windows 11 refuses one with no other name even when true, and
    /// where only the classic delete works, false makes no difference.</param>
    public static void DeleteChild(SafeNode parent, string name, bool evenRunning = true)
    {
        using SafeFileHandle handle = OpenRaw(parent, name);
        MarkDeleted(handle, name, evenRunning);
    }

    /// <summary>
    /// Deletes the name the handle was opened by. A POSIX delete first: the name goes when this handle closes, even while another account
    /// holds the file to look at it. Where that is not taken (error 1, 50 or 87: an older Windows 10, FAT), the classic delete, which
    /// leaves the name until the last handle closes.
    /// </summary>
    private static void MarkDeleted(SafeFileHandle handle, string what, bool evenRunning = true)
    {
        int error = WithoutWaiting(() =>
        {
            uint flags = DispositionFlags | (evenRunning ? 0 : ForceImageCheck);
            return !Faults.Fails(NativeCall.Delete) && NativeMethods.SetDispositionEx(handle, DispositionInfoEx, ref flags, sizeof(uint))
                ? 0
                : Marshal.GetLastWin32Error();
        });
        if (error == 0) { return; }
        if (error is InvalidFunction or NotSupported or InvalidParameter)
        {
            NativeMethods.FileBasicInfo basic = new() { Attributes = 0x80 };   // NORMAL: clears read-only; zero times are left as they are
            _ = NativeMethods.SetBasicInfo(handle, 0, ref basic, (uint)Marshal.SizeOf<NativeMethods.FileBasicInfo>());
            error = WithoutWaiting(() =>
            {
                byte delete = 1;
                return !Faults.Fails(NativeCall.DeleteClassic) && NativeMethods.SetDisposition(handle, DispositionInfo, ref delete, 1)
                    ? 0
                    : Marshal.GetLastWin32Error();
            });
            if (error == 0) { return; }
        }
        throw new IOException($"Cannot delete {what} (error {error}).", new Win32Exception(error));
    }

    /// <summary>
    /// Renames a file in its folder in one step on disk. The file must not be a link or have other names. With
    /// <paramref name="replace"/> a link at the new name is replaced, never followed. The file is the one at that name now: for one just
    /// written, use <see cref="RenameChild(SafeNode, SafeNode, string, string, bool)"/>.
    /// </summary>
    /// <exception cref="IOException">Nothing was renamed: the file is missing, held by another program, or the new name is taken by a
    /// running program or while <paramref name="replace"/> is false.</exception>
    /// <exception cref="RenameNotConfirmedException">It was renamed, but what is at the new name could not be confirmed.</exception>
    public static void RenameChild(SafeNode parent, string from, string to, bool replace)
    {
        RequirePlainName(to);
        using SafeNode file = Child(parent, from, false, DeleteAccess | Meta, FileOpen, null);
        Rename(parent, file, from, to, replace);
    }

    /// <summary>
    /// Renames a file through its own open handle, so what gets the new name is the file that was written, never another one put at its
    /// name since. Otherwise as <see cref="RenameChild(SafeNode, string, string, bool)"/>.
    /// </summary>
    /// <param name="parent">The folder.</param>
    /// <param name="file">The file, made with <c>toRename</c> (<see cref="CreateChild"/>). Close it before anything is told to read or
    /// start it: until then only a program that shares it for reading, writing and deleting can open it (with <c>exclusive</c>,
    /// none).</param>
    /// <param name="from">Its name in the folder.</param>
    /// <param name="to">Its new name there.</param>
    /// <param name="replace">Whether a file at the new name is replaced.</param>
    /// <exception cref="UnsafePathException">What is at <paramref name="from"/> is not this file. Nothing was renamed.</exception>
    /// <exception cref="IOException">Nothing was renamed: the new name is taken, in use (32, or <see cref="StillHeld"/> after about a
    /// second), or a folder or a read-only file (5, as for one in use that may be closed soon); or the file was not made for this
    /// (5).</exception>
    /// <exception cref="RenameNotConfirmedException">It was renamed, but what is at the new name could not be confirmed.</exception>
    public static void RenameChild(SafeNode parent, SafeNode file, string from, string to, bool replace)
    {
        RequirePlainName(to);
        _ = LiveFile(file);
        try
        {
            // Opened as whatever it is: a link or a folder is then refused as one.
            using SafeNode there = Accept(NtOpenRelative(parent, from, Meta, FileOpen,
                OptionReparsePoint | OptionBackupIntent | OptionSynchronous, null, "open"), from, false);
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
        // The new name is relative to the folder's handle (RootDirectory), so a folder swapped for a link after opening changes nothing. A
        // link already at that name is replaced, never followed.
        bool added = false;
        try
        {
            folder.DangerousAddRef(ref added);
            byte[] information = RenameInformation(folder.DangerousGetHandle(), to, replace);
            int error = WithoutWaiting(() => Faults.Fails(NativeCall.Rename) ? Faults.Status()
                // FileRenameInformation
                : NativeMethods.NtSetInformationFile(file.Handle, out _, information, (uint)information.Length, 10), givesStatus: true);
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

    /// <summary>
    /// What Windows is given for a rename: the structure, and the name written over its last field. The size is that of the whole structure
    /// and the name (Microsoft Learn, FILE_RENAME_INFORMATION).
    /// </summary>
    internal static byte[] RenameInformation(IntPtr folder, string to, bool replace)
    {
        byte[] name = System.Text.Encoding.Unicode.GetBytes(to);
        NativeMethods.FileRenameInformation head = new()
        {
            ReplaceIfExists = replace ? 1u : 0u,
            RootDirectory = folder,
            FileNameLength = (uint)name.Length
        };
        byte[] information = new byte[Marshal.SizeOf<NativeMethods.FileRenameInformation>() + name.Length];
        MemoryMarshal.Write(information, in head);
        name.CopyTo(information, (int)Marshal.OffsetOf<NativeMethods.FileRenameInformation>(nameof(head.FileName)));
        return information;
    }
}
