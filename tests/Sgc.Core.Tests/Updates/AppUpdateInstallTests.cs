// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;

namespace Sgc.Core.Tests;

/// <summary>A downloaded update that waits for Install: only the vouched-for file of a newer version is ever started.</summary>
public sealed class AppUpdateInstallTests : AppUpdateTestBase
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATagWithNoReleaseChangesNothingAtTheClickOrAtInstall(bool sure)
    {
        _inFront = false;
        using AppUpdate update = await Found();
        (_newest, _below) = ("9.9.9", ["0.9.4", "0.9.3"]);
        _ = (sure ? _unpublished : _unsure).Add("9.9.9");
        await update.UpdateAsync();
        Assert.Equal((UpdateStep.Ready, 1), (update.Step, _downloads));
        _setupEnds.SetResult();
        await Install(update);
        Assert.Single(_started);
    }

    [Fact]
    public async Task AReleaseThatIsGoneByInstallIsDroppedAndNotStarted()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        Assert.Single(Files);
        _unpublished.Add("0.9.4");
        await Install(update);
        Assert.Empty(_started);
        Assert.Empty(Files);
        Assert.Equal((UpdateStep.None, null), (update.Step, update.Version));
    }

    [Fact]
    public async Task WithTheWindowNotInFrontItWaitsForInstall()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        Assert.Equal(UpdateStep.Ready, update.Step);
        Assert.Empty(_started);
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));   // the timed check leaves it waiting
        Assert.Equal(UpdateStep.Ready, update.Step);

        _setupEnds.SetResult();
        await Install(update);
        Assert.Single(_started);
        Assert.Equal(1, _downloads);
    }

    [Fact]
    public async Task APersonWhoGoesElsewhereAfterInstallIsNotAskedByWindows()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        TaskCompletionSource looking = new();
        _looking = looking.Task;
        Task going = Install(update);
        _inFront = false;   // another window, before the list has answered
        looking.SetResult();
        await going;
        Assert.Equal(UpdateStep.Ready, update.Step);
        Assert.Empty(_started);
        Assert.Single(Files);

        _setupEnds.SetResult();
        await Install(update);
        Assert.Single(_started);
    }

    [Fact]
    public async Task ACheckBegunBeforeTheUpdateDoesNotDropItsFile()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        TaskCompletionSource looking = new();
        _looking = looking.Task;
        Task<UpdateAnswer> check = update.CheckAsync(default);
        _looking = Task.CompletedTask;
        await update.UpdateAsync();
        Assert.Equal(UpdateStep.Ready, update.Step);
        _newest = "0.9.3";   // the check is answered with an older copy of the list
        looking.SetResult();
        _ = await check;
        Assert.Equal(UpdateStep.Ready, update.Step);
        Assert.Single(Files);
    }

    [Fact]
    public async Task ACheckBegunBeforeInstallDoesNotDropTheFileThatStillWaits()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        TaskCompletionSource looking = new();
        _looking = looking.Task;
        Task<UpdateAnswer> check = update.CheckAsync(default);
        _looking = Task.CompletedTask;
        await update.InstallAsync();   // the person goes to another window after the click, so the file waits on
        Assert.Equal(UpdateStep.Ready, update.Step);
        _newest = "0.9.3";   // the check is answered with an older copy of the list
        looking.SetResult();
        _ = await check;
        Assert.Equal(UpdateStep.Ready, update.Step);
        Assert.Single(Files);
    }

    [Theory]
    [InlineData("0.9.3")]
    [InlineData("0.9.5")]
    public async Task AWaitingFileThatIsNoLongerTheNewestIsDroppedAndNotStarted(string now)
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        _newest = now;
        await Install(update);
        Assert.Empty(_started);
        Assert.Empty(Files);
        Assert.Equal(now == "0.9.5" ? "0.9.5" : null, update.Version?.Text);
        Assert.Equal(now == "0.9.5" ? UpdateStep.Found : UpdateStep.None, update.Step);
    }

    [Fact]
    public async Task AWaitingFileThatWasInstalledMeanwhileIsNotStarted()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        _newest = null;   // offline now
        _installed = "0.9.4";
        await Install(update);
        Assert.Empty(_started);
        Assert.Empty(Files);
        Assert.Equal(UpdateStep.None, update.Step);
    }

    [Fact]
    public async Task InstallSaysAtOnceThatTheSetupIsOpening()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        TaskCompletionSource looking = new();
        _looking = looking.Task;
        Task going = Install(update);
        Assert.Equal(UpdateStep.SetupStarting, update.Step);   // before the list has answered
        Assert.Empty(_started);
        _setupEnds.SetResult();
        looking.SetResult();
        await going;
        Assert.Single(_started);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NothingIsInstalledWhenTheLastLookHearsNothing(bool hangs)
    {
        (_inFront, _installLook) = (false, TimeSpan.FromMilliseconds(200));
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        Assert.Equal(UpdateStep.Ready, update.Step);
        if (hangs) { _looking = new TaskCompletionSource().Task; }
        else { _newest = null; }
        await Install(update).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(UpdateStep.NotStarted, update.Step);   // which offers the download page
        Assert.Empty(_started);
        Assert.Empty(Files);
    }

    [Fact]
    public async Task AWaitingFileIsInstalledWhenOnlyItsHashesDoNotAnswer()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        _vouched.Clear();   // the list still names it as the newest, and the file was checked when it came
        _setupEnds.SetResult();
        await Install(update);
        Assert.Single(_started);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWaitingFileThatWasReplacedInItsReleaseIsDropped(bool byTheTimedCheck)
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        _replaced = true;
        if (byTheTimedCheck) { _ = await update.CheckAsync(default); }
        else { await Install(update); }
        Assert.Equal((UpdateStep.Found, 999), (update.Step, update.Size));
        Assert.Empty(_started);
        Assert.Empty(Files);
    }

    [Fact]
    public async Task LaterOnAWaitingFileDeletesIt()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        Assert.Single(Files);
        update.Later();
        Assert.Empty(Files);
        Assert.Equal((UpdateStep.Found, false), (update.Step, update.Wanted));
    }

    [Fact]
    public async Task AWaitingFileIsNotStartedByACopyThatMayNoLongerInstall()
    {
        _inFront = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        _canInstall = false;
        await Install(update);
        Assert.Empty(_started);
        Assert.Empty(Files);
        Assert.Equal(UpdateStep.NotStarted, update.Step);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]    // with administrator rights
    [InlineData(false, false, false)]
    public void OnlyAnInstalledCopyWithThePersonsOwnRightsInstalls(bool elevated, bool installed, bool can) =>
        Assert.Equal(can, UpdateParts.Real(Source, () => installed, () => elevated, () => IntPtr.Zero).CanInstall());

    [Fact]
    public void TheSetupIsStartedAsThePersonFromSystem32WithTheOneSwitch()
    {
        ProcessStartInfo start = UpdateParts.SetupToStart(@"C:\x\PuddleJumperSetup-0.9.4.exe");
        Assert.Equal((@"C:\x\PuddleJumperSetup-0.9.4.exe", "/startedbyapp", string.Empty), (start.FileName, start.Arguments, start.Verb));
        Assert.True(start.UseShellExecute);
        Assert.Equal(Environment.SystemDirectory, start.WorkingDirectory);
    }

    [Fact]
    public void AFileThatIsNoProgramDoesNotStart() => Assert.Null(UpdateParts.StartSetup(_person.Combine("not-there.exe")));

    [Theory]
    [InlineData("/startedbyapp", true)]
    [InlineData("/x /StartedByApp DesktopShortcut=1", true)]
    [InlineData("/startedbyapps", false)]
    [InlineData("x=/startedbyapp", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TheSetupLooksForTheSwitchAsAWordOfItsOwn(string? line, bool found) => Assert.Equal(found, SetupStart.IsByTheApp(line));
}
