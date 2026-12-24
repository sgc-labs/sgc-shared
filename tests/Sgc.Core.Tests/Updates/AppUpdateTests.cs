// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Security.Cryptography;

namespace Sgc.Core.Tests;

/// <summary>
/// An app's update of itself, step by step: what it says it found out, that nothing is downloaded or started without the person, and that
/// only the vouched-for file of a newer version is ever started. The setup is a stand-in: nothing is started here.
/// </summary>
public sealed class AppUpdateTests : IDisposable
{
    private static readonly ReleaseSource Source = new("sgc-labs", "PuddleJumper", "puddle-jumper-v", "PuddleJumperSetup-",
        "PuddleJumper", "Puddle Jumper");
    private readonly TestFolder _person = new();
    private readonly byte[] _bytes = RandomNumberGenerator.GetBytes(1000);
    private readonly HashSet<string> _vouched = ["0.9.3", "0.9.4", "0.9.5"];
    private readonly HashSet<string> _unpublished = [];   // tags the list names whose release is not out
    private readonly HashSet<string> _unsure = [];        // and those of which that is not certain
    private readonly List<string> _asked = [], _started = [];
    private string[] _below = [], _withdrawn = [];        // what else the list names, under the newest
    private readonly List<UpdateStep> _steps = [];
    private readonly TaskCompletionSource _setupEnds = new();
    private string? _newest = "0.9.4", _installed = "0.9.3";
    private bool _replaced;
    private Task _looking = Task.CompletedTask;
    private bool _canInstall = true, _inFront = true, _starts = true;
    private int _downloads;
    private Func<ProvenSetup, Action<long>, CancellationToken, Task<(DownloadEnd, UpdateFile?)>>? _download;

    public void Dispose() => _person.Dispose();

    private Task _opening = Task.CompletedTask;
    private TimeSpan _installLook = TimeSpan.FromSeconds(20);

    private static ReleaseVersion V(string text) =>
        ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    private sealed class Proofs(AppUpdateTests test) : IReleaseProofs
    {
        public Task<ReleaseProof> ForAsync(ReleaseVersion version, CancellationToken cancel)
        {
            test._asked.Add(version.Text);
            return Task.FromResult(new ReleaseProof(test._unsure.Contains(version.Text) ? null : !test._unpublished.Contains(version.Text),
                test._vouched.Contains(version.Text) ? test.Proven(version) : null));
        }
    }

    private ProvenSetup Proven(ReleaseVersion version) => new(version, _replaced ? 999 : _bytes.Length, SHA256.HashData(_bytes));

    private AppUpdate Make(string? running = "0.9.3", IReleaseProofs? proofs = null)
    {
        AppUpdate update = new(Source, running is null ? null : V(running), new UpdateParts
        {
            Releases = async cancel =>
            {
                await _looking.WaitAsync(cancel);
                return _newest is null
                    ? null
                    : new([.. _below.Prepend(_newest).Where(v => v.Length > 0).Select(V)], [.. _withdrawn.Select(V)]);
            },
            Proofs = proofs ?? new Proofs(this),
            Download = (setup, progress, cancel) =>
            {
                _downloads++;
                return _download is { } other ? other(setup, progress, cancel) : FileOf(setup);
            },
            Start = async path =>
            {
                _started.Add(path);
                await _opening;
                // a setup started by mistake fails its test, and does not hang it
                return _starts ? _setupEnds.Task.WaitAsync(TimeSpan.FromSeconds(10)) : null;
            },
            Installed = () => _installed is null ? null : V(_installed),
            CanInstall = () => _canInstall,
            InFront = () => _inFront,
            InstallLook = _installLook,
        });
        update.Changed += (_, _) => _steps.Add(update.Step);
        return update;
    }

    /// <summary>The person's Install: they press it in our window, so that one is in front.</summary>
    private Task Install(AppUpdate update)
    {
        _inFront = true;
        return update.InstallAsync();
    }

    private async Task<(DownloadEnd, UpdateFile?)> FileOf(ProvenSetup setup)
    {
        UpdateFile file = new UpdateFolder(Source, _person.Path, () => false).NewFile(setup);
        file.Reserve();
        file.Write(_bytes, 0);
        Assert.True(await file.ProveAsync(CancellationToken.None));
        return (DownloadEnd.Ready, file);
    }

    private string[] Files =>
        Directory.Exists(_person.Combine("SGC Labs"))
            ? Directory.GetFiles(_person.Combine("SGC Labs"), "*.exe", SearchOption.AllDirectories)
            : [];

    private async Task<AppUpdate> Found()
    {
        AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));
        Assert.Equal(UpdateStep.Found, update.Step);
        return update;
    }

    // --- what a check says ---

    [Theory]
    [InlineData("0.9.4", UpdateAnswer.Newer)]
    [InlineData("0.9.3", UpdateAnswer.UpToDate)]
    [InlineData("0.9.2", UpdateAnswer.UpToDate)]
    [InlineData(null, UpdateAnswer.Unknown)]
    public async Task NewestIsSaidOnlyWhenTheListOfReleasesWasRead(string? newest, UpdateAnswer answer)
    {
        _newest = newest;
        using AppUpdate update = Make();
        Assert.Equal(answer, await update.CheckAsync(default));
        Assert.Equal(answer == UpdateAnswer.Newer, update.Wanted);
        Assert.Equal(answer == UpdateAnswer.Newer ? "0.9.4" : null, update.Version?.Text);
        Assert.Equal(0, _downloads);
    }

    [Fact]
    public async Task AVersionNothingVouchesForOnlyLeadsToTheDownloadPage()
    {
        _newest = "0.9.6";
        using AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));
        Assert.Equal((UpdateStep.PageOnly, true, "0.9.6", 0), (update.Step, update.Wanted, update.Version?.Text, update.Size));
        await update.UpdateAsync();
        await update.InstallAsync();
        update.Later();
        Assert.Equal((UpdateStep.PageOnly, false), (update.Step, update.Wanted));
        Assert.Equal(0, _downloads);
        Assert.Empty(_started);

        _vouched.Add("0.9.6");   // the next check finds its hashes
        await update.CheckAsync(default);
        Assert.Equal((UpdateStep.Found, 1000), (update.Step, update.Size));
    }

    [Fact]
    public async Task WhatVouchesForAnotherVersionVouchesForNothing()
    {
        using AppUpdate update = Make(proofs: new Wrong(Proven(V("0.9.5"))));
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));
        Assert.Equal((UpdateStep.PageOnly, "0.9.4"), (update.Step, update.Version?.Text));
    }

    private sealed class Wrong(ProvenSetup setup) : IReleaseProofs
    {
        public Task<ReleaseProof> ForAsync(ReleaseVersion version, CancellationToken cancel) =>
            Task.FromResult(new ReleaseProof(true, setup));
    }

    [Theory]
    [InlineData("0.9.3", true, 0)]    // nothing newer
    [InlineData("0.9.4", true, 1)]
    [InlineData("0.9.4", false, 1)]   // a copy that cannot install it: only whether it is out
    public async Task GithubIsAskedOnlyAboutANewerVersion(string newest, bool canInstall, int asked)
    {
        (_newest, _canInstall, _below) = (newest, canInstall, ["0.9.2"]);
        using AppUpdate update = Make();
        await update.CheckAsync(default);
        Assert.Equal(asked, _asked.Count);
        Assert.Equal(asked == 0 ? UpdateStep.None : canInstall ? UpdateStep.Found : UpdateStep.PageOnly, update.Step);
    }

    /// <summary>GitHub's list names a tag as soon as it is made, with or without a release.</summary>
    [Theory]
    [InlineData("9.9.9", "0.9.4 0.9.3", "9.9.9", UpdateAnswer.Newer, "0.9.4")]
    [InlineData("0.9.5", "0.9.4 0.9.3", "0.9.5 0.9.4", UpdateAnswer.UpToDate, null)]
    [InlineData("0.9.5", "0.9.4 0.9.3", "0.9.4", UpdateAnswer.Newer, "0.9.5")]
    [InlineData("9.9.9", "9.9.8 9.9.7 0.9.3", "9.9.9 9.9.8 9.9.7", UpdateAnswer.UpToDate, null)]
    [InlineData("9.9.9", "9.9.8 9.9.7 0.9.4", "9.9.9 9.9.8 9.9.7", UpdateAnswer.Unknown, null)]   // it stops asking, and never says newest
    public async Task ATagWithNoReleaseIsPassedOver(string newest, string below, string unpublished, UpdateAnswer answer, string? version)
    {
        (_newest, _below) = (newest, below.Split(' '));
        _unpublished.UnionWith(unpublished.Split(' '));
        foreach (bool canInstall in new[] { true, false })
        {
            _canInstall = canInstall;
            _asked.Clear();
            using AppUpdate update = Make();
            Assert.Equal(answer, await update.CheckAsync(default));
            Assert.Equal((version, version is not null), (update.Version?.Text, update.Wanted));
            Assert.InRange(_asked.Count, 1, AppUpdate.MostAsked);
        }
    }

    /// <summary>A pre-release, by its label, is offered only to a copy that has a label too.</summary>
    [Theory]
    [InlineData("0.9.3", "0.9.4-beta", "0.9.3", UpdateAnswer.UpToDate, null)]
    [InlineData("0.9.3", "0.9.5-beta", "0.9.4 0.9.3", UpdateAnswer.Newer, "0.9.4")]   // and hides no release under it
    [InlineData("0.9.3-beta", "0.9.5-beta", "0.9.4", UpdateAnswer.Newer, "0.9.5-beta")]
    [InlineData("0.9.3-beta", "0.9.3", "", UpdateAnswer.Newer, "0.9.3")]
    public async Task APreReleaseIsOfferedOnlyToAPreRelease(string running, string newest, string below,
        UpdateAnswer answer, string? version)
    {
        (_installed, _newest, _below) = (running, newest, below.Split(' '));
        _vouched.Add("0.9.5-beta");
        using AppUpdate update = Make(running: running);
        Assert.Equal(answer, await update.CheckAsync(default));
        Assert.Equal((version, version is not null), (update.Version?.Text, update.Wanted));
        Assert.DoesNotContain(_asked, asked => asked.Contains('-') && !running.Contains('-'));   // GitHub is not even asked about it
    }

    [Fact]
    public async Task AnOlderCopyIsToldOfAnInstalledPreRelease()
    {
        (_installed, _newest) = ("0.9.4-beta", "0.9.4-beta");
        using AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.OpenAgain, await update.CheckAsync(default));
    }

    [Fact]
    public async Task ATagThatMayHaveNoReleaseIsNotOfferedAndHidesNothing()
    {
        (_newest, _below) = ("9.9.9", ["0.9.4", "0.9.3"]);
        _unsure.Add("9.9.9");
        using AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));
        Assert.Equal((UpdateStep.Found, "0.9.4"), (update.Step, update.Version?.Text));
        (_below, _withdrawn) = ([], ["0.9.3"]);
        using AppUpdate other = Make();
        Assert.Equal(UpdateAnswer.Unknown, await other.CheckAsync(default));   // never "the newest"
        Assert.Null(other.Version);
    }

    [Fact]
    public async Task AListWithNothingButWithdrawnVersionsDoesNotMakeThisOneTheNewest()
    {
        (_newest, _withdrawn) = ("", ["0.9.2"]);
        using AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.Unknown, await update.CheckAsync(default));
    }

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

    [Theory]
    [InlineData("0.9.2", null, UpdateAnswer.Withdrawn)]   // never called the newest
    [InlineData("0.9.4", null, UpdateAnswer.Newer)]
    [InlineData("0.9.4", "0.9.4", UpdateAnswer.OpenAgain)]
    public async Task AWithdrawnVersionThatRunsIsSaidToBeSo(string newest, string? installed, UpdateAnswer answer)
    {
        (_newest, _withdrawn, _installed) = (newest, ["0.9.3", "0.9.1"], installed);
        using AppUpdate update = Make();
        Assert.Equal(answer, await update.CheckAsync(default));
        Assert.Equal(answer == UpdateAnswer.Newer, update.Wanted);
    }

    [Fact]
    public void TheRealPartsAskGithub() => Assert.IsType<GitHubProofs>(UpdateParts.Real(Source, () => true).Proofs);

    [Fact]
    public async Task ACopyThatIsNoReleaseIsNeverTold()
    {
        using AppUpdate update = Make(running: null);
        Assert.Equal(UpdateAnswer.Unknown, await update.CheckAsync(default));
        Assert.False(update.Wanted);
    }

    [Fact]
    public async Task AnOlderCopyStillRunningAfterAnUpdateIsNeitherOfferedItNorCalledTheNewest()
    {
        _installed = "0.9.4";
        using AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.OpenAgain, await update.CheckAsync(default));
        Assert.Equal(UpdateStep.None, update.Step);
    }

    [Fact]
    public async Task AVersionThatIsWithdrawnGoesAndNoAnswerChangesNothing()
    {
        using AppUpdate update = await Found();
        _newest = null;
        Assert.Equal(UpdateAnswer.Unknown, await update.CheckAsync(default));
        Assert.Equal((UpdateStep.Found, "0.9.4"), (update.Step, update.Version?.Text));
        _newest = "0.9.3";
        Assert.Equal(UpdateAnswer.UpToDate, await update.CheckAsync(default));
        Assert.Equal((UpdateStep.None, false, null), (update.Step, update.Wanted, update.Version));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HashesThatCannotBeHadForAMomentTakeNothingBack(bool waiting)
    {
        _inFront = !waiting;
        using AppUpdate update = await Found();
        if (waiting) { await update.UpdateAsync(); }
        UpdateStep before = update.Step;
        _vouched.Clear();
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));
        Assert.Equal(before, update.Step);
        if (!waiting) { return; }
        _setupEnds.SetResult();
        await Install(update);   // the file was proven when it came
        Assert.Single(_started);
    }

    [Fact]
    public async Task WithoutHashesAtTheClickNothingIsDownloaded()
    {
        using AppUpdate update = await Found();
        _vouched.Clear();
        await update.UpdateAsync();
        Assert.Equal((UpdateStep.PageOnly, "0.9.4", 0), (update.Step, update.Version?.Text, _downloads));
    }

    // --- the person's clicks ---

    [Fact]
    public async Task UpdateDownloadsAndStartsTheFileAndLetsItGoWhenTheSetupEnds()
    {
        using AppUpdate update = await Found();
        Task going = update.UpdateAsync();
        await Until(() => update.Step == UpdateStep.SetupOpen);
        string path = Assert.Single(_started);
        Assert.Equal(Assert.Single(Files), path);
        Assert.ThrowsAny<IOException>(() => File.Delete(path));   // held while the setup is open
        await update.UpdateAsync();                               // a second click does nothing
        await update.InstallAsync();
        update.Later();
        Assert.Equal((1, UpdateStep.SetupOpen, true), (_downloads, update.Step, update.Wanted));

        _setupEnds.SetResult();   // No at Windows' prompt
        await going;
        Assert.Equal((UpdateStep.Found, true), (update.Step, update.Wanted));
        Assert.Empty(Files);
        Assert.Equal([UpdateStep.Found, UpdateStep.Downloading, UpdateStep.SetupStarting, UpdateStep.SetupOpen, UpdateStep.Found], _steps);
    }

    [Fact]
    public async Task AfterASetupThatWorkedNothingIsOfferedAnyMore()
    {
        using AppUpdate update = await Found();
        Task going = update.UpdateAsync();
        await Until(() => update.Step == UpdateStep.SetupOpen);
        _installed = "0.9.4";
        _setupEnds.SetResult();
        await going;
        Assert.Equal(UpdateStep.None, update.Step);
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

    [Theory]
    [InlineData("0.9.3", UpdateStep.None, 0)]
    [InlineData("0.9.5", UpdateStep.Found, 0)]    // the person says yes to that one first
    [InlineData(null, UpdateStep.Stopped, 0)]
    [InlineData("0.9.6", UpdateStep.PageOnly, 0)]
    public async Task TheListIsReadAgainAtTheClick(string? now, UpdateStep step, int downloads)
    {
        using AppUpdate update = await Found();
        _newest = now;
        await update.UpdateAsync();
        Assert.Equal((step, downloads), (update.Step, _downloads));
        Assert.Empty(_started);
    }

    [Theory]
    [InlineData((int)DownloadEnd.Stopped, UpdateStep.Stopped)]
    [InlineData((int)DownloadEnd.FailedCheck, UpdateStep.FailedCheck)]
    [InlineData((int)DownloadEnd.NoSpace, UpdateStep.NoSpace)]
    [InlineData((int)DownloadEnd.NoFolder, UpdateStep.NotStarted)]
    public async Task ADownloadThatFailsSaysHowAndStartsNothing(int end, UpdateStep step)
    {
        using AppUpdate update = await Found();
        _download = (_, _, _) => Task.FromResult<(DownloadEnd, UpdateFile?)>(((DownloadEnd)end, null));
        await update.UpdateAsync();
        Assert.Equal((step, true), (update.Step, update.Wanted));
        Assert.Empty(_started);
        if (step == UpdateStep.NotStarted) { return; }

        _download = null;   // Try again
        _setupEnds.SetResult();
        await update.UpdateAsync();
        Assert.Single(_started);
    }

    [Fact]
    public async Task ASetupWindowsDoesNotStartIsSaidAndItsFileDeleted()
    {
        _starts = false;
        using AppUpdate update = await Found();
        await update.UpdateAsync();
        Assert.Equal(UpdateStep.NotStarted, update.Step);
        Assert.Empty(Files);
    }

    [Fact]
    public async Task CancelEndsTheDownloadAndOffersItAgain()
    {
        using AppUpdate update = await Found();
        _download = async (_, _, cancel) =>
        {
            await Task.Delay(Timeout.Infinite, cancel);
            return (DownloadEnd.Stopped, null);
        };
        Task going = update.UpdateAsync();
        await Until(() => _downloads == 1);
        update.Cancel();
        await going;
        Assert.Equal((UpdateStep.Found, true), (update.Step, update.Wanted));
    }

    [Fact]
    public async Task CancelAsTheLastByteComesStartsNothingAndDeletesTheFile()
    {
        using AppUpdate update = await Found();
        _download = async (setup, _, _) =>
        {
            (DownloadEnd, UpdateFile?) done = await FileOf(setup);
            update.Cancel();   // pressed once the download was over, before the app came to know
            return done;
        };
        await update.UpdateAsync();
        Assert.Equal((UpdateStep.Found, true), (update.Step, update.Wanted));
        Assert.Empty(_started);
        Assert.Empty(Files);
    }

    [Fact]
    public async Task OnceTheSetupIsBeingStartedNothingSaysItCanBeCalledOff()
    {
        using AppUpdate update = await Found();
        TaskCompletionSource opening = new();
        _opening = opening.Task;
        Task going = update.UpdateAsync();
        await Until(() => _started.Count == 1);
        Assert.Equal(UpdateStep.SetupStarting, update.Step);
        opening.SetResult();
        await Until(() => update.Step == UpdateStep.SetupOpen);
        _setupEnds.SetResult();
        await going;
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
    [InlineData((int)DownloadEnd.Stopped, UpdateStep.Stopped)]
    [InlineData((int)DownloadEnd.FailedCheck, UpdateStep.FailedCheck)]
    [InlineData((int)DownloadEnd.NoSpace, UpdateStep.NoSpace)]
    public async Task UpdateAfterLaterShowsWhatBecomesOfIt(int end, UpdateStep step)
    {
        using AppUpdate update = await Found();
        update.Later();
        Assert.False(update.Wanted);
        _download = (_, _, _) => Task.FromResult<(DownloadEnd, UpdateFile?)>(((DownloadEnd)end, null));
        await update.UpdateAsync();   // pressed in About
        Assert.Equal((step, true), (update.Step, update.Wanted));
    }

    [Fact]
    public async Task UpdateAfterLaterThenCancelKeepsTheOffer()
    {
        using AppUpdate update = await Found();
        update.Later();
        _download = (_, _, _) => throw new OperationCanceledException();
        await update.UpdateAsync();   // pressed in About, then Cancel
        Assert.Equal((UpdateStep.Found, true), (update.Step, update.Wanted));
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
    public async Task AnErrorNobodyForesawLeavesAWayOn()
    {
        using AppUpdate update = await Found();
        _download = (_, _, _) => throw new InvalidOperationException("test");
        await update.UpdateAsync();
        Assert.Equal(UpdateStep.Stopped, update.Step);

        _download = null;
        _opening = Task.FromException(new InvalidOperationException("test"));
        await update.UpdateAsync();
        Assert.Equal(UpdateStep.NotStarted, update.Step);
        Assert.Empty(Files);
    }

    [Fact]
    public async Task ASetupWhoseEndCannotBeToldKeepsItsFileAndLeavesAWayOn()
    {
        using AppUpdate update = await Found();
        _setupEnds.SetException(new InvalidOperationException("test"));
        await update.UpdateAsync();
        Assert.Equal(UpdateStep.Found, update.Step);
        File.Delete(Assert.Single(Files));   // it may still be running from it, so it was only let go
    }

    [Fact]
    public async Task ALineThatCannotBeDrawnDoesNotLeaveTheUpdateStuck()
    {
        using AppUpdate update = await Found();
        bool broken = true;
        update.Changed += (_, _) =>
        {
            if (!broken) { return; }
            broken = false;
            throw new InvalidOperationException("test");
        };
        await update.UpdateAsync();
        Assert.Equal((UpdateStep.Stopped, 0), (update.Step, _downloads));
        _setupEnds.SetResult();
        await update.UpdateAsync();
        Assert.Equal(1, _downloads);
    }

    [Fact]
    public async Task LaterPutsTheNoticeAwayUntilANewerVersionStill()
    {
        using AppUpdate update = await Found();
        update.Later();
        Assert.False(update.Wanted);
        Assert.Equal((UpdateStep.Found, "0.9.4"), (update.Step, update.Version?.Text));   // About still offers it
        await update.CheckAsync(default);
        Assert.False(update.Wanted);
        _newest = "0.9.5";
        await update.CheckAsync(default);
        Assert.True(update.Wanted);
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
    public async Task ACopyThatCannotInstallOffersThePageAndDownloadsNothing()
    {
        _canInstall = false;
        using AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));
        await update.UpdateAsync();
        Assert.Equal((UpdateStep.PageOnly, true, 0), (update.Step, update.Wanted, _downloads));
    }

    [Fact]
    public async Task ProgressOnlyGoesUp()
    {
        using AppUpdate update = await Found();
        List<int> shown = [];
        update.Changed += (_, _) => shown.Add(update.Percent);
        TaskCompletionSource<(DownloadEnd, UpdateFile?)> ends = new();
        Action<long>? tell = null;
        _download = (_, progress, _) =>
        {
            tell = progress;
            return ends.Task;
        };
        Task going = update.UpdateAsync();
        await Until(() => tell is not null);
        tell!(500);
        await Until(() => update.Percent == 50);
        tell(200);
        tell(600);
        await Until(() => update.Percent == 60);
        Assert.Equal(shown.Order(), shown);
        ends.SetResult((DownloadEnd.Stopped, null));
        await going;
        int changes = shown.Count;
        tell(700);
        await Task.Delay(200);   // for what it would have posted
        Assert.Equal((UpdateStep.Stopped, 60, changes), (update.Step, update.Percent, shown.Count));
    }

    [Fact]
    public async Task APercentThatComesAfterTheDownloadIsNotShown()
    {
        TaskCompletionSource opens = new();
        _opening = opens.Task;
        using AppUpdate update = await Found();
        Action<long>? tell = null;
        _download = (setup, progress, _) =>
        {
            tell = progress;
            return FileOf(setup);
        };
        Task going = update.UpdateAsync();
        await Until(() => _started.Count == 1);
        int changes = _steps.Count;
        tell!(500);
        await Task.Delay(200);   // for what it would have posted
        Assert.Equal((UpdateStep.SetupStarting, 0, changes), (update.Step, update.Percent, _steps.Count));
        opens.SetResult();
        await going;
    }

    // --- the app ends ---

    [Fact]
    public async Task ClosingTheAppEndsADownloadAndDeletesAWaitingFile()
    {
        AppUpdate downloading = await Found();
        bool ended = false;
        _download = async (_, _, cancel) =>
        {
            try { await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false); }
            finally { ended = true; }
            return (DownloadEnd.Stopped, null);
        };
        Task going = downloading.UpdateAsync();
        await Until(() => _downloads == 1);
        downloading.Dispose();
        Assert.True(ended);
        await going;

        _download = null;
        _inFront = false;
        AppUpdate waiting = await Found();
        await waiting.UpdateAsync();
        Assert.Single(Files);
        waiting.Dispose();
        Assert.Empty(Files);
        Assert.Empty(_started);
    }

    [Fact]
    public async Task ClosingTheAppWhileTheSetupIsOpenLeavesItsFile()
    {
        AppUpdate update = await Found();
        Task going = update.UpdateAsync();
        await Until(() => update.Step == UpdateStep.SetupOpen);
        update.Dispose();
        string file = Assert.Single(Files);
        _setupEnds.SetResult();
        await going;
        File.Delete(file);   // no longer held
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingTheAppWhileWindowsOpensTheSetupLeavesItsFile(bool opens)
    {
        TaskCompletionSource opening = new();
        (_opening, _starts) = (opening.Task, opens);
        AppUpdate update = await Found();
        Task going = update.UpdateAsync();
        await Until(() => _started.Count == 1);
        Task closing = Task.Run(update.Dispose);
        await Task.Delay(200);
        string file = Assert.Single(Files);
        Assert.False(closing.IsCompleted);
        Assert.ThrowsAny<IOException>(() => File.Delete(file));   // held until Windows has opened it
        opening.SetResult();
        await closing.WaitAsync(TimeSpan.FromSeconds(10));
        File.Delete(file);
        await going;
    }

    [Fact]
    public async Task ClosingTheAppDoesNotWaitForeverForWindows()
    {
        TaskCompletionSource opening = new();
        _opening = opening.Task;
        AppUpdate update = await Found();
        Task going = update.UpdateAsync();
        await Until(() => _started.Count == 1);
        await Task.Run(update.Dispose).WaitAsync(TimeSpan.FromSeconds(20));
        File.Delete(Assert.Single(Files));   // let go
        opening.SetResult();
        await going;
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

    // --- the start ---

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

    private static async Task Until(Func<bool> there)
    {
        Stopwatch since = Stopwatch.StartNew();
        while (!there())
        {
            Assert.True(since.Elapsed < TimeSpan.FromSeconds(20), "It did not come.");
            await Task.Delay(5);
        }
    }
}
