// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>An elevated operation is run step by step,
/// and put back newest first when anything goes wrong (docs/elevated-helper.md).</summary>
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
            _ =>
            {
                log.Add("do " + say);
                return failDo ? throw new InvalidOperationException("secret detail C:\\Windows") : Task.CompletedTask;
            },
            hasUndo ? _ =>
            {
                log.Add("undo " + say);
                return failUndo ? throw new IOException("x") : Task.CompletedTask;
            } : null);

    private static async Task<(ElevatedResult Result, List<ElevatedProgress> Progress)> Run(Fake op,
        Func<ElevatedProgress, Task>? report = null, CancellationToken cancel = default)
    {
        List<ElevatedProgress> progress = [];
        ElevatedResult r = await ElevatedRunner.RunAsync(op, Request(), report ?? (p =>
        {
            progress.Add(p);
            return Task.CompletedTask;
        }), cancel);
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
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), Step("Two", log),
            Step("Three", log, failDo: true), Step("Four", log)]));
        Assert.Equal(["do One", "do Two", "do Three", "undo Three", "undo Two", "undo One"], log);   // Four was never begun
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
    }

    [Fact]
    public async Task AnUndoThatFailsIsSaidAndTheRestAreStillUndone()
    {
        List<string> log = [];
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), Step("Two", log, failUndo: true),
            Step("Three", log, failDo: true)]));
        Assert.Equal(["do One", "do Two", "do Three", "undo Three", "undo Two", "undo One"], log);
        Assert.False(r.Undone);
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
    }

    [Fact]
    public async Task AStepWithNothingToUndoIsSkippedWhenUndoing()
    {
        List<string> log = [];
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), Step("Two", log, hasUndo: false),
            Step("Three", log, failDo: true)]));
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
            new ElevatedStep("Two", _ =>
            {
                log.Add("do Two");
                cancel.Cancel();
                return Task.CompletedTask;
            }, _ =>
            {
                log.Add("undo Two");
                return Task.CompletedTask;
            }),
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

    [Theory]
    [InlineData(1)]   // before the first step
    [InlineData(2)]   // after a step that only looked
    public async Task ARunStoppedBeforeItChangedAnythingSaysNothingWasChanged(int closesAt)
    {
        List<string> log = [];
        int sent = 0;
        ElevatedStep check = new("Checking", _ =>
        {
            log.Add("look");
            return Task.CompletedTask;
        }, Checks: true);
        (ElevatedResult r, _) = await Run(new Fake(_ => [check, Step("One", log)]),
            report: _ => ++sent == closesAt ? throw new IOException("pipe closed") : Task.CompletedTask);
        Assert.Equal(Enumerable.Repeat("look", closesAt - 1), log);
        Assert.Equal((ElevatedRunner.StoppedInChecks, true), (r.Reason, r.Undone));
        Assert.Equal(SupportOutcome.StoppedInChecks, SupportVocabulary.OutcomeOf(r));
        Assert.Equal("it was stopped before anything was changed", SupportReport.Say(SupportOutcome.StoppedInChecks));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunThatKeptARepairNeverSaysThatEverythingWasUndone(bool stopped)
    {
        List<string> log = [];
        using CancellationTokenSource cancel = new();
        ElevatedStep repairs = Step("One", log) with { Kept = () => true };
        ElevatedStep second = stopped
            ? new("Two", _ =>
            {
                log.Add("do Two");
                cancel.Cancel();
                return Task.CompletedTask;
            }, _ =>
            {
                log.Add("undo Two");
                return Task.CompletedTask;
            })
            : Step("Two", log, failDo: true);
        (ElevatedResult r, _) = await Run(new Fake(_ => [repairs, second, Step("Three", log)]), cancel: cancel.Token);
        Assert.Equal(["do One", "do Two", "undo Two", "undo One"], log);   // its undo still runs: it keeps only what it repaired
        (string told, SupportOutcome kept, string recorded) = stopped
            ? (ElevatedRunner.StoppedButRepairs, SupportOutcome.StoppedButRepairs, "it was stopped, and everything but repairs was undone")
            : (ElevatedRunner.PutBackButRepairs, SupportOutcome.PutBackButRepairs,
                "it did not finish, and everything but repairs was undone");
        Assert.Equal((told, false), (r.Reason, r.Undone));   // not undone whole, so no place says "Nothing was changed."
        Assert.Equal((kept, recorded), (SupportVocabulary.OutcomeOf(r), SupportReport.Say(kept)));
    }

    [Theory]
    [InlineData("undone", ElevatedRunner.DidNotClose, true)]
    [InlineData("repairs kept", ElevatedRunner.DidNotClose, false)]
    [InlineData("undo fails", ElevatedRunner.NotAllPutBack, false)]
    [InlineData("cannot be undone", ElevatedRunner.DidNotClose, false)]
    [InlineData("cannot be undone, undo fails", ElevatedRunner.CouldNotFinish, false)]
    public async Task ARestartIsAskedForUnlessAnUndoFailed(string how, string told, bool undone)
    {
        List<string> log = [];
        ElevatedStep first = Step("One", log, failUndo: how.EndsWith("undo fails", StringComparison.Ordinal)) with
        {
            Kept = () => how == "repairs kept",
            Irreversible = how.StartsWith("cannot be undone", StringComparison.Ordinal),
        };
        ElevatedStep second = new("Two", _ => throw new ElevatedNotClosedException());
        (ElevatedResult r, _) = await Run(new Fake(_ => [first, second]));
        Assert.Equal((false, told, undone), (r.Done, r.Reason, r.Undone));
        if (told != ElevatedRunner.DidNotClose) { return; }
        Assert.Equal(SupportOutcome.DidNotClose, SupportVocabulary.OutcomeOf(r));
        Assert.Equal("the program it had to stop did not close, so Windows needs a restart", SupportReport.Say(SupportOutcome.DidNotClose));
    }

    /// <summary>What a step did decides, not what it may do: it is asked once its own undo is over.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunThatFoundNothingToRepairIsUndoneWhole(bool stopped)
    {
        List<string> log = [];
        using CancellationTokenSource cancel = new();
        ElevatedStep mayRepair = Step("One", log) with { Kept = () =>
        {
            log.Add("asked");
            return false;
        } };
        ElevatedStep second = new("Two", _ => stopped ? cancel.CancelAsync() : throw new IOException("x"));
        (ElevatedResult r, _) = await Run(new Fake(_ => [mayRepair, second, Step("Three", log)]), cancel: cancel.Token);
        Assert.Equal((stopped ? ElevatedRunner.Stopped : ElevatedRunner.PutBack, true), (r.Reason, r.Undone));
        Assert.Equal(["do One", "undo One", "asked"], log);
    }

    [Fact]
    public async Task AStepThatCannotSayWhetherItKeptARepairCountsAsOneThatDid()
    {
        List<string> log = [];
        ElevatedStep unsure = Step("One", log) with { Kept = () => throw new IOException("x") };
        (ElevatedResult r, _) = await Run(new Fake(_ => [unsure, Step("Two", log, failDo: true)]));
        Assert.Equal((ElevatedRunner.PutBackButRepairs, false), (r.Reason, r.Undone));
    }

    [Fact]
    public async Task AStepThatWouldKeepARepairAndWasNotBegunChangesNoSentence()
    {
        List<string> log = [];
        ElevatedStep check = new("Checking", _ => throw new ElevatedRefusal(ElevatedWhy.Busy), Checks: true);
        (ElevatedResult refused, _) = await Run(new Fake(_ => [check, Step("One", log) with { Kept = () => true }]));
        Assert.Equal((ElevatedWhy.Busy, true), (refused.Why, refused.Undone));
        (ElevatedResult failed, _) = await Run(new Fake(_ => [Step("One", log, failDo: true),
            Step("Two", log) with { Kept = () => true }]));
        Assert.Equal((ElevatedRunner.PutBack, true), (failed.Reason, failed.Undone));
        // a check that repairs as well: its refusal must not say that nothing was changed
        (ElevatedResult mixed, _) = await Run(new Fake(_ => [check with { Kept = () => true }]));
        Assert.Equal((ElevatedRunner.PutBackButRepairs, ElevatedWhy.None, false), (mixed.Reason, mixed.Why, mixed.Undone));
        // an undo that failed, or a step that cannot be undone, is still the graver news
        (ElevatedResult left, _) = await Run(new Fake(_ => [Step("One", log, failUndo: true) with { Kept = () => true },
            Step("Two", log, failDo: true)]));
        Assert.Equal(ElevatedRunner.NotAllPutBack, left.Reason);
        (ElevatedResult gone, _) = await Run(new Fake(_ => [Step("One", log) with { Kept = () => true },
            new("Removing", _ => throw new IOException("x"), Irreversible: true)]));
        Assert.Equal(ElevatedRunner.CouldNotFinish, gone.Reason);
    }

    [Fact]
    public async Task AStepsOwnIoFailureIsAFailureNotAStop()
    {
        List<string> log = [];
        ElevatedStep failing = new("Writing", _ => throw new IOException("disk full"), _ =>
        {
            log.Add("undo Writing");
            return Task.CompletedTask;
        });
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), failing]));
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);   // not "It was stopped"
        Assert.Equal(["do One", "undo Writing", "undo One"], log);
    }

    [Fact]
    public async Task AFailureAfterAnIrreversibleStepSaysItCouldNotBeFinishedAndToRunItAgain()
    {
        List<string> log = [];
        ElevatedStep removing = new("Removing", _ =>
        {
            log.Add("do Removing");
            return Task.CompletedTask;
        }, Irreversible: true);
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), removing, Step("Two", log, failDo: true)]));
        Assert.False(r.Undone);
        Assert.Equal(ElevatedRunner.CouldNotFinish, r.Reason);
        Assert.Equal(["do One", "do Removing", "do Two", "undo Two", "undo One"], log);   // what can be put back still is
    }

    private static ElevatedStep Going(string say, List<string> log, Exception? fails = null) =>
        new(say, _ =>
        {
            log.Add("do " + say);
            return fails is null ? Task.CompletedTask : throw fails;
        }, Irreversible: true, GoesOn: true);

    public static TheoryData<string> Failures() => ["io", "refusal", "cancelled", "timeout"];

    /// <summary>Whatever a step fails with, a refusal or a cancel of its own included,
    /// the steps after it are done and the run is not called done.</summary>
    [Theory]
    [MemberData(nameof(Failures))]
    public async Task AStepThatGoesOnLeavesNothingAfterItUndone(string kind)
    {
        Exception fails = kind switch
        {
            "io" => new IOException("held"),
            "refusal" => new ElevatedRefusal(ElevatedWhy.NotThisProxy),
            "cancelled" => new OperationCanceledException(),
            _ => new TimeoutException(),
        };
        for (int failing = 0; failing < 3; failing++)
        {
            List<string> log = [];
            StepLog said = new();
            string[] names = ["One", "Two", "Three"];
            ElevatedStep[] steps = [new("Checking", _ => Task.CompletedTask, Checks: true),
                .. names.Select((name, i) => Going(name, log, i == failing ? fails : null))];
            ElevatedResult r = await ElevatedRunner.RunAsync(new Fake(_ => steps), Request(), _ => Task.CompletedTask,
                CancellationToken.None, said);
            Assert.Equal(["do One", "do Two", "do Three"], log);
            Assert.Equal((false, false, ElevatedRunner.CouldNotFinish, ElevatedWhy.None), (r.Done, r.Undone, r.Reason, r.Why));
            Assert.Equal([failing + 2], said.Failed);   // the log names the one that failed, and no other
            Assert.Equal(4, said.Ended);
        }
    }

    [Fact]
    public async Task StepsThatGoOnAndAllWorkAreDone()
    {
        List<string> log = [];
        (ElevatedResult r, _) = await Run(new Fake(_ => [Going("One", log), Going("Two", log)]));
        Assert.Equal((true, null), (r.Done, r.Reason));
    }

    /// <summary>A step that does not go on ends the run as ever, before and after ones that do.</summary>
    [Theory]
    [InlineData(0, "do One")]
    [InlineData(1, "do One", "do Two")]
    public async Task AStepThatDoesNotGoOnStillEndsTheRun(int failing, params string[] done)
    {
        List<string> log = [];
        ElevatedStep Ending(string say) => new(say, _ =>
        {
            log.Add("do " + say);
            throw new IOException("held");
        }, Irreversible: true);
        ElevatedStep[] steps = failing == 0
            ? [Ending("One"), Going("Two", log)]
            : [Going("One", log, new IOException("held")), Ending("Two"), Going("Three", log)];
        (ElevatedResult r, _) = await Run(new Fake(_ => steps));
        Assert.Equal(done, log);
        Assert.Equal((false, ElevatedRunner.CouldNotFinish), (r.Done, r.Reason));
    }

    /// <summary>With a step that goes on in the plan, no step before or after it may have an undo, and none after it may be one that
    /// changes something and can fail as if it had not.</summary>
    [Theory]
    [InlineData("before, with an undo")]
    [InlineData("after, with an undo")]
    [InlineData("after, irreversible, with an undo")]
    [InlineData("after, not irreversible")]
    public async Task NothingIsPutBackInAPlanThatGoesOn(string wrong)
    {
        List<string> log = [];
        ElevatedStep other = new("Other", _ =>
        {
            log.Add("do Other");
            return Task.CompletedTask;
        }, wrong.EndsWith("an undo", StringComparison.Ordinal) ? _ => Task.CompletedTask : null,
            Irreversible: wrong.Contains(", irreversible", StringComparison.Ordinal));
        ElevatedStep[] steps = wrong.StartsWith("before", StringComparison.Ordinal)
            ? [other, Going("One", log)]
            : [Going("One", log), other];
        (ElevatedResult r, _) = await Run(new Fake(_ => steps));
        Assert.Empty(log);
        Assert.Equal((true, ElevatedRunner.CouldNotGoAhead), (r.Undone, r.Reason));
    }

    /// <summary>Going on past a step that could be put back would leave a change behind,
    /// so such a plan is refused before anything is done.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task OnlyAStepThatCannotBePutBackMayGoOn(bool irreversible, bool undo)
    {
        List<string> log = [];
        ElevatedStep wrong = new("Two", _ =>
        {
            log.Add("do Two");
            return Task.CompletedTask;
        }, undo ? _ => Task.CompletedTask : null, Irreversible: irreversible, GoesOn: true);
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), wrong]));
        Assert.Empty(log);
        Assert.Equal((false, true, ElevatedRunner.CouldNotGoAhead), (r.Done, r.Undone, r.Reason));
    }

    /// <summary>Notes how each step ended.</summary>
    private sealed class StepLog : ISupportLog
    {
        public List<int> Failed { get; } = [];

        public int Ended { get; private set; }

        public void RunStarted(SupportOp op) { }

        public void StepBegan(int number, int count, SupportStep name) { }

        public void StepEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took)
        {
            Ended++;
            if (kind != SupportError.None) { Failed.Add(number); }
        }

        public void UndoEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took) { }

        public void RunEnded(SupportOutcome outcome, int exitCode, TimeSpan took) { }

        public void RunEnded(SupportOutcome outcome, ElevatedWhy why, int exitCode, TimeSpan took) { }

        public void Refused(SupportRefusal why) { }
    }

    [Fact]
    public async Task AFailedCheckSaysNothingWasChangedNotThatChangesWerePutBack()
    {
        List<string> log = [];
        ElevatedStep check = new("Checking", _ => throw new InvalidOperationException("already there"), Checks: true);
        (ElevatedResult r, _) = await Run(new Fake(_ => [check, Step("One", log)]));
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);
        Assert.True(r.Undone);
        Assert.Empty(log);
    }

    [Fact]
    public async Task AFailureAfterTheChecksIsStillPutBack()
    {
        List<string> log = [];
        ElevatedStep check = new("Checking", _ => Task.CompletedTask, Checks: true);
        (ElevatedResult r, _) = await Run(new Fake(_ => [check, Step("One", log, failDo: true)]));
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
    }

    [Fact]
    public async Task APlanThatCannotBeMadeIsRefusedWithNothingDone()
    {
        (ElevatedResult r, _) = await Run(new Fake(_ => throw new InvalidOperationException("odd records")));
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);
    }

    [Fact]
    public async Task ASentenceTheAppWouldRefuseIsFoundBeforeAnythingIsDoneAndSaidAsACleanRefusal()
    {
        List<string> log = [];
        (ElevatedResult r, List<ElevatedProgress> p) = await Run(new Fake(_ => [Step("Fine", log),
            Step("See C:\\Windows\\System32", log)]));
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);
        Assert.True(r.Undone);
        Assert.Empty(log);
        Assert.Empty(p);
    }

    [Fact]
    public async Task AnOperationWithNoStepsOrTooManyIsRefusedWithNothingDone()
    {
        List<string> log = [];
        (ElevatedResult none, _) = await Run(new Fake(_ => []));
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, none.Reason);
        (ElevatedResult many, _) = await Run(new Fake(_ => [.. Enumerable.Range(0, 101).Select(i => Step("Step", log))]));
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, many.Reason);
        Assert.Empty(log);
    }

    [Fact]
    public async Task APlanThatThrowsAnythingAtAllIsARefusalAndNeverAnUnhandledError()
    {
        foreach (Exception e in new Exception[] { new DivideByZeroException(), new FormatException("x"), new UnsafePathException("a link"),
            new System.ComponentModel.Win32Exception(5), new KeyNotFoundException() })
        {
            (ElevatedResult r, _) = await Run(new Fake(_ => throw e));
            Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);
            Assert.True(r.Undone);
        }
    }

    [Fact]
    public async Task AClosedPipeAfterAnIrreversibleStepHasBegunDoesNotStopTheRunItIsCarriedThrough()
    {
        List<string> log = [];
        ElevatedStep removing = new("Removing", _ =>
        {
            log.Add("do Removing");
            return Task.CompletedTask;
        }, Irreversible: true);
        ElevatedStep removingMore = new("Removing more", _ =>
        {
            log.Add("do Removing more");
            return Task.CompletedTask;
        }, Irreversible: true);
        int sent = 0;
        (ElevatedResult r,
            _) = await Run(new Fake(_ => [Step("Checking", log), removing, removingMore, Step("Tidying", log, hasUndo: false)]),
            // the app closes just after the first irreversible step was announced
            report: _ => ++sent >= 3 ? throw new IOException("pipe closed") : Task.CompletedTask);
        Assert.True(r.Done);
        Assert.Equal(["do Checking", "do Removing", "do Removing more", "do Tidying"], log);
    }

    [Fact]
    public async Task AClosedPipeOfAnyKindAfterAnIrreversibleStepHasBegunIsCarriedThroughToo()
    {
        foreach (Exception closed in new Exception[] { new IOException("broken pipe"), new ObjectDisposedException("pipe"),
            new OperationCanceledException("did not read") })
        {
            List<string> log = [];
            ElevatedStep removing = new("Removing", _ =>
            {
                log.Add("do Removing");
                return Task.CompletedTask;
            }, Irreversible: true);
            int sent = 0;
            (ElevatedResult r, _) = await Run(new Fake(_ => [removing, Step("Tidying", log, hasUndo: false)]),
                report: _ => ++sent >= 2 ? throw closed : Task.CompletedTask);
            Assert.True(r.Done);
            Assert.Equal(["do Removing", "do Tidying"], log);
        }
    }

    [Fact]
    public async Task AStopAfterAnIrreversibleStepHasBegunDoesNotStopItEither()
    {
        List<string> log = [];
        using CancellationTokenSource cancel = new();
        List<bool> canBeCancelled = [];
        ElevatedStep removing = new("Removing", ct =>
        {
            canBeCancelled.Add(ct.CanBeCanceled);
            log.Add("do Removing");
            cancel.Cancel();
            return Task.CompletedTask;
        }, Irreversible: true);
        (ElevatedResult r, _) = await Run(new Fake(_ => [removing, new ElevatedStep("Tidying", ct =>
        {
            canBeCancelled.Add(ct.CanBeCanceled);
            log.Add("do Tidying");
            return Task.CompletedTask;
        })]), cancel: cancel.Token);
        Assert.True(r.Done);
        Assert.Equal(["do Removing", "do Tidying"], log);
        Assert.All(canBeCancelled, c => Assert.False(c));   // the steps are not handed a token that could cut them short
    }

    [Fact]
    public async Task AStepThatFailsAfterAnIrreversibleOneIsNeverSaidToBeAStopEvenWhenItThrowsACancel()
    {
        List<string> log = [];
        ElevatedStep removing = new("Removing", _ =>
        {
            log.Add("do Removing");
            return Task.CompletedTask;
        }, Irreversible: true);
        ElevatedStep timedOut = new("Waiting", _ => throw new OperationCanceledException("its own time limit"));
        (ElevatedResult r, _) = await Run(new Fake(_ => [removing, timedOut]));
        Assert.Equal(ElevatedRunner.CouldNotFinish, r.Reason);
        Assert.False(r.Undone);
    }

    [Fact]
    public async Task AClosedPipeBeforeAnyIrreversibleStepStillPutsEverythingBack()
    {
        List<string> log = [];
        ElevatedStep removing = new("Removing", _ =>
        {
            log.Add("do Removing");
            return Task.CompletedTask;
        }, Irreversible: true);
        int sent = 0;
        (ElevatedResult r, _) = await Run(new Fake(_ => [Step("One", log), Step("Two", log), removing]),
            // closed as the irreversible step is announced: nothing has been taken away yet
            report: _ => ++sent == 3 ? throw new IOException("pipe closed") : Task.CompletedTask);
        Assert.Equal(["do One", "do Two", "undo Two", "undo One"], log);   // it never began, so it was never done
        Assert.Equal(ElevatedRunner.Stopped, r.Reason);
    }
}
