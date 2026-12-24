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
    /// <summary>The owner, group and permissions as a self-relative security descriptor.</summary>
    /// <exception cref="IOException">Windows would not give them; the inner <see cref="Win32Exception"/> says why.</exception>
    public static byte[] GetSecurity(SafeNode node)
    {
        SafeFileHandle handle = Live(node);
        return ReadSecurity((byte[]? buffer, uint length, out uint needed) =>
        {
            needed = 0;
            return !Faults.Fails(NativeCall.ReadSecurity)
                && NativeMethods.GetKernelObjectSecurity(handle, SecurityInformation, buffer, length, out needed);
        });
    }

    /// <summary>One GetKernelObjectSecurity call on a handle (replaceable in tests).</summary>
    internal delegate bool SecurityRead(byte[]? buffer, uint length, out uint needed);

    /// <summary>
    /// How many times the read is tried while the permissions keep growing between sizing the buffer and reading into it.
    /// </summary>
    internal const int SecurityReadTries = 3;

    /// <summary>
    /// Sizes the buffer, then reads. The permissions can change in between, so error 122 (buffer too small) sizes it again.
    /// </summary>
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
        // Windows keeps a DACL's "auto-inherited" flag (0x0400) only when the write asks for it (0x0100); without this an undo is not
        // byte-exact.
        byte[] copy = (byte[])descriptor.Clone();
        ushort control = BitConverter.ToUInt16(copy, 2);
        if ((control & 0x0400) != 0)
        {
            control |= 0x0100;
            copy[2] = (byte)(control & 0xff);
            copy[3] = (byte)(control >> 8);
        }
        SafeFileHandle handle = Live(node);
        int error = WithoutWaiting(() => !Faults.Fails(NativeCall.SetSecurity)
            && NativeMethods.SetKernelObjectSecurity(handle, SecurityInformation, copy)
            ? 0
            : Marshal.GetLastWin32Error());
        if (error != 0) { throw new IOException($"Cannot set permissions (error {error}).", new Win32Exception(error)); }
    }

    /// <summary>
    /// Sets permissions on a node and everything inside it, parent first, so a folder is locked before anything inside it is opened. A link
    /// inside is refused. The root must have been opened with <see cref="SafeAccess.SetSecurity"/>.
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
                using SafeNode child = Child(node, entry.Name, entry.IsDirectory,
                    (uint)SafeAccess.SetSecurity | Meta | (entry.IsDirectory ? ListDirectory : 0u), FileOpen, null);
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
            throw new ArgumentException("Cannot convert the permissions.", nameof(descriptor),
                new Win32Exception(Marshal.GetLastWin32Error()));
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
}
