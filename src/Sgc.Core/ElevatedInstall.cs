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
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// The one operation an app's helper runs with no pipe and no prompt once Windows Installer has installed or updated the app
/// (docs/elevated-helper.md, "Getting ready at the install"). The installer starts the helper with <see cref="Argument"/>, alone or
/// followed by the SID of the account the setup program runs as (Windows Installer's <c>UserSID</c> property), as a commit action of its
/// own account: after everything else in the install has succeeded, and never in a repair.
/// </summary>
/// <param name="operation">Makes the operation from the folder the helper runs from, already checked. The operation is given no argument,
/// or the one named <see cref="AccountArgument"/>.</param>
/// <param name="keepsSupportLog">Read from the app's own settings, never from the command line.</param>
/// <param name="lockWait">How long to wait for another helper to finish.</param>
/// <param name="givesUpAfter">See <see cref="GivesUpAfter"/>.</param>
/// <param name="delay">For a test: the wait between looks at the lock.</param>
/// <param name="clock">For a test: starts a clock and gives the time since.</param>
public sealed partial class ElevatedInstallJob(Func<string, IElevatedOperation> operation,
    Func<bool> keepsSupportLog, TimeSpan? lockWait = null,
    TimeSpan? givesUpAfter = null, Func<TimeSpan, CancellationToken, Task>? delay = null, Func<Func<TimeSpan>>? clock = null)
{
    /// <summary>The helper's first argument. It names no path.</summary>
    public const string Argument = "--ready-for-install";

    /// <summary>
    /// The one argument the operation may be given: the SID of the account the setup program ran as, when <see cref="NamesAPersonHere"/>.
    /// </summary>
    public const string AccountArgument = "userSid";

    internal static readonly TimeSpan LockLook = TimeSpan.FromMilliseconds(500);

    /// <summary>For the app's settings to say whether a log is kept, here and in the removal; not known in time is no log.</summary>
    internal static readonly TimeSpan LogChoiceWithin = TimeSpan.FromSeconds(5);

    public TimeSpan LockWait { get; } = lockWait ?? TimeSpan.FromSeconds(60);

    /// <summary>
    /// From when the lock is taken until the helper ends whatever a step is doing, so an install can never wait for ever. Minutes on
    /// purpose: putting back an update that had all but finished takes as long as finishing it, and stops sharing twice.
    /// </summary>
    public TimeSpan GivesUpAfter { get; } = givesUpAfter ?? TimeSpan.FromMinutes(5);

    /// <summary>
    /// True for <see cref="Argument"/> alone, or followed by one SID or by an empty argument, as Windows Installer's <c>UserSID</c> is
    /// empty for some installs.
    /// </summary>
    public static bool IsFor(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Length is 1 or 2 && args[0] == Argument && (args.Length == 1 || args[1].Length == 0 || SidShape().IsMatch(args[1]));
    }

    /// <summary>
    /// True when the account on the command line may be passed to the operation: it has the shape of a person's account, spelt as Windows
    /// spells it, is a user's, and is signed in at this PC now. The last leaves out an account that only had its password typed into
    /// Windows' prompt at somebody else's desk, and the hidden account that approves under administrator protection.
    /// </summary>
    internal static bool NamesAPersonHere(IElevatedEnvironment env, string sid) =>
        AppPeerRule.HasUserSidShape(sid) && AppPeerRule.IsSpeltAsWindowsSpellsIt(sid) && env.IsRealUser(sid) && env.IsSignedIn(sid);

    internal IElevatedOperation Operation(string folder) => operation(folder);

    internal bool KeepsSupportLog()
    {
        try { return TimeLimit.TryRun(keepsSupportLog, LogChoiceWithin, CancellationToken.None, out bool keeps) && keeps; }
        catch (Exception) { return false; }   // not known: nothing is written on a guess
    }

    internal Func<TimeSpan> StartClock()
    {
        if (clock is not null) { return clock(); }
        Stopwatch watch = Stopwatch.StartNew();
        return () => watch.Elapsed;
    }

    /// <summary>
    /// The one-helper-at-a-time lock; null when it is still held after <see cref="LockWait"/>. Another helper is never interrupted.
    /// </summary>
    internal Task<IDisposable?> TakeLockAsync(IElevatedEnvironment env, string folder, CancellationToken cancel) =>
        WaitForLockAsync(env, folder, LockWait, StartClock(), delay ?? Task.Delay, cancel);

    /// <summary>
    /// Looks every <see cref="LockLook"/> until <paramref name="wait"/> has passed on <paramref name="waited"/>; null when the lock is
    /// still held then. The removal waits the same way.
    /// </summary>
    internal static async Task<IDisposable?> WaitForLockAsync(IElevatedEnvironment env, string folder, TimeSpan wait, Func<TimeSpan> waited,
        Func<TimeSpan, CancellationToken, Task> delay, CancellationToken cancel)
    {
        while (true)
        {
            if (env.TakeLock(folder) is { } held) { return held; }
            if (waited() + LockLook > wait) { return null; }
            await delay(LockLook, cancel).ConfigureAwait(false);
        }
    }

    /// <summary>Any SID, as text. Which SIDs are a person's is <see cref="AppPeerRule.HasUserSidShape"/>'s to say.</summary>
    [GeneratedRegex(@"^S-1-[0-9]{1,3}(-[0-9]{1,10}){1,14}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SidShape();
}

public static partial class ElevatedEntry
{
    /// <summary>
    /// Runs the helper for a Windows Installer install or update. It does nothing (exit code 2) unless it is the installed helper, checked
    /// as for any run, has administrator rights, and runs as LocalSystem, the account Windows Installer's service runs its actions as. An
    /// administrator is refused, unlike at the removal: they have the app's own button. After those checks it always exits 0: it must
    /// never fail the app's install, and what it could not do that button does.
    /// <para>The account on the command line is passed on only when <see cref="ElevatedInstallJob.NamesAPersonHere"/>; any other is the
    /// same as none.</para>
    /// <para>It waits for another helper to finish, then runs the operation to its end. Only a run still going after
    /// <see cref="ElevatedInstallJob.GivesUpAfter"/> is left behind.</para>
    /// </summary>
    private static async Task<int> RunForInstallAsync(ElevatedInstallJob job, string[] args,
        IElevatedEnvironment env, CancellationToken cancel)
    {
        string folder;
        try
        {
            string? self = env.SelfPath;
            if (self is null || !Path.IsPathFullyQualified(self) || env.CheckFolder(self) is not null) { return ElevatedHost.Refused; }
            if (!env.IsAdministrator) { return ElevatedHost.Refused; }
            if (!string.Equals(env.UserSid, ElevatedUninstallJob.LocalSystemSid, StringComparison.OrdinalIgnoreCase))
            {
                return ElevatedHost.Refused;
            }
            folder = Path.GetDirectoryName(self)!;
            env.SetCurrentFolder(folder);
        }
        catch (Exception)
        {
            return ElevatedHost.Refused;
        }

        ISupportLog log = NoSupportLog.Instance;
        IDisposable? held = null;
        bool leftBehind = false;
        try
        {
            log = job.KeepsSupportLog() ? env.OpenSupportLog(folder) : NoSupportLog.Instance;
            if (env.AnyInUse(Path.Combine(folder, Path.GetFileName(env.SelfPath!))))
            {
                log.Refused(SupportRefusal.FilesInUse);   // the app's own button does it later
                return ElevatedHost.Worked;
            }
            held = await job.TakeLockAsync(env, folder, cancel).ConfigureAwait(false);
            if (held is null)
            {
                log.Refused(SupportRefusal.Busy);   // another helper is still at work: it is not interrupted, and nothing is changed
                return ElevatedHost.Worked;
            }
            Dictionary<string, JsonElement> given = [];
            if (args.Length == 2 && ElevatedInstallJob.NamesAPersonHere(env, args[1]))
            {
                using JsonDocument text = JsonDocument.Parse('"' + args[1] + '"');   // digits and hyphens only, by the shape just checked
                given[ElevatedInstallJob.AccountArgument] = text.RootElement.Clone();
            }
            IElevatedOperation operation = job.Operation(folder);
            ElevatedRequest request = new(operation.Name, given, Guid.NewGuid().ToString("D"));
            Func<TimeSpan> took = job.StartClock();
            // the runner reports each step before it begins it: here nobody listens, and nobody can stop the run part-way
            Task<ElevatedResult> run = Task.Run(() => ElevatedRunner.RunAsync(operation, request, static _ => Task.CompletedTask,
                CancellationToken.None, log), CancellationToken.None);
            ElevatedResult result;
            try { result = await run.WaitAsync(job.GivesUpAfter, CancellationToken.None).ConfigureAwait(false); }
            catch (TimeoutException) when (!run.IsCompleted)
            {
                // Stuck for minutes: the helper ends and the install goes on; the app's own button puts right what is left. The lock and
                // the log are not let go: the run has them until the process ends, a moment from now, and no other helper may start beside
                // it.
                leftBehind = true;
                return ElevatedHost.Worked;
            }
            log.RunEnded(SupportVocabulary.OutcomeOf(result), SupportVocabulary.WhyOf(result), ElevatedHost.Worked, took());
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
            }
        }
    }
}
