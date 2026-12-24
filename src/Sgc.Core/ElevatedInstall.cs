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
/// What an app's helper does when Windows Installer has installed or updated the app (docs/elevated-helper.md, "Getting ready at the install"):
/// the one operation it runs with no pipe and no prompt. The installer starts the helper with <see cref="Argument"/>, alone or followed by the SID
/// of the account the setup program runs as (Windows Installer's <c>UserSID</c> property), as a commit action of its own account: after
/// everything else in the install has succeeded, and never in a repair. The condition is in the MSI's tables. A helper whose app gives no job
/// refuses that argument like any other.
/// </summary>
/// <param name="operation">Makes the operation to run, from the folder the helper runs from (its own, already checked). The operation is given no argument, or the one named <see cref="AccountArgument"/>.</param>
/// <param name="keepsSupportLog">True when the person has not turned the helper's support log off (read from the app's own settings, never from the command line).</param>
/// <param name="lockWait">How long to wait for another helper to finish (60 seconds when left out).</param>
/// <param name="givesUpAfter">How long the run may take before the helper ends whatever it is doing (5 minutes when left out).</param>
/// <param name="delay">The wait between looks at the lock; <see cref="Task.Delay(TimeSpan, CancellationToken)"/> when left out (a test replaces it).</param>
/// <param name="clock">Starts a clock and gives the time since; a stopwatch when left out (a test replaces it).</param>
public sealed partial class ElevatedInstallJob(Func<string, IElevatedOperation> operation, Func<bool> keepsSupportLog, TimeSpan? lockWait = null,
    TimeSpan? givesUpAfter = null, Func<TimeSpan, CancellationToken, Task>? delay = null, Func<Func<TimeSpan>>? clock = null)
{
    /// <summary>The helper's first argument for this. It names no path.</summary>
    public const string Argument = "--ready-for-install";

    /// <summary>The name of the one argument the operation may be given: the SID of the account the setup program ran as, when it is a person's who is signed in here (<see cref="NamesAPersonHere"/>).</summary>
    public const string AccountArgument = "userSid";

    /// <summary>How often the lock is looked at while another helper holds it.</summary>
    internal static readonly TimeSpan LockLook = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How long the app's settings have to say whether a log is kept, in this mode and in the removal's. It is read before the run and its own
    /// time limits begin; not known in time is no log.
    /// </summary>
    internal static readonly TimeSpan LogChoiceWithin = TimeSpan.FromSeconds(5);

    /// <summary>How long to wait for another helper to finish.</summary>
    public TimeSpan LockWait { get; } = lockWait ?? TimeSpan.FromSeconds(60);

    /// <summary>
    /// The one time limit: how long the run may take, from when the lock is taken, before the helper ends whatever a step is doing, as a
    /// power cut would, so that an install can never wait for ever. It is minutes on purpose. A slow run is carried through, never stopped
    /// part-way and put back: putting back an update that had all but finished takes as long as finishing it, and stops sharing twice.
    /// </summary>
    public TimeSpan GivesUpAfter { get; } = givesUpAfter ?? TimeSpan.FromMinutes(5);

    /// <summary>
    /// True when the command line is this mode's: <see cref="Argument"/> alone, or followed by one SID or by an empty argument. Windows
    /// Installer writes its <c>UserSID</c> there, which is empty for some installs (and an MSI may write it in quotes), so all three are
    /// the same request. Anything else is not this mode's.
    /// </summary>
    public static bool IsFor(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Length is 1 or 2 && args[0] == Argument && (args.Length == 1 || args[1].Length == 0 || SidShape().IsMatch(args[1]));
    }

    /// <summary>
    /// True when the account on the command line may be passed to the operation. All of these must hold, and each is asked of Windows by the
    /// helper itself, never taken from the command line: it has a person's account's shape (<see cref="AppPeerRule.HasUserSidShape"/>, so never
    /// the system's own or a service's), spelt as Windows spells it; Windows says it is a user's account (<see cref="AppPeerRule.IsRealUser(string?)"/>);
    /// and that account is signed in at this PC now (<see cref="AppPeerRule.IsSignedIn(string?)"/>). The last one leaves out an account that
    /// only had its password typed into Windows' prompt at somebody else's desk, the hidden account that approves under administrator
    /// protection, and an account that is switched off: none of them has a session of its own.
    /// </summary>
    internal static bool NamesAPersonHere(IElevatedEnvironment env, string sid) =>
        AppPeerRule.HasUserSidShape(sid) && AppPeerRule.IsSpeltAsWindowsSpellsIt(sid) && env.IsRealUser(sid) && env.IsSignedIn(sid);

    /// <summary>Makes the operation.</summary>
    internal IElevatedOperation Operation(string folder) => operation(folder);

    /// <summary>Whether the support log may be written.</summary>
    internal bool KeepsSupportLog()
    {
        try { return TimeLimit.TryRun(keepsSupportLog, LogChoiceWithin, CancellationToken.None, out bool keeps) && keeps; }
        catch (Exception) { return false; }   // not known: nothing is written on a guess
    }

    /// <summary>A clock started now.</summary>
    internal Func<TimeSpan> StartClock()
    {
        if (clock is not null) { return clock(); }
        Stopwatch watch = Stopwatch.StartNew();
        return () => watch.Elapsed;
    }

    /// <summary>
    /// The one-helper-at-a-time lock, waited for up to <see cref="LockWait"/>: another helper (the app's own, started by a person) is never
    /// interrupted. Null when it is still held at the end of the wait.
    /// </summary>
    internal Task<IDisposable?> TakeLockAsync(IElevatedEnvironment env, string folder, CancellationToken cancel) =>
        WaitForLockAsync(env, folder, LockWait, StartClock(), delay ?? Task.Delay, cancel);

    /// <summary>Takes the lock, looking every <see cref="LockLook"/> until <paramref name="wait"/> has passed on <paramref name="waited"/>; null when it is still held then. The removal waits the same way.</summary>
    internal static async Task<IDisposable?> WaitForLockAsync(IElevatedEnvironment env, string folder, TimeSpan wait, Func<TimeSpan> waited, Func<TimeSpan, CancellationToken, Task> delay, CancellationToken cancel)
    {
        while (true)
        {
            if (env.TakeLock(folder) is { } held) { return held; }
            if (waited() + LockLook > wait) { return null; }
            await delay(LockLook, cancel).ConfigureAwait(false);
        }
    }

    /// <summary>Any SID, as text. Which SIDs are a person's account is <see cref="AppPeerRule.HasUserSidShape"/>'s to say, not this shape's.</summary>
    [GeneratedRegex(@"^S-1-[0-9]{1,3}(-[0-9]{1,10}){1,14}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SidShape();
}

public static partial class ElevatedEntry
{
    /// <summary>
    /// Runs the helper for a Windows Installer install or update (<see cref="ElevatedInstallJob.Argument"/>). It does nothing and says nothing (exit
    /// code 2, as for any refusal) unless it is the installed helper (its program and everything in its folder checked as for any run: not from a
    /// folder others can change), has administrator rights, and runs as LocalSystem, the account Windows Installer's service runs its actions as.
    /// No other account may start this mode: an administrator has the app's own button, behind Windows' prompt.
    /// After that it always exits 0: it must never fail the app's install. What it could not do, the app's own button does.
    /// <para>
    /// The account on the command line is passed to the operation only when it is a person's account, signed in at this PC now
    /// (<see cref="ElevatedInstallJob.NamesAPersonHere"/>). Any other SID there (the system's own, for an install started by a management
    /// tool; an administrator's whose password was typed at another person's desk) is the same as none: the operation runs with no account.
    /// </para>
    /// <para>
    /// It waits for another helper to finish (<see cref="ElevatedInstallJob.LockWait"/>), then runs the operation to its end, however slow.
    /// Only a run still going after <see cref="ElevatedInstallJob.GivesUpAfter"/> is left behind, whatever it is doing, so the install
    /// cannot wait for ever.
    /// </para>
    /// </summary>
    private static async Task<int> RunForInstallAsync(ElevatedInstallJob job, string[] args, IElevatedEnvironment env, CancellationToken cancel)
    {
        string folder;
        try
        {
            string? self = env.SelfPath;
            if (self is null || !Path.IsPathFullyQualified(self) || env.CheckFolder(self) is not null) { return ElevatedHost.Refused; }
            if (!env.IsAdministrator) { return ElevatedHost.Refused; }
            if (!string.Equals(env.UserSid, ElevatedUninstallJob.LocalSystemSid, StringComparison.OrdinalIgnoreCase)) { return ElevatedHost.Refused; }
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
            // The runner tells the app of each step before it begins it: here nobody listens, and nobody can stop the run part-way.
            Task<ElevatedResult> run = Task.Run(() => ElevatedRunner.RunAsync(operation, request, static _ => Task.CompletedTask, CancellationToken.None, log), CancellationToken.None);
            ElevatedResult result;
            try { result = await run.WaitAsync(job.GivesUpAfter, CancellationToken.None).ConfigureAwait(false); }
            catch (TimeoutException) when (!run.IsCompleted)
            {
                // Stuck for minutes: the helper ends and the install goes on; what is left is what the app's own button puts right. The lock and the log
                // are not let go here: the run still has them until the process ends, a moment from now, and no other helper may start beside it.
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
