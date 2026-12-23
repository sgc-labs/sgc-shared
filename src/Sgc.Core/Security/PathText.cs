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
using System.Runtime.InteropServices;

namespace Sgc.Core;

/// <summary>
/// What can be said of a path from its text alone, with nothing on disk or on the network looked at. Path.GetFullPath is not used for a path that has
/// not been checked, because it looks a name with "~" in it up on disk to spell it in full.
/// </summary>
internal static class PathText
{
    /// <summary>
    /// True for a drive's letter and root ("C:\"), or two separators (a network or device name). .NET calls "\??\" and "\?\" full too, but Windows works
    /// those out from the current drive.
    /// </summary>
    public static bool IsFull(string path) =>
        path.Length > 2 && ((IsLetter(path[0]) && path[1] == ':' && IsSeparator(path[2])) || (IsSeparator(path[0]) && IsSeparator(path[1])));

    /// <summary>The full form of a path: "." and ".." taken out and "/" turned round (Microsoft Learn, GetFullPathNameW: it does not verify that the path exists).</summary>
    /// <exception cref="ArgumentException">Not a full path. It is never resolved against the current folder: an elevated process inherits that from whoever started it.</exception>
    public static string Full(string path)
    {
        if (!IsFull(path) || path.Contains('\0')) { throw new ArgumentException($"Not a full path: {path}", nameof(path)); }
        return Ask((buffer, size) => NativeMethods.GetFullPathNameW(path, size, buffer, IntPtr.Zero), path.Length) ?? throw new ArgumentException($"Not a full path: {path}", nameof(path));
    }

    /// <summary>
    /// True when <paramref name="path"/>, which anyone may have written, names the same file as <paramref name="trusted"/>, a full path of this app's own:
    /// the same text in any case, or with some of its names in their short 8.3 form. Only <paramref name="trusted"/> is looked at on disk, for its short names.
    /// </summary>
    public static bool IsSame(string path, string trusted)
    {
        if (!IsFull(path) || path.Contains('\0')) { return false; }
        string full = Full(path);
        if (string.Equals(full, trusted, StringComparison.OrdinalIgnoreCase)) { return true; }
        if (!full.Contains('~')) { return false; }
        string[] asked = full.Split('\\'), names = trusted.Split('\\');
        string[]? shorts = Ask((buffer, size) => NativeMethods.GetShortPathNameW(trusted, buffer, size), trusted.Length)?.Split('\\');
        if (shorts is null || asked.Length != names.Length || shorts.Length != names.Length) { return false; }
        for (int i = 0; i < names.Length; i++)
        {
            if (!string.Equals(asked[i], names[i], StringComparison.OrdinalIgnoreCase) && !string.Equals(asked[i], shorts[i], StringComparison.OrdinalIgnoreCase)) { return false; }
        }
        return true;
    }

    private static bool IsLetter(char c) => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');

    private static bool IsSeparator(char c) => c is '\\' or '/';

    /// <summary>A text Windows writes into a buffer, asked for again with the size it says it needs; null when it gives none.</summary>
    private static string? Ask(Func<char[], uint, uint> call, int length)
    {
        char[] buffer = new char[length + 8];
        uint got = call(buffer, (uint)buffer.Length);
        if (got >= buffer.Length)
        {
            buffer = new char[got + 1];
            got = call(buffer, (uint)buffer.Length);
        }
        return got == 0 || got >= buffer.Length ? null : new string(buffer, 0, (int)got);
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetFullPathNameW(string name, uint length, [Out] char[] buffer, IntPtr filePart);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetShortPathNameW(string path, [Out] char[] buffer, uint length);
    }
}
