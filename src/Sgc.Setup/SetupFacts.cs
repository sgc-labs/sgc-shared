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
using System.Windows;
using System.Windows.Media;
using Sgc.Shell.Design;

namespace Sgc.Setup;

/// <summary>One page of the setup window (DESIGN_SYSTEM.md sections 10 and 11). An empty list or string means none.</summary>
/// <param name="Line">Aim for eight words.</param>
/// <param name="Facts">Always on show, such as an install's consent facts.</param>
/// <param name="LearnMore">The paragraphs behind "Learn more".</param>
/// <param name="Primary">The primary button's words.</param>
public sealed record SetupPage(string Headline, string Line, IReadOnlyList<string> Facts, IReadOnlyList<string> LearnMore, string Primary)
{
    public static SetupPage Plain(string headline, string line = "") => new(headline, line, [], [], string.Empty);

    /// <summary>A person has to have seen this last page: a passive run the app started stays open on it.</summary>
    public bool Stays { get; init; }
}

/// <summary>Every word the setup window shows. The library holds none of an app's words.</summary>
public sealed record SetupWords
{
    /// <summary>While Burn looks at the PC: a statement alone, with an empty bar under it.</summary>
    public required SetupPage Checking { get; init; }

    /// <summary>Before an install: the consent facts are on show.</summary>
    public required SetupPage Install { get; init; }

    public required SetupPage Update { get; init; }

    /// <summary>For when this version is run again. The page also offers Remove (<see cref="RemoveButton"/>).</summary>
    public required SetupPage Repair { get; init; }

    public required SetupPage Remove { get; init; }

    /// <summary>While each job runs. The step under the statement is <see cref="Preparing"/>, then <see cref="SetupPage.Line"/>.</summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Working { get; init; }

    public required IReadOnlyDictionary<SetupJob, SetupPage> Done { get; init; }

    /// <summary>
    /// When a job ended well but Windows must restart the PC to finish it (exit code 3010), keyed by every <see cref="SetupJob"/>. Setup
    /// never restarts the PC itself, so the words ask the person to, and never say that the job is done.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> RestartNeeded { get; init; }

    /// <summary>
    /// A job failed, other than for the reasons of <see cref="FailedMidJob"/>, <see cref="Blocked"/> and <see cref="Busy"/>. "{code}" in a
    /// "Learn more" paragraph becomes the error's number.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Failed { get; init; }

    /// <summary>The person stopped a job before Windows began changing the PC, or an install at any time: nothing was changed.</summary>
    public required SetupPage Cancelled { get; init; }

    /// <summary>
    /// The person stopped an update or a repair, its two keys, after Windows began changing the PC. The earlier version is back, but the
    /// app may have been closed and setup cannot tell: never say that nothing changed, or that the app was closed.
    /// <see cref="SetupPage.Primary"/> is the Open button's words, shown only when the app's program is there, so the words must not send
    /// the person to open the app.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> CancelledMidJob { get; init; }

    /// <summary>
    /// An update or a repair failed after Windows began changing the PC; the same keys and rules as <see cref="CancelledMidJob"/>. "{code}"
    /// in a "Learn more" paragraph becomes the error's number.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> FailedMidJob { get; init; }

    /// <summary>
    /// The person stopped a removal after Windows began changing the PC. The app is still there, but what the removal's own steps took away
    /// may not come back, so never say that nothing was changed. The facts say what may be lost, and stand too on the page of a removal
    /// that Windows Installer refused by policy. <see cref="SetupPage.Primary"/> is the Open button's words, also for a removal stopped
    /// earlier.
    /// </summary>
    public required SetupPage RemoveCancelled { get; init; }

    /// <summary>
    /// The line of a stopped or failed removal when the app's program is not there, so it must not send the person to open the app. Empty
    /// for no line.
    /// </summary>
    public required string RemoveStoppedWithoutApp { get; init; }

    /// <summary>
    /// This PC's settings refused a job (<see cref="SetupScreens.RefusedByPolicy"/>), keyed by every <see cref="SetupJob"/>: Windows gave
    /// no administrator's permission, or Windows Installer refused by policy as the package started. Nothing was changed, as a bundle of
    /// the family holds one package. A restart does not change such settings, so the words ask for none.
    /// <para>In the second case setup has already closed the app, so the words must not say that it is open; the page then offers Open,
    /// with the words of <see cref="FailedMidJob"/>. A removal is shown here only for the first case, as its own steps may have run before
    /// the second. "{code}" in a "Learn more" paragraph becomes the error's number.</para>
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Blocked { get; init; }

    /// <summary>
    /// Windows Installer was busy with another installation and refused an install, an update or a repair, its three keys, as the package
    /// started (<see cref="SetupFlow.InstallerBusy"/>). Nothing was changed, but the app may have been closed, as for
    /// <see cref="Blocked"/>. A removal is not shown here, as its own steps may have run. "{code}" in a "Learn more" paragraph becomes the
    /// error's number.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Busy { get; init; }

    /// <summary>
    /// A newer version is installed. With <see cref="SetupPage.Primary"/> set, the page opens it when its program is there.
    /// </summary>
    public required SetupPage NewerInstalled { get; init; }

    /// <summary>Windows 10 lacks updates the app needs; <see cref="SetupPage.Primary"/> opens Windows Update.</summary>
    public required SetupPage WindowsUpdates { get; init; }

    /// <summary>
    /// Windows is older than <see cref="Sgc.Setup.WindowsUpdates.FirstSupportedBuild"/>: no update helps, so there is no button.
    /// </summary>
    public required SetupPage WindowsTooOld { get; init; }

    /// <summary>When Windows still has files of the app to delete or replace at its next restart, so nothing was started.</summary>
    public required SetupPage RestartFirst { get; init; }

    /// <summary>
    /// The restart would take away files that an install, an update or a repair, its three keys, put in place, so the app has to be
    /// installed again after it.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> FilesLost { get; init; }

    /// <summary>
    /// Another installer's earlier install is on the PC (<see cref="SetupFacts.EarlierUpgradeCodes"/>); <see cref="SetupPage.Primary"/>
    /// opens Windows' list of installed apps.
    /// </summary>
    public SetupPage? RemoveEarlier { get; init; }

    /// <summary>
    /// Shown in Windows' own message box, headline and line alone, when the setup window could not be made and the run stops.
    /// </summary>
    public required SetupPage WindowFailed { get; init; }

    /// <summary>
    /// Windows' own message when the PC lacks .NET Framework 4.8 and an install, an update or a repair stops. The line is a yes-or-no
    /// question: yes opens Microsoft's page for it.
    /// </summary>
    public required SetupPage FrameworkNeeded { get; init; }

    /// <summary>The step while the files are made ready, before Windows starts changing the PC.</summary>
    public required string Preparing { get; init; }

    /// <summary>The step once Cancel was pressed, until the run has ended.</summary>
    public string Cancelling { get; init; } = "Cancelling";

    public required string CancelButton { get; init; }

    public required string CloseButton { get; init; }

    /// <summary>On a page that says a job failed or was stopped.</summary>
    public string TryAgainButton { get; init; } = "Try again";

    /// <summary>
    /// What <c>/?</c>, <c>/h</c> or <c>/help</c> shows: the options setup takes from a command line, all of them Burn's own (WiX 7.0.1,
    /// src/burn/engine/core.cpp, <c>ParseCommandLine</c>).
    /// </summary>
    public string Switches { get; init; } = SharedSwitches;

    /// <summary>The family's words for <see cref="Switches"/>.</summary>
    public const string SharedSwitches =
        "You can start this setup with these options:\n\n"
        + "/repair: repairs the app\n"
        + "/uninstall: removes the app\n"
        + "/passive: shows progress, with no questions\n"
        + "/quiet: shows nothing\n"
        + "/log file: writes what the setup does to that file\n"
        + "/layout folder: copies the setup's files into that folder\n\n"
        + "With none, the setup installs or updates the app, or repairs it if this version is installed.";

    /// <summary>On the Repair page. It has its ellipsis because the Remove page asks first.</summary>
    public string RemoveButton { get; init; } = "Remove…";

    /// <summary>For a screen reader: the same words with the app's name, such as "Remove &lt;App&gt;…".</summary>
    public required string RemoveButtonSpoken { get; init; }

    public string LicenceLink { get; init; } = "Licence";

    public string PrivacyLink { get; init; } = "Privacy";

    /// <summary>What a screen reader hears after the name of a link that opens a page in the browser.</summary>
    public string BrowserHelp { get; init; } = "Opens in your browser.";

    /// <summary>When Windows would not open the page of a link. The page's address goes under it.</summary>
    public string PageNotOpened { get; init; } = "The page did not open. Try again, or go to";

    public required string LearnMoreButton { get; init; }

    /// <summary>The link at the end of what <see cref="LearnMoreButton"/> opened.</summary>
    public string ShowLessButton { get; init; } = "Show less";

    /// <summary>
    /// What a screen reader hears after the name of the button that starts a job, such as that Windows asks for permission.
    /// </summary>
    public string GoHelp { get; init; } = string.Empty;

    /// <summary>What a screen reader hears as the window's state while it checks.</summary>
    public required string CheckingStatus { get; init; }

    /// <summary>
    /// The line when what a page's button opens could not be opened, such as "Open {name} from the Start menu.". <c>{name}</c> becomes the
    /// app's name or <see cref="SettingsName"/>.
    /// </summary>
    public required string NotOpened { get; init; }

    /// <summary>
    /// As <see cref="NotOpened"/>, when Windows had not answered in time and may still open it, so the line must be true either way.
    /// </summary>
    public required string NotOpenedYet { get; init; }

    /// <summary>
    /// On the page that says why an update did not finish, when the app that started it was closed and could not be opened again.
    /// </summary>
    public string NotOpenedAgain { get; init; } = "{name} did not open again.";

    /// <summary>Above the lines of <see cref="SetupChoice.NotSaved"/>, so the last page does not read as a complete success.</summary>
    public string NotSavedHeading { get; init; } = "Some choices were not saved.";

    /// <summary>The name of Windows' Settings, in <see cref="NotOpened"/> and <see cref="NotOpenedYet"/>.</summary>
    public required string SettingsName { get; init; }
}

/// <summary>What an app gives the family's setup window.</summary>
/// <param name="AppName">Shown, with "setup" after it, in the window's title.</param>
/// <param name="Mark">Makes the app's mark for the title bar. Called on the window's own thread.</param>
/// <param name="ProgramPath">The app's program relative to the 64-bit Program Files folder, such as <c>App\current\App.exe</c>; "Open"
/// starts it.</param>
public sealed record SetupFacts(string AppName, Func<ImageSource> Mark, SetupWords Words, string ProgramPath)
{
    /// <summary>Stands beside the ring in the picture (<see cref="RingPicture.Craft"/>); null draws the ring alone.</summary>
    public Func<CraftLook, Drawing>? Craft { get; init; }

    /// <summary>
    /// Makes the app's own picture, which then stands in the ring's place, no higher than its <c>MaxHeight</c> and no lower than its
    /// <c>MinHeight</c>; null keeps the ring, and so does one that cannot be made.
    /// </summary>
    public Func<FrameworkElement>? Picture { get; init; }

    /// <summary>
    /// Tells the app's own picture whether the page on show says that the app is installed (<see cref="SetupScreen.IsInstalled"/>), each
    /// time that changes; it starts as not installed.
    /// </summary>
    public Action<FrameworkElement, bool>? PictureInstalled { get; init; }

    /// <summary>
    /// Tells the app's own picture how far the job on show has come, 0 to 1, each time that changes: it fills as the bar does, and is whole
    /// once the app is installed. Never told of a removal.
    /// </summary>
    public Action<FrameworkElement, double>? PictureProgress { get; init; }

    /// <summary>An https page opened as the person signed in; empty for no link.</summary>
    public string LicencePage { get; init; } = string.Empty;

    /// <summary>As <see cref="LicencePage"/>.</summary>
    public string PrivacyPage { get; init; } = string.Empty;

    /// <summary>
    /// The words as they are true now, or null when they never change while setup is open. Asked again as the Remove page opens, at Try
    /// again and as a run ends. Called on the window's thread or on Burn's, so it must answer at once. When it fails, the words on show
    /// stay.
    /// </summary>
    public Func<SetupWords>? WordsNow { get; init; }

    /// <summary>Empty when the app gives none.</summary>
    public string PageOf(SetupLink link) => link == SetupLink.Licence ? LicencePage : PrivacyPage;

    // an app's mistake is found as its setup starts. No newer helpers: this runs before the check for .NET Framework 4.8
    internal void CheckPages()
    {
        foreach (string? page in new[] { LicencePage, PrivacyPage })
        {
            if (page is null || page.Length > 0 && !page.StartsWith("https://", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("SetupFacts.LicencePage and PrivacyPage must be https addresses, or empty.");
            }
        }
    }

    // the app's folder is made from it, and what runs in that folder is ended
    internal void CheckProgram()
    {
        string[] parts = (ProgramPath ?? string.Empty).Split('\\');
        bool plain = parts.Length > 1 && parts.All(part => part.Trim(' ', '.').Length > 0 && part.IndexOfAny(['/', ':']) < 0);
        if (!plain || !ProgramPath!.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("SetupFacts.ProgramPath must be a folder and an .exe, such as App\\current\\App.exe.");
        }
    }

    /// <summary>
    /// Upgrade codes of earlier installers of another kind. While one has a product on the PC, setup asks for it to be removed first
    /// (<see cref="SetupRefusal.RemoveEarlier"/>). Leave out those that the MSI replaces itself, through its Upgrade table.
    /// </summary>
    public IReadOnlyList<string> EarlierUpgradeCodes { get; init; } = [];

    /// <summary>
    /// The Velopack app id of an earlier per-machine Velopack release, or null. What it left in a person's profile is removed after a job
    /// that went well, for the person who ran it (<see cref="Sgc.Core.VelopackLeftovers"/>).
    /// </summary>
    public string? EarlierVelopackAppId { get; init; }

    /// <summary>
    /// The name the app keeps window places under (<c>Sgc.Shell.Placement.Use</c>), or null. A removal deletes that file for the person who
    /// ran it, an update does not.
    /// </summary>
    public string? WindowPlacesApp { get; init; }

    /// <summary>
    /// The name of the app's one-copy lock (<c>Sgc.Shell.SingleInstance</c>), or null. Setup then asks the app's copy in this session to
    /// close first (<see cref="Sgc.Core.AppCloseSignal"/>), so its tray icon goes too, and ends it only if it stays open.
    /// </summary>
    public string? OneCopyName { get; init; }

    /// <summary>What the person may turn off or add before a first install, under one "Options" link.</summary>
    public SetupOptions? Options { get; init; }

    /// <summary>What the Remove page asks about beside the app itself.</summary>
    public SetupRemoval? Removal { get; init; }

    /// <summary>
    /// What setup does itself once a removal has ended well: given whether <see cref="Removal"/>'s box was ticked (false when nobody was
    /// asked) and setup's log. Not called when an update takes this version off. It runs on Burn's thread with setup's rights, which may be
    /// an administrator's; what it throws is logged.
    /// </summary>
    public Action<bool, Action<string>>? AfterRemoval { get; init; }

    /// <summary>For a removal nobody was asked about that has ended well: what it should have stopped and left running, or null.</summary>
    public Func<SetupLeft?>? LeftByRemoval { get; init; }
}
