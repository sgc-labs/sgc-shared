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

namespace Sgc.Setup;

/// <summary>
/// One page of the setup window, in the app's own words (DESIGN_SYSTEM.md sections 10 and 11): one statement, at most one short line, the facts that stay on show
/// (an install's consent facts), and what "Learn more" holds.
/// </summary>
/// <param name="Headline">The page's one statement.</param>
/// <param name="Line">One short line under it (eight words or fewer), or empty.</param>
/// <param name="Facts">Short lines always on show under the statement; empty for none.</param>
/// <param name="LearnMore">The paragraphs behind "Learn more"; empty for no "Learn more".</param>
/// <param name="Primary">The words on the page's one primary button, or empty for none.</param>
public sealed record SetupPage(string Headline, string Line, IReadOnlyList<string> Facts, IReadOnlyList<string> LearnMore, string Primary)
{
    /// <summary>A page of a statement and a line only.</summary>
    /// <param name="headline">The statement.</param>
    /// <param name="line">The line, or empty.</param>
    public static SetupPage Plain(string headline, string line = "") => new(headline, line, [], [], string.Empty);
}

/// <summary>
/// Every word the setup window shows, from the app: a page for each step of each job, the progress step names, and the buttons every page shares. The library
/// holds none of an app's words; each app's own tests hold its pages to its word budget.
/// </summary>
public sealed record SetupWords
{
    /// <summary>While Burn looks at the PC (the shape-less ring and "Checking…").</summary>
    public required SetupPage Checking { get; init; }

    /// <summary>Before an install: the consent facts are on show.</summary>
    public required SetupPage Install { get; init; }

    /// <summary>Before an update over an older version.</summary>
    public required SetupPage Update { get; init; }

    /// <summary>Before a repair, when this version is run again. Its page also offers Remove (<see cref="RemoveButton"/>).</summary>
    public required SetupPage Repair { get; init; }

    /// <summary>Before a removal.</summary>
    public required SetupPage Remove { get; init; }

    /// <summary>While each job runs: the statement, and the step under the progress bar is <see cref="Preparing"/> then <see cref="SetupPage.Line"/>.</summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Working { get; init; }

    /// <summary>When each job is done.</summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Done { get; init; }

    /// <summary>
    /// When a job ended well but Windows must restart the PC to finish it (Burn's <c>ApplyRestart.RestartRequired</c>, exit code 3010), keyed by every
    /// <see cref="SetupJob"/>. Some of the app's files are replaced or removed only by the restart, so the page never says the job is done and never offers to
    /// open the app: it has only Close. The setup never restarts the PC itself (exit code 1641 is never given), so the words ask the person to restart it.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> RestartNeeded { get; init; }

    /// <summary>
    /// When a job did not finish before Windows began changing the PC (and every failed install or removal), but for a job Windows refused its permission
    /// (<see cref="Blocked"/>). "{code}" in a "Learn more" paragraph is replaced with the error's number.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Failed { get; init; }

    /// <summary>When the person stopped an install, or an update or a repair before Windows began changing the PC (no to Windows' permission prompt, or Cancel while it got ready); nothing was changed.</summary>
    public required SetupPage Cancelled { get; init; }

    /// <summary>
    /// When the person stopped an update or a repair once Windows began changing the PC, keyed by <see cref="SetupJob.Update"/> and <see cref="SetupJob.Repair"/>
    /// (sgc-labs/sgc-shared#72). Windows put back the version that was there, but the app's own installer may have closed the app on the way, and the setup
    /// cannot tell whether it was open: so this never says nothing was changed, and never that the app was closed for certain. <see cref="SetupPage.Primary"/>
    /// is the words of the Open button ("Open &lt;App&gt;"), offered when the app's program is there to open; without it the page offers only Close, so its
    /// words must not send the person to open the app.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> CancelledMidJob { get; init; }

    /// <summary>
    /// When an update or a repair failed once Windows began changing the PC, keyed as <see cref="CancelledMidJob"/> and held to the same rules. "{code}" in a
    /// "Learn more" paragraph is replaced with the error's number.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> FailedMidJob { get; init; }

    /// <summary>
    /// When the person stopped a removal, or refused Windows' permission prompt for it. The app is still on the PC, but what its own removal did before the
    /// setup was started (or what the removal's own steps did before Burn rolled back the files) may not come back, so this never says nothing was changed.
    /// <see cref="SetupPage.Primary"/>, here and in the removal's <see cref="Failed"/> page, is the words of an Open button, offered when the app's program is there.
    /// </summary>
    public required SetupPage RemoveCancelled { get; init; }

    /// <summary>
    /// The line of a stopped or failed removal's page when the app's program is not there to open, in place of the page's own line: the page then has only Close,
    /// so this must not send the person to open the app. Empty for no line.
    /// </summary>
    public required string RemoveStoppedWithoutApp { get; init; }

    /// <summary>
    /// When Windows refused a job the administrator's permission it needs, before any package ran (<see cref="SetupFlow.PermissionBlocked"/>), keyed by every
    /// <see cref="SetupJob"/>. Nothing was changed, as the setup ran nothing. For a removal an app starts after its own removal steps, that holds only where
    /// those steps could not have run either, as with the family's elevated helper: it asks the same person's permission from the same Windows (the "runas"
    /// verb), which a PC that refuses every request refuses too, and the app starts the setup only once its own removal is done. A restart does not change the
    /// PC's settings, so these pages do not ask for one. "{code}" in a "Learn more" paragraph is replaced with the error's number.
    /// </summary>
    public required IReadOnlyDictionary<SetupJob, SetupPage> Blocked { get; init; }

    /// <summary>When a newer version is installed.</summary>
    public required SetupPage NewerInstalled { get; init; }

    /// <summary>
    /// When Windows 10 is missing the updates the app needs, with as <see cref="SetupPage.Primary"/> the words of the button that opens Windows Update
    /// (the fix is a button: DESIGN_SYSTEM.md section 11).
    /// </summary>
    public required SetupPage WindowsUpdates { get; init; }

    /// <summary>When Windows is older than any the app starts on (<see cref="Sgc.Setup.WindowsUpdates.FirstSupportedBuild"/>). No update helps, so it has no button of its own.</summary>
    public required SetupPage WindowsTooOld { get; init; }

    /// <summary>
    /// When an earlier install by another installer is on the PC (<see cref="SetupFacts.EarlierUpgradeCodes"/>): what to do, and as <see cref="SetupPage.Primary"/> the
    /// button that opens Windows' list of installed apps. Needed only by an app that names earlier upgrade codes.
    /// </summary>
    public SetupPage? RemoveEarlier { get; init; }

    /// <summary>
    /// What Windows' own plain message says when the setup window could not be made and the run stops without changing anything (<see cref="SetupFlow.WindowFailed"/>):
    /// the headline and the line, nothing else.
    /// </summary>
    public required SetupPage WindowFailed { get; init; }

    /// <summary>
    /// What Windows' own plain message says when the PC lacks .NET Framework 4.8 and an install, update or repair stops without changing anything (<see cref="SetupFlow.FrameworkMissing"/>):
    /// the headline, and as the line a yes-or-no question whose yes opens Microsoft's page for it. Shown only in a run with the window; a quiet or passive run asks nothing.
    /// </summary>
    public required SetupPage FrameworkNeeded { get; init; }

    /// <summary>The step shown under the progress bar while the files are made ready, before Windows starts changing the PC.</summary>
    public required string Preparing { get; init; }

    /// <summary>The button that stops: before a job and while it runs.</summary>
    public required string CancelButton { get; init; }

    /// <summary>The button that closes the window once nothing more can be done.</summary>
    public required string CloseButton { get; init; }

    /// <summary>The removal button beside Repair, with its ellipsis: it asks first (the Remove page).</summary>
    public required string RemoveButton { get; init; }

    /// <summary>The words of the "Learn more" button.</summary>
    public required string LearnMoreButton { get; init; }

    /// <summary>
    /// What a screen reader hears after the name of the button that starts a job (Install, Update, Repair, Remove), such as that Windows asks for permission next; empty for
    /// nothing more than the name.
    /// </summary>
    public string GoHelp { get; init; } = string.Empty;

    /// <summary>What a screen reader hears as the window's state while it checks.</summary>
    public required string CheckingStatus { get; init; }

    /// <summary>
    /// Where the app is, said on the page after an install, an update or a repair as the first fact under the statement (sgc-labs/PuddleJumper#160), such as
    /// "Installed in {folder}": <c>{folder}</c> is replaced with the folder the setup put it in (<see cref="SetupFacts.InstallFolderIn"/>), never a folder typed into the words.
    /// </summary>
    public required string InstalledIn { get; init; }

    /// <summary>
    /// The line in place of a page's own when the thing its button opens could not be opened (the app, or a Settings page): the window then stays, with only Close.
    /// Eight words or fewer, saying what to do, such as "Open {name} from the Start menu.": <c>{name}</c> is replaced with the app's name or <see cref="SettingsName"/>.
    /// </summary>
    public required string NotOpened { get; init; }

    /// <summary>
    /// The same, when Windows had not answered by the time the setup stopped waiting, so it may still open afterwards: the line must stay true either way, such as
    /// "{name} has not opened yet.". <c>{name}</c> as in <see cref="NotOpened"/>.
    /// </summary>
    public required string NotOpenedYet { get; init; }

    /// <summary>The name of Windows' Settings, in <see cref="NotOpened"/> and <see cref="NotOpenedYet"/> for the buttons that open a page of it.</summary>
    public required string SettingsName { get; init; }
}

/// <summary>What an app gives the family's setup window: its name, its mark, its words and where its program is once installed.</summary>
/// <param name="AppName">The app's name, in the band and the window's title.</param>
/// <param name="Mark">Makes the app's mark for the band (a new one each time it is asked: a window is made again when the drawing fails), with no size of its own: it fills the
/// larger square the setup window's band gives it (<c>Brand.Size.Mark.Setup</c>, DESIGN_SYSTEM.md section 1.1).</param>
/// <param name="Words">Every word the window shows.</param>
/// <param name="ProgramPath">The app's program, relative to the 64-bit Program Files folder, such as <c>App\current\App.exe</c>: "Open" starts it. Its first folder is the
/// folder the app's installer installs into (<see cref="InstallFolderIn"/>).</param>
public sealed record SetupFacts(string AppName, Func<FrameworkElement> Mark, SetupWords Words, string ProgramPath)
{
    /// <summary>
    /// The folder the app is installed in, in the given Program Files folder: the first folder of <see cref="ProgramPath"/> (<c>App\current\App.exe</c> is installed in
    /// <c>Program Files\App</c>). The setup passes the 64-bit Program Files folder Windows gives it, so the page says where the files are on this PC.
    /// </summary>
    /// <param name="programFiles">The 64-bit Program Files folder, such as <c>C:\Program Files\</c>.</param>
    public string InstallFolderIn(string programFiles)
    {
        ArgumentNullException.ThrowIfNull(programFiles);
        string top = ProgramPath.Split(['\\', '/'], 2)[0];
        return System.IO.Path.Combine(programFiles, top);
    }

    /// <summary>
    /// The upgrade codes of the app's earlier installers (another kind of installer, whose install this one cannot replace): while one of them has a product on the PC,
    /// the setup asks for it to be removed first (<see cref="SetupRefusal.RemoveEarlier"/>, <see cref="SetupWords.RemoveEarlier"/>). Empty for an app that had none.
    /// An earlier installer whose product the app's MSI replaces through its Upgrade table is not listed here: that run is an update (<see cref="SetupFlow.ReplacesEarlier"/>).
    /// </summary>
    public IReadOnlyList<string> EarlierUpgradeCodes { get; init; } = [];

    /// <summary>
    /// The Velopack app id of an earlier release installed per machine with Velopack, or null for an app that had none. Opening that release left a copy of
    /// Velopack's <c>Update.exe</c> and its log in the person's profile; after an install, update, repair or removal that succeeded, the setup removes exactly
    /// those from the profile of the person who ran it (<see cref="Sgc.Core.VelopackLeftovers"/>; an app can do the same at its own start for whoever opens it).
    /// </summary>
    public string? EarlierVelopackAppId { get; init; }

    /// <summary>
    /// The name the app keeps its windows' places under (<c>Sgc.Shell.Placement.Use</c>), or null for an app that keeps none. After a removal that succeeded, the setup deletes that file
    /// of the person who ran it (<see cref="Sgc.Core.WindowPlacesFile"/>); not when a newer version's setup runs this one to take the old version away, so the places outlast an update.
    /// </summary>
    public string? WindowPlacesApp { get; init; }

    /// <summary>What the person may turn off or add before a first install, under one "Options" link; null for an app with nothing of the kind.</summary>
    public SetupOptions? Options { get; init; }
}
