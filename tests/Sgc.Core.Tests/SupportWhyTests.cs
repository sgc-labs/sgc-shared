// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Pipes;
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>The support log and the log file name the reason on the closed list that a check refused for,
/// and records from before still read.</summary>
public sealed class SupportWhyTests
{
    private static readonly DateTime At = new(2026, 12, 2, 10, 15, 0, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 12, 3, 8, 30, 0, DateTimeKind.Utc);

    private sealed class Refusing(ElevatedWhy why) : IElevatedOperation
    {
        public string Name => SupportVocabulary.SetupOperationName;

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
            [new ElevatedStep("Checking your computer", _ => throw new ElevatedRefusal(why), Checks: true)];
    }

    private static ElevatedRequest Request() =>
        new(SupportVocabulary.SetupOperationName, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D"));

    public static TheoryData<ElevatedWhy> EveryReason() => [.. ElevatedReasons.All];

    [Theory]
    [MemberData(nameof(EveryReason))]
    public async Task EveryReasonACheckRefusesForGoesThroughTheRunnerTheLogAndTheRecord(ElevatedWhy why)
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        ElevatedResult result = await ElevatedRunner.RunAsync(new Refusing(why), Request(),
            _ => Task.CompletedTask, CancellationToken.None, log);
        log.RunEnded(SupportVocabulary.OutcomeOf(result), SupportVocabulary.WhyOf(result), ElevatedHost.Failed,
            TimeSpan.FromMilliseconds(40));

        Assert.Equal(why, result.Why);
        Assert.Equal(SupportOutcome.Refused, SupportVocabulary.OutcomeOf(result));
        Assert.Contains($"\nend Refused exit=1 40 why={why}\n", store.Text, StringComparison.Ordinal);
        List<SupportEntry> entries = SupportLogFormat.Read(store.Bytes);
        SupportEntry end = Assert.Single(entries, e => e.Kind == SupportEntryKind.End);
        Assert.Equal((SupportOutcome.Refused, why), (end.Outcome, end.Why));

        string report = SupportReport.Build(store.Bytes, "Sample App", "0.9.0", Now)!;
        Assert.Contains("  Ended: a check refused to go ahead, so nothing was changed (exit code 1)", report, StringComparison.Ordinal);
        Assert.Contains($"  Why: {SupportReport.Say(why)}\r\n", report, StringComparison.Ordinal);
        Assert.Contains($"({ElevatedReasons.NameOf(why)})", report, StringComparison.Ordinal);
        Assert.DoesNotContain("a reason this version does not know", report, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryReasonHasItsOwnWordInTheRecordAndNoneIsLeftToTheUnknownSentence()
    {
        List<string> said = [.. ElevatedReasons.All.Select(SupportReport.Say)];
        Assert.Equal(said.Count, said.Distinct().Count());
        Assert.DoesNotContain(said, s => s.Contains("does not know", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARefusalIsNoLongerLoggedAsTheCatchAllOutcomeOrErrorKind()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        ElevatedResult result = await ElevatedRunner.RunAsync(new Refusing(ElevatedWhy.CouldNotCheckPc), Request(),
            _ => Task.CompletedTask, CancellationToken.None, log);
        log.RunEnded(SupportVocabulary.OutcomeOf(result), SupportVocabulary.WhyOf(result), ElevatedHost.Failed, TimeSpan.Zero);
        Assert.DoesNotContain("end Other", store.Text, StringComparison.Ordinal);
        Assert.Contains("end Refused exit=1 0 why=CouldNotCheckPc", store.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheHostWritesTheReasonOfARefusedRunToTheLogWhenItEnds()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(45));
        Task<int> helper = ElevatedHost.RunAsync(name,
            new Dictionary<string, IElevatedOperation> { [SupportVocabulary.SetupOperationName] = new Refusing(ElevatedWhy.OtherProxy) },
            SupportVocabulary.SetupOperationName, new AnyPeerRule(), limit.Token, log);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, ElevatedMessage.ToLine(Request()), limit.Token);
        while (await ElevatedPipe.ReadLineAsync(server, limit.Token) is { } line
            && !line.Contains("\"done\"", StringComparison.Ordinal)) { }
        Assert.Equal(ElevatedHost.Failed, await helper);
        Assert.Contains("\nend Refused exit=1 ", store.Text, StringComparison.Ordinal);
        Assert.EndsWith(" why=OtherProxy\n", store.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BusyIsLoggedAndRecordedByName()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(45));
        Task<int> helper = ElevatedHost.RunAsync(name,
            new Dictionary<string, IElevatedOperation> { [SupportVocabulary.SetupOperationName] = new Refusing(ElevatedWhy.None) },
            SupportVocabulary.SetupOperationName, new AnyPeerRule(), limit.Token, log, busy: true);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, ElevatedMessage.ToLine(Request()), limit.Token);
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? r));
        Assert.Equal(ElevatedWhy.Busy, r!.Why);
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Equal("refused 2026-12-02T10:15Z Busy\n", store.Text);
        string report = SupportReport.Build(store.Bytes, "Sample App", "0.9.0", Now)!;
        Assert.Contains("Another run of the helper was changing Sample App, so this one did nothing.", report, StringComparison.Ordinal);
    }

    [Fact]
    public void ARecordWrittenBeforeReasonsWereKeptStillReadsAndSaysWhatItDid()
    {
        // The old shape: a refusal ended CouldNotGoAhead or Other, with no why field.
        byte[] old = System.Text.Encoding.ASCII.GetBytes(
            "run 2026-12-02T10:15Z SnowflakeSetup\nbegin 1/1 CheckPc\nstep 1/1 CheckPc WrongState 5\nend Other exit=1 9\n" +
            "run 2026-12-02T10:20Z SnowflakeSetup\nend CouldNotGoAhead exit=1 9\n");
        List<SupportEntry> entries = SupportLogFormat.Read(old);
        Assert.Equal(2, entries.Count(e => e.Kind == SupportEntryKind.End));
        Assert.All(entries.Where(e => e.Kind == SupportEntryKind.End), e => Assert.Equal(ElevatedWhy.None, e.Why));
        string report = SupportReport.Build(old, "Sample App", "0.9.0", Now)!;
        Assert.Contains("Ended: it did not work, for another reason (exit code 1), 9 ms in all", report, StringComparison.Ordinal);
        Assert.Contains("Ended: it could not go ahead, so nothing was changed (exit code 1), 9 ms in all",
            report, StringComparison.Ordinal);
        Assert.DoesNotContain("Why:", report, StringComparison.Ordinal);
    }

    [Fact]
    public void AReasonThisVersionDoesNotKnowReadsAsUnknownInsteadOfFailing()
    {
        byte[] newer =
            System.Text.Encoding.ASCII.GetBytes("run 2026-12-02T10:15Z SnowflakeSetup\nend Refused exit=1 9 why=SomeLaterReason\n");
        SupportEntry end = Assert.Single(SupportLogFormat.Read(newer), e => e.Kind == SupportEntryKind.End);
        Assert.Equal((SupportOutcome.Refused, ElevatedWhy.None), (end.Outcome, end.Why));
        Assert.Equal("end Refused exit=1 9 why=Unknown", SupportLogFormat.Render(end));   // the word is never kept
        Assert.Contains("  Why: a reason this version does not know.\r\n",
            SupportReport.Build(newer, "Sample App", "0.9.0", Now), StringComparison.Ordinal);
    }

    [Fact]
    public void AReasonNumberThatIsNotOnTheListIsWrittenAsUnknownNeverAsTheNumber()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        log.RunStarted(SupportOp.SnowflakeSetup);
        log.RunEnded(SupportOutcome.Refused, (ElevatedWhy)9999, 1, TimeSpan.Zero);
        log.RunEnded(SupportOutcome.Refused, ElevatedWhy.None, 1, TimeSpan.Zero);
        Assert.Equal("run 2026-12-02T10:15Z SnowflakeSetup\nend Refused exit=1 0 why=Unknown\nend Refused exit=1 0 why=Unknown\n",
            store.Text);
    }

    [Fact]
    public void AReasonOnARunThatWasNotRefusedIsLeftOffAndTheLineWithOneIsDropped()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        log.RunEnded(SupportOutcome.PutBack, ElevatedWhy.Busy, 1, TimeSpan.Zero);
        Assert.Equal("end PutBack exit=1 0\n", store.Text);
        Assert.False(SupportLogFormat.TryParse("end PutBack exit=1 0 why=Busy", out _));
        Assert.False(SupportLogFormat.TryParse("end Refused exit=1 0 why=C:", out _));
        Assert.False(SupportLogFormat.TryParse("end Refused exit=1 0 why=Busy extra", out _));
        Assert.False(SupportLogFormat.TryParse("end Refused exit=1 0 Busy", out _));
    }

    [Fact]
    public void ABuildBeforeReasonsWereKeptDropsTheNewEndLineAndKeepsTheRest()
    {
        // The old rules, as they were: an end line is "end", an outcome, an exit code and the milliseconds, exactly four words, and the
        // outcome must be on the old list, which is written out here by name (Worked to Other,
        // before Refused was added), not read from today's enum.
        string[] oldOutcomes = ["Worked", "NotUnderstood", "CouldNotGoAhead", "PutBack", "NotAllPutBack", "Stopped",
            "StoppedNotAllPutBack", "CouldNotFinish", "Other"];
        bool OldReaderKeeps(string line)
        {
            string[] w = line.Split(' ');
            return w.Length == 4 && w[0] == "end" && oldOutcomes.Contains(w[1], StringComparer.Ordinal);
        }
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        log.RunStarted(SupportOp.SnowflakeSetup);
        log.RunEnded(SupportOutcome.Refused, ElevatedWhy.Busy, 1, TimeSpan.FromMilliseconds(9));
        log.RunEnded(SupportOutcome.PutBack, 1, TimeSpan.FromMilliseconds(9));
        string[] ends = [.. store.Text.Split('\n').Where(l => l.StartsWith("end ", StringComparison.Ordinal))];
        Assert.Equal("end Refused exit=1 9 why=Busy", ends[0]);   // what is written, so the test depends on it
        Assert.False(OldReaderKeeps(ends[0]));
        Assert.True(OldReaderKeeps(ends[1]));
        // the old list is today's without Refused and the four after it, in the same order
        Assert.Equal(oldOutcomes, Enum.GetNames<SupportOutcome>()[..^5]);
    }

    [Fact]
    public void TheOutcomesAddedSinceAreLastSoNoExistingNumberMoved()
    {
        Assert.Equal((int)SupportOutcome.Other + 1, (int)SupportOutcome.Refused);
        SupportOutcome[] since = [SupportOutcome.StoppedInChecks, SupportOutcome.PutBackButRepairs, SupportOutcome.StoppedButRepairs,
            SupportOutcome.DidNotClose];
        Assert.Equal(since, Enum.GetValues<SupportOutcome>().Where(o => o > SupportOutcome.Refused));
        Assert.Equal(8, (int)SupportOutcome.Other);
    }
}
