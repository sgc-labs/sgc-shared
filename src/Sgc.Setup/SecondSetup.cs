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
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;

namespace Sgc.Setup;

/// <summary>What is known of a run as Windows is about to take the setup's own entry off the list of installed apps.</summary>
internal sealed record RemovalRun
{
    /// <summary>The entry goes altogether; it stays where another package still needs it.</summary>
    public bool EntryGoes { get; init; }

    public SetupJob Job { get; init; }

    /// <summary>With the window and its questions: not quiet, not passive.</summary>
    public bool WithQuestions { get; init; }

    /// <summary>A newer version's setup runs this one to take the old version away.</summary>
    public bool ForAnUpdate { get; init; }

    /// <summary>The run has an administrator's rights, so it leaves the person's own files alone.</summary>
    public bool Administrator { get; init; }

    public bool System { get; init; }

    /// <summary>Another version is installed too, and uses the same files.</summary>
    public bool OtherVersion { get; init; }
}

/// <summary>
/// A removal with an administrator's rights must not touch files a person can turn into links, and may run as another account. So as it
/// ends it has the desktop start the setup once more, as the person, who then answers for their own files. The second one installs and
/// removes nothing. The two exchange signs without content, in this Windows session only.
/// <para>Another program could give the signs. It could close the removal's window early or keep the question away, and no more: only a
/// press in the second window deletes history or settings.</para>
/// </summary>
internal static class SecondSetup
{
    /// <summary>On the second setup's command line.</summary>
    internal const string Switch = "/afterremoval";

    /// <summary>
    /// How long the removal waits for the second setup to open its file, which Windows Installer's engine takes away next, and then for its
    /// window.
    /// </summary>
    internal static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(10);

    /// <summary>How long the second setup waits for the removal to end well.</summary>
    internal static readonly TimeSpan EndLimit = TimeSpan.FromMinutes(1);

    private const string Uninstalls = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";

    internal static bool IsWanted(RemovalRun run) =>
        run is { EntryGoes: true, Job: SetupJob.Remove, WithQuestions: true, ForAnUpdate: false, Administrator: true, System: false,
            OtherVersion: false };

    internal static bool IsSecond(string? commandLine) =>
        commandLine?.Split(' ').Any(part => string.Equals(part.Trim('"'), Switch, StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>
    /// The setup file Windows keeps for the removal, or null when it is not the one this run was started from, or lies anywhere but in one
    /// folder of the package cache, where only administrators can write.
    /// </summary>
    /// <param name="registered">As the machine's part of the registry names it.</param>
    /// <param name="startedFrom">The file this run was started from.</param>
    /// <param name="cache">The machine's package cache.</param>
    internal static string? KeptFile(string? registered, string? startedFrom, string cache)
    {
        if (string.IsNullOrWhiteSpace(registered) || string.IsNullOrWhiteSpace(startedFrom)) { return null; }
        try
        {
            string file = Path.GetFullPath(registered);
            bool same = string.Equals(file, registered, StringComparison.OrdinalIgnoreCase)
                && string.Equals(file, Path.GetFullPath(startedFrom), StringComparison.OrdinalIgnoreCase);
            string? above = Path.GetDirectoryName(Path.GetDirectoryName(file));
            return same && string.Equals(above, cache, StringComparison.OrdinalIgnoreCase) ? file : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    internal static string PackageCache =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Package Cache");

    /// <summary>The setup file named by the entry on the list of installed apps; null when there is no such entry.</summary>
    /// <param name="key">The bundle's provider key.</param>
    internal static string? Registered(string key)
    {
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using RegistryKey? entry = machine.OpenSubKey(Uninstalls + key);
            if (entry?.GetValue("BundleCachePath") is string path) { return path; }
        }
        return null;
    }

    /// <summary>Whether it came true within the time.</summary>
    internal static bool Until(Func<bool> itIs, TimeSpan limit, Func<TimeSpan> elapsed, Action pause)
    {
        TimeSpan start = elapsed();
        while (!itIs())
        {
            if (elapsed() - start >= limit) { return false; }
            pause();
        }
        return true;
    }

    internal static bool IsSystem()
    {
        using WindowsIdentity me = WindowsIdentity.GetCurrent();
        return me.IsSystem;
    }
}

/// <summary>A sign one of the two setups gives the other, for as long as it is held.</summary>
internal enum SetupSign
{
    /// <summary>The second setup runs, so its file is open.</summary>
    Up,

    /// <summary>The second setup's window is on the screen.</summary>
    OnScreen,

    /// <summary>The second setup found nothing of the person's to ask about.</summary>
    NothingToAsk,

    /// <summary>The removal ended well, and its window waits for the second one.</summary>
    Removed,
}

/// <summary>The signs between the two setups: named events of this Windows session.</summary>
/// <param name="key">The bundle's provider key.</param>
internal sealed class SetupSigns(string key)
{
    private string Name(SetupSign sign) => $@"Local\SGC Labs after removal {key} {sign}";

    /// <summary>Dispose it to take the sign back. Null when Windows will not make it.</summary>
    internal IDisposable? Give(SetupSign sign)
    {
        try { return new EventWaitHandle(false, EventResetMode.ManualReset, Name(sign)); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException) { return null; }
    }

    internal bool Sees(SetupSign sign)
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(Name(sign), out EventWaitHandle? there)) { return false; }
            there?.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException) { return true; }   // it is there, and another account's
        catch (Exception e) when (e is IOException or WaitHandleCannotBeOpenedException) { return false; }
    }
}
