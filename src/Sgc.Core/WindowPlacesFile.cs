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

namespace Sgc.Core;

/// <summary>
/// The per-person file that remembers where an app's windows were, and its removal with what an update left beside it.
/// <c>Sgc.Shell.Placement</c> writes it; the setup program deletes it on uninstall (its .NET Framework 4.8 build compiles this file in, see
/// Sgc.Setup.csproj). In local, not roaming, app data, because a screen layout belongs to one PC.
/// </summary>
public static class WindowPlacesFile
{
    private const string Family = "SGC Labs";
    private const string Name = "windows.json";
    // the names UpdateFolder gives, which this file's .NET Framework build does not have
    private const string Updates = "Updates", UpdateGoingOn = "busy";

    /// <summary>
    /// The file, for the person running this process, or null when Windows gives no full path for their local data folder.
    /// </summary>
    /// <param name="app">The app's name, which is its folder's name.</param>
    public static string? PathFor(string app)
    {
        string localAppData = LocalAppData;
        if (!IsFolderName(app)) { throw new ArgumentException("not a plain folder name", nameof(app)); }
        return IsProfileFolder(localAppData) ? PathIn(localAppData, app) : null;
    }

    /// <summary>
    /// The folder of the app's own files on this PC, for the person running this process, or empty when Windows gives no full path.
    /// </summary>
    /// <param name="app">The app's name, which is its folder's name.</param>
    public static string FolderFor(string app) => PathFor(app) is { } file ? Path.GetDirectoryName(file)! : string.Empty;

    /// <summary>The file, under a profile's local data folder.</summary>
    /// <param name="localAppData">That folder: a full path, never one taken from the current folder.</param>
    /// <param name="app">The app's name.</param>
    public static string PathIn(string localAppData, string app)
    {
        if (!IsProfileFolder(localAppData)) { throw new ArgumentException("not a full path", nameof(localAppData)); }
        if (!IsFolderName(app)) { throw new ArgumentException("not a plain folder name", nameof(app)); }
        return Path.Combine(localAppData, Family, app, Name);
    }

    /// <summary>The name a save is written under before it takes the file's place.</summary>
    /// <param name="path">The file.</param>
    public static string Unfinished(string path) => path + ".tmp";

    /// <summary>
    /// Deletes the current person's file, and its folders once empty. Never throws. Like <see cref="VelopackLeftovers"/>, it acts only with
    /// that person's own rights: run as SYSTEM or administrator, it leaves everything.
    /// </summary>
    public static void RemoveForThisPerson(string app, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            if (VelopackLeftovers.IsMoreThanThePerson())
            {
                log("window places: not looked for (this program runs as SYSTEM or as administrator, not as the person)");
                return;
            }
            RemoveFrom(LocalAppData, app, log);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { log($"window places: not removed ({e.GetType().Name}: {e.Message})"); }
    }

    /// <summary>
    /// Deletes the file under <paramref name="localAppData"/> (the person's local app data folder), and its folders once empty. A link on
    /// the way is left as it is. Never throws.
    /// </summary>
    public static void RemoveFrom(string localAppData, string app, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            if (!IsProfileFolder(localAppData))
            {
                log("window places: not looked for (no profile folder)");
                return;
            }
            string file = PathIn(localAppData, app);
            string folder = Path.GetDirectoryName(file)!;
            string family = Path.GetDirectoryName(folder)!;
            if (!Directory.Exists(folder)) { return; }
            if (!VelopackLeftovers.IsRealDirectory(family) || !VelopackLeftovers.IsRealDirectory(folder))
            {
                log($"window places: {folder} is a link, left");
                return;
            }
            foreach (string each in new[] { file, Unfinished(file) })
            {
                if (!File.Exists(each)) { continue; }
                if (!VelopackLeftovers.IsRealFile(each))
                {
                    log($"window places: {each} is a link, left");
                    continue;
                }
                File.Delete(each);
                log($"window places: removed {each}");
            }
            RemoveUpdates(Path.Combine(folder, Updates), log);
            foreach (string each in new[] { folder, family })
            {
                if (Directory.GetFileSystemEntries(each).Length != 0) { return; }   // something else is kept there
                Directory.Delete(each, recursive: false);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { log($"window places: stopped ({e.GetType().Name}: {e.Message})"); }
    }

    /// <summary>
    /// What a one-step update left: setup files in folders named as it names them, never through a link. A setup still running from there
    /// stays.
    /// </summary>
    private static void RemoveUpdates(string updates, Action<string> log)
    {
        if (!Directory.Exists(updates)) { return; }
        if (!VelopackLeftovers.IsRealDirectory(updates))
        {
            log($"updates: {updates} is a link, left");
            return;
        }
        try
        {
            foreach (string room in Directory.GetDirectories(updates))
            {
                string name = Path.GetFileName(room);
                if (name.Length != 32
                    || name.Trim("0123456789abcdef".ToCharArray()).Length != 0
                    || !VelopackLeftovers.IsRealDirectory(room))
                {
                    continue;
                }
                try
                {
                    foreach (string setup in Directory.GetFiles(room, "*Setup-*.exe"))
                    {
                        if (!VelopackLeftovers.IsRealFile(setup)) { continue; }
                        File.Delete(setup);
                        log($"updates: removed {setup}");
                    }
                    if (Directory.GetFileSystemEntries(room).Length == 0) { Directory.Delete(room, recursive: false); }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    log($"updates: {room} left ({e.GetType().Name}: {e.Message})");
                }
            }
            string busy = Path.Combine(updates, UpdateGoingOn);
            if (VelopackLeftovers.IsRealFile(busy)) { File.Delete(busy); }
            if (Directory.GetFileSystemEntries(updates).Length == 0) { Directory.Delete(updates, recursive: false); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"updates: not all removed ({e.GetType().Name}: {e.Message})");
        }
    }

    private static string LocalAppData =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);

    // a pattern, which the net48 build also reads as not null
    private static bool IsProfileFolder(string? folder) => folder is { Length: > 0 } && Path.IsPathFullyQualified(folder);

    private static bool IsFolderName(string? app) =>
        app is { Length: > 0 } && app.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && app.Trim(' ', '.').Length == app.Length;
}
