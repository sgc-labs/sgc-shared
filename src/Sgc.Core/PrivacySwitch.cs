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
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// The one privacy switch (issue sgc-labs/Chappaai#163): "Keep history and logs", on by default. It is the setting <see cref="SettingName"/> in the app
/// folder's settings.json, which the widget and the .exe apps share, so one choice covers all of them. While it is off, the history
/// (history.json and outages.json) and the error log (errors.log) are not written: figures are kept in memory only and are gone when the
/// app closes. What still works with it off: live figures, notifications and the month's data allowance (counted from memory).
/// <para>
/// Nothing here reads or changes tor's own logs: those are tor's, in the folder its torrc names, and the app keeps no copy of them.
/// settings.json itself stays, because it holds this choice and the person's other choices; it is not a history or a log.
/// </para>
/// </summary>
public static class PrivacySwitch
{
    /// <summary>The name of the setting in settings.json.</summary>
    public const string SettingName = "KeepHistoryAndLogs";

    /// <summary>The setting's default: on.</summary>
    public const bool Default = true;

    // The app's own files in the app folder and nothing else: history.json with its previous save, the copies set aside when it was
    // damaged and the temp files of a save cut short; outages.json with its temp and damaged copies; errors.log and the one before.
    private static readonly Regex Own = new(
        @"^(history\.json(\.bak|\.damaged-[^\\/]*|\.[^\\/]*\.tmp)?|outages\.json(\.tmp|\.damaged-[^\\/]*)?|errors\.log(\.old)?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The settings file in an app folder.</summary>
    public static string SettingsPath(string appDir) => Path.Combine(appDir, "settings.json");

    /// <summary>
    /// True when history and logs are kept: the setting is on or not there, or there is no file (the default is on). False when the file says
    /// so, and when it is there but cannot be read or does not hold a JSON object (empty, or damaged): the person may have turned the switch off, so nothing is written until it
    /// reads again (sgc-labs/sgc-shared#142). Reads the file each time, so a change made by another app is seen.
    /// </summary>
    public static bool IsKeeping(string settingsPath)
    {
        try
        {
            if (string.IsNullOrEmpty(settingsPath) || !Path.IsPathFullyQualified(settingsPath)) { return Default; }
            // read, and see why it failed: File.Exists also says no to a file this account may not look at
            using JsonDocument? doc = PsJson.Parse(File.ReadAllText(settingsPath));
            if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object) { return false; }
            if (!PsJson.Properties(doc.RootElement).TryGetValue(SettingName, out JsonElement value) || value.ValueKind == JsonValueKind.Null) { return Default; }
            return SettingsStore.ConvertValue(Default, Default, value) is not false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return Default;     // no settings file: nothing was chosen
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// The app's own history and log files in <paramref name="appDir"/> (the app folder itself, no folder under it): full paths, none
    /// of them settings.json and none of tor's. Empty when the folder is not a full path or not there.
    /// </summary>
    public static IReadOnlyList<string> KeptFiles(string appDir)
    {
        List<string> found = [];
        try
        {
            if (string.IsNullOrEmpty(appDir) || !Path.IsPathFullyQualified(appDir) || !Directory.Exists(appDir)) { return found; }
            foreach (string file in Directory.EnumerateFiles(appDir))
            {
                if (Own.IsMatch(Path.GetFileName(file))) { found.Add(file); }
            }
        }
        catch (Exception)
        {
            // a folder that cannot be listed has nothing the app can show or remove
        }
        return found;
    }

    /// <summary>
    /// Deletes what <see cref="KeptFiles"/> lists. A file that is a link is removed as the link, never the file it points to; a read-only
    /// file is made writable first. Never throws. Run only after the person has said yes.
    /// </summary>
    public static PrivacyCleanup DeleteKept(string appDir)
    {
        int removed = 0, left = 0;
        foreach (string file in KeptFiles(appDir))
        {
            try
            {
                File.SetAttributes(file, File.GetAttributes(file) & ~FileAttributes.ReadOnly);
                File.Delete(file);
                removed++;
            }
            catch (Exception)
            {
                left++;
            }
        }
        return new PrivacyCleanup(removed, left);
    }
}

/// <summary>How many of the app's own files were removed, and how many could not be (in use, or no permission).</summary>
public sealed record PrivacyCleanup(int Removed, int Left);
