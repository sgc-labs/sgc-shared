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
using System.Text.Json;
using Microsoft.Win32;

namespace Sgc.Core;

/// <summary>
/// What an app's helper does when Windows Installer removes the app (issue sgc-labs/Chappaai#222, docs/elevated-helper.md, "Removal by the installer"): the one operation it
/// runs with no pipe and no prompt, and whether it may write its support log. The installer starts the helper with exactly
/// <see cref="Argument"/> as a deferred action of its own account, only for a complete removal (not an upgrade and not a repair): the condition is in
/// the MSI's tables, put there and checked by tools\PjPack. A helper whose app gives no job refuses that argument like any other.
/// </summary>
/// <param name="operation">Makes the operation to run, given the wait the operation must use between its looks (so the whole run has an end). It is the same operation the app's own Remove button runs.</param>
/// <param name="keepsSupportLog">True when the person has not turned the helper's support log off (read from the app's own settings, never from the command line).</param>
/// <param name="waits">How long the operation's own waits may add up to before one of them fails (35 seconds when left out).</param>
/// <param name="whole">How long the whole run may take before the helper ends it (50 seconds when left out).</param>
/// <param name="appEnder">Ends the app's program when the removal finds it still open (issue sgc-labs/PuddleJumper#25); none leaves it alone.</param>
/// <param name="appEnding">How long ending the app may take, before the removal starts (8 seconds when left out).</param>
/// <param name="startEntry">The name of the app's start-with-Windows value (issue sgc-labs/Chappaai#310), taken away from every signed-in account where it starts the app being removed; none leaves them all alone.</param>
/// <param name="accounts">The accounts' registries (HKEY_USERS when left out; a test gives a key of its own).</param>
/// <param name="personal">The values the app keeps in a person's own part of the registry (issue sgc-labs/sgc-shared#122), taken away from every signed-in account; none leaves them all alone.</param>
public sealed class ElevatedUninstallJob(Func<Func<TimeSpan, CancellationToken, Task>, IElevatedOperation> operation, Func<bool> keepsSupportLog, TimeSpan? waits = null, TimeSpan? whole = null, IInstalledAppEnder? appEnder = null, TimeSpan? appEnding = null,
    string? startEntry = null, Func<RegistryKey>? accounts = null, PersonalValues? personal = null)
{
    /// <summary>How long ending the app may take.</summary>
    public TimeSpan AppEnding { get; } = appEnding ?? TimeSpan.FromSeconds(8);

    /// <summary>Ends the app's program, exactly the file at <paramref name="appPath"/>, wherever it is running. Never throws and never fails the removal.</summary>
    internal void EndApp(string appPath)
    {
        try { _ = appEnder?.EndRunning(appPath, AppEnding); }
        catch (Exception) { /* the removal of the app goes on whatever this meets */ }
    }

    /// <summary>The start-with-Windows value's name, or null when the app has none.</summary>
    public string? StartEntry { get; } = startEntry;

    /// <summary>
    /// Takes the app's start-with-Windows value away from every account signed in now where it starts exactly the program at <paramref name="appPath"/>
    /// (<see cref="StartWithWindows.RemoveFromLoadedAccounts"/>): the removal runs as the system, which has no account of the person's to clear, so without
    /// this the value would be left starting a program that is gone, and a later install at the same place would start it again unasked (issue sgc-labs/Chappaai#310).
    /// Never throws and never fails the removal.
    /// </summary>
    internal void RemoveStartEntries(string appPath)
    {
        if (StartEntry is string name) { InAccounts(users => StartWithWindows.RemoveFromLoadedAccounts(name, appPath, users)); }
    }

    /// <summary>The values the app keeps for a person, or null when it has none.</summary>
    public PersonalValues? Personal { get; } = personal;

    /// <summary>
    /// Takes the app's own values away from every account signed in now (<see cref="PersonalValues.RemoveFromLoadedAccounts"/>), so a removed app leaves nothing of
    /// its own in them and a later install asks again. Never throws and never fails the removal.
    /// </summary>
    internal void RemovePersonalValues()
    {
        if (Personal is { } values) { InAccounts(values.RemoveFromLoadedAccounts); }
    }

    private void InAccounts(Func<RegistryKey, int> remove)
    {
        try
        {
            if (accounts is null) { _ = remove(Registry.Users); }
            else
            {
                using RegistryKey given = accounts();
                _ = remove(given);
            }
        }
        catch (Exception) { /* the removal of the app goes on whatever this meets */ }
    }

    /// <summary>The helper's one argument for this: nothing follows it, and it names no path.</summary>
    public const string Argument = "--remove-for-uninstall";

    /// <summary>The account Windows Installer's service runs as: the one account other than an administrator that may start this mode.</summary>
    public const string LocalSystemSid = "S-1-5-18";

    /// <summary>How long the operation's waits may add up to.</summary>
    public TimeSpan Waits { get; } = waits ?? TimeSpan.FromSeconds(35);

    /// <summary>How long the whole run may take.</summary>
    public TimeSpan Whole { get; } = whole ?? TimeSpan.FromSeconds(50);

    /// <summary>Makes the operation, bounded by <paramref name="deadline"/>.</summary>
    internal IElevatedOperation Operation(UninstallDeadline deadline) => operation(deadline.Delay);

    /// <summary>Whether the support log may be written.</summary>
    internal bool KeepsSupportLog()
    {
        try { return keepsSupportLog(); }
        catch (Exception) { return false; }   // not known: nothing is written on a guess
    }
}

/// <summary>A wait that gives up: an operation that waits through this cannot go on past the time it was given.</summary>
public sealed class UninstallDeadline
{
    private readonly TimeSpan _limit;
    private readonly Func<TimeSpan> _elapsed;

    /// <summary>Starts counting now.</summary>
    /// <param name="limit">How much waiting there may be in all.</param>
    /// <param name="elapsed">The time since the start; a stopwatch when left out (a test replaces it).</param>
    public UninstallDeadline(TimeSpan limit, Func<TimeSpan>? elapsed = null)
    {
        _limit = limit;
        if (elapsed is null)
        {
            Stopwatch clock = Stopwatch.StartNew();
            elapsed = () => clock.Elapsed;
        }
        _elapsed = elapsed;
    }

    /// <summary>Waits as <see cref="Task.Delay(TimeSpan, CancellationToken)"/> does, unless that would pass the deadline: then it throws <see cref="TimeoutException"/> and the operation fails there.</summary>
    public Task Delay(TimeSpan span, CancellationToken cancel)
    {
        if (_elapsed() + span > _limit) { throw new TimeoutException("The removal ran out of time."); }
        return Task.Delay(span, cancel);
    }
}

public static partial class ElevatedEntry
{
    /// <summary>
    /// The helper started by Windows Installer for a removal (<see cref="ElevatedUninstallJob.Argument"/>). It does nothing and says nothing (exit code 2, as for any
    /// refusal) unless it is the installed helper (its program and everything in its folder checked as for any run: not from a folder others can change),
    /// with administrator rights, as LocalSystem or as a real account on this PC. Once those pass it ends with exit code 0 whatever happens, because
    /// it must never fail or hold up the removal of the app: what it could not remove is the same as it was before, and the person's own Remove
    /// button does it again. Once the lock is taken, and before the removal starts, it ends the app itself if it is still open (issue sgc-labs/PuddleJumper#25,
    /// <see cref="InstalledAppEnder"/>): only the program file beside the helper, named by the app's file name, never anything else. It is first
    /// because an app that is still running holds its own files and may start the sharing again or write to its folder while the removal works; and it is
    /// after the lock so that a helper which finds another at work (<see cref="SupportRefusal.Busy"/>) ends nothing and changes nothing. Then, with the app
    /// ended, the app's start-with-Windows value is taken from every signed-in account where it starts that program (issue sgc-labs/Chappaai#310).
    /// </summary>
    private static async Task<int> RunForUninstallAsync(ElevatedUninstallJob job, string appExeName, IElevatedEnvironment env, CancellationToken cancel)
    {
        string folder;
        try
        {
            string? self = env.SelfPath;
            if (self is null || !Path.IsPathFullyQualified(self) || env.CheckFolder(self) is not null) { return ElevatedHost.Refused; }
            if (!env.IsAdministrator) { return ElevatedHost.Refused; }
            string? user = env.UserSid;
            if (user is null || !(string.Equals(user, ElevatedUninstallJob.LocalSystemSid, StringComparison.OrdinalIgnoreCase) || env.IsRealUser(user))) { return ElevatedHost.Refused; }
            folder = Path.GetDirectoryName(self)!;
            env.SetCurrentFolder(folder);
        }
        catch (Exception)
        {
            return ElevatedHost.Refused;
        }

        ISupportLog log = NoSupportLog.Instance;
        bool taken = false;
        try
        {
            log = job.KeepsSupportLog() ? env.OpenExistingSupportLog(folder) : NoSupportLog.Instance;   // only a log that is already there: nothing is made for a removal
            using IDisposable? held = env.TakeLock(folder);
            if (held is null)
            {
                log.Refused(SupportRefusal.Busy);   // another helper is at work: it is not interrupted, and nothing is changed
                return ElevatedHost.Worked;
            }
            taken = true;
            Task wholeRun = Task.Delay(job.Whole, CancellationToken.None);   // counted from here, so ending the app is inside the whole run's time too (issue sgc-labs/Chappaai#303)
            job.EndApp(Path.Combine(folder, appExeName));   // first, before anything is removed: the lock is ours, so this is the one run that may; never throws
            job.RemoveStartEntries(Path.Combine(folder, appExeName));   // once the app is ended, so it cannot write the value again; never throws (issue sgc-labs/Chappaai#310)
            job.RemovePersonalValues();   // after it too, for the same reason; never throws
            Stopwatch took = Stopwatch.StartNew();
            IElevatedOperation operation = job.Operation(new UninstallDeadline(job.Waits));
            if (wholeRun.IsCompleted)
            {
                // Ending the app and the start entries used up the whole run's time: the removal is not started only to be left part-way. It changed nothing,
                // so it is logged as a run that could not go ahead, and the helper ends as for any run cut short (exit 0; the person's own button removes it).
                log.RunStarted(SupportVocabulary.OpOf(operation.Name));
                log.RunEnded(SupportOutcome.CouldNotGoAhead, ElevatedHost.Worked, took.Elapsed);
                return ElevatedHost.Worked;
            }
            ElevatedRequest request = new(operation.Name, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D"));
            Task<ElevatedResult> run = Task.Run(() => ElevatedRunner.RunAsync(operation, request, _ => Task.CompletedTask, cancel, log), CancellationToken.None);
            if (await Task.WhenAny(run, wholeRun).ConfigureAwait(false) != run)
            {
                return ElevatedHost.Worked;   // out of time: the helper ends and the removal of the app goes on; what is left is what the person's own button removes
            }
            ElevatedResult result = await run.ConfigureAwait(false);
            log.RunEnded(SupportVocabulary.OutcomeOf(result), SupportVocabulary.WhyOf(result), ElevatedHost.Worked, took.Elapsed);
            return ElevatedHost.Worked;
        }
        catch (Exception)
        {
            log.Refused(SupportRefusal.Unexpected);
            return ElevatedHost.Worked;
        }
        finally
        {
            (log as IDisposable)?.Dispose();
            if (taken)
            {
                // The lock was ours and is let go (the using above has ended), and the log is closed: the lock's files are deleted, so the app's removal
                // leaves nothing behind. The installer's list of files is made before this helper runs, so it cannot name a lock this run made (sgc-labs/sgc-shared#67).
                try { env.RemoveLockFiles(folder); }
                catch (Exception)
                {
                    // the removal of the app goes on whatever is left
                }
            }
        }
    }
}
