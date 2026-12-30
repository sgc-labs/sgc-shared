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

    /// <summary>Runs the job again without the window closing. After a failed removal it is the quiet removal button.</summary>
    TryAgain,

    /// <summary>
    /// Starts the app as the person signed in, and closes the window once it has started; when it could not, the window stays and says so
    /// (<see cref="SetupScreens.NotOpened"/>).
    /// </summary>
    Open,

    /// <summary>Turns a Repair page into the Remove page, which asks first.</summary>
    AskRemove,

    /// <summary>
    /// Opens Windows' list of installed apps, where an earlier install is removed, and closes the window as <see cref="Open"/> does.
    /// </summary>
    OpenAppsList,

    /// <summary>Opens Windows Update in Windows' Settings, and closes the window as <see cref="Open"/> does.</summary>
    OpenWindowsUpdate,

    /// <summary>After a removal: leaves the person's files, and closes the window.</summary>
    Keep,

    /// <summary>After a removal: deletes the person's files.</summary>
    Delete,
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
/// One screen of the setup window, worked out from the step, the job and the app's words: the window draws it and nothing else
/// (DESIGN_SYSTEM.md section 10).
/// </summary>
/// <param name="Level"> Good when done, Warning when something is left to do or to look at, Problem when it failed, Paused when nothing
/// happened. A page <see cref="WithoutShape"/> keeps it but does not draw it. </param>
/// <param name="ShowsProgress">The job's step is on show in the line's place, with the progress bar under it.</param>
/// <param name="Danger">The quiet removal button at the left of the footer, or none.</param>
/// <param name="Status">What a screen reader hears as the state: the level's own words are about an app at work, not its setup.</param>
public sealed record SetupScreen(SetupStep Step, SetupJob Job, SummaryLevel Level, SetupPage Page, bool ShowsProgress, SetupButton Primary,
    SetupButton Secondary, SetupButton Danger, string Status)
{
    /// <summary>A question, or a page on which work goes on, has no state: the ring would say something untrue, as it means off.</summary>
    public bool WithoutShape => Step is SetupStep.Checking or SetupStep.Ready or SetupStep.Working;

    /// <summary>Not after a removal or a failure, nor while Windows still has to restart.</summary>
    public bool IsInstalled => Step == SetupStep.Done && Job != SetupJob.Remove && Level == SummaryLevel.Good;

    /// <summary>Whether the page has the links to the licence and the privacy policy.</summary>
    public bool HasLinks => Step == SetupStep.Ready && Job != SetupJob.Remove;

    /// <summary>The words of <see cref="SetupButton.Delete"/>.</summary>
    public string DeleteLabel { get; init; } = string.Empty;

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
            SetupButton.Keep => Page.Primary,
            SetupButton.Delete => DeleteLabel,
            _ => string.Empty,
        };
    }
}

/// <summary>Which screen the setup window shows, for every step of every job.</summary>
public static class SetupScreens
{
    /// <summary>The question after a removal. Keep is the button Enter and Escape press.</summary>
    internal static SetupScreen AskAfterwards(SetupAfterwards words) =>
        new(SetupStep.Ready, SetupJob.Remove, SummaryLevel.Paused, words.Question with { Primary = words.KeepButton }, false,
            SetupButton.Keep, SetupButton.Delete, SetupButton.None, ReadyStatus) { DeleteLabel = words.DeleteButton };

    /// <summary>What became of the files once the person had them deleted.</summary>
    internal static SetupScreen Afterwards(SetupAfterwards words, bool someLeft) =>
        new(SetupStep.Done, SetupJob.Remove, someLeft ? SummaryLevel.Warning : SummaryLevel.Good, someLeft ? words.SomeLeft : words.Deleted,
            false, SetupButton.Close, someLeft ? SetupButton.TryAgain : SetupButton.None, SetupButton.None,
            someLeft ? NotFinishedStatus : FinishedStatus);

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

    /// <summary>Refuses as the setup is built, not on a PC that has the earlier app, where the window would have nothing to show.</summary>
    public static void CheckEarlier(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.EarlierUpgradeCodes.Count > 0) { _ = RemoveEarlierPage(facts.Words); }
    }

    /// <summary>
    /// Refuses as the setup is built words that would fail later, on the window's thread: a page or a button's words missing.
    /// </summary>
    public static void CheckMidJobWords(SetupWords words)
    {
        ArgumentNullException.ThrowIfNull(words);
        // No tuples here: this runs before the framework check, and .NET Framework 4.6.2 (Windows 10 1607 LTSB) has no System.ValueTuple.
        // One would end the run with a TypeLoadException. Net48BuildTests holds it.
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
            if (job != SetupJob.Remove
                && (words.FilesLost is null || !words.FilesLost.TryGetValue(job, out SetupPage? lost) || lost is null))
            {
                throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.FilesLost)} has no page for {job}.");
            }
        }
        if (words.RemoveStoppedWithoutApp is null)
        {
            throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.RemoveStoppedWithoutApp)} is missing.");
        }
        if (string.IsNullOrWhiteSpace(words.RemoveButtonSpoken)
            || string.IsNullOrWhiteSpace(words.LicenceLink)
            || string.IsNullOrWhiteSpace(words.PrivacyLink)
            || string.IsNullOrWhiteSpace(words.PageNotOpened))
        {
            throw new InvalidOperationException($"SetupWords.{nameof(SetupWords.RemoveButtonSpoken)}, {nameof(SetupWords.LicenceLink)}, "
                + $"{nameof(SetupWords.PrivacyLink)} or {nameof(SetupWords.PageNotOpened)} is blank.");
        }
        CheckNameLine(nameof(SetupWords.NotOpened), words.NotOpened);
        CheckNameLine(nameof(SetupWords.NotOpenedYet), words.NotOpenedYet);
        CheckNameLine(nameof(SetupWords.NotOpenedAgain), words.NotOpenedAgain);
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
    /// Whether this PC's settings refused the job, so its page is <see cref="SetupWords.Blocked"/>. A removal that Windows Installer
    /// refused keeps the failed removal's page, as the app's own removal steps may have run before.
    /// </summary>
    /// <param name="errorCode">The run's Windows error code (<see cref="SetupFlow.ExitCodeFor"/>).</param>
    /// <param name="begun">Whether a package began to run.</param>
    public static bool RefusedByPolicy(int errorCode, SetupJob job, bool begun) =>
        errorCode == SetupFlow.PermissionBlocked && !begun || errorCode == SetupFlow.PolicyForbidden && job != SetupJob.Remove;

    /// <summary>The screen for a step.</summary>
    /// <param name="refusal">Why it will not run, for <see cref="SetupStep.Refused"/>.</param>
    /// <param name="errorCode">The error's number, for <see cref="SetupStep.Failed"/>.</param>
    /// <param name="begun">Whether a package began to run before the run was stopped or failed: the app may have been closed then.</param>
    /// <param name="programThere">Whether the app's program is there, so that a page can offer Open.</param>
    /// <param name="restartRequired">Windows must restart the PC to finish a <see cref="SetupStep.Done"/> job.</param>
    /// <param name="filesLost">The restart would take away files the job put in place, so the job did not finish.</param>
    public static SetupScreen For(SetupStep step, SetupJob job, SetupRefusal refusal, SetupWords words, int errorCode = 0,
        bool begun = false, bool programThere = false,
        bool restartRequired = false, bool filesLost = false)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (filesLost)
        {
            SetupPage again = words.FilesLost[job];
            return new(SetupStep.Failed, job, SummaryLevel.Problem, again, false, SetupButton.Close, SetupButton.None,
                SetupButton.None, NotFinishedStatus);
        }
        if (step == SetupStep.Done && restartRequired)
        {
            return new(step, job, SummaryLevel.Warning, words.RestartNeeded[job], false, SetupButton.Close, SetupButton.None,
                SetupButton.None, RestartStatus);
        }
        if (step == SetupStep.Failed
            && (RefusedByPolicy(errorCode, job, begun) || errorCode == SetupFlow.InstallerBusy && job != SetupJob.Remove))
        {
            bool busy = errorCode == SetupFlow.InstallerBusy;
            SetupPage page = WithCode((busy ? words.Busy : words.Blocked)[job], errorCode);
            // Windows Installer refuses as the package starts, after setup closed the app
            bool open = begun && programThere && job is (SetupJob.Update or SetupJob.Repair);
            if (open) { page = page with { Primary = words.FailedMidJob[job].Primary }; }
            return new(step, job, busy ? SummaryLevel.Warning : SummaryLevel.Problem, page, false,
                open ? SetupButton.Open : busy ? SetupButton.TryAgain : SetupButton.Close,
                open || busy ? SetupButton.Close : SetupButton.None, SetupButton.None, NotFinishedStatus);
        }
        // the app may have been closed, so the page offers to open it again
        if (begun && step is (SetupStep.Cancelled or SetupStep.Failed) && job is (SetupJob.Update or SetupJob.Repair))
        {
            bool failed = step == SetupStep.Failed;
            SetupPage page = (failed ? words.FailedMidJob : words.CancelledMidJob)[job];
            if (programThere && page.Primary.Length == 0)
            {
                throw new InvalidOperationException(
                    $"SetupWords.{(failed ? nameof(SetupWords.FailedMidJob) : nameof(SetupWords.CancelledMidJob))}[{job}] "
                        + "needs the words of its Open button as Primary.");
            }
            return new(step, job, failed ? SummaryLevel.Problem : SummaryLevel.Warning, failed ? WithCode(page, errorCode) : page, false,
                programThere ? SetupButton.Open : SetupButton.TryAgain, SetupButton.Close, SetupButton.None,
                failed ? NotFinishedStatus : StoppedStatus);
        }
        // The app is still there, closed perhaps. Without its program the page never asks for it to be opened. A failed removal can be
        // tried again, unless policy refused it, on the quiet removal button: removal is never the primary one (DESIGN_SYSTEM.md section 5)
        if (job == SetupJob.Remove && step is (SetupStep.Cancelled or SetupStep.Failed))
        {
            bool failed = step == SetupStep.Failed;
            bool untouched = !failed && !begun;
            SetupPage page = failed ? FailedRemovalPage(words, errorCode)
                : untouched ? words.Cancelled with { Primary = words.RemoveCancelled.Primary }
                : words.RemoveCancelled;
            if (page.Primary.Length > 0)
            {
                if (!programThere && !untouched) { page = page with { Line = words.RemoveStoppedWithoutApp }; }
                return new(step, job, failed ? SummaryLevel.Problem : untouched ? SummaryLevel.Paused : SummaryLevel.Warning,
                    failed ? WithCode(page, errorCode) : page, false,
                    programThere ? SetupButton.Open : SetupButton.Close, programThere ? SetupButton.Close : SetupButton.None,
                    failed && errorCode != SetupFlow.PolicyForbidden ? SetupButton.TryAgain : SetupButton.None,
                    failed ? NotFinishedStatus : StoppedStatus);
            }
        }
        return step switch
        {
            SetupStep.Checking => new(step, job, SummaryLevel.Paused, words.Checking, false, SetupButton.None, SetupButton.Cancel,
                SetupButton.None, words.CheckingStatus),
            // removal is never the primary button (DESIGN_SYSTEM.md section 5)
            SetupStep.Ready when job == SetupJob.Remove => new(step, job, SummaryLevel.Paused, words.Remove, false, SetupButton.Cancel,
                SetupButton.Go, SetupButton.None, ReadyStatus),
            SetupStep.Ready => new(step, job, SummaryLevel.Paused, ReadyPage(job, words), false, SetupButton.Go, SetupButton.Cancel,
                job == SetupJob.Repair ? SetupButton.AskRemove : SetupButton.None, ReadyStatus),
            SetupStep.Working => new(step, job, SummaryLevel.Paused, words.Working[job], true, SetupButton.None, SetupButton.Cancel,
                SetupButton.None, WorkingStatus),
            SetupStep.Done => new(step, job, SummaryLevel.Good, words.Done[job], false,
                job == SetupJob.Remove ? SetupButton.Close : SetupButton.Open,
                job == SetupJob.Remove ? SetupButton.None : SetupButton.Close, SetupButton.None, FinishedStatus),
            SetupStep.Failed => new(step, job, SummaryLevel.Problem,
                WithCode(job == SetupJob.Remove ? FailedRemovalPage(words, errorCode) : words.Failed[job], errorCode), false,
                job == SetupJob.Remove ? SetupButton.Close : SetupButton.TryAgain,
                job == SetupJob.Remove ? SetupButton.None : SetupButton.Close,
                job == SetupJob.Remove && errorCode != SetupFlow.PolicyForbidden ? SetupButton.TryAgain : SetupButton.None,
                NotFinishedStatus),
            // what the removal's own steps did may stay done
            SetupStep.Cancelled => new(step, job, job == SetupJob.Remove && begun ? SummaryLevel.Warning : SummaryLevel.Paused,
                job == SetupJob.Remove && begun ? words.RemoveCancelled : words.Cancelled, false,
                job == SetupJob.Remove ? SetupButton.Close : SetupButton.TryAgain,
                job == SetupJob.Remove ? SetupButton.None : SetupButton.Close, SetupButton.None, StoppedStatus),
            SetupStep.Refused when refusal == SetupRefusal.RemoveEarlier => new(step, job, SummaryLevel.Problem, RemoveEarlierPage(words),
                false, SetupButton.OpenAppsList,
                SetupButton.Close, SetupButton.None, RefusedStatus),
            SetupStep.Refused when refusal == SetupRefusal.WindowsUpdates => new(step, job, SummaryLevel.Problem, WindowsUpdatesPage(words),
                false, SetupButton.OpenWindowsUpdate,
                SetupButton.Close, SetupButton.None, RefusedStatus),
            SetupStep.Refused when refusal == SetupRefusal.RestartFirst =>
                new(step, job, SummaryLevel.Warning, words.RestartFirst, false, SetupButton.Close, SetupButton.None,
                    SetupButton.None, RefusedStatus),
            // a newer version is nothing wrong, so the page is calm
            SetupStep.Refused when refusal == SetupRefusal.NewerInstalled => NewerInstalledScreen(job, words, programThere),
            _ => new(step, job, SummaryLevel.Problem, words.WindowsTooOld, false, SetupButton.Close, SetupButton.None,
                SetupButton.None, RefusedStatus),
        };
    }

    /// <summary>For a removal that policy refused, the failed page's own facts may advise trying again, which is no advice there.</summary>
    private static SetupPage FailedRemovalPage(SetupWords words, int errorCode) => errorCode == SetupFlow.PolicyForbidden
        ? words.Failed[SetupJob.Remove] with
        {
            Facts = [.. words.Blocked[SetupJob.Remove].Facts, .. words.RemoveCancelled.Facts],
            LearnMore = words.Blocked[SetupJob.Remove].LearnMore
        }
        : words.Failed[SetupJob.Remove];

    private static SetupScreen NewerInstalledScreen(SetupJob job, SetupWords words, bool programThere)
    {
        bool open = programThere && words.NewerInstalled.Primary.Length > 0;
        return new(SetupStep.Refused, job, SummaryLevel.Paused, words.NewerInstalled, false, open ? SetupButton.Open : SetupButton.Close,
            open ? SetupButton.Close : SetupButton.None, SetupButton.None, RefusedStatus);
    }

    /// <summary>
    /// The same page with only Close and <see cref="SetupWords.NotOpened"/> as its line, after a button could not open what it names. The
    /// state stays, as the job's result has not changed.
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

    /// <summary>The same page with <see cref="SetupWords.NotOpenedAgain"/> as its line; its facts say why the job ended.</summary>
    /// <param name="name">The app's name.</param>
    public static SetupScreen NotOpenedAgain(SetupScreen screen, string name, SetupWords words)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(words);
        string said = words.NotOpenedAgain.Replace("{name}", name, StringComparison.Ordinal);
        return screen with { Page = screen.Page with { Line = said } };
    }

    private static SetupPage WindowsUpdatesPage(SetupWords words) =>
        words.WindowsUpdates is { Primary.Length: > 0 } page ? page
            : throw new InvalidOperationException("SetupWords.WindowsUpdates needs the words of its Windows Update button as Primary.");

    private static SetupPage RemoveEarlierPage(SetupWords words) =>
        words.RemoveEarlier is { Primary.Length: > 0 } page ? page
            : throw new InvalidOperationException("An app that names earlier upgrade codes gives SetupWords.RemoveEarlier, with the "
                + "words of its button as Primary.");

    private static SetupPage ReadyPage(SetupJob job, SetupWords words) => job switch
    {
        SetupJob.Update => words.Update,
        SetupJob.Repair => words.Repair,
        SetupJob.Remove => words.Remove,
        _ => words.Install,
    };

    // {code} can stand in the line, the facts and what Learn more opens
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
