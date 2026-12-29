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
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>
/// Opens keys in a person's own part of the registry, where the person can put a link anywhere. One that ends the path is opened as it is;
/// Windows follows one higher up whatever is asked, so the opened key is asked for its own name.
/// </summary>
internal static class UnlinkedKeys
{
    private const uint OpenLink = 0x8, Read = 0x20019, SetValue = 0x2, Delete = 0x10000;
    private const int FileNotFound = 2, PathNotFound = 3;
    private const int KeyNameInformation = 3, BufferOverflow = unchecked((int)0x80000005), BufferTooSmall = unchecked((int)0xC0000023);

    /// <summary>
    /// The key at <paramref name="path"/> below <paramref name="under"/>, for reading and for changing its values, or null when it is not
    /// there itself.
    /// </summary>
    /// <exception cref="IOException">Windows would not open it.</exception>
    internal static RegistryKey? Open(RegistryKey under, string path) =>
        OpenHandle(under, path, Read | SetValue) is { } handle ? RegistryKey.FromHandle(handle) : null;

    /// <summary>Deletes the key at <paramref name="path"/> when it holds no value and no key. True when it went.</summary>
    /// <exception cref="IOException">Windows would not open or delete it.</exception>
    internal static bool DeleteIfEmpty(RegistryKey under, string path)
    {
        if (OpenHandle(under, path, Read | Delete) is not { } handle) { return false; }
        using RegistryKey key = RegistryKey.FromHandle(handle);
        if (key.ValueCount > 0 || key.SubKeyCount > 0) { return false; }
        int status = NativeMethods.NtDeleteKey(handle);   // by its handle: never a key put in its place since
        if (status != 0) { throw new IOException($"Cannot delete a key (status 0x{status:X8})."); }
        return true;
    }

    private static SafeRegistryHandle? OpenHandle(RegistryKey under, string path, uint access)
    {
        ArgumentNullException.ThrowIfNull(under);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        // Windows cannot be asked the name of HKEY_USERS itself, so the account below it is the start.
        string[] parts = path.Split(['\\'], 2);
        SafeRegistryHandle? first = OpenOne(under.Handle, parts[0], parts.Length == 1 ? access : Read);
        if (first is null || parts.Length == 1) { return first; }
        using (first)
        {
            if (OpenOne(first, parts[1], access) is not { } key) { return null; }
            bool itself = false;
            // if not, a link led somewhere else
            try { itself = string.Equals(NameOf(key), NameOf(first) + @"\" + parts[1], StringComparison.OrdinalIgnoreCase); }
            finally { if (!itself) { key.Dispose(); } }
            return itself ? key : null;
        }
    }

    private static SafeRegistryHandle? OpenOne(SafeRegistryHandle under, string path, uint access)
    {
        int error = NativeMethods.RegOpenKeyExW(under, path, OpenLink, access, out SafeRegistryHandle key);
        if (error == 0) { return key; }
        key.Dispose();
        return error is FileNotFound or PathNotFound
            ? null
            : throw new IOException($"Cannot open a key (error {error}).", new Win32Exception(error));
    }

    /// <summary>The whole name of an open key, such as \REGISTRY\USER\S-1-5-21-…\Software (KEY_NAME_INFORMATION).</summary>
    private static string NameOf(SafeRegistryHandle key)
    {
        int size = 1024;
        while (true)
        {
            byte[] answer = new byte[size];
            int status = NativeMethods.NtQueryKey(key, KeyNameInformation, answer, answer.Length, out int needed);
            if (status is BufferOverflow or BufferTooSmall && needed > size)
            {
                size = needed;
                continue;
            }
            if (status != 0) { throw new IOException($"Cannot read a key's name (status 0x{status:X8})."); }
            // its length in bytes, then the name with no zero after it
            return System.Text.Encoding.Unicode.GetString(answer, 4, BitConverter.ToInt32(answer, 0));
        }
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int RegOpenKeyExW(SafeRegistryHandle key, string subKey, uint options, uint access,
            out SafeRegistryHandle result);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int NtQueryKey(SafeRegistryHandle key, int kind, [Out] byte[] answer, int length, out int needed);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int NtDeleteKey(SafeRegistryHandle key);
    }
}
