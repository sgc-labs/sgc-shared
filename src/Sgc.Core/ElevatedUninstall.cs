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
/// What an app's helper does when Windows Installer removes the app (docs/elevated-helper.md, "Removal by the installer"): the one operation it
/// runs with no pipe and no prompt, and whether it may write its support log. The installer starts the helper with exactly
/// <see cref="Argument"/> as a deferred action of its own account, only for a complete removal (not an upgrade and not a repair): the condition is in
/// the MSI's tables, put there and checked by tools\PjPack. A helper whose app gives no job refuses that argument like any other.
/// </summary>
/// <param name="operation">Makes the operation to run, given the wait the operation must use between its looks (so the whole run has an end).</param>
/// <param name="keepsSupportLog">True when the person has not turned the helper's support log off (read from the app's own settings, never from the command line).</param>
/// <param name="waits">How long the operation's own waits may add up to before one of them fails (35 seconds when left out).</param>
/// <param name="whole">How long the whole run may take before the helper ends it (50 seconds when left out).</param>
/// <param name="appEnder">Ends the app's program when the removal finds it still open; none leaves it alone.</param>
/// <param name="appEnding">How long ending the app may take, before the removal starts (8 seconds when left out).</param>
/// <param name="startEntry">The name of the app's start-with-Windows value, taken away from every signed-in account where it starts the app being removed; none leaves them all alone.</param>
/// <param name="accounts">The accounts' registries (HKEY_USERS when left out; a test gives a key of its own).</param>
/// <param name="personal">The values the app keeps in a person's own part of the registry, taken away from every signed-in account; none leaves them all alone.</param>
/// <param name="lockWait">How long to wait for another helper to finish (60 seconds when left out).</param>
/// <param name="delay">The wait between looks at the lock; <see cref="Task.Delay(TimeSpan, CancellationToken)"/> when left out (a test replaces it).</param>
/// <param name="clock">Starts the clock the wait for the lock is counted on; a stopwatch when left out (a test replaces it).</param>
public sealed class ElevatedUninstallJob(Func<Func<TimeSpan, CancellationToken, Task>, IElevatedOperation> operation, Func<bool> keepsSupportLog, TimeSpan? waits = null, TimeSpan? whole = null, IInstalledAppEnder? appEnder = null, TimeSpan? appEnding = null,
    string? startEntry = null, Func<RegistryKey>? accounts = null, PersonalValues? personal = null, TimeSpan? lockWait = null, Func<TimeSpan, CancellationToken, Task>? delay = null, Func<Func<TimeSpan>>? clock = null)
{
    /// <summary>How long to wait for another helper to finish.</summary>
    public TimeSpan LockWait { get; } = lockWait ?? TimeSpan.FromSeconds(60);

    /// <summary>
    /// The one-helper-at-a-time lock, waited for up to <see cref="LockWait"/>: another helper is never interrupted. Null when it is still held then.
    /// </summary>
    internal Task<IDisposable?> TakeLockAsync(IElevatedEnvironment env, string folder, CancellationToken cancel)
    {
        Func<TimeSpan> waited;
        if (clock is not null) { waited = clock(); }
        else
        {
            Stopwatch watch = Stopwatch.StartNew();
            waited = () => watch.Elapsed;
        }
        return ElevatedInstallJob.WaitForLockAsync(env, folder, LockWait, waited, delay ?? Task.Delay, cancel);
    }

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
    /// Removes the start-with-Windows value from every signed-in account where it starts exactly <paramref name="appPath"/>.
    /// The removal runs as the system, so without this the value would point at a gone program and start a later install at the same place unasked.
    /// Never throws and never fails the removal.
    /// </summary>
    internal void RemoveStartEntries(string appPath)
    {
        if (StartEntry is string name) { InAccounts(users => StartWithWindows.RemoveFromLoadedAccounts(name, appPath, users)); }
    }

    /// <summary>The values the app keeps for a person, or null when it has none.</summary>
    public PersonalValues? Personal { get; } = personal;

    /// <summary>
    /// Removes the app's own values from every signed-in account, so a later install asks again. Never throws and never fails the removal.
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

    /// <summary>What Windows Installer may have the helper do before the removal itself, each by its name after <see cref="Argument"/>; none when left out.</summary>
    public IReadOnlyList<ElevatedUninstallStep> Steps { get; init; } = [];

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
        try { return TimeLimit.TryRun(keepsSupportLog, ElevatedInstallJob.LogChoiceWithin, CancellationToken.None, out bool keeps) && keeps; }
        catch (Exception) { return false; }   // not known: nothing is written on a guess
    }
}

/// <summary>
/// Something a removal does first, in a run of the helper of its own. Unlike the removal's, its exit code says how it went, so the MSI can stop there
/// (<c>Return="check"</c>) or have Windows Installer log it (<c>Return="ignore"</c>).
/// </summary>
public sealed record ElevatedUninstallStep
{
    /// <summary>Makes a step.</summary>
    /// <param name="name">What follows <see cref="ElevatedUninstallJob.Argument"/> on the helper's command line for it: small letters and hyphens.</param>
    /// <param name="operation">Makes the operation to run, given the wait it must use between its looks.</param>
    /// <param name="waits">How long the operation's own waits may add up to before one of them fails.</param>
    /// <param name="whole">How long the whole run may take before the helper ends, wherever the operation is then: longer than <paramref name="waits"/>, and than the operation takes to put things back.</param>
    public ElevatedUninstallStep(string name, Func<Func<TimeSpan, CancellationToken, Task>, IElevatedOperation> operation, TimeSpan waits, TimeSpan whole)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (name[0] == '-' || name.AsSpan().ContainsAnyExcept(Letters)) { throw new ArgumentException("A step's name is small letters and hyphens.", nameof(name)); }
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(waits, whole);
        (Name, _operation, Waits, Whole) = (name, operation, waits, whole);
    }

    private static readonly System.Buffers.SearchValues<char> Letters = System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyz-");

    private readonly Func<Func<TimeSpan, CancellationToken, Task>, IElevatedOperation> _operation;

    /// <summary>What follows the removal's argument for it.</summary>
    public string Name { get; }

    /// <summary>How long the operation's waits may add up to.</summary>
    public TimeSpan Waits { get; }

    /// <summary>How long the whole run may take.</summary>
    public TimeSpan Whole { get; }

    /// <summary>Refusals that mean there was nothing to do, so the step is done.</summary>
    public IReadOnlyList<ElevatedWhy> NothingToDo { get; init; } = [];

    /// <summary>Makes the operation, bounded by <paramref name="deadline"/>.</summary>
    internal IElevatedOperation Operation(UninstallDeadline deadline) => _operation(deadline.Delay);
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
    /// Runs the helper for a Windows Installer removal (<see cref="ElevatedUninstallJob.Argument"/>). It does nothing and says nothing (exit code 2, as for any refusal) unless it is the installed helper
    /// (its program and everything in its folder checked as for any run: not from a folder others can change), has administrator rights, and runs as LocalSystem or a real account on this PC.
    /// After that it always exits 0: it never fails the app's removal itself. What it could not remove stays as before; an app whose service must not be left on has its MSI stop and delete that service next.
    /// After taking the lock and before the removal starts, it ends the app if still open (<see cref="InstalledAppEnder"/>): only the program file beside the helper, named by the app's file name.
    /// A running app holds its files and may restart sharing or write to its folder. It waits for a helper that is at work (<see cref="ElevatedUninstallJob.LockWait"/>); one still at work then (<see cref="SupportRefusal.Busy"/>) is not interrupted, and this one ends and changes nothing.
    /// With the app ended, it removes the app's start-with-Windows value from every signed-in account where it starts that program.
    /// </summary>
    private static async Task<int> RunForUninstallAsync(ElevatedUninstallJob job, string appExeName, IElevatedEnvironment env, CancellationToken cancel)
    {
        if (FolderForUninstall(env) is not { } folder) { return ElevatedHost.Refused; }
        ISupportLog log = NoSupportLog.Instance;
        IDisposable? held = null;
        bool leftBehind = false;
        try
        {
            log = job.KeepsSupportLog() ? env.OpenExistingSupportLog(folder) : NoSupportLog.Instance;   // only a log that is already there: nothing is made for a removal
            held = await job.TakeLockAsync(env, folder, cancel).ConfigureAwait(false);
            if (held is null)
            {
                log.Refused(SupportRefusal.Busy);   // another helper is still at work: it is not interrupted, and nothing is changed
                return ElevatedHost.Worked;
            }
            Task wholeRun = Task.Delay(job.Whole, CancellationToken.None);   // counted from here, so ending the app is inside the whole run's time too
            job.EndApp(Path.Combine(folder, appExeName));   // first, before anything is removed: the lock is ours, so this is the one run that may; never throws
            job.RemoveStartEntries(Path.Combine(folder, appExeName));   // once the app is ended, so it cannot write the value again; never throws
            job.RemovePersonalValues();   // after it too, for the same reason; never throws
            Stopwatch took = Stopwatch.StartNew();
            IElevatedOperation operation = job.Operation(new UninstallDeadline(job.Waits));
            if (wholeRun.IsCompleted)
            {
                // Ending the app and the start entries used up the run's time, so don't start a removal that would stop part-way.
                // The start entries and personal values are already gone, so this is a removal not finished, not one that changed nothing:
                // log it as such and exit 0 like any run cut short.
                log.RunStarted(SupportVocabulary.OpOf(operation.Name));
                log.RunEnded(SupportOutcome.CouldNotFinish, ElevatedHost.Worked, took.Elapsed);
                return ElevatedHost.Worked;
            }
            ElevatedRequest request = new(operation.Name, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D"));
            Task<ElevatedResult> run = Task.Run(() => ElevatedRunner.RunAsync(operation, request, _ => Task.CompletedTask, cancel, log), CancellationToken.None);
            if (await Task.WhenAny(run, wholeRun).ConfigureAwait(false) != run && !run.IsCompleted)
            {
                // Out of time: the helper ends and the removal of the app goes on; what is left stays. The lock and the
                // log are not let go here: the run still has them until the process ends, a moment from now, and no other helper may start beside it.
                leftBehind = true;
                return ElevatedHost.Worked;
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
            if (!leftBehind)
            {
                held?.Dispose();
                (log as IDisposable)?.Dispose();
                if (held is not null)
                {
                    // The lock is released and the log closed, so delete the lock's files to leave nothing behind.
                    // The installer lists its files before this helper runs, so it cannot know about this lock.
                    try { env.RemoveLockFiles(folder); }
                    catch (Exception)
                    {
                        // the removal of the app goes on whatever is left
                    }
                }
            }
        }
    }

    private static string? FolderForUninstall(IElevatedEnvironment env, bool systemOnly = false)
    {
        try
        {
            string? self = env.SelfPath;
            if (self is null || !Path.IsPathFullyQualified(self) || env.CheckFolder(self) is not null) { return null; }
            if (!env.IsAdministrator) { return null; }
            string? user = env.UserSid;
            if (user is null || !(string.Equals(user, ElevatedUninstallJob.LocalSystemSid, StringComparison.OrdinalIgnoreCase) || (!systemOnly && env.IsRealUser(user)))) { return null; }
            string folder = Path.GetDirectoryName(self)!;
            env.SetCurrentFolder(folder);
            return folder;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Runs an <see cref="ElevatedUninstallStep"/>, after the removal's own checks and under its lock.</summary>
    private static async Task<int> RunUninstallStepAsync(ElevatedUninstallJob job, ElevatedUninstallStep step, IElevatedEnvironment env, CancellationToken cancel)
    {
        // A program with a person's administrator rights could do for good what they were never asked.
        if (FolderForUninstall(env, systemOnly: true) is not { } folder) { return ElevatedHost.Refused; }
        ISupportLog log = NoSupportLog.Instance;
        IDisposable? held = null;
        bool leftBehind = false;
        try
        {
            log = job.KeepsSupportLog() ? env.OpenExistingSupportLog(folder) : NoSupportLog.Instance;
            held = await job.TakeLockAsync(env, folder, cancel).ConfigureAwait(false);
            if (held is null)
            {
                log.Refused(SupportRefusal.Busy);
                return ElevatedHost.Failed;
            }
            Task wholeRun = Task.Delay(step.Whole, CancellationToken.None);
            Stopwatch took = Stopwatch.StartNew();
            IElevatedOperation operation = step.Operation(new UninstallDeadline(step.Waits));
            ElevatedRequest request = new(operation.Name, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D"));
            Task<ElevatedResult> run = Task.Run(() => ElevatedRunner.RunAsync(operation, request, _ => Task.CompletedTask, cancel, log), CancellationToken.None);
            if (await Task.WhenAny(run, wholeRun).ConfigureAwait(false) != run && !run.IsCompleted)
            {
                leftBehind = true;   // the run has the lock and the log until this process ends
                return ElevatedHost.Failed;
            }
            ElevatedResult result = await run.ConfigureAwait(false);
            int code = result.Done || step.NothingToDo.Contains(result.Why) ? ElevatedHost.Worked : ElevatedHost.Failed;
            log.RunEnded(SupportVocabulary.OutcomeOf(result), SupportVocabulary.WhyOf(result), code, took.Elapsed);
            return code;
        }
        catch (Exception)
        {
            log.Refused(SupportRefusal.Unexpected);
            return ElevatedHost.Failed;
        }
        finally
        {
            if (!leftBehind)
            {
                held?.Dispose();
                (log as IDisposable)?.Dispose();
            }
        }
    }
}
