// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;

namespace Sgc.Core.Tests;

/// <summary>From the click on Update to the setup's end: the download, its progress, a cancel, and the app closing on the way.</summary>
public sealed class AppUpdateDownloadTests : AppUpdateTestBase
{
    [Fact]
    public async Task WithoutHashesAtTheClickNothingIsDownloaded()
    {
        using AppUpdate update = await Found();
        _vouched.Clear();
        await update.UpdateAsync();
        Assert.Equal((UpdateStep.PageOnly, "0.9.4", 0), (update.Step, update.Version?.Text, _downloads));
    }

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
