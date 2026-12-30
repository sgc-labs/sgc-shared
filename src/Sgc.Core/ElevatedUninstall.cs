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
/// The removal an app's helper runs for Windows Installer, with no pipe and no prompt (docs/elevated-helper.md, "Removal by the
/// installer"). The installer starts the helper with <see cref="Argument"/> as a deferred action of its own account, only for a complete
/// removal, not an upgrade or a repair: that condition is in the MSI, put there and checked by the app's pack tool. A helper whose app
/// gives no job refuses the argument.
/// </summary>
/// <param name="operation">Makes the operation from the wait it must use between its looks, so the whole run has an end.</param>
/// <param name="keepsSupportLog">Read from the app's own settings, never from the command line.</param>
/// <param name="waits">How long the operation's own waits may add up to before one of them fails.</param>
/// <param name="whole">How long the whole run may take before the helper ends it.</param>
/// <param name="appEnder">Null leaves an open app running.</param>
/// <param name="appEnding">How long ending the app may take, before the removal starts.</param>
/// <param name="startEntry">The app's start-with-Windows value, removed from every signed-in account where it starts the app being removed;
/// null leaves them all.</param>
/// <param name="accounts">HKEY_USERS when left out.</param>
/// <param name="personal">The app's values in a person's own part of the registry, removed from every signed-in account; null leaves them
/// all.</param>
/// <param name="lockWait">How long to wait for another helper to finish.</param>
/// <param name="delay">For a test: the wait between looks at the lock.</param>
/// <param name="clock">For a test: the clock that wait is counted on.</param>
public sealed class ElevatedUninstallJob(Func<Func<TimeSpan, CancellationToken, Task>, IElevatedOperation> operation,
    Func<bool> keepsSupportLog, TimeSpan? waits = null, TimeSpan? whole = null,
    IInstalledAppEnder? appEnder = null, TimeSpan? appEnding = null,
    string? startEntry = null, Func<RegistryKey>? accounts = null, PersonalValues? personal = null, TimeSpan? lockWait = null,
    Func<TimeSpan, CancellationToken, Task>? delay = null, Func<Func<TimeSpan>>? clock = null)
{
    public TimeSpan LockWait { get; } = lockWait ?? TimeSpan.FromSeconds(60);

    /// <summary>The one-helper-at-a-time lock; null when it is still held after <see cref="LockWait"/>.</summary>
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

    public TimeSpan AppEnding { get; } = appEnding ?? TimeSpan.FromSeconds(8);

    /// <summary>
    /// Ends exactly the program at <paramref name="appPath"/>, wherever it is running. Never throws and never fails the removal.
    /// </summary>
    internal void EndApp(string appPath)
    {
        try { _ = appEnder?.EndRunning(appPath, AppEnding); }
        catch (Exception) { /* the removal of the app goes on whatever this meets */ }
    }

    public string? StartEntry { get; } = startEntry;

    /// <summary>
    /// Removes the start-with-Windows value from every signed-in account where it starts exactly <paramref name="appPath"/>, or it would
    /// start a later install at the same place unasked. Never throws.
    /// </summary>
    internal void RemoveStartEntries(string appPath)
    {
        if (StartEntry is string name) { InAccounts(users => StartWithWindows.RemoveFromLoadedAccounts(name, appPath, users)); }
    }

    public PersonalValues? Personal { get; } = personal;

    /// <summary>Removes the app's own values from every signed-in account, so a later install asks again. Never throws.</summary>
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

    /// <summary>Only the name of one of the <see cref="Steps"/> may follow it, never a path.</summary>
    public const string Argument = "--remove-for-uninstall";

    /// <summary>
    /// What Windows Installer may have the helper do before the removal itself, each by its name after <see cref="Argument"/>.
    /// </summary>
    public IReadOnlyList<ElevatedUninstallStep> Steps { get; init; } = [];

    /// <summary>Windows Installer's service runs as this account: the one other than an administrator that may start this mode.</summary>
    public const string LocalSystemSid = "S-1-5-18";

    public TimeSpan Waits { get; } = waits ?? TimeSpan.FromSeconds(35);

    public TimeSpan Whole { get; } = whole ?? TimeSpan.FromSeconds(50);

    internal IElevatedOperation Operation(UninstallDeadline deadline) => operation(deadline.Delay);

    internal bool KeepsSupportLog()
    {
        try
        {
            return TimeLimit.TryRun(keepsSupportLog, ElevatedInstallJob.LogChoiceWithin, CancellationToken.None, out bool keeps) && keeps;
        }
        catch (Exception) { return false; }   // not known: nothing is written on a guess
    }
}

/// <summary>
/// Something a removal does first, in a run of the helper of its own. Unlike the removal's, its exit code says how it went, so the MSI can
/// stop there (<c>Return="check"</c>) or only log it (<c>Return="ignore"</c>).
/// </summary>
public sealed record ElevatedUninstallStep
{
    /// <param name="name">Follows <see cref="ElevatedUninstallJob.Argument"/> on the command line: small letters and hyphens.</param>
    /// <param name="operation">Makes the operation from the wait it must use between its looks.</param>
    /// <param name="waits">How long the operation's own waits may add up to before one of them fails.</param>
    /// <param name="whole">How long the whole run may take before the helper ends, wherever the operation is then: longer than
    /// <paramref name="waits"/>, and than the operation takes to put things back.</param>
    public ElevatedUninstallStep(string name, Func<Func<TimeSpan, CancellationToken, Task>, IElevatedOperation> operation,
        TimeSpan waits, TimeSpan whole)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (name[0] == '-' || name.AsSpan().ContainsAnyExcept(Letters))
        {
            throw new ArgumentException("A step's name is small letters and hyphens.", nameof(name));
        }
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(waits, whole);
        (Name, _operation, Waits, Whole) = (name, operation, waits, whole);
    }

    private static readonly System.Buffers.SearchValues<char> Letters = System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyz-");

    private readonly Func<Func<TimeSpan, CancellationToken, Task>, IElevatedOperation> _operation;

    public string Name { get; }

    public TimeSpan Waits { get; }

    public TimeSpan Whole { get; }

    /// <summary>Refusals that mean there was nothing to do, so the step is done.</summary>
    public IReadOnlyList<ElevatedWhy> NothingToDo { get; init; } = [];

    internal IElevatedOperation Operation(UninstallDeadline deadline) => _operation(deadline.Delay);
}

/// <summary>An operation that waits through this cannot go on past the time it was given.</summary>
public sealed class UninstallDeadline
{
    private readonly TimeSpan _limit;
    private readonly Func<TimeSpan> _elapsed;

    /// <summary>Starts counting now.</summary>
    /// <param name="limit">How much waiting there may be in all.</param>
    /// <param name="elapsed">For a test: the time since the start.</param>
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

    /// <summary>Throws <see cref="TimeoutException"/> when the wait would pass the deadline, and the operation fails there.</summary>
    public Task Delay(TimeSpan span, CancellationToken cancel)
    {
        if (_elapsed() + span > _limit) { throw new TimeoutException("The removal ran out of time."); }
        return Task.Delay(span, cancel);
    }
}

public static partial class ElevatedEntry
{
    /// <summary>
    /// Runs the helper for a Windows Installer removal. It does nothing (exit code 2) unless it is the installed helper, checked as for any
    /// run, has administrator rights, and runs as LocalSystem or a real account on this PC. After that it always exits 0: it never fails
    /// the app's removal itself. An app whose service must not be left on has its MSI stop and delete that service next.
    /// <para>With the lock taken it ends the app if still open, only the program file beside the helper: a running app holds its files and
    /// may restart sharing or write to its folder. A helper still at work after <see cref="ElevatedUninstallJob.LockWait"/> is not
    /// interrupted, and this one ends and changes nothing.</para>
    /// <para>Each signed-in person's choices go last, unless the app may stay (<see cref="IRemovalOperation.AppCanGo"/>) and act against a
    /// choice it no longer finds.</para>
    /// </summary>
    private static async Task<int> RunForUninstallAsync(ElevatedUninstallJob job, string appExeName,
        IElevatedEnvironment env, CancellationToken cancel)
    {
        if (FolderForUninstall(env) is not { } folder) { return ElevatedHost.Refused; }
        ISupportLog log = NoSupportLog.Instance;
        IDisposable? held = null;
        bool leftBehind = false;
        try
        {
            // only a log that is already there: none is made for a removal
            log = job.KeepsSupportLog() ? env.OpenExistingSupportLog(folder) : NoSupportLog.Instance;
            held = await job.TakeLockAsync(env, folder, cancel).ConfigureAwait(false);
            if (held is null)
            {
                log.Refused(SupportRefusal.Busy);   // another helper is still at work: it is not interrupted, and nothing is changed
                return ElevatedHost.Worked;
            }
            // counted from here, so ending the app is inside the whole run's time too
            Task wholeRun = Task.Delay(job.Whole, CancellationToken.None);
            // before anything is removed: the lock is ours, so this is the one run that may; never throws
            job.EndApp(Path.Join(folder, appExeName));
            Stopwatch took = Stopwatch.StartNew();
            IElevatedOperation operation = job.Operation(new UninstallDeadline(job.Waits));
            if (wholeRun.IsCompleted)
            {
                // the app was ended, so this is a removal not finished, not one that changed nothing
                log.RunStarted(SupportVocabulary.OpOf(operation.Name));
                log.RunEnded(SupportOutcome.CouldNotFinish, ElevatedHost.Worked, took.Elapsed);
                return ElevatedHost.Worked;
            }
            void RemoveChoices()
            {
                if (operation is IRemovalOperation { AppCanGo: false }) { return; }
                job.RemoveStartEntries(Path.Join(folder, appExeName));
                job.RemovePersonalValues();
            }

            ElevatedRequest request = new(operation.Name, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D"));
            Task<ElevatedResult> run = Task.Run(() => ElevatedRunner.RunAsync(operation, request, _ => Task.CompletedTask, cancel, log),
                CancellationToken.None);
            if (await Task.WhenAny(run, wholeRun).ConfigureAwait(false) != run && !run.IsCompleted)
            {
                // Out of time: the helper ends, the removal of the app goes on, and what is left stays. The lock and the log are not let
                // go: the run has them until the process ends, so no other helper may start beside it.
                leftBehind = true;
                RemoveChoices();
                return ElevatedHost.Worked;
            }
            ElevatedResult result = await run.ConfigureAwait(false);
            RemoveChoices();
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
                    // the installer lists its files before this helper runs, so it cannot know about this lock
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
            if (user is null
                || !(string.Equals(user, ElevatedUninstallJob.LocalSystemSid, StringComparison.OrdinalIgnoreCase)
                    || (!systemOnly && env.IsRealUser(user))))
            {
                return null;
            }
            string folder = Path.GetDirectoryName(self)!;
            env.SetCurrentFolder(folder);
            return folder;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Runs after the removal's own checks and under its lock.</summary>
    private static async Task<int> RunUninstallStepAsync(ElevatedUninstallJob job, ElevatedUninstallStep step,
        IElevatedEnvironment env, CancellationToken cancel)
    {
        // a program with a person's administrator rights could do for good what they were never asked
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
            Task<ElevatedResult> run = Task.Run(() => ElevatedRunner.RunAsync(operation, request, _ => Task.CompletedTask, cancel, log),
                CancellationToken.None);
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
