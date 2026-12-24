// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Core.Tests;

/// <summary>What an app says of newer versions: which it offers, which it passes over, and that nothing is downloaded unasked.</summary>
public sealed class AppUpdateTests : AppUpdateTestBase
{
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

    // --- the person's clicks ---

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
    public async Task ACopyThatCannotInstallOffersThePageAndDownloadsNothing()
    {
        _canInstall = false;
        using AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));
        await update.UpdateAsync();
        Assert.Equal((UpdateStep.PageOnly, true, 0), (update.Step, update.Wanted, _downloads));
    }

    // --- the app ends ---

    // --- the start ---
}
