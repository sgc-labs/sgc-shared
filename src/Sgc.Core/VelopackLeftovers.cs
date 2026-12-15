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
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// What an earlier release made with Velopack left in the profile of a person who opened it (the setup window's <c>SetupFacts.EarlierVelopackAppId</c>,
/// sgc-labs/PuddleJumper#141). Two places call it: the setup window, after a finished job, for the person who ran it; and the installed app, at each start,
/// for whoever opens it (sgc-labs/PuddleJumper#142), so every person on the PC who still uses the app is covered with their own rights. It is here, in Sgc.Core,
/// so both use one copy: the apps reference this library, and the setup window's .NET Framework 4.8 build compiles this file in from its source (Sgc.Setup.csproj).
/// A per-machine Velopack install starts its app through <c>Update.exe start</c>, which finds its own folder in Program Files read-only and falls back to
/// <c>%LOCALAPPDATA%\&lt;app id&gt;</c>: it copies <c>Update.exe</c> there, makes an empty <c>packages</c> folder, and writes
/// <c>%LOCALAPPDATA%\velopack\velopack_&lt;app id&gt;.log</c>. Removing the MSI leaves all three.
/// <para>
/// Only that exact layout is removed: the folder holding nothing but Velopack's own <c>Update.exe</c> (by its version information) and, if there, an empty
/// <c>packages</c> folder, or what is left of that once <c>Update.exe</c> is gone (an earlier run ended part-way: only the empty <c>packages</c> folder, or nothing);
/// and that one log, then the <c>velopack</c> folder only if nothing else is in it (other Velopack apps share it). Anything else, or a link
/// anywhere on the way, and the folder is left as it is. Nothing is ever removed with a recursive delete.
/// </para>
/// <para>
/// It runs only as the person whose profile it is, with that person's own rights: never as SYSTEM and never elevated, so it never deletes in a folder a less
/// trusted program could have pointed somewhere else (Microsoft Learn, "Symbolic link and junction attacks"). A run as SYSTEM or as administrator leaves it.
/// </para>
/// </summary>
public static class VelopackLeftovers
{
    private const string UpdateExe = "Update.exe";
    private const string Packages = "packages";
    private const string VelopackProduct = "Velopack";

    /// <summary>
    /// Removes the leftovers from the profile of the person running this process, when it runs as that person and not elevated. Never throws.
    /// </summary>
    /// <param name="appId">The earlier release's Velopack app id (its folder's name), such as <c>PuddleJumper</c>.</param>
    /// <param name="log">Where each thing done or left, and why, is written.</param>
    /// <returns>The paths removed.</returns>
    public static IReadOnlyList<string> RemoveForThisPerson(string appId, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(log);
        try
        {
            if (IsMoreThanThePerson())
            {
                log("earlier per-user copy: not looked for (this program runs as SYSTEM or as administrator, not as the person)");
                return [];
            }
            return RemoveFrom(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), appId, log);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log($"earlier per-user copy: not removed ({e.GetType().Name}: {e.Message})");
            return [];
        }
    }

    /// <summary>
    /// Removes the leftovers under <paramref name="localAppData"/>, when their layout is exactly Velopack's. Never throws: what cannot be removed is logged and left.
    /// </summary>
    /// <param name="localAppData">The person's local application data folder.</param>
    /// <param name="appId">The Velopack app id: letters, digits, dot, hyphen and underscore only, not starting with a dot.</param>
    /// <param name="log">Where each thing done or left, and why, is written.</param>
    /// <returns>The paths removed.</returns>
    public static IReadOnlyList<string> RemoveFrom(string localAppData, string appId, Action<string> log) => RemoveFrom(localAppData, appId, log, IsVelopack);

    /// <summary><see cref="RemoveFrom(string, string, Action{string})"/> with the check of Update.exe's version information given (the tests carry no Velopack binary).</summary>
    /// <param name="localAppData">The person's local application data folder.</param>
    /// <param name="appId">The Velopack app id.</param>
    /// <param name="log">Where each thing done or left is written.</param>
    /// <param name="isVelopack">Whether a file is Velopack's own Update.exe.</param>
    internal static IReadOnlyList<string> RemoveFrom(string localAppData, string appId, Action<string> log, Func<string, bool> isVelopack)
    {
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(isVelopack);
        List<string> removed = [];
        if (string.IsNullOrEmpty(localAppData) || !Path.IsPathRooted(localAppData) || !IsPlainName(appId))
        {
            log("earlier per-user copy: not looked for (no profile folder, or not a plain app id)");
            return removed;
        }
        try
        {
            if (IsRealDirectory(localAppData))
            {
                RemoveFolder(Path.Combine(localAppData, appId), removed, log, isVelopack);
                RemoveLog(Path.Combine(localAppData, "velopack"), "velopack_" + appId + ".log", removed, log);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log($"earlier per-user copy: stopped ({e.GetType().Name}: {e.Message})");
        }
        return removed;
    }

    /// <summary>Whether <paramref name="appId"/> can only name one folder in the profile folder: no separators, no dots alone, nothing Windows reads specially.</summary>
    /// <param name="appId">The app id.</param>
    internal static bool IsPlainName(string? appId) => appId is { Length: > 0 and <= 100 } && Regex.IsMatch(appId, "^[A-Za-z0-9_-][A-Za-z0-9._-]*$") && appId[appId.Length - 1] != '.';

    private static void RemoveFolder(string folder, List<string> removed, Action<string> log, Func<string, bool> isVelopack)
    {
        if (!Directory.Exists(folder)) { return; }
        if (!IsRealDirectory(folder)) { log($"earlier per-user copy: {folder} is a link, left"); return; }
        string[] entries = Directory.GetFileSystemEntries(folder);
        string update = Path.Combine(folder, UpdateExe);
        string packages = Path.Combine(folder, Packages);
        bool onlyOurs = entries.All(e => string.Equals(e, update, StringComparison.OrdinalIgnoreCase) || string.Equals(e, packages, StringComparison.OrdinalIgnoreCase));
        bool hasUpdate = entries.Any(e => string.Equals(e, update, StringComparison.OrdinalIgnoreCase));
        // Update.exe may already be gone: an earlier run that was ended, or could not remove packages, after deleting it leaves the rest to finish now
        if (!onlyOurs || (hasUpdate && (!IsRealFile(update) || !isVelopack(update))))
        {
            log($"earlier per-user copy: {folder} holds more than Velopack's Update.exe and an empty packages folder, left");
            return;
        }
        bool hasPackages = entries.Any(e => string.Equals(e, packages, StringComparison.OrdinalIgnoreCase));
        if (hasPackages && (!IsRealDirectory(packages) || Directory.GetFileSystemEntries(packages).Length != 0))
        {
            log($"earlier per-user copy: {packages} is not an empty folder, left");
            return;
        }
        if (hasUpdate) { File.Delete(update); removed.Add(update); }
        if (hasPackages) { Directory.Delete(packages, recursive: false); removed.Add(packages); }
        Directory.Delete(folder, recursive: false);   // fails, and so leaves it, if anything came into it meanwhile
        removed.Add(folder);
        log($"earlier per-user copy: removed {folder}");
    }

    private static void RemoveLog(string velopack, string name, List<string> removed, Action<string> log)
    {
        if (!Directory.Exists(velopack)) { return; }
        if (!IsRealDirectory(velopack)) { log($"earlier per-user copy: {velopack} is a link, left"); return; }
        string file = Path.Combine(velopack, name);
        if (File.Exists(file))
        {
            if (!IsRealFile(file)) { log($"earlier per-user copy: {file} is a link, left"); return; }
            File.Delete(file);
            removed.Add(file);
            log($"earlier per-user copy: removed {file}");
        }
        // shared by every Velopack app on the PC: removed only when nothing else is in it
        if (Directory.GetFileSystemEntries(velopack).Length == 0)
        {
            Directory.Delete(velopack, recursive: false);
            removed.Add(velopack);
        }
    }

    /// <summary>Whether this process has more than the person's own day-to-day rights: it is SYSTEM, or an administrator's elevated process.</summary>
    internal static bool IsMoreThanThePerson()
    {
        using WindowsIdentity me = WindowsIdentity.GetCurrent();
        return me.IsSystem || new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static bool IsRealDirectory(string path)
    {
        DirectoryInfo d = new(path);
        return d.Exists && (d.Attributes & FileAttributes.ReparsePoint) == 0;
    }

    internal static bool IsRealFile(string path)
    {
        FileInfo f = new(path);
        return f.Exists && (f.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0;
    }

    /// <summary>Whether a file's version information names Velopack as its product, as Velopack's Update.exe does (1.2.161: product "Velopack").</summary>
    /// <param name="path">The file.</param>
    internal static bool IsVelopack(string path)
    {
        try { return string.Equals(FileVersionInfo.GetVersionInfo(path).ProductName, VelopackProduct, StringComparison.Ordinal); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
