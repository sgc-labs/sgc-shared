// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
// Compiled by MSBuild while it publishes (Launcher.targets), never into a program.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>
/// Replaces a program's resources (file properties, manifest, icon) with another program's. The launcher is built
/// with none, identical for every app and version. It sits in front of the helper under the helper's name, so it
/// must match the helper in Windows' approval prompt, Task Manager and Properties.
/// </summary>
public sealed class CopyProgramResources : Task
{
    private const uint AsDataFile = 0x2, AsImageResource = 0x20;

    /// <summary>The program whose resources are read.</summary>
    [Required]
    public string From { get; set; } = "";

    /// <summary>The program that gets them.</summary>
    [Required]
    public string To { get; set; } = "";

    public override bool Execute()
    {
        IntPtr module = LoadLibraryExW(From, IntPtr.Zero, AsDataFile | AsImageResource);
        if (module == IntPtr.Zero) { return Fail("reading " + From); }
        int count = 0;
        try
        {
            IntPtr update = BeginUpdateResourceW(To, true);
            if (update == IntPtr.Zero) { return Fail("opening " + To); }
            bool good = EnumResourceTypesW(module, (m, type, p) =>
                EnumResourceNamesW(m, type, (m2, type2, name, p2) =>
                    EnumResourceLanguagesW(m2, type2, name, (m3, type3, name3, language, p3) =>
                    {
                        IntPtr found = FindResourceExW(m3, type3, name3, language);
                        uint size = found == IntPtr.Zero ? 0 : SizeofResource(m3, found);
                        IntPtr loaded = size == 0 ? IntPtr.Zero : LoadResource(m3, found);
                        IntPtr data = loaded == IntPtr.Zero ? IntPtr.Zero : LockResource(loaded);
                        if (data == IntPtr.Zero || !UpdateResourceW(update, type3, name3, language, data, size)) { return false; }
                        count++;
                        return true;
                    }, IntPtr.Zero), IntPtr.Zero), IntPtr.Zero);
            if (!good || count == 0)
            {
                EndUpdateResourceW(update, true);
                return Fail("copying the resources of " + From);
            }
            if (!EndUpdateResourceW(update, false)) { return Fail("writing " + To); }
        }
        finally { FreeLibrary(module); }
        Log.LogMessage(MessageImportance.Low, "{0} resources copied from {1} to {2}.", count, From, To);
        return true;
    }

    private bool Fail(string what)
    {
        Log.LogError(null, "SL0004", null, null, 0, 0, 0, 0, "The launcher could not be given its file properties ({0}): {1}", what,
            new Win32Exception(Marshal.GetLastWin32Error()).Message);
        return false;
    }

    private delegate bool EachType(IntPtr module, IntPtr type, IntPtr p);
    private delegate bool EachName(IntPtr module, IntPtr type, IntPtr name, IntPtr p);
    private delegate bool EachLanguage(IntPtr module, IntPtr type, IntPtr name, ushort language, IntPtr p);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode,
        SetLastError = true)] private static extern IntPtr LoadLibraryExW(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool EnumResourceTypesW(IntPtr module, EachType each, IntPtr p);
    [DllImport("kernel32.dll",
        SetLastError = true)] private static extern bool EnumResourceNamesW(IntPtr module, IntPtr type, EachName each, IntPtr p);
    [DllImport("kernel32.dll",
        SetLastError = true)] private static extern bool EnumResourceLanguagesW(IntPtr module, IntPtr type,
            IntPtr name, EachLanguage each, IntPtr p);
    [DllImport("kernel32.dll",
        SetLastError = true)] private static extern IntPtr FindResourceExW(IntPtr module, IntPtr type, IntPtr name, ushort language);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint SizeofResource(IntPtr module, IntPtr found);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr LoadResource(IntPtr module, IntPtr found);
    [DllImport("kernel32.dll")] private static extern IntPtr LockResource(IntPtr loaded);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode,
        SetLastError = true)] private static extern IntPtr BeginUpdateResourceW(string file, bool deleteExisting);
    [DllImport("kernel32.dll",
        SetLastError = true)] private static extern bool UpdateResourceW(IntPtr update, IntPtr type, IntPtr name,
            ushort language, IntPtr data, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool EndUpdateResourceW(IntPtr update, bool discard);
}
