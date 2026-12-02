// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Midway.Core.Tests;

/// <summary>An elevated operation is run step by step, and put back newest first when anything goes wrong (docs/elevated-helper.md).</summary>
public sealed class ElevatedRunnerTests
{
    private static readonly string Id = Guid.NewGuid().ToString("D");

    private sealed class Fake(Func<IReadOnlyDictionary<string, JsonElement>, IReadOnlyList<ElevatedStep>> plan) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) => plan(args);
    }

    private static ElevatedRequest Request() => new("fake-op", new Dictionary<string, JsonElement>(), Id);

    private static ElevatedStep Step(string say, List<string> log, bool failDo = false, bool failUndo = false, bool hasUndo = true) =>
        new(say,
            _ => { log.Add("do " + say); return failDo ? throw new InvalidOperationException("secret detail C:\\Windows") : Task.CompletedTask; },
            hasUndo ? _ => { log.Add("undo " + say); return failUndo ? throw new IOException("x") : Task.CompletedTask; } : null);

    private static async Task<(ElevatedResult Result, List<ElevatedProgress> Progress)> Run(Fake op, Func<ElevatedProgress, Task>? report = null, CancellationToken cancel = default)
    {
        List<ElevatedProgress> progress = [];
        ElevatedResult r = await ElevatedRunner.RunAsync(op, Request(), report ?? (p => { progress.Add(p); return Task.CompletedTask; }), cancel);
        return (r, progress);
    }

    [Fact]
    public async Task AllStepsRunInOrderEachAnnouncedFirstAndTheResultIsDone()
    {
        List<string> log = [];
        (ElevatedResult r, List<ElevatedProgress> p) = await Run(new Fake(_ => [Step("One", log), Step("Two", log), Step("Three", log)]));
        Assert.True(r.Done);
        Assert.Equal(["do One", "do Two", "do Three"], log);
        Assert.Equal([(1, 3, "One"), (2, 3, "Two"), (3, 3, "Three")], p.Select(x => (x.Step, x.Of, x.Say)).ToArray());
    }

    [Fact]
    public async Task AFailedStepUndoesItAndEveryEarlierStepNewestFirst()
    {
        List<string> log = [];
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), Step("Two", log), Step("Three", log, failDo: true), Step("Four", log)]));
        Assert.Equal(["do One", "do Two", "do Three", "undo Three", "undo Two", "undo One"], log);   // Four was never begun
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
    }

    [Fact]
    public async Task AnUndoThatFailsIsSaidAndTheRestAreStillUndone()
    {
        List<string> log = [];
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), Step("Two", log, failUndo: true), Step("Three", log, failDo: true)]));
        Assert.Equal(["do One", "do Two", "do Three", "undo Three", "undo Two", "undo One"], log);
        Assert.False(r.Undone);
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
    }

    [Fact]
    public async Task AStepWithNothingToUndoIsSkippedWhenUndoing()
    {
        List<string> log = [];
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), Step("Two", log, hasUndo: false), Step("Three", log, failDo: true)]));
        Assert.Equal(["do One", "do Two", "do Three", "undo Three", "undo One"], log);
        Assert.True(r.Undone);
    }

    [Fact]
    public async Task TheResultNeverCarriesAnExceptionsOwnText()
    {
        List<string> log = [];
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log, failDo: true)]));
        Assert.DoesNotContain("secret", r.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("\\", r.Reason, StringComparison.Ordinal);
        Assert.True(ElevatedMessage.TryReadResult(ElevatedMessage.ToLine(r), out _));   // and the app would accept it
    }

    [Fact]
    public async Task ArgumentsOutOfRangeChangeNothingAndAreSaidSo()
    {
        (ElevatedResult r, List<ElevatedProgress> p) = await Run(new Fake(_ => throw new ArgumentException("capacity is 500")));
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(p);
    }

    [Fact]
    public async Task ACancelBetweenStepsStopsAndUndoes()
    {
        List<string> log = [];
        using CancellationTokenSource cancel = new();
        Fake op = new(_ => [
            Step("One", log),
            new ElevatedStep("Two", _ => { log.Add("do Two"); cancel.Cancel(); return Task.CompletedTask; }, _ => { log.Add("undo Two"); return Task.CompletedTask; }),
            Step("Three", log),
        ]);
        (ElevatedResult r, _) = await Run(op, cancel: cancel.Token);
        Assert.Equal(["do One", "do Two", "undo Two", "undo One"], log);
        Assert.Equal(ElevatedRunner.Stopped, r.Reason);
        Assert.True(r.Undone);
    }

    [Fact]
    public async Task APipeThatClosesDuringAReportStopsTheRunAndUndoes()
    {
        List<string> log = [];
        int sent = 0;
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), Step("Two", log), Step("Three", log)]),
            report: _ => ++sent == 3 ? throw new IOException("pipe closed") : Task.CompletedTask);
        Assert.Equal(["do One", "do Two", "undo Two", "undo One"], log);   // the third step's announcement failed, so it was never begun
        Assert.Equal(ElevatedRunner.Stopped, r.Reason);
    }

    [Fact]
    public async Task ASentenceTheAppWouldRefuseIsFoundBeforeAnythingIsDone()
    {
        List<string> log = [];
        await Assert.ThrowsAsync<ArgumentException>(() => Run(new Fake(_ => [Step("Fine", log), Step("See C:\\Windows\\System32", log)])));
        Assert.Empty(log);
    }

    [Fact]
    public async Task AnOperationWithNoStepsIsABug()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Run(new Fake(_ => [])));
    }
}