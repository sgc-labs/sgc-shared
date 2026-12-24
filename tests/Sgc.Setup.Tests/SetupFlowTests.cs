// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.Core;
using Sgc.Setup;
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup.Tests;

/// <summary>What a run of the setup does and refuses, and what it tells whoever started it.</summary>
public sealed class SetupFlowTests
{
    private static SetupDetection Found(LaunchAction asked = LaunchAction.Install, bool same = false, bool older = false,
        bool newer = false, bool updates = false, bool earlier = false,
        bool tooOld = false, bool restart = false) =>
        new(asked, same, older, newer, updates, earlier, tooOld, restart);

    [Fact]
    public void ANewPcGetsAnInstallAnOlderVersionAnUpdateAndTheSameVersionARepair()
    {
        Assert.Equal(SetupJob.Install, SetupFlow.JobFor(Found()));
        Assert.Equal(SetupJob.Update, SetupFlow.JobFor(Found(older: true)));
        Assert.Equal(SetupJob.Repair, SetupFlow.JobFor(Found(same: true)));
        // this version is there: putting it right comes first
        Assert.Equal(SetupJob.Repair, SetupFlow.JobFor(Found(same: true, older: true)));
    }

    // a product the MSI's Upgrade table replaces is an earlier version even with no earlier setup program registered (an app's earlier
    // installer, under an upgrade code the MSI takes over): the run is an update.
    // Only for the whole PC, the one context a per-machine install finds and removes
    [Theory]
    [InlineData(RelatedOperation.MajorUpgrade, true, true)]
    [InlineData(RelatedOperation.MajorUpgrade, false, false)]
    [InlineData(RelatedOperation.Downgrade, true, false)]   // a newer one, found by the detect-only row
    [InlineData(RelatedOperation.None, true, false)]
    [InlineData(RelatedOperation.MinorUpdate, true, false)]
    [InlineData(RelatedOperation.Remove, true, false)]
    public void AProductTheMsiReplacesForTheWholePcIsAnEarlierVersion(RelatedOperation operation, bool perMachine, bool earlier)
    {
        Assert.Equal(earlier, SetupFlow.ReplacesEarlier(operation, perMachine));
        Assert.Equal(earlier ? SetupJob.Update : SetupJob.Install,
            SetupFlow.JobFor(Found(older: SetupFlow.ReplacesEarlier(operation, perMachine))));
    }

    [Theory]
    [InlineData(LaunchAction.Uninstall)]
    [InlineData(LaunchAction.UnsafeUninstall)]
    public void WindowsAskingForARemovalGetsARemovalWhateverIsInstalled(LaunchAction asked)
    {
        Assert.Equal(SetupJob.Remove, SetupFlow.JobFor(Found(asked, same: true)));
        Assert.Equal(SetupJob.Remove, SetupFlow.JobFor(Found(asked, newer: true)));
    }

    [Theory]
    [InlineData(LaunchAction.Repair)]
    [InlineData(LaunchAction.Modify)]
    public void WindowsAskingForARepairOrAChangeGetsARepair(LaunchAction asked) =>
        Assert.Equal(SetupJob.Repair, SetupFlow.JobFor(Found(asked, same: true)));

    [Fact]
    public void ANewerVersionInstalledRefusesAnInstallOrAnUpdateButNeverARemoval()
    {
        Assert.Equal(SetupRefusal.NewerInstalled, SetupFlow.RefusalFor(SetupJob.Install, Found(newer: true)));
        Assert.Equal(SetupRefusal.NewerInstalled, SetupFlow.RefusalFor(SetupJob.Update, Found(older: true, newer: true)));
        Assert.Equal(SetupRefusal.None, SetupFlow.RefusalFor(SetupJob.Remove, Found(LaunchAction.Uninstall, newer: true, updates: true)));
        Assert.Equal(SetupRefusal.None, SetupFlow.RefusalFor(SetupJob.Install, Found()));
    }

    [Fact]
    public void WindowsWithoutItsUpdatesRefusesEverythingButARemoval()
    {
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            Assert.Equal(SetupRefusal.WindowsUpdates, SetupFlow.RefusalFor(job, Found(updates: true)));
        }
        Assert.Equal(SetupRefusal.None, SetupFlow.RefusalFor(SetupJob.Remove, Found(updates: true)));
    }

    [Fact]
    public void ARestartThatWaitsRefusesEverythingButARemovalAfterEveryOtherRefusal()
    {
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            Assert.Equal(SetupRefusal.RestartFirst, SetupFlow.RefusalFor(job, Found(restart: true)));
            Assert.Equal(SetupRefusal.WindowsUpdates, SetupFlow.RefusalFor(job, Found(updates: true, restart: true)));
        }
        Assert.Equal(SetupRefusal.None, SetupFlow.RefusalFor(SetupJob.Remove, Found(LaunchAction.Uninstall, restart: true)));
    }

    /// <summary>A Windows older than any the app starts on is refused before anything else, for every job but a removal.</summary>
    [Fact]
    public void AWindowsTooOldRefusesEverythingButARemovalBeforeAnyOtherRefusal()
    {
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            Assert.Equal(SetupRefusal.WindowsTooOld, SetupFlow.RefusalFor(job, Found(tooOld: true)));
            Assert.Equal(SetupRefusal.WindowsTooOld,
                SetupFlow.RefusalFor(job, Found(newer: true, earlier: true, updates: true, tooOld: true)));
        }
        Assert.Equal(SetupRefusal.None, SetupFlow.RefusalFor(SetupJob.Remove, Found(LaunchAction.Uninstall, tooOld: true)));
    }

    [Fact]
    public void AnEarlierInstallByAnotherInstallerRefusesEverythingButARemoval()
    {
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            Assert.Equal(SetupRefusal.RemoveEarlier, SetupFlow.RefusalFor(job, Found(earlier: true)));
            // it goes first: once removed, the updates are asked for
            Assert.Equal(SetupRefusal.RemoveEarlier, SetupFlow.RefusalFor(job, Found(earlier: true, updates: true)));
        }
        Assert.Equal(SetupRefusal.NewerInstalled, SetupFlow.RefusalFor(SetupJob.Install, Found(newer: true, earlier: true)));
        Assert.Equal(SetupRefusal.None, SetupFlow.RefusalFor(SetupJob.Remove, Found(LaunchAction.Uninstall, earlier: true)));
        Assert.Equal(SetupJob.Install, SetupFlow.JobFor(Found(earlier: true)));   // the job is still what this setup would do
    }

    [Fact]
    public void AnEarlierInstallIsFoundByAnyOfItsUpgradeCodesAndNeverOnAGuess()
    {
        Dictionary<string, bool?> pc = new() { ["{A}"] = false, ["{B}"] = true, ["{C}"] = null };
        Assert.True(EarlierInstalls.Any(["{A}", "{B}"], c => pc[c]));
        Assert.False(EarlierInstalls.Any(["{A}", "{C}"], c => pc[c]));   // Windows Installer could not say: not refused
        Assert.False(EarlierInstalls.Any([], c => throw new InvalidOperationException("never asked")));
    }

    [Fact]
    public void WindowsInstallerSaysNoForAnUpgradeCodeNothingHas() =>
        // made up for this test: no product on any PC has it
        Assert.False(EarlierInstalls.AnyOnThisPc(["{3D8E1A52-5C1B-4F11-9E07-6C2A0B8F4D19}"]));

    [Fact]
    public void EachJobAsksWindowsForItsOwnAction()
    {
        Assert.Equal(LaunchAction.Install, SetupFlow.ActionFor(SetupJob.Install));
        // an upgrade is an install that replaces the older bundle
        Assert.Equal(LaunchAction.Install, SetupFlow.ActionFor(SetupJob.Update));
        Assert.Equal(LaunchAction.Repair, SetupFlow.ActionFor(SetupJob.Repair));
        Assert.Equal(LaunchAction.Uninstall, SetupFlow.ActionFor(SetupJob.Remove));
    }

    [Fact]
    public void ARefusalEndsWithTheWindowsInstallerCodeThatSaysWhy()
    {
        Assert.Equal(1638, SetupFlow.ExitCodeFor(SetupRefusal.NewerInstalled));   // ERROR_PRODUCT_VERSION
        Assert.Equal(1150, SetupFlow.ExitCodeFor(SetupRefusal.WindowsUpdates));   // ERROR_OLD_WIN_VERSION
        Assert.Equal(1150, SetupFlow.ExitCodeFor(SetupRefusal.WindowsTooOld));
        Assert.Equal(350, SetupFlow.ExitCodeFor(SetupRefusal.RestartFirst));   // ERROR_FAIL_NOACTION_REBOOT
        // ERROR_PRODUCT_VERSION: another version of this product is installed
        Assert.Equal(1638, SetupFlow.ExitCodeFor(SetupRefusal.RemoveEarlier));
        Assert.Equal(0, SetupFlow.ExitCodeFor(SetupRefusal.None));
    }

    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(0, true, 3010)]                         // done, and Windows must restart
    [InlineData(unchecked((int)0x80070642), false, 1602)]   // cancelled
    [InlineData(unchecked((int)0x800704C7), false, 1223)]   // the permission prompt was refused
    [InlineData(unchecked((int)0x80070643), false, 1603)]   // a fatal error during the install
    [InlineData(unchecked((int)0x80070643), true, 3017)]    // failed, and a restart is needed
    [InlineData(unchecked((int)0x80004005), false, unchecked((int)0x80004005))]   // not a Windows error: the status itself
    public void AFinishedRunEndsWithACodeAnInstallerOrScriptUnderstands(int status, bool restart, int code) =>
        Assert.Equal(code, SetupFlow.ExitCodeFor(status, restart));

    [Fact]
    public void ARunCountsAsCancelledWhenCancelWasPressedOrWindowsSaysItWas()
    {
        Assert.True(SetupFlow.WasCancelled(unchecked((int)0x80004004), cancelPassedOn: true));   // E_ABORT after the Cancel button
        Assert.True(SetupFlow.WasCancelled(unchecked((int)0x80070642), cancelPassedOn: false));
        // the status of a run cancelled before it applied
        Assert.True(SetupFlow.WasCancelled(SetupFlow.CancelledStatus, cancelPassedOn: false));
        Assert.Equal(SetupFlow.Cancelled, SetupFlow.ExitCodeFor(SetupFlow.CancelledStatus, false));
        Assert.True(SetupFlow.WasCancelled(unchecked((int)0x800704C7), cancelPassedOn: false));
        Assert.False(SetupFlow.WasCancelled(unchecked((int)0x80070643), cancelPassedOn: false));
        Assert.False(SetupFlow.WasCancelled(0, cancelPassedOn: true));   // it finished before the press took
    }

    /// <summary>A Cancel stops the job until its package has begun, then only the running package itself, and never once that package
    /// closes: Burn would uninstall what was just installed.</summary>
    [Theory]
    [InlineData(false, false, false, true)]   // before the package begins
    [InlineData(true, false, true, true)]     // the package's own progress while it runs
    [InlineData(true, false, false, false)]   // Burn's report after the package's work, before it is told the package ended
    [InlineData(true, true, false, false)]    // after it, or as the earlier setup's entry is taken off
    [InlineData(true, true, true, false)]     // the package's own progress once it closes, or that entry's
    public void ACancelIsNeverPassedOnOnceThePackageHasDoneItsWork(bool began, bool tooLate, bool askedByPackage, bool passedOn)
    {
        Assert.Equal(passedOn, SetupFlow.CancelsNow(cancelPressed: true, began, tooLate, askedByPackage));
        Assert.False(SetupFlow.CancelsNow(cancelPressed: false, began, tooLate, askedByPackage));
    }

    /// <summary>
    /// Without the window only a removal goes on, since Windows' list of installed apps must always be able to remove the app.
    /// Install, update and repair wait for a yes, so they change nothing and end with ERROR_INSTALL_UI_FAILURE.
    /// </summary>
    [Fact]
    public void WithoutItsWindowOnlyARemovalGoesOn()
    {
        Assert.True(SetupFlow.GoesOnWithoutTheWindow(SetupJob.Remove));
        Assert.All(Enum.GetValues<SetupJob>().Where(j => j != SetupJob.Remove), j => Assert.False(SetupFlow.GoesOnWithoutTheWindow(j)));
        Assert.Equal(1621, SetupFlow.WindowFailed);   // ERROR_INSTALL_UI_FAILURE
    }

    /// <summary>
    /// .NET Framework 4.8 is there from its Release value 528040 on (Microsoft Learn, "How to: Determine which .NET Framework versions are
    /// installed"); 4.7.2 (Windows 10 LTSC 1809), one less, or none at all is missing.
    /// A run without it ends with Windows' code for an app this Windows does not support.
    /// </summary>
    [Fact]
    public void DotNetFramework48IsThereFromItsFirstReleaseValueOn()
    {
        Assert.True(FrameworkCheck.IsMissing(null));
        Assert.True(FrameworkCheck.IsMissing(461814));
        Assert.True(FrameworkCheck.IsMissing(528039));
        Assert.False(FrameworkCheck.IsMissing(528040));
        Assert.False(FrameworkCheck.IsMissing(533320));   // 4.8.1
        Assert.Equal(1654, SetupFlow.FrameworkMissing);   // ERROR_INSTALL_REJECTED
        // the .NET 11 build is never a setup program: it has nothing to check
        Assert.False(FrameworkCheck.IsMissing(FrameworkCheck.ReadRelease()));
    }

    /// <summary>
    /// src/Sgc.SetupProgram.props names .NET Framework 4 and no sku, so without 4.8 the program still starts and shows its own check,
    /// not .NET's message, which waits for an answer even in a quiet run. Net48RunTests checks the built program.
    /// </summary>
    [Fact]
    public void TheSharedSetupConfigNamesDotNetFramework4AndNoSku() =>
        SetupProgramConfig.AssertNamesDotNetFramework4AndNoSku(Repo.File("src/Sgc.Setup/Setup.App.config"));

    // the code of the run, whichever of its files holds it
    private static string TheRun() =>
        string.Concat(Directory.GetFiles(Path.GetDirectoryName(Repo.File("src/Sgc.Setup/SetupApplication.cs"))!, "SetupApplication*.cs")
            .Select(File.ReadAllText));

    /// <summary>
    /// The .NET Framework 4.8 question is a Windows message box: Yes/No, warning icon, No as default (MB_DEFBUTTON2), so Enter never
    /// opens a page the person did not choose (DESIGN_SYSTEM.md section 12). Values from Microsoft Learn, "MessageBoxW function".
    /// Net48RunTests (no-window) proves the window never starts without 4.8.
    /// </summary>
    [Fact]
    public void TheQuestionAboutTheFrameworkHasNoAsItsDefault()
    {
        Type native = typeof(SetupApplication).GetNestedType("NativeMethods", System.Reflection.BindingFlags.NonPublic)!;
        uint flags = (uint)native.GetField("MessageBoxYesNoWarningNoFirst",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetRawConstantValue()!;
        Assert.Equal(0x4u, flags & 0xFu);   // MB_YESNO
        Assert.Equal(0x30u, flags & 0xF0u);   // MB_ICONWARNING
        Assert.Equal(0x100u, flags & 0xF00u);   // MB_DEFBUTTON2: the second button, No
        Assert.Equal(0u, flags & ~0xFFFu);   // nothing else: no system modality, no top-most, no service notification
        string run = TheRun();
        // the question uses it
        Assert.Contains("NativeMethods.MessageBoxYesNoWarningNoFirst) == NativeMethods.IdYes", run, StringComparison.Ordinal);
    }

    /// <summary>The run decides it from the job, before it asks Burn to plan anything:
    /// no other path in the run turns a failed window into a quiet run.</summary>
    [Fact]
    public void ARunWhoseWindowFailedNeverBecomesQuiet()
    {
        string run = TheRun();
        Assert.DoesNotContain("_quiet = true", run, StringComparison.Ordinal);
        Assert.Contains("SetupFlow.GoesOnWithoutTheWindow(_job)", run, StringComparison.Ordinal);
    }

    /// <summary>
    /// Files in use: the app's MSI closes its own app, so the window answers Ignore, go on, to each message. Never OK: to the Restart
    /// Manager message OK has Restart Manager close and later restart programs, a second closer beside the MSI's (Microsoft Learn, "Using
    /// Restart Manager with an External UI"). After Cancel, Cancel, so a press during the run still stops it here.
    /// </summary>
    [Theory]
    [InlineData(FilesInUseType.Msi)]   // INSTALLMESSAGE_FILESINUSE, seen in Puddle Jumper's quiet runs
    [InlineData(FilesInUseType.MsiRm)]   // INSTALLMESSAGE_RMFILESINUSE, seen in its update with the window
    [InlineData(FilesInUseType.Netfx)]   // no package of the family sends it
    public void FilesInUseAreAnsweredGoOnOrCancelAfterCancel(FilesInUseType source)
    {
        Assert.Equal(Result.Ignore, SetupFlow.FilesInUseAnswer(source, cancels: false));
        Assert.Equal(Result.Cancel, SetupFlow.FilesInUseAnswer(source, cancels: true));
        Assert.Equal(5, (int)Result.Ignore);   // IDIGNORE, as Burn hands it to Windows Installer
        Assert.Equal(2, (int)Result.Cancel);   // IDCANCEL
    }

    /// <summary>
    /// Go on past Restart Manager's message, and Windows then needs a restart: Microsoft Learn says IDIGNORE to that message needs one at
    /// the end. The run ends with 3010, the last page asks for the restart with only Close, and a passive window stays open on it.
    /// </summary>
    [Theory]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    [InlineData(SetupJob.Remove)]
    public void GoingOnPastRestartManagersMessageAndThenNeedingARestartEndsWith3010AndSaysSo(SetupJob job)
    {
        Assert.Equal(Result.Ignore, SetupFlow.FilesInUseAnswer(FilesInUseType.MsiRm, cancels: false));
        Assert.Equal(SetupFlow.RestartRequired, SetupFlow.ExitCodeFor(0, restartRequired: true));
        Assert.False(SetupFlow.PassiveCloses(cancelled: false, 0, restartRequired: true));
        SetupScreen done = SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, SetupScreensTests.Words,
            SetupFlow.RestartRequired, restartRequired: true);
        Assert.Equal(SetupScreens.RestartStatus, done.Status);
        Assert.Equal(SummaryLevel.Warning, done.Level);
        Assert.Equal(SetupButton.Close, done.Primary);
        Assert.Equal(SetupButton.None, done.Secondary);

        // and the run takes Burn's restart into both: the code it ends with and whether a passive window closes
        string run = TheRun();
        Assert.Contains("bool restart = args.Restart == ApplyRestart.RestartRequired;", run, StringComparison.Ordinal);
        Assert.Contains("SetupFlow.ExitCodeFor(status, restartRequired)", run, StringComparison.Ordinal);
        Assert.Contains("SetupFlow.PassiveCloses(cancelled, status, restartRequired)", run, StringComparison.Ordinal);
    }

    /// <summary>The run gives Windows Installer exactly that answer,
    /// and nothing in the run answers OK or says it closes anything.</summary>
    [Fact]
    public void TheRunAnswersFilesInUseWithTheDecidedAnswer()
    {
        string run = TheRun();
        Assert.Contains("Result answer = SetupFlow.FilesInUseAnswer(args.Source, CancelsNow(askedByPackage: true));",
            run, StringComparison.Ordinal);
        Assert.Contains("args.Result = answer;", run, StringComparison.Ordinal);
        Assert.DoesNotContain("Result.Ok", run, StringComparison.Ordinal);
        Assert.DoesNotContain("closing them", run, StringComparison.Ordinal);
    }

    /// <summary>
    /// A run the app started goes straight to an update, opens the app when this version is there already, and otherwise asks as any run
    /// does: the person chose an update in the app, never an install, a repair or a removal.
    /// </summary>
    [Theory]
    [InlineData(LaunchAction.Install, false, true, true, StartedByApp.Update)]
    [InlineData(LaunchAction.Install, false, true, false, StartedByApp.Update)]
    [InlineData(LaunchAction.Install, true, false, true, StartedByApp.OpenTheApp)]
    [InlineData(LaunchAction.Install, true, false, false, StartedByApp.Ask)]
    [InlineData(LaunchAction.Install, false, false, true, StartedByApp.Ask)]
    [InlineData(LaunchAction.Repair, true, false, true, StartedByApp.Ask)]
    [InlineData(LaunchAction.Modify, true, false, true, StartedByApp.Ask)]
    [InlineData(LaunchAction.Uninstall, true, false, true, StartedByApp.Ask)]
    [InlineData(LaunchAction.Uninstall, false, true, true, StartedByApp.Ask)]
    public void ARunTheAppStartedSkipsOnlyWhatThePersonAlreadyChose(LaunchAction requested, bool thisInstalled, bool older,
        bool programThere, StartedByApp does) =>
        Assert.Equal(does, SetupFlow.ByTheApp(new SetupDetection(requested, thisInstalled, older, false, false), programThere));

    /// <summary>The app comes back whenever its own update may have closed it, done or not;
    /// never when nothing was changed, and never while a restart is owed.</summary>
    [Theory]
    [InlineData(SetupJob.Update, true, true, false, true)]
    [InlineData(SetupJob.Update, false, true, false, true)]
    [InlineData(SetupJob.Update, false, false, false, false)]
    [InlineData(SetupJob.Update, true, true, true, false)]
    [InlineData(SetupJob.Update, false, true, true, false)]
    [InlineData(SetupJob.Install, true, true, false, false)]
    [InlineData(SetupJob.Repair, true, true, false, false)]
    [InlineData(SetupJob.Remove, true, true, false, false)]
    public void TheAppComesBackAfterItsOwnUpdate(SetupJob job, bool done, bool changeBegan, bool restart, bool back) =>
        Assert.Equal(back, SetupFlow.BringsTheAppBack(job, done, changeBegan, restart));
}
