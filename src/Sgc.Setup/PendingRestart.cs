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
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Sgc.Setup;

/// <summary>What Windows will do to the app's files at its next restart: its list of deletions and moves, carried out in order.</summary>
public static class PendingRestart
{
    private const string SessionManager = @"SYSTEM\CurrentControlSet\Control\Session Manager";

    // Windows goes on in the second value when the first is full
    private static readonly string[] Lists = ["PendingFileRenameOperations", "PendingFileRenameOperations2"];

    private const string PathMark = @"\??\";

    // Windows Installer's own leftovers beside the files it replaced
    private static readonly string[] Temporary = [".tmp", ".rbf"];

    /// <summary>
    /// Whether a file inside <paramref name="folder"/> waits for a restart. An entry whose file is not there holds nobody up:
    /// what it would do to a new file, <see cref="LosesFilesIn"/> says after the job. A list that cannot be read counts as empty.
    /// </summary>
    /// <param name="folder">The full path of the app's own folder.</param>
    public static bool WaitsForFilesIn(string folder) => WaitingIn(Read(), folder).Any(File.Exists);

    /// <summary>Whether the restart takes away a file that is inside <paramref name="folder"/> now, or may, and puts none there.</summary>
    /// <param name="folder">The full path of the app's own folder.</param>
    public static bool LosesFilesIn(string folder)
    {
        List<PendingMove> list = Read();
        return GoneAfter(list, folder).Any(File.Exists) || AnyUnclear(list, folder);
    }

    /// <summary>The files of the entries that have either end inside <paramref name="folder"/>.</summary>
    /// <param name="list">Windows' list.</param>
    /// <param name="folder">The full path of the app's own folder.</param>
    internal static IEnumerable<string> WaitingIn(IEnumerable<PendingMove> list, string folder)
    {
        string inside = Inside(folder);
        return list
            .Where(move => IsInside(FullPath(move.From), inside) || IsInside(FullPath(move.To), inside))
            .Select(move => FullPath(move.From) ?? "");
    }

    /// <summary>The paths inside <paramref name="folder"/> that hold no file once Windows has gone through its list.</summary>
    /// <param name="list">Windows' list.</param>
    /// <param name="folder">The full path of the app's own folder.</param>
    internal static IReadOnlyCollection<string> GoneAfter(IEnumerable<PendingMove> list, string folder)
    {
        string inside = Inside(folder);
        HashSet<string> gone = new(StringComparer.OrdinalIgnoreCase);
        foreach (PendingMove move in list)
        {
            string? from = FullPath(move.From);
            if (IsInside(from, inside) && !Temporary.Contains(Path.GetExtension(from), StringComparer.OrdinalIgnoreCase))
            {
                gone.Add(from!);
            }
            if (FullPath(move.To) is { } to)
            {
                gone.Remove(to);
            }
        }
        return gone;
    }

    /// <summary>Whether an entry names <paramref name="folder"/> in a way that cannot be read with certainty.</summary>
    /// <param name="list">Windows' list.</param>
    /// <param name="folder">The full path of the app's own folder.</param>
    internal static bool AnyUnclear(IEnumerable<PendingMove> list, string folder)
    {
        string inside = Inside(folder);
        return list.Any(move => IsUnclear(move.From, inside) || IsUnclear(move.To, inside));
    }

    /// <summary>One value of the list as the registry holds it: a file, then its new name, which is empty for a deletion.</summary>
    /// <param name="names">The value's lines.</param>
    internal static IEnumerable<PendingMove> InPairs(IReadOnlyList<string> names)
    {
        for (int i = 0; i < names.Count; i += 2)
        {
            yield return new PendingMove(names[i], i + 1 < names.Count ? names[i + 1] : "");
        }
    }

    private static List<PendingMove> Read()
    {
        List<PendingMove> list = [];
        try
        {
            using RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? key = root.OpenSubKey(SessionManager);
            foreach (string value in Lists)
            {
                list.AddRange(InPairs(key?.GetValue(value) as string[] ?? []));
            }
        }
        catch (Exception e) when (e is SecurityException or IOException or UnauthorizedAccessException)
        {
            list.Clear();
        }
        return list;
    }

    private static string Inside(string folder) => Path.GetFullPath(folder).TrimEnd('\\') + '\\';

    private static bool IsInside(string? path, string inside) =>
        path?.StartsWith(inside, StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsUnclear(string name, string inside) =>
        FullPath(name) is null && name.Contains(inside, StringComparison.OrdinalIgnoreCase);

    // "*1\??\C:\App\App.exe" and "!\??\C:\App\App.exe" are both C:\App\App.exe
    private static string? FullPath(string name)
    {
        int mark = name.IndexOf(PathMark, StringComparison.Ordinal);
        string path = mark < 0 ? "" : name.Substring(mark + PathMark.Length);
        if (path.Length < 3 || path[1] != ':' || path[2] != '\\')
        {
            return null;
        }
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException or SecurityException)
        {
            return null;
        }
    }
}

/// <summary>One entry of Windows' list for the next restart.</summary>
/// <param name="From">The file, as the registry names it.</param>
/// <param name="To">Its new name, or empty when the file is to be deleted.</param>
internal readonly record struct PendingMove(string From, string To);
