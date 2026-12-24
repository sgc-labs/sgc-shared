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
using System.Globalization;
using Sgc.Core;

namespace Sgc.Setup;

/// <summary>What a button of the setup window does.</summary>
public enum SetupButton
{
    /// <summary>No button.</summary>
    None,

    /// <summary>Starts the job the page offers.</summary>
    Go,

    /// <summary>Stops: closes the window before a job, or cancels the job while it runs.</summary>
    Cancel,

    /// <summary>Closes the window.</summary>
    Close,

    /// <summary>
    /// Runs the job again without the window closing (the page that follows the check offers it again): after an install, update or repair failed or was stopped
    /// before Windows changed anything, after an update or repair failed or was stopped part way when the app's program is not there to open, and, as the quiet removal button, after a removal failed.
    /// </summary>
    TryAgain,

    /// <summary>
    /// Starts the app that was just installed, or that a job stopped part way may have closed, as the person signed in, and closes the window once it has started;
    /// when it could not, the window stays and says so (<see cref="SetupScreens.NotOpened"/>).
    /// </summary>
    Open,

    /// <summary>Turns a Repair page into the Remove page, which asks first.</summary>
    AskRemove,

    /// <summary>Opens Windows' list of installed apps, where an earlier install is removed (<see cref="SetupRefusal.RemoveEarlier"/>), and closes the window as <see cref="Open"/> does.</summary>
    OpenAppsList,

    /// <summary>Opens Windows Update in Windows' Settings, where the updates the app needs are installed (<see cref="SetupRefusal.WindowsUpdates"/>), and closes the window as <see cref="Open"/> does.</summary>
    OpenWindowsUpdate,
}

/// <summary>A link of the setup window that opens a page in the person's browser.</summary>
public enum SetupLink
{
    /// <summary>The app's licence (<see cref="SetupFacts.LicencePage"/>).</summary>
    Licence,

    /// <summary>The app's privacy policy (<see cref="SetupFacts.PrivacyPage"/>).</summary>
    Privacy,
}

/// <summary>
/// One screen of the setup window, worked out from the step, the job and the app's words: the window draws it and nothing else (DESIGN_SYSTEM.md section 10).
/// </summary>
/// <param name="Step">Where the run is.</param>
/// <param name="Job">What the run does.</param>
/// <param name="Level">The state's shape before the headline: Good when done, Warning when something is left to do or to look at, Problem when it failed, the ring when nothing happened. A page <see cref="WithoutShape"/> keeps it but does not draw it.</param>
/// <param name="Page">The words.</param>
/// <param name="ShowsProgress">The job's step is on show in the line's place, with the progress bar under it.</param>
/// <param name="Primary">The one primary button, rightmost.</param>
/// <param name="Secondary">The button left of it (Cancel or Close), or none.</param>
/// <param name="Danger">The quiet removal button at the left of the footer, or none.</param>
/// <param name="Status">What a screen reader hears as the hero's state: every screen gives one, as the level's own words are about an app at work, not its setup.</param>
public sealed record SetupScreen(SetupStep Step, SetupJob Job, SummaryLevel Level, SetupPage Page, bool ShowsProgress, SetupButton Primary, SetupButton Secondary, SetupButton Danger, string Status)
{
    /// <summary>
    /// A question, and a page on which work goes on, has no state to show, so no shape stands before its headline, whatever <see cref="Level"/> holds: the ring would say
    /// something untrue, as it means off or not started.
    /// </summary>
    public bool WithoutShape => Step is SetupStep.Checking or SetupStep.Ready or SetupStep.Working;

    /// <summary>Whether the page has the links to the licence and to the privacy policy: every page that offers to install, update or repair.</summary>
    public bool HasLinks => Step == SetupStep.Ready && Job != SetupJob.Remove;

    /// <summary>The words on a button.</summary>
    /// <param name="button">The button.</param>
    /// <param name="words">The app's words.</param>
    public string Label(SetupButton button, SetupWords words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return button switch
        {
            SetupButton.Go or SetupButton.Open or SetupButton.OpenAppsList or SetupButton.OpenWindowsUpdate => Page.Primary,
            SetupButton.Cancel => words.CancelButton,
            SetupButton.Close => words.CloseButton,
            SetupButton.TryAgain => words.TryAgainButton,
            SetupButton.AskRemove => words.RemoveButton,
            _ => string.Empty,
        };
    }
}

/// <summary>Which screen the setup window shows, for every step of every job.</summary>
public static class SetupScreens
{
    /// <summary>What a screen reader hears as the state of a page that offers a job.</summary>
    public const string ReadyStatus = "Ready";

    /// <summary>The state while a job runs.</summary>
    public const string WorkingStatus = "In progress";

    /// <summary>The state of a job that ended well.</summary>
    public const string FinishedStatus = "Finished";

    /// <summary>The state of a job that Windows finishes only with a restart.</summary>
    public const string RestartStatus = "Restart needed";

    /// <summary>The state of a job the person stopped.</summary>
    public const string StoppedStatus = "Stopped";

    /// <summary>The state of a job that failed, or that Windows refused its permission.</summary>
    public const string NotFinishedStatus = "Not finished";

    /// <summary>The state of a run the setup will not do on this PC.</summary>
    public const string RefusedStatus = "Cannot continue";

    /// <summary>Refuses at once, when the setup is built, an app that names earlier upgrade codes (<see cref="SetupFacts.EarlierUpgradeCodes"/>) and gives no page
    /// for them: on a PC with the earlier app the window would have nothing to show.</summary>
    /// <param name="facts">The app's facts.</param>
    public static void CheckEarlier(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.EarlierUpgradeCodes.Count > 0) { _ = RemoveEarlierPage(facts.Words); }
    }

    /// <summary>
    /// Refuses at once, when the setup is built, words that would fail on the window's thread later: the pages for an update or a repair stopped once Windows
    /// began changing the PC must exist for both jobs and have the words of the Open button as Primary, so a page is never missing, or drawn with a blank button,
    /// <see cref="SetupWords.Blocked"/> and <see cref="SetupWords.RestartNeeded"/> must have a page for every job, <see cref="SetupWords.Busy"/> and <see cref="SetupWords.FilesLost"/> one for every job but a removal. <see cref="SetupWords.RemoveStoppedWithoutApp"/> must be given. <see cref="SetupWords.NotOpened"/> and <see cref="SetupWords.NotOpenedYet"/> must have <c>{name}</c> in them, and
    /// <see cref="SetupWords.SettingsName"/> must be given. <see cref="SetupWords.WindowsUpdates"/> must have the words of its Windows Update button as Primary.
    /// </summary>
    /// <param name="words">The app's words.</param>
    public static void CheckMidJobWords(SetupWords words)
    {
        ArgumentNullException.ThrowIfNull(words);
        // No tuples here: this runs in the constructor, before the framework check, and System.ValueTuple is not in .NET Framework 4.6.2's mscorlib
        // (Windows 10 1607 LTSB), so a tuple would end the run with a TypeLoadException instead of the check's quiet answer. Net48BuildTests holds it.
        CheckMidJobPages(nameof(SetupWords.CancelledMidJob), words.CancelledMidJob);
        CheckMidJobPages(nameof(SetupWords.FailedMidJob), words.FailedMidJob);
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
        {
            if (words.Blocked is null || !words.Blocked.TryGetValue(job, out SetupPage? page) || page is null)
            {
                throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.Blocked)} has no page for {job}.");
            }
            if (words.RestartNeeded is null || !words.RestartNeeded.TryGetValue(job, out SetupPage? restart) || restart is null)
            {
                throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.RestartNeeded)} has no page for {job}.");
            }
            if (job != SetupJob.Remove && (words.Busy is null || !words.Busy.TryGetValue(job, out SetupPage? busy) || busy is null))
            {
                throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.Busy)} has no page for {job}.");
            }
            if (job != SetupJob.Remove && (words.FilesLost is null || !words.FilesLost.TryGetValue(job, out SetupPage? lost) || lost is null))
            {
                throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.FilesLost)} has no page for {job}.");
            }
        }
        if (words.RemoveStoppedWithoutApp is null)
        {
            throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.RemoveStoppedWithoutApp)} is missing.");
        }
        if (string.IsNullOrWhiteSpace(words.RemoveButtonSpoken) || string.IsNullOrWhiteSpace(words.LicenceLink) || string.IsNullOrWhiteSpace(words.PrivacyLink))
        {
            throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.RemoveButtonSpoken)}, {nameof(SetupWords.LicenceLink)} or {nameof(SetupWords.PrivacyLink)} is blank.");
        }
        CheckNameLine(nameof(SetupWords.NotOpened), words.NotOpened);
        CheckNameLine(nameof(SetupWords.NotOpenedYet), words.NotOpenedYet);
        if (string.IsNullOrWhiteSpace(words.SettingsName))
        {
            throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.SettingsName)} is missing.");
        }
        if (string.IsNullOrWhiteSpace(words.NotSavedHeading))
        {
            throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.NotSavedHeading)} is blank.");
        }
        _ = WindowsUpdatesPage(words);
    }

    // a line that names what could not be opened: without {name} it would not say what
    private static void CheckNameLine(string name, string? line)
    {
        if (line is null || line.IndexOf("{name}", StringComparison.Ordinal) < 0)
        {
            throw new InvalidOperationException($"SetupWords.{name} needs {{name}} where the name goes.");
        }
    }

    private static void CheckMidJobPages(string name, IReadOnlyDictionary<SetupJob, SetupPage>? pages)
    {
        foreach (SetupJob job in new[] { SetupJob.Update, SetupJob.Repair })
        {
            if (pages is null || !pages.TryGetValue(job, out SetupPage? page) || page is null)
            {
                throw new InvalidOperationException($"SetupWords.{name} has no page for {job}.");
            }
            if (page.Primary.Length == 0)
            {
                throw new InvalidOperationException($"SetupWords.{name}[{job}] needs the words of its Open button as Primary.");
            }
        }
    }

    /// <summary>
    /// Whether this PC's settings refused the job, so its page is <see cref="SetupWords.Blocked"/> (DESIGN_SYSTEM.md section 10 holds the table of codes):
    /// Windows refused the administrator's permission before any package ran (<see cref="SetupFlow.PermissionBlocked"/>), for every job, or Windows Installer
    /// refused an install, an update or a repair by policy (<see cref="SetupFlow.PolicyForbidden"/>). A removal Windows Installer refused keeps the failed
    /// removal's page, as the app's own removal steps may have run before the setup.
    /// </summary>
    /// <param name="errorCode">The run's Windows error code (<see cref="SetupFlow.ExitCodeFor"/>).</param>
    /// <param name="job">The job.</param>
    /// <param name="begun">Whether a package began to run.</param>
    public static bool RefusedByPolicy(int errorCode, SetupJob job, bool begun) =>
        errorCode == SetupFlow.PermissionBlocked && !begun || errorCode == SetupFlow.PolicyForbidden && job != SetupJob.Remove;

    /// <summary>The screen for a step.</summary>
    /// <param name="refusal">Why it will not run, for <see cref="SetupStep.Refused"/>.</param>
    /// <param name="errorCode">The error's number, for <see cref="SetupStep.Failed"/>.</param>
    /// <param name="begun">Whether a package began to run before the run was cancelled or failed. An update's or repair's installer may then have closed the app, so their pages are <see cref="SetupWords.CancelledMidJob"/> and <see cref="SetupWords.FailedMidJob"/>. A removal stopped after that has <see cref="SetupWords.RemoveCancelled"/>, one stopped before it <see cref="SetupWords.Cancelled"/>.</param>
    /// <param name="programThere">Whether the app's program is there to open, for those pages, a stopped or failed removal's and the page that says a newer version is installed. If so they offer Open as primary with Close beside it; if not, a removal's page has only Close and <see cref="SetupWords.RemoveStoppedWithoutApp"/> replaces its line, which asks for the app to be opened.</param>
    /// <param name="restartRequired">Whether Windows must restart the PC to finish a <see cref="SetupStep.Done"/> job. The page is then <see cref="SetupWords.RestartNeeded"/> with the triangle and only Close, since some of the app's files change only on restart.</param>
    /// <param name="filesLost">The restart would take away files the job put in place, so the job did not finish, whatever Windows Installer said.</param>
    public static SetupScreen For(SetupStep step, SetupJob job, SetupRefusal refusal, SetupWords words, int errorCode = 0, bool begun = false, bool programThere = false,
        bool restartRequired = false, bool filesLost = false)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (filesLost)
        {
            SetupPage again = words.FilesLost[job];
            return new(SetupStep.Failed, job, SummaryLevel.Problem, again, false, SetupButton.Close, SetupButton.None, SetupButton.None, NotFinishedStatus);
        }
        if (step == SetupStep.Done && restartRequired)
        {
            return new(step, job, SummaryLevel.Warning, words.RestartNeeded[job], false, SetupButton.Close, SetupButton.None, SetupButton.None, RestartStatus);
        }
        // this PC's settings refused the job, or Windows Installer was busy with another: Windows changed nothing, and a restart is not the advice
        if (step == SetupStep.Failed && (RefusedByPolicy(errorCode, job, begun) || errorCode == SetupFlow.InstallerBusy && job != SetupJob.Remove))
        {
            bool busy = errorCode == SetupFlow.InstallerBusy;
            SetupPage page = WithCode((busy ? words.Busy : words.Blocked)[job], errorCode);
            // Windows Installer refuses as the package starts, after the setup closed the app: an update's or a repair's page opens it again when it can
            bool open = begun && programThere && job is (SetupJob.Update or SetupJob.Repair);
            if (open) { page = page with { Primary = words.FailedMidJob[job].Primary }; }
            return new(step, job, busy ? SummaryLevel.Warning : SummaryLevel.Problem, page, false, open ? SetupButton.Open : busy ? SetupButton.TryAgain : SetupButton.Close,
                open || busy ? SetupButton.Close : SetupButton.None, SetupButton.None, NotFinishedStatus);
        }
        // an update or a repair stopped once Windows began changing the PC: the app may have been closed, so the page says so and opens it again when it can, and when it cannot offers to try again; an install closes no app of its own, and a removal leaves none to open
        if (begun && step is (SetupStep.Cancelled or SetupStep.Failed) && job is (SetupJob.Update or SetupJob.Repair))
        {
            bool failed = step == SetupStep.Failed;
            SetupPage page = (failed ? words.FailedMidJob : words.CancelledMidJob)[job];
            if (programThere && page.Primary.Length == 0)
            {
                throw new InvalidOperationException($"SetupWords.{(failed ? nameof(SetupWords.FailedMidJob) : nameof(SetupWords.CancelledMidJob))}[{job}] needs the words of its Open button as Primary.");
            }
            return new(step, job, failed ? SummaryLevel.Problem : SummaryLevel.Warning, failed ? WithCode(page, errorCode) : page, false,
                programThere ? SetupButton.Open : SetupButton.TryAgain, SetupButton.Close, SetupButton.None, failed ? NotFinishedStatus : StoppedStatus);
        }
        // a removal stopped before its package began, as by a no to Windows, changed nothing, and its page says so; one stopped later says what may be so.
        // A stopped or failed removal leaves the app where it was, closed perhaps: its page opens it when the words give that button and the program is there,
        // and never asks for it to be opened when there is no button to do that with. A failed one can be tried again, unless policy refused it, on the quiet removal button: removal is never
        // the primary button (DESIGN_SYSTEM.md section 5)
        if (job == SetupJob.Remove && step is (SetupStep.Cancelled or SetupStep.Failed))
        {
            bool failed = step == SetupStep.Failed;
            bool untouched = !failed && !begun;
            SetupPage page = failed ? FailedRemovalPage(words, errorCode) : untouched ? words.Cancelled with { Primary = words.RemoveCancelled.Primary } : words.RemoveCancelled;
            if (page.Primary.Length > 0)
            {
                if (!programThere && !untouched) { page = page with { Line = words.RemoveStoppedWithoutApp }; }
                return new(step, job, failed ? SummaryLevel.Problem : untouched ? SummaryLevel.Paused : SummaryLevel.Warning, failed ? WithCode(page, errorCode) : page, false,
                    programThere ? SetupButton.Open : SetupButton.Close, programThere ? SetupButton.Close : SetupButton.None, failed && errorCode != SetupFlow.PolicyForbidden ? SetupButton.TryAgain : SetupButton.None, failed ? NotFinishedStatus : StoppedStatus);
            }
        }
        return step switch
        {
            SetupStep.Checking => new(step, job, SummaryLevel.Paused, words.Checking, false, SetupButton.None, SetupButton.Cancel, SetupButton.None, words.CheckingStatus),
            // removal is never the primary button (DESIGN_SYSTEM.md section 5): before a removal, Cancel is, and Remove sits beside it as the family's question window has it
            SetupStep.Ready when job == SetupJob.Remove => new(step, job, SummaryLevel.Paused, words.Remove, false, SetupButton.Cancel, SetupButton.Go, SetupButton.None, ReadyStatus),
            SetupStep.Ready => new(step, job, SummaryLevel.Paused, ReadyPage(job, words), false, SetupButton.Go, SetupButton.Cancel,
                job == SetupJob.Repair ? SetupButton.AskRemove : SetupButton.None, ReadyStatus),
            SetupStep.Working => new(step, job, SummaryLevel.Paused, words.Working[job], true, SetupButton.None, SetupButton.Cancel, SetupButton.None, WorkingStatus),
            // an app is opened after an install, an update or a repair; nothing is left to open after a removal
            SetupStep.Done => new(step, job, SummaryLevel.Good, words.Done[job], false, job == SetupJob.Remove ? SetupButton.Close : SetupButton.Open,
                job == SetupJob.Remove ? SetupButton.None : SetupButton.Close, SetupButton.None, FinishedStatus),
            // a job that failed can be run again from the page, with Close beside it; a removal from the quiet removal button, as it is never the primary one
            SetupStep.Failed => new(step, job, SummaryLevel.Problem, WithCode(job == SetupJob.Remove ? FailedRemovalPage(words, errorCode) : words.Failed[job], errorCode), false, job == SetupJob.Remove ? SetupButton.Close : SetupButton.TryAgain,
                job == SetupJob.Remove ? SetupButton.None : SetupButton.Close, job == SetupJob.Remove && errorCode != SetupFlow.PolicyForbidden ? SetupButton.TryAgain : SetupButton.None, NotFinishedStatus),
            // a removal stopped once its package began is not "nothing was changed": what its own steps did may stay done
            SetupStep.Cancelled => new(step, job, job == SetupJob.Remove && begun ? SummaryLevel.Warning : SummaryLevel.Paused, job == SetupJob.Remove && begun ? words.RemoveCancelled : words.Cancelled, false,
                job == SetupJob.Remove ? SetupButton.Close : SetupButton.TryAgain, job == SetupJob.Remove ? SetupButton.None : SetupButton.Close, SetupButton.None, StoppedStatus),
            // the fix is a button (DESIGN_SYSTEM.md section 11): the list where the earlier install is removed, with Close beside it
            SetupStep.Refused when refusal == SetupRefusal.RemoveEarlier => new(step, job, SummaryLevel.Problem, RemoveEarlierPage(words), false, SetupButton.OpenAppsList,
                SetupButton.Close, SetupButton.None, RefusedStatus),
            // the same for missing updates: Windows Update, with Close beside it
            SetupStep.Refused when refusal == SetupRefusal.WindowsUpdates => new(step, job, SummaryLevel.Problem, WindowsUpdatesPage(words), false, SetupButton.OpenWindowsUpdate,
                SetupButton.Close, SetupButton.None, RefusedStatus),
            SetupStep.Refused when refusal == SetupRefusal.RestartFirst =>
                new(step, job, SummaryLevel.Warning, words.RestartFirst, false, SetupButton.Close, SetupButton.None, SetupButton.None, RefusedStatus),
            // a newer version is nothing wrong: the page is calm, and opens that version when the words give the button and its program is there
            SetupStep.Refused when refusal == SetupRefusal.NewerInstalled => NewerInstalledScreen(job, words, programThere),
            _ => new(step, job, SummaryLevel.Problem, words.WindowsTooOld, false, SetupButton.Close, SetupButton.None, SetupButton.None, RefusedStatus),
        };
    }

    /// <summary>The failed removal's page. One that policy refused says why as the refusal page does, and what may be lost as the stopped removal's page does: the failed
    /// page's own facts may advise trying again, which is no advice there.</summary>
    private static SetupPage FailedRemovalPage(SetupWords words, int errorCode) => errorCode == SetupFlow.PolicyForbidden
        ? words.Failed[SetupJob.Remove] with { Facts = [.. words.Blocked[SetupJob.Remove].Facts, .. words.RemoveCancelled.Facts], LearnMore = words.Blocked[SetupJob.Remove].LearnMore }
        : words.Failed[SetupJob.Remove];

    private static SetupScreen NewerInstalledScreen(SetupJob job, SetupWords words, bool programThere)
    {
        bool open = programThere && words.NewerInstalled.Primary.Length > 0;
        return new(SetupStep.Refused, job, SummaryLevel.Paused, words.NewerInstalled, false, open ? SetupButton.Open : SetupButton.Close,
            open ? SetupButton.Close : SetupButton.None, SetupButton.None, RefusedStatus);
    }

    /// <summary>
    /// The screen after Open, or a button opening a Settings page, failed: the same page with only Close and <see cref="SetupWords.NotOpened"/> as its line
    /// (<see cref="SetupWords.NotOpenedYet"/> when Windows did not answer in time). The state stays, as the job's result has not changed.
    /// </summary>
    /// <param name="name">The app's name, or <see cref="SetupWords.SettingsName"/>.</param>
    /// <param name="timedOut">Windows did not answer in time, so it may still open.</param>
    public static SetupScreen NotOpened(SetupScreen screen, string name, bool timedOut, SetupWords words)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(words);
        string line = (timedOut ? words.NotOpenedYet : words.NotOpened).Replace("{name}", name, StringComparison.Ordinal);
        return screen with
        {
            Page = screen.Page with { Line = line },
            ShowsProgress = false,
            Primary = SetupButton.Close,
            Secondary = SetupButton.None,
            Danger = SetupButton.None,
        };
    }

    private static SetupPage WindowsUpdatesPage(SetupWords words) =>
        words.WindowsUpdates is { Primary.Length: > 0 } page ? page
            : throw new InvalidOperationException("SetupWords.WindowsUpdates needs the words of its Windows Update button as Primary.");

    private static SetupPage RemoveEarlierPage(SetupWords words) =>
        words.RemoveEarlier is { Primary.Length: > 0 } page ? page
            : throw new InvalidOperationException("An app that names earlier upgrade codes gives SetupWords.RemoveEarlier, with the words of its button as Primary.");

    private static SetupPage ReadyPage(SetupJob job, SetupWords words) => job switch
    {
        SetupJob.Update => words.Update,
        SetupJob.Repair => words.Repair,
        SetupJob.Remove => words.Remove,
        _ => words.Install,
    };

    // the error number goes where the page says {code}: in its line, among its facts and in what Learn more opens
    private static SetupPage WithCode(SetupPage page, int code)
    {
        string number = code.ToString(CultureInfo.InvariantCulture);
        return page with
        {
            Line = page.Line.Replace("{code}", number, StringComparison.Ordinal),
            Facts = [.. page.Facts.Select(f => f.Replace("{code}", number, StringComparison.Ordinal))],
            LearnMore = [.. page.LearnMore.Select(p => p.Replace("{code}", number, StringComparison.Ordinal))],
        };
    }
}
