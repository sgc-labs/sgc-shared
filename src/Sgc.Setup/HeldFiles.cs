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
using System.Diagnostics;
using System.IO;

namespace Sgc.Setup;

/// <summary>Files of the app that another program holds open, such as a virus scanner.</summary>
internal static class HeldFiles
{
    private const int SharingViolation = unchecked((int)0x80070020);
    private static readonly TimeSpan BetweenLooks = TimeSpan.FromMilliseconds(200);

    /// <summary>Waits until no file in <paramref name="folder"/> is held, or the time is up.</summary>
    /// <param name="folder">The full path of the app's own folder. One that is not there holds nothing.</param>
    /// <param name="limit">The longest wait.</param>
    /// <param name="found">Told once, before a wait, which files are held.</param>
    /// <returns>The files that are still held.</returns>
    public static IReadOnlyList<string> Wait(string folder, TimeSpan limit, Action<IReadOnlyList<string>> found)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }
        Stopwatch clock = Stopwatch.StartNew();
        string[] held = [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(IsHeld)];
        if (held.Length > 0)
        {
            found(held);
        }
        while (held.Length > 0 && clock.Elapsed < limit)
        {
            Thread.Sleep(BetweenLooks);
            held = [.. held.Where(IsHeld)];
        }
        return held;
    }

    // a program that only runs from its file does not hold it: Windows Installer can move that one aside
    private static bool IsHeld(string path)
    {
        try
        {
            using FileStream alone = new(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException e)
        {
            return e.HResult == SharingViolation;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
