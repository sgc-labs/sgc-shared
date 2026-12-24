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
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup;

public enum SetupJob
{
    Install,

    Update,

    /// <summary>Puts this same version back as it should be.</summary>
    Repair,

    Remove,
}

/// <summary>What a run the app itself started does (<see cref="SetupFlow.ByTheApp"/>).</summary>
public enum StartedByApp
{
    /// <summary>The page asks first, as in any run.</summary>
    Ask,

    Update,

    /// <summary>This version is already installed: nothing is changed.</summary>
    OpenTheApp,
}

public enum SetupStep
{
    /// <summary>Burn is looking at what is on the PC.</summary>
    Checking,

    Ready,

    Working,

    Done,

    /// <summary>Windows put back what was there, though an update's or a repair's own installer may have closed the app first.</summary>
    Failed,

    /// <summary>
    /// The person stopped it, or said no to Windows' administrator prompt. Before Windows began changing the PC nothing was changed; after that it is as <see cref="Failed"/>.
    /// </summary>
    Cancelled,

    Refused,
}

/// <summary>Why the setup will not run on this PC.</summary>
public enum SetupRefusal
{
    None,

    /// <summary>This one would take the PC back.</summary>
    NewerInstalled,

    /// <summary>Windows 10 is missing the updates the app needs to start (<see cref="WindowsUpdates"/>).</summary>
    WindowsUpdates,

    /// <summary>An earlier install of the app by another installer (<see cref="SetupFacts.EarlierUpgradeCodes"/>) has to be removed first (<see cref="EarlierInstalls"/>).</summary>
    RemoveEarlier,

    /// <summary>Windows is older than any the app starts on (<see cref="WindowsUpdates.FirstSupportedBuild"/>): no update of it helps.</summary>
    WindowsTooOld,

    /// <summary>Windows still has files of the app to delete or replace at its next restart (<see cref="PendingRestart"/>).</summary>
    RestartFirst,
}

/// <summary>What Burn found on the PC.</summary>
/// <param name="Requested">What the command line asked for: Install from a double-click, Uninstall or Modify from Windows' Apps list.</param>
/// <param name="ThisInstalled">This bundle, at this version, is installed.</param>
/// <param name="WindowsMissingUpdates">Windows 10 without the updates the app needs.</param>
/// <param name="EarlierInstalled">An earlier install made by another installer is on the PC.</param>
/// <param name="WindowsTooOld">Windows is older than any the app starts on.</param>
/// <param name="RestartWaits">Windows still has files of the app to delete or replace at its next restart.</param>
public sealed record SetupDetection(LaunchAction Requested, bool ThisInstalled, bool OlderInstalled, bool NewerInstalled, bool WindowsMissingUpdates, bool EarlierInstalled = false,
    bool WindowsTooOld = false, bool RestartWaits = false);

/// <summary>The setup's decisions, apart from Burn and the window.</summary>
public static class SetupFlow
{
    /// <summary>ERROR_SUCCESS_REBOOT_REQUIRED.</summary>
    public const int RestartRequired = 3010;

    /// <summary>ERROR_FAIL_NOACTION_REBOOT: nothing was done, as Windows has to restart first.</summary>
    public const int RestartFirst = 350;

    /// <summary>ERROR_FAIL_REBOOT_REQUIRED: the job failed, and Windows has to restart.</summary>
    public const int FailedRestartRequired = 3017;

    /// <summary>ERROR_INSTALL_USEREXIT.</summary>
    public const int Cancelled = 1602;

    /// <summary>ERROR_PRODUCT_VERSION: a newer version, which this will not replace.</summary>
    public const int NewerVersionInstalled = 1638;

    /// <summary>ERROR_OLD_WIN_VERSION: here, Windows 10's updates, or a Windows older than 10 version 1607.</summary>
    public const int WindowsTooOld = 1150;

    /// <summary>ERROR_INSTALL_FAILURE, when nothing more is known.</summary>
    public const int InstallFailure = 1603;

    /// <summary>ERROR_CANCELLED: the person said no at Windows' administrator prompt.</summary>
    public const int PromptRefused = 1223;

    /// <summary>
    /// ERROR_ACCESS_DISABLED_BY_POLICY (Microsoft Learn, "System Error Codes (1000-1299)"): Burn could not start its administrator part, as on a
    /// standard account where this PC's settings refuse every request for administrator permission. It comes before any package runs.
    /// </summary>
    public const int PermissionBlocked = 1260;

    /// <summary>
    /// ERROR_INSTALL_PACKAGE_REJECTED (Microsoft Learn, "MsiExec.exe and InstMsi.exe error messages"). Windows Installer refuses the package as it is started, as with the
    /// DisableMSI policy, so the MSI changes nothing; Burn has begun the package by then, so the setup may have closed the app.
    /// </summary>
    public const int PolicyForbidden = 1625;

    /// <summary>
    /// ERROR_INSTALL_ALREADY_RUNNING (the same page). Windows Installer runs one installation at a time and refuses this one as it is started, so the MSI changes nothing; Burn 7
    /// does not wait or try again (its apply lock is compiled out), and has begun the package by then, so the setup may have closed the app.
    /// </summary>
    public const int InstallerBusy = 1618;

    /// <summary>ERROR_INSTALL_UI_FAILURE: the run changed nothing (<see cref="GoesOnWithoutTheWindow"/>).</summary>
    public const int WindowFailed = 1621;

    /// <summary>
    /// ERROR_INSTALL_REJECTED, "not supported on this version of Windows" (Microsoft Learn, "System Error Codes (1300-1699)"): here the PC lacks
    /// .NET Framework 4.8, which the setup window needs (<see cref="FrameworkCheck"/>). The run changed nothing.
    /// </summary>
    public const int FrameworkMissing = 1654;

    /// <summary><see cref="Cancelled"/> as Burn gives it, an HRESULT (HRESULT_FROM_WIN32), for a run cancelled before Burn applied anything.</summary>
    public const int CancelledStatus = unchecked((int)0x80070642);

    /// <summary>
    /// For a visible run whose window could not be made: only a removal, so Windows' Apps list can always remove the app. Other jobs wait for the person's yes, so they change
    /// nothing and end with <see cref="WindowFailed"/>. Quiet and passive runs go on as asked, window or not.
    /// </summary>
    public static bool GoesOnWithoutTheWindow(SetupJob job) => job == SetupJob.Remove;

    /// <summary>
    /// Whether a product Burn found beside the setup's MSI is an earlier version this install replaces, making the run an update (<see cref="SetupDetection.OlderInstalled"/>).
    /// Burn reports each installed product the MSI's Upgrade table names (WiX's <c>msiengine.cpp</c>, <c>MsiEngineDetectPackage</c>); a row that is not detect-only is a
    /// major upgrade, removed inside the install by <c>RemoveExistingProducts</c> (Microsoft Learn, "Upgrade table", "FindRelatedProducts action").
    /// That holds even with no earlier setup program registered: another installer's product under an upgrade code the MSI takes over, or its MSI alone.
    /// Windows Installer removes only products in the install's own context, and the family installs for the whole PC, so a per-user product does not count.
    /// </summary>
    public static bool ReplacesEarlier(RelatedOperation operation, bool perMachine) => operation == RelatedOperation.MajorUpgrade && perMachine;

    public static SetupJob JobFor(SetupDetection found)
    {
        ArgumentNullException.ThrowIfNull(found);
        return found.Requested switch
        {
            LaunchAction.Uninstall or LaunchAction.UnsafeUninstall => SetupJob.Remove,
            LaunchAction.Repair or LaunchAction.Modify => SetupJob.Repair,
            _ when found.ThisInstalled => SetupJob.Repair,   // the same version run again: put it back as it should be (Remove is offered beside it)
            _ when found.OlderInstalled => SetupJob.Update,
            _ => SetupJob.Install,
        };
    }

    /// <summary>A removal is never refused: a person can always take the app off.</summary>
    public static SetupRefusal RefusalFor(SetupJob job, SetupDetection found)
    {
        ArgumentNullException.ThrowIfNull(found);
        if (job == SetupJob.Remove) { return SetupRefusal.None; }
        if (found.WindowsTooOld) { return SetupRefusal.WindowsTooOld; }   // nothing else this run could do would start
        if (found.NewerInstalled && job is SetupJob.Install or SetupJob.Update) { return SetupRefusal.NewerInstalled; }
        if (found.EarlierInstalled) { return SetupRefusal.RemoveEarlier; }   // two programs in one folder: whatever this run would do, that one goes first
        if (found.WindowsMissingUpdates) { return SetupRefusal.WindowsUpdates; }
        return found.RestartWaits ? SetupRefusal.RestartFirst : SetupRefusal.None;
    }

    public static LaunchAction ActionFor(SetupJob job) => job switch
    {
        SetupJob.Remove => LaunchAction.Uninstall,
        SetupJob.Repair => LaunchAction.Repair,
        _ => LaunchAction.Install,
    };

    public static int ExitCodeFor(SetupRefusal refusal) => refusal switch
    {
        SetupRefusal.NewerInstalled or SetupRefusal.RemoveEarlier => NewerVersionInstalled,
        SetupRefusal.WindowsUpdates or SetupRefusal.WindowsTooOld => WindowsTooOld,
        SetupRefusal.RestartFirst => RestartFirst,
        _ => 0,
    };

    /// <summary>As WiX's own setup window gives it: 0, 3010 when Windows needs a restart, a Windows error's own number (HRESULT 0x8007xxxx), else the HRESULT as it is.</summary>
    /// <param name="status">The HRESULT Burn gave the end of the run.</param>
    /// <param name="restartRequired">Burn says Windows needs a restart to finish.</param>
    public static int ExitCodeFor(int status, bool restartRequired)
    {
        if (restartRequired) { return status >= 0 ? RestartRequired : FailedRestartRequired; }
        if (status >= 0) { return 0; }
        return (status & 0x7FFF0000) == 0x00070000 ? status & 0xFFFF : status;   // FACILITY_WIN32: the Windows error's own number
    }

    /// <summary>Only when the job was done as asked: a window that just closed after a cancel, a failure or a job needing a restart would look like success.</summary>
    public static bool PassiveCloses(bool cancelled, int status, bool restartRequired) => !cancelled && status >= 0 && !restartRequired;

    /// <summary>
    /// What a run the app itself started (<c>/startedbyapp</c>) does once the PC has been looked at and nothing refuses the job. The person chose to install in the
    /// app, so an update starts at once. With this version already there, nothing is left to do but open the app. Anything else is not what they chose, so its
    /// page asks, as in any run: nothing installed, a repair or removal asked for, or this version there without its program.
    /// </summary>
    /// <param name="found">What Burn found.</param>
    /// <param name="programThere">The app's program is where the setup installs it.</param>
    public static StartedByApp ByTheApp(SetupDetection found, bool programThere)
    {
        ArgumentNullException.ThrowIfNull(found);
        if (JobFor(found) == SetupJob.Update) { return StartedByApp.Update; }
        return found.Requested == LaunchAction.Install && found.ThisInstalled && programThere ? StartedByApp.OpenTheApp : StartedByApp.Ask;
    }

    /// <summary>
    /// For a run the app started: it was open before its update closed it, so it comes back, updated or as it was. Not when it was never closed (Windows had changed nothing yet),
    /// and not while a restart is owed.
    /// </summary>
    public static bool BringsTheAppBack(SetupJob job, bool done, bool changeBegan, bool restartRequired) =>
        job == SetupJob.Update && (done || changeBegan) && !restartRequired;

    /// <summary>
    /// Ignore, to both of Windows Installer's files-in-use messages: the app's MSI closes its own app with WiX's <c>util:CloseApplication</c> after them (they are sent at
    /// <c>InstallValidate</c>), in every session and kind of run. In a major upgrade that comes after the old release's removal. One app's MSI does this today; all are to
    /// (<c>docs/decisions.md</c>). To <c>INSTALLMESSAGE_RMFILESINUSE</c>, IDIGNORE goes on without Restart Manager closing anything and needs a restart at the end (3010), where IDOK
    /// would have it close and later restart the programs holding the files (Microsoft Learn, "Using Restart Manager with an External UI"); to <c>INSTALLMESSAGE_FILESINUSE</c>,
    /// IDIGNORE goes on ("Returning Values from an External User Interface Handler"). Burn passes the answer on unchanged (WiX v7.0.1, <c>apply.cpp</c>, <c>MsiExecuteMessageHandler</c>).
    /// </summary>
    /// <param name="source">All get the same answer; <see cref="FilesInUseType.Netfx"/> is sent by no package of the family.</param>
    /// <param name="cancels">The person pressed Cancel in time (<see cref="CancelsNow"/>): the answer is Cancel, which ends the install as at any other step.</param>
    public static Result FilesInUseAnswer(FilesInUseType source, bool cancels)
    {
        _ = source;   // the MSI does the closing, whichever message came
        return cancels ? Result.Cancel : Result.Ignore;
    }

    /// <summary>
    /// Whether a pressed Cancel is passed on when Burn asks. Before the package begins, always: nothing has changed yet. While it runs, only through the package's own
    /// questions (its progress, its files in use), so Windows Installer stops and puts back what was there. Once its closing step has begun, never: that step commits, and
    /// Burn undoes a committed install by uninstalling it (WiX 7.0.1, <c>src/burn/engine</c>: <c>msiengine.cpp</c> plans that rollback, <c>apply.cpp</c> runs it when any
    /// later question is cancelled). In an update the earlier release is gone by then, so the person would be left without the app and what it had kept.
    /// </summary>
    /// <param name="packageBegan">Burn began running the package.</param>
    /// <param name="tooLate">Windows Installer began the package's closing step, the package ended, or a removal's package began: what a removal deletes is not put back.</param>
    /// <param name="askedByPackage">The question is the running package's own, not a step before, between or after packages.</param>
    public static bool CancelsNow(bool cancelPressed, bool packageBegan, bool tooLate, bool askedByPackage) =>
        cancelPressed && (askedByPackage ? !tooLate : !packageBegan);

    /// <summary>Cancel, or no at Windows' administrator prompt. Whether anything was changed by then is for the run to say: a package may have begun.</summary>
    /// <param name="status">The HRESULT Burn gave the end of the run.</param>
    /// <param name="cancelPassedOn">Burn or Windows Installer was told to cancel. A Cancel pressed too late stops nothing, so a failure after it is a failure.</param>
    public static bool WasCancelled(int status, bool cancelPassedOn) =>
        status < 0 && (cancelPassedOn || ExitCodeFor(status, false) is Cancelled or PromptRefused);
}
