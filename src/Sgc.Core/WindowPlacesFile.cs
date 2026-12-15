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
/// The one small file an app keeps for a person so its windows reopen where they were left (sgc-labs/sgc-shared#58): where it is, and its removal. Two programs need it: the app,
/// which writes it (<c>Sgc.Shell.Placement</c>), and the setup program, which deletes it when the person removes the app (its .NET Framework 4.8 build compiles this file in from its
/// source, Sgc.Setup.csproj). It is in the person's local data, not the roaming one: a layout of screens belongs to one PC.
/// </summary>
public static class WindowPlacesFile
{
    private const string Family = "SGC Labs";
    private const string Name = "windows.json";

    /// <summary>The file, for the person running this process.</summary>
    /// <param name="app">The app's name, which is its folder's name.</param>
    public static string PathFor(string app) => PathIn(LocalAppData, app);

    /// <summary>The file, under a profile's local data folder.</summary>
    /// <param name="localAppData">That folder.</param>
    /// <param name="app">The app's name.</param>
    public static string PathIn(string localAppData, string app)
    {
        if (!IsFolderName(app)) { throw new ArgumentException("not a plain folder name", nameof(app)); }
        return Path.Combine(localAppData, Family, app, Name);
    }

    /// <summary>The name a save is written under before it takes the file's place.</summary>
    /// <param name="path">The file.</param>
    public static string Unfinished(string path) => path + ".tmp";

    /// <summary>
    /// Deletes the file of the person running this process, and the folders it was in when nothing else is in them. Like <see cref="VelopackLeftovers"/>, only with that person's own
    /// rights: run as SYSTEM or as administrator, it leaves everything. Never throws.
    /// </summary>
    /// <param name="app">The app's name.</param>
    /// <param name="log">Where what was done or left is written.</param>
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

    /// <summary>Deletes the file under <paramref name="localAppData"/>, and its folders when they are empty. A link on the way is left as it is. Never throws.</summary>
    /// <param name="localAppData">The person's local application data folder.</param>
    /// <param name="app">The app's name.</param>
    /// <param name="log">Where what was done or left is written.</param>
    public static void RemoveFrom(string localAppData, string app, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            if (string.IsNullOrEmpty(localAppData) || !Path.IsPathRooted(localAppData))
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
                if (!VelopackLeftovers.IsRealFile(each)) { log($"window places: {each} is a link, left"); continue; }
                File.Delete(each);
                log($"window places: removed {each}");
            }
            foreach (string each in new[] { folder, family })
            {
                if (Directory.GetFileSystemEntries(each).Length != 0) { return; }   // something else is kept there
                Directory.Delete(each, recursive: false);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { log($"window places: stopped ({e.GetType().Name}: {e.Message})"); }
    }

    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);

    private static bool IsFolderName(string? app) =>
        app is { Length: > 0 } && app.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && app.Trim(' ', '.').Length == app.Length;
}
