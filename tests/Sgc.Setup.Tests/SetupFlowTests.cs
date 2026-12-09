// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.Setup;
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup.Tests;

/// <summary>What a run of the setup does and refuses, and what it tells whoever started it (issue #42).</summary>
public sealed class SetupFlowTests
{
    private static SetupDetection Found(LaunchAction asked = LaunchAction.Install, bool same = false, bool older = false, bool newer = false, bool updates = false, bool earlier = false) =>
        new(asked, same, older, newer, updates, earlier);

    [Fact]
    public void ANewPcGetsAnInstallAnOlderVersionAnUpdateAndTheSameVersionARepair()
    {
        Assert.Equal(SetupJob.Install, SetupFlow.JobFor(Found()));
        Assert.Equal(SetupJob.Update, SetupFlow.JobFor(Found(older: true)));
        Assert.Equal(SetupJob.Repair, SetupFlow.JobFor(Found(same: true)));
        Assert.Equal(SetupJob.Repair, SetupFlow.JobFor(Found(same: true, older: true)));   // this version is there: putting it right comes first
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
    public void WindowsAskingForARepairOrAChangeGetsARepair(LaunchAction asked) => Assert.Equal(SetupJob.Repair, SetupFlow.JobFor(Found(asked, same: true)));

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
    public void AnEarlierInstallByAnotherInstallerRefusesEverythingButARemoval()
    {
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            Assert.Equal(SetupRefusal.RemoveEarlier, SetupFlow.RefusalFor(job, Found(earlier: true)));
            Assert.Equal(SetupRefusal.RemoveEarlier, SetupFlow.RefusalFor(job, Found(earlier: true, updates: true)));   // it goes first: once removed, the updates are asked for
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
        Assert.False(EarlierInstalls.AnyOnThisPc(["{3D8E1A52-5C1B-4F11-9E07-6C2A0B8F4D19}"]));   // made up for this test: no product on any PC has it

    [Fact]
    public void EachJobAsksWindowsForItsOwnAction()
    {
        Assert.Equal(LaunchAction.Install, SetupFlow.ActionFor(SetupJob.Install));
        Assert.Equal(LaunchAction.Install, SetupFlow.ActionFor(SetupJob.Update));   // an upgrade is an install that replaces the older bundle
        Assert.Equal(LaunchAction.Repair, SetupFlow.ActionFor(SetupJob.Repair));
        Assert.Equal(LaunchAction.Uninstall, SetupFlow.ActionFor(SetupJob.Remove));
    }

    [Fact]
    public void ARefusalEndsWithTheWindowsInstallerCodeThatSaysWhy()
    {
        Assert.Equal(1638, SetupFlow.ExitCodeFor(SetupRefusal.NewerInstalled));   // ERROR_PRODUCT_VERSION
        Assert.Equal(1150, SetupFlow.ExitCodeFor(SetupRefusal.WindowsUpdates));   // ERROR_OLD_WIN_VERSION
        Assert.Equal(1638, SetupFlow.ExitCodeFor(SetupRefusal.RemoveEarlier));   // ERROR_PRODUCT_VERSION: another version of this product is installed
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
        Assert.True(SetupFlow.WasCancelled(unchecked((int)0x80004004), cancelPressed: true));   // E_ABORT after the Cancel button
        Assert.True(SetupFlow.WasCancelled(unchecked((int)0x80070642), cancelPressed: false));
        Assert.True(SetupFlow.WasCancelled(SetupFlow.CancelledStatus, cancelPressed: false));   // the status of a run cancelled before it applied
        Assert.Equal(SetupFlow.Cancelled, SetupFlow.ExitCodeFor(SetupFlow.CancelledStatus, false));
        Assert.True(SetupFlow.WasCancelled(unchecked((int)0x800704C7), cancelPressed: false));
        Assert.False(SetupFlow.WasCancelled(unchecked((int)0x80070643), cancelPressed: false));
        Assert.False(SetupFlow.WasCancelled(0, cancelPressed: true));   // it finished before the press took
    }

    /// <summary>
    /// When the window cannot be made, only a removal goes on (Windows' list of installed apps can always take the app off); an install, update or repair shows its
    /// facts and waits for a yes, so without the window it changes nothing, and ends with Windows' code for an installer whose window failed.
    /// </summary>
    [Fact]
    public void WithoutItsWindowOnlyARemovalGoesOn()
    {
        Assert.True(SetupFlow.GoesOnWithoutTheWindow(SetupJob.Remove));
        Assert.All(Enum.GetValues<SetupJob>().Where(j => j != SetupJob.Remove), j => Assert.False(SetupFlow.GoesOnWithoutTheWindow(j)));
        Assert.Equal(1621, SetupFlow.WindowFailed);   // ERROR_INSTALL_UI_FAILURE
    }

    /// <summary>
    /// .NET Framework 4.8 is there from its Release value 528040 on (Microsoft Learn, "How to: Determine which .NET Framework versions are installed"); 4.7.2
    /// (Windows 10 LTSC 1809), one less, or none at all is missing. A run without it ends with Windows' code for an app this Windows does not support.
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
        Assert.False(FrameworkCheck.IsMissing(FrameworkCheck.ReadRelease()));   // the .NET 11 build is never a setup program: it has nothing to check
    }

    /// <summary>
    /// The setup program's configuration names .NET Framework 4 and no sku, so where 4.8 is missing the program still starts and its own check speaks, never
    /// .NET's message, which waits for an answer even in a quiet run.
    /// </summary>
    [Fact]
    public void TheSetupProgramStartsOnAnyDotNetFramework4()
    {
        System.Xml.Linq.XDocument config = System.Xml.Linq.XDocument.Load(Repo.File("src/Sgc.Setup/Setup.App.config"));
        System.Xml.Linq.XElement runtime = Assert.Single(config.Descendants("supportedRuntime"));
        Assert.Equal("v4.0", (string?)runtime.Attribute("version"));
        Assert.Null(runtime.Attribute("sku"));
    }

    /// <summary>The check comes before anything of the window: in the run, it is read and acted on before the window's thread is made.</summary>
    [Fact]
    public void TheFrameworkIsCheckedBeforeTheWindowIsBegun()
    {
        string run = File.ReadAllText(Repo.File("src/Sgc.Setup/SetupApplication.cs"));
        int check = run.IndexOf("FrameworkCheck.IsMissing(release)", StringComparison.Ordinal);
        int window = run.IndexOf("new(GuardedWindowThread)", StringComparison.Ordinal);
        Assert.True(check > 0 && window > check, "the framework check is not before the window's thread");
    }

    /// <summary>The run decides it from the job, before it asks Burn to plan anything: no other path in the run turns a failed window into a quiet run.</summary>
    [Fact]
    public void ARunWhoseWindowFailedNeverBecomesQuiet()
    {
        string run = File.ReadAllText(Repo.File("src/Sgc.Setup/SetupApplication.cs"));
        Assert.DoesNotContain("_quiet = true", run, StringComparison.Ordinal);
        Assert.Contains("SetupFlow.GoesOnWithoutTheWindow(_job)", run, StringComparison.Ordinal);
    }
}
