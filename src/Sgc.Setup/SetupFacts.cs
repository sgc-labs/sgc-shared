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
using System.Windows.Media;
using Sgc.Shell.Design;

namespace Sgc.Setup;

/// <summary>
/// One page of the setup window (DESIGN_SYSTEM.md sections 10 and 11): a headline, an optional short line (aim for eight words), facts always on show
/// (such as an install's consent facts), the paragraphs behind "Learn more", and the primary button's words. An empty list or string means none.
/// </summary>
public sealed record SetupPage(string Headline, string Line, IReadOnlyList<string> Facts, IReadOnlyList<string> LearnMore, string Primary)
{
    /// <summary>A page of a statement and a line only.</summary>
    /// <param name="headline">The page's headline.</param>
    /// <param name="line">The sentence under it, or empty.</param>
    public static SetupPage Plain(string headline, string line = "") => new(headline, line, [], [], string.Empty);

    /// <summary>A last page that a person has to have seen: a passive run closes by itself after a job done as asked, but one the app started stays open on it.</summary>
    public bool Stays { get; init; }
}

/// <summary>
/// Every word the setup window shows: pages for each job's steps, progress step names and shared buttons. The library holds none of an app's words;
/// each app's tests hold its pages to its word budget.
/// </summary>
public sealed record SetupWords
{
    /// <summary>While Burn looks at the PC: a statement alone, with an empty bar under it.</summary>
    public required SetupPage Checking { get; init; }

    /// <summary>Before an install: the consent facts are on show.</summary>
    public required SetupPage Install { get; init; }

    /// <summary>Before an update over an older version.</summary>
    public required SetupPage Update { get; init; }

    /// <summary>Before a repair, when this version is run again. Its page also offers Remove (<see cref="RemoveButton"/>).</summary>
    public required SetupPage Repair { get; init; }

    /// <summary>Before a removal.</summary>
    public required SetupPage Remove { get; init; }

    /// <summary>While each job runs: the statement, and the step under it is <see cref="Preparing"/> then <see cref="SetupPage.Line"/>.</summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Working { get; init; }

    /// <summary>When each job is done.</summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Done { get; init; }

    /// <summary>
    /// When a job ended well but Windows must restart the PC to finish it (Burn's <c>ApplyRestart.RestartRequired</c>, exit code 3010), keyed by every
    /// <see cref="SetupJob"/>. Some of the app's files are replaced or removed only by the restart, so the page never says the job is done and never offers to
    /// open the app: it has only Close. The setup never restarts the PC itself (exit code 1641 is never given), so the words ask the person to restart it.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> RestartNeeded { get; init; }

    /// <summary>A job failed before Windows began changing the PC (or any failed install or removal), unless this PC's settings refused it (<see cref="Blocked"/>)
    /// or Windows Installer was busy (<see cref="Busy"/>).
    /// "{code}" in a "Learn more" paragraph becomes the error's number.</summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Failed { get; init; }

    /// <summary>When the person stopped an install, or an update, a repair or a removal before Windows began changing the PC (no to Windows' permission prompt, or Cancel while it got ready); nothing was changed.</summary>
    public required SetupPage Cancelled { get; init; }

    /// <summary>
    /// The person stopped an update or repair after Windows began changing the PC; keyed by <see cref="SetupJob.Update"/> and <see cref="SetupJob.Repair"/>.
    /// Windows restored the old version, but the app's installer may have closed the app and the setup cannot tell, so never say nothing changed or that the app was closed.
    /// <see cref="SetupPage.Primary"/> is the Open button's words ("Open &lt;App&gt;"), offered when the app's program is there; otherwise Try again and Close show,
    /// so the words must not send the person to open the app.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> CancelledMidJob { get; init; }

    /// <summary>An update or repair failed after Windows began changing the PC; keyed and ruled as <see cref="CancelledMidJob"/>.
    /// "{code}" in a "Learn more" paragraph becomes the error's number.</summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> FailedMidJob { get; init; }

    /// <summary>
    /// When the person stopped a removal after Windows began changing the PC; stopped before that, it has <see cref="Cancelled"/>. The app is still on the PC,
    /// but what the removal's own steps did before Burn rolled back the files may not come back, so this never says nothing was changed.
    /// <see cref="SetupPage.Primary"/> is the words of an Open button, offered when the app's program is there: here, in the removal's <see cref="Failed"/> page, and
    /// beside <see cref="Cancelled"/> after a removal, since an app that starts its own removal has closed itself.
    /// Its facts say what may be lost. They stand too on the page of a removal Windows Installer refused by policy, after the reason from <see cref="Blocked"/>.
    /// </summary>
    public required SetupPage RemoveCancelled { get; init; }

    /// <summary>Replaces the line of a stopped or failed removal's page when the app's program is not there: the page has only Close,
    /// so this must not send the person to open the app. Empty for no line.</summary>
    public required string RemoveStoppedWithoutApp { get; init; }

    /// <summary>
    /// When this PC's settings refused a job (<see cref="SetupScreens.RefusedByPolicy"/>), keyed by every <see cref="SetupJob"/>: Windows refused the administrator's
    /// permission it needs before any package ran (<see cref="SetupFlow.PermissionBlocked"/>), or Windows Installer refused an install, an update or a repair
    /// by policy as its package started (<see cref="SetupFlow.PolicyForbidden"/>). Windows changed nothing: the family's bundles carry one package, the app's,
    /// so a refusal as it starts comes before any change (a bundle that carried a second package would have to say which one ran first). In the second case the setup has already closed the
    /// app's open copies, so for an update or a repair the page offers Open, with the words of the <see cref="FailedMidJob"/> page's button, when the program
    /// is there, and these words must not say the app is still open. A removal refused by Windows Installer is not shown here, as the app's own removal steps
    /// may have run before the setup. For a removal refused permission, "nothing was changed" holds only where those steps could not have run either, as with the
    /// family's elevated helper: it asks the same person's permission from the same Windows (the "runas" verb), which a PC that refuses every request refuses
    /// too, and an app with removal steps of its own starts the setup only once they are done. A restart does not change the PC's settings, so these pages do not ask for one.
    /// "{code}" in a "Learn more" paragraph is replaced with the error's number.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Blocked { get; init; }

    /// <summary>
    /// When Windows Installer was busy with another installation and refused an install, an update or a repair as its package started
    /// (<see cref="SetupFlow.InstallerBusy"/>), keyed by those three jobs. Windows changed nothing, as the bundle's one package was refused as it started
    /// (the same rule as <see cref="Blocked"/>); the advice is to let the other installation finish,
    /// then try again, which the page offers. The setup has already closed the app's open copies, so for an update or a repair the page offers Open instead,
    /// with the words of the <see cref="FailedMidJob"/> page's button, when the program is there. A removal is not shown here, as the app's own removal
    /// steps may have run before the setup. "{code}" in a "Learn more" paragraph is replaced with the error's number.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Busy { get; init; }

    /// <summary>When a newer version is installed. A calm page, not a problem; with <see cref="SetupPage.Primary"/> set it opens that version when its program is there.</summary>
    public required SetupPage NewerInstalled { get; init; }

    /// <summary>
    /// When Windows 10 is missing the updates the app needs, with as <see cref="SetupPage.Primary"/> the words of the button that opens Windows Update
    /// (the fix is a button: DESIGN_SYSTEM.md section 11).
    /// </summary>
    public required SetupPage WindowsUpdates { get; init; }

    /// <summary>When Windows is older than any the app starts on (<see cref="Sgc.Setup.WindowsUpdates.FirstSupportedBuild"/>). No update helps, so it has no button of its own.</summary>
    public required SetupPage WindowsTooOld { get; init; }

    /// <summary>An earlier install by another installer is on the PC (<see cref="SetupFacts.EarlierUpgradeCodes"/>); <see cref="SetupPage.Primary"/> opens Windows'
    /// list of installed apps. Needed only by an app that names earlier upgrade codes.</summary>
    public SetupPage? RemoveEarlier { get; init; }

    /// <summary>
    /// What Windows' own plain message says when the setup window could not be made and the run stops without changing anything (<see cref="SetupFlow.WindowFailed"/>):
    /// the headline and the line, nothing else.
    /// </summary>
    public required SetupPage WindowFailed { get; init; }

    /// <summary>Windows' plain message when the PC lacks .NET Framework 4.8 and an install, update or repair stops unchanged (<see cref="SetupFlow.FrameworkMissing"/>).
    /// The line is a yes-or-no question; yes opens Microsoft's page for it. Only runs with the window ask; quiet or passive runs do not.</summary>
    public required SetupPage FrameworkNeeded { get; init; }

    /// <summary>The step shown while the files are made ready, before Windows starts changing the PC.</summary>
    public required string Preparing { get; init; }

    /// <summary>The step shown there once Cancel was pressed, until the run has ended.</summary>
    public string Cancelling { get; init; } = "Cancelling";

    /// <summary>The button that stops: before a job and while it runs.</summary>
    public required string CancelButton { get; init; }

    /// <summary>The button that closes the window once nothing more can be done.</summary>
    public required string CloseButton { get; init; }

    /// <summary>The button on a page that says a job failed or was stopped, which runs the job again.</summary>
    public string TryAgainButton { get; init; } = "Try again";

    /// <summary>
    /// What <c>/?</c>, <c>/h</c> or <c>/help</c> shows, in Windows' own message box titled with the app's name: the options the setup takes from a command line.
    /// Each is one Burn reads itself (WiX v7, src/burn/engine/core.cpp, <c>ParseCommandLine</c>); with none, Burn asks for an install, which finds a repair when the
    /// same version is installed (<see cref="SetupFlow.JobFor"/>), and the Repair page offers Remove beside it.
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

    /// <summary>The removal button on the Repair page, short and with its ellipsis: it asks first (the Remove page).</summary>
    public string RemoveButton { get; init; } = "Remove…";

    /// <summary>What a screen reader hears for that button: the same words with the app's name, such as "Remove &lt;App&gt;…".</summary>
    public required string RemoveButtonSpoken { get; init; }

    /// <summary>The words of the link to the app's licence.</summary>
    public string LicenceLink { get; init; } = "Licence";

    /// <summary>The words of the link to the app's privacy policy.</summary>
    public string PrivacyLink { get; init; } = "Privacy";

    /// <summary>The words of the "Learn more" button.</summary>
    public required string LearnMoreButton { get; init; }

    /// <summary>What a screen reader hears after a job's start button name (Install, Update, Repair, Remove), such as that Windows asks for permission next; empty for nothing more.</summary>
    public string GoHelp { get; init; } = string.Empty;

    /// <summary>What a screen reader hears as the window's state while it checks.</summary>
    public required string CheckingStatus { get; init; }

    /// <summary>
    /// The line in place of a page's own when the thing its button opens could not be opened (the app, or a Settings page): the window then stays, with only Close.
    /// A short line (aim for eight words) saying what to do, such as "Open {name} from the Start menu.": <c>{name}</c> is replaced with the app's name or <see cref="SettingsName"/>.
    /// </summary>
    public required string NotOpened { get; init; }

    /// <summary>As <see cref="NotOpened"/>, when Windows had not answered before the setup stopped waiting and may still open it, so the line must stay true
    /// either way, such as "{name} has not opened yet.".</summary>
    public required string NotOpenedYet { get; init; }

    /// <summary>
    /// The sentence above the lines of <see cref="SetupChoice.NotSaved"/> on the last page, so the page does not read as a complete success when a choice could
    /// not be saved. An app may give its own; aim for eight words.
    /// </summary>
    public string NotSavedHeading { get; init; } = "Some choices were not saved.";

    /// <summary>The name of Windows' Settings, in <see cref="NotOpened"/> and <see cref="NotOpenedYet"/> for the buttons that open a page of it.</summary>
    public required string SettingsName { get; init; }
}

/// <summary>What an app gives the family's setup window.</summary>
/// <param name="AppName">Shown, with "setup" after it, in the window's title.</param>
/// <param name="Mark">Makes the app's mark for the title bar, which is a dark surface. Called on the window's own thread.</param>
/// <param name="ProgramPath">The app's program relative to the 64-bit Program Files folder, such as <c>App\current\App.exe</c>; "Open" starts it.</param>
public sealed record SetupFacts(string AppName, Func<ImageSource> Mark, SetupWords Words, string ProgramPath)
{
    /// <summary>The app's craft, which stands beside the ring in the picture (<see cref="RingPicture.Craft"/>); null draws the ring alone.</summary>
    public Func<CraftLook, Drawing>? Craft { get; init; }

    /// <summary>The address of the app's licence, an https page opened as the person signed in; empty for no link.</summary>
    public string LicencePage { get; init; } = string.Empty;

    /// <summary>The address of the app's privacy policy, an https page opened as the person signed in; empty for no link.</summary>
    public string PrivacyPage { get; init; } = string.Empty;

    /// <summary>
    /// The words as they are true now, or null when they never change while setup is open. Some depend on what the app is doing on this PC, and that can change under an open
    /// window, so setup asks again when the Remove page is opened from Repair, when Try again is pressed and as a run ends, also one with no page to show: the log has the last page's words. Called on the window's
    /// thread, or on Burn's when there is no page, so it answers at once; it only looks.
    /// Words that break the rules, or a look that fails, leave the ones on show.
    /// </summary>
    public Func<SetupWords>? WordsNow { get; init; }

    /// <summary>The address a link opens; empty when the app gives none.</summary>
    /// <param name="link">The link.</param>
    public string PageOf(SetupLink link) => link == SetupLink.Licence ? LicencePage : PrivacyPage;

    // an app's mistake is found as its setup starts. No newer helpers: this runs before the check for .NET Framework 4.8
    internal void CheckPages()
    {
        foreach (string? page in new[] { LicencePage, PrivacyPage })
        {
            if (page is null || page.Length > 0 && !page.StartsWith("https://", StringComparison.Ordinal)) { throw new InvalidOperationException("SetupFacts.LicencePage and PrivacyPage must be https addresses, or empty."); }
        }
    }

    /// <summary>Upgrade codes of earlier installers of another kind, whose installs this one cannot replace. While one has a product on the PC, the setup asks for it
    /// to be removed first (<see cref="SetupRefusal.RemoveEarlier"/>, <see cref="SetupWords.RemoveEarlier"/>). Empty for none. Earlier installers the MSI replaces
    /// through its Upgrade table are not listed: that run is an update (<see cref="SetupFlow.ReplacesEarlier"/>).</summary>
    public IReadOnlyList<string> EarlierUpgradeCodes { get; init; } = [];

    /// <summary>The Velopack app id of an earlier per-machine Velopack release, or null. Opening it left Velopack's <c>Update.exe</c> and its log in the person's profile;
    /// after a successful install, update, repair or removal, the setup removes exactly those for the person who ran it
    /// (<see cref="Sgc.Core.VelopackLeftovers"/>; an app can do the same at its own start for whoever opens it).</summary>
    public string? EarlierVelopackAppId { get; init; }

    /// <summary>The name the app keeps window places under (<c>Sgc.Shell.Placement.Use</c>), or null. After a successful removal the setup deletes that file for the person
    /// who ran it (<see cref="Sgc.Core.WindowPlacesFile"/>), but not when a newer version's setup removes the old one, so places survive an update.</summary>
    public string? WindowPlacesApp { get; init; }

    /// <summary>The name of the app's one-copy lock (<c>Sgc.Shell.SingleInstance</c>), or null. Before the app's package runs, the setup asks the app's copy in this session to
    /// close, as Close in its tray menu does, so its tray icon goes with it, and ends it only if it is still open after a short wait (<see cref="Sgc.Core.AppCloseSignal"/>).
    /// With null, open copies are ended at once.</summary>
    public string? OneCopyName { get; init; }

    /// <summary>What the person may turn off or add before a first install, under one "Options" link; null for an app with nothing of the kind.</summary>
    public SetupOptions? Options { get; init; }

    /// <summary>What the Remove page asks about beside the app itself; null for an app with nothing of the kind.</summary>
    public SetupRemoval? Removal { get; init; }

    /// <summary>
    /// Looks whether a removal nobody was asked about left something running that it should have stopped; null when it did not. Asked once it has ended well.
    /// </summary>
    public Func<SetupLeft?>? LeftByRemoval { get; init; }
}
