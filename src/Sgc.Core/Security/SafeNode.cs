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
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>What a node needs to be opened for, besides reading its attributes and permissions (always included).</summary>
[Flags]
public enum SafeAccess : uint
{
    /// <summary>Attributes and permissions only (and the folder's list, for a folder).</summary>
    None = 0,

    /// <summary>WRITE_DAC and WRITE_OWNER: change the permissions and the owner.</summary>
    SetSecurity = 0x000C0000,

    /// <summary>DELETE and FILE_WRITE_ATTRIBUTES: delete it (a read-only attribute is cleared first).</summary>
    Delete = 0x00010100,

    /// <summary>Read the content (GENERIC_READ).</summary>
    Read = 0x80000000,

    /// <summary>Read and replace the content (GENERIC_READ | GENERIC_WRITE).</summary>
    ReadWrite = 0xC0000000,
}

/// <summary>A name inside a folder, as <see cref="SafeFs.ListChildren"/> lists it.</summary>
/// <param name="Name">The name alone, never a path.</param>
/// <param name="IsDirectory">A folder (a junction or a link to a folder is a folder too).</param>
/// <param name="IsLink">A reparse point: a junction, a symbolic link or a mount point. Never to be followed.</param>
public readonly record struct SafeEntry(string Name, bool IsDirectory, bool IsLink);

/// <summary>
/// A file or folder held open by handle (ChappaaiNode in ChappaaiAdmin.ps1). It was not a link, and for
/// a file had one name only, when it was opened. Dispose it when done.
/// </summary>
public sealed class SafeNode : IDisposable
{
    internal SafeNode(SafeFileHandle handle, bool isDirectory, uint linkCount, string fileId)
    {
        Handle = handle;
        IsDirectory = isDirectory;
        LinkCount = linkCount;
        FileId = fileId;
    }

    /// <summary>A folder; false for a file.</summary>
    public bool IsDirectory { get; }

    /// <summary>How many names the node has (always 1 for a file that was accepted; 1 or more for a folder).</summary>
    public uint LinkCount { get; }

    /// <summary>Volume and file index in hex: the same node has the same id however it is reached.</summary>
    public string FileId { get; }

    internal SafeFileHandle Handle { get; }

    /// <summary>Closes the handle.</summary>
    public void Dispose() => Handle.Dispose();
}
