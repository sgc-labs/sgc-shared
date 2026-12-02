// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Midway.Core;
using Midway.Shell;

namespace Midway.App.Tests;

/// <summary>What an app does around one run of its elevated helper: a progress window up, the helper's progress passed to it, the run's outcome handed back.</summary>
public sealed class ElevatedFlowTests
{
    private static ElevatedOutcome Done() => new(new ElevatedResult(true, null, false), Declined: false);

    [Fact]
    public void ARunsOutcomeIsHandedBackAndProgressFromAnyThreadReachesTheWindow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> said = [];
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, async (progress, _) =>
        {
            await Task.Run(() => progress(new ElevatedProgress(1, 2, "One")), CancellationToken.None);   // from a pool thread, as the launcher calls it
            said.Add("sent");
            return Done();
        }, CancellationToken.None);
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.True(flow.Result.Result.Done);
        Assert.Equal(["sent"], said);
    });

    [Fact]
    public void ADeclinedRunClosesTheWindowAndSaysSo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, (_, _) => Task.FromResult(new ElevatedOutcome(new ElevatedResult(false, ElevatedLauncher.NothingChanged, true), Declined: true)), CancellationToken.None);
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.True(flow.Result.Declined);
    });

    [Fact]
    public void ARunThatThrowsIsAFailureSaidInASentenceNotAnUnhandledException() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, (_, _) => throw new InvalidOperationException("secret detail"), CancellationToken.None);
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.False(flow.Result.Result.Done);
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, flow.Result.Result.Reason);
    });

    [Fact]
    public void ACancelledRunClosesTheWindowAndTheCancelIsSeen() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using CancellationTokenSource cancel = new();
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, async (_, c) => { await Task.Delay(Timeout.Infinite, c); return Done(); }, cancel.Token);
        cancel.Cancel();
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.True(flow.IsCanceled);
    });
}
