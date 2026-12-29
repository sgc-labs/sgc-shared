// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.RegularExpressions;

namespace Sgc.Core.Tests;

/// <summary>The helper's support log: what a line can hold, that nothing but the closed vocabulary gets in, and the size cap.</summary>
public sealed class SupportLogTests
{
    private static readonly DateTime At = new(2026, 12, 2, 10, 15, 42, DateTimeKind.Utc);

    /// <summary>What every line of the log may look like, whatever was put in:
    /// a word of letters, small numbers, and the marks of the shapes.</summary>
    private static readonly Regex Allowed = new(
        @"^(run \d{4}-\d{2}-\d{2}T\d{2}:\d{2}Z [A-Za-z]+|begin \d{1,3}/\d{1,3} [A-Za-z]+|(step|undo) \d{1,3}/\d{1,3} [A-Za-z]+ [A-Za-z]+ "
            + @"\d{1,8}|end [A-Za-z]+ exit=[0-2] \d{1,8}|refused \d{4}-\d{2}-\d{2}T\d{2}:\d{2}Z [A-Za-z]+)$",
        RegexOptions.CultureInvariant);

    private static void AssertEveryLineIsInTheVocabulary(string text)
    {
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Assert.Matches(Allowed, line);
            Assert.True(SupportLogFormat.TryParse(line, out _), line);   // and it reads back: a word that is not in an enum would not
        }
    }

    [Fact]
    public void ARunIsWrittenAsOneLinePerThingThatHappenedInTheClosedShapes()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        log.RunStarted(SupportOp.SnowflakeSetup);
        log.StepBegan(1, 3, SupportStep.CheckPc);
        log.StepEnded(1, 3, SupportStep.CheckPc, SupportError.None, TimeSpan.FromMilliseconds(12.9));
        log.StepBegan(2, 3, SupportStep.MakeService);
        log.StepEnded(2, 3, SupportStep.MakeService, SupportError.AccessDenied, TimeSpan.FromMilliseconds(40));
        log.UndoEnded(2, 3, SupportStep.MakeService, SupportError.None, TimeSpan.FromMilliseconds(3));
        log.RunEnded(SupportOutcome.PutBack, 1, TimeSpan.FromMilliseconds(1250));
        log.Refused(SupportRefusal.NotTheApp);
        Assert.Equal(
            "run 2026-12-02T10:15Z SnowflakeSetup\nbegin 1/3 CheckPc\nstep 1/3 CheckPc ok 12\nbegin 2/3 MakeService\nstep 2/3 MakeService "
                + "AccessDenied 40\nundo 2/3 MakeService ok 3\nend PutBack exit=1 1250\nrefused 2026-12-02T10:15Z NotTheApp\n",
            store.Text);
        AssertEveryLineIsInTheVocabulary(store.Text);
    }

    [Fact]
    public void TwoHelpersWritingOneLogBetweenThemLoseNoLine()
    {
        // The busy helper opens the log before the running one writes its steps.
        // Each line appends to the file as it is now, not to the copy read at open.
        MemoryStore store = new(Encoding.ASCII.GetBytes("refused 2026-12-01T09:00Z NotTheApp\n"));
        using SupportLogFile running = new(store, () => At);
        using SupportLogFile busy = new(store, () => At);
        running.RunStarted(SupportOp.SnowflakeSetup);
        running.StepBegan(1, 2, SupportStep.CheckPc);
        busy.Refused(SupportRefusal.Busy);
        running.StepEnded(1, 2, SupportStep.CheckPc, SupportError.None, TimeSpan.FromMilliseconds(5));
        Assert.Equal(
            "refused 2026-12-01T09:00Z NotTheApp\nrun 2026-12-02T10:15Z SnowflakeSetup\nbegin 1/2 CheckPc\nrefused 2026-12-02T10:15Z "
                + "Busy\nstep 1/2 CheckPc ok 5\n",
            store.Text);
    }

    [Fact]
    public void ALineTheGuardCannotBeHadForIsDroppedAndTheFileIsLeftAsItIs()
    {
        GuardedStore store = new() { Bytes = Encoding.ASCII.GetBytes("refused 2026-12-01T09:00Z NotTheApp\n"), Free = false };
        using SupportLogFile log = new(store, () => At);
        log.Refused(SupportRefusal.Busy);
        Assert.Equal(0, store.Writes);
        store.Free = true;   // not turned off: the next line is written, under the guard
        log.Refused(SupportRefusal.Busy);
        Assert.Equal("refused 2026-12-01T09:00Z NotTheApp\nrefused 2026-12-02T10:15Z Busy\n", Encoding.ASCII.GetString(store.Bytes!));
        Assert.Equal(1, store.Writes);
        Assert.Equal(0, store.Held);   // and the guard was let go
    }

    private sealed class GuardedStore : ISupportStore
    {
        public byte[]? Bytes { get; set; }

        public bool Free { get; set; } = true;

        public int Writes { get; private set; }

        public int Held { get; private set; }

        public byte[]? Read()
        {
            Assert.Equal(1, Held);   // read under the guard
            return Bytes;
        }

        public void Write(byte[] bytes)
        {
            Assert.Equal(1, Held);   // and written under it
            Writes++;
            Bytes = bytes;
        }

        public IDisposable? Guard()
        {
            if (!Free) { return null; }
            Held++;
            return new Release(() => Held--);
        }

        public void Dispose()
        {
        }

        private sealed class Release(Action release) : IDisposable
        {
            public void Dispose() => release();
        }
    }

    [Fact]
    public void ALineIsKeptOnDiskAsItHappensSoARunThatIsKilledStillLeavesItsTrail()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        log.RunStarted(SupportOp.SnowflakeRemove);
        log.StepBegan(1, 5, SupportStep.CheckRemovable);
        Assert.Equal("run 2026-12-02T10:15Z SnowflakeRemove\nbegin 1/5 CheckRemovable\n", store.Text);
    }

    [Fact]
    public void ARefusalIsKeptAsWhatItCameFrom()
    {
        Assert.Equal(SupportError.ConnectionNotShown, SupportVocabulary.ErrorOf(new ElevatedRefusal(ElevatedWhy.RelayNeedsRestart, SupportError.ConnectionNotShown)));
        Assert.Equal(SupportError.WrongState, SupportVocabulary.ErrorOf(new ElevatedRefusal(ElevatedWhy.RelayNeedsRestart)));
    }

    [Fact]
    public void EveryKindOfFailureHasItsOwnWords()
    {
        SupportError[] kinds = [.. Enum.GetValues<SupportError>().Where(e => e is not (SupportError.None or SupportError.Other))];
        Assert.Equal(kinds.Length, kinds.Select(SupportReport.Say).Where(s => s != SupportReport.Say(SupportError.Other)).Distinct().Count());
    }

    [Fact]
    public void ANumberCastToAnEnumThatIsNotAMemberIsNeverWrittenAsThatNumber()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        log.RunStarted((SupportOp)12345);
        log.StepBegan(1, 2, (SupportStep)(-7));
        log.StepEnded(1, 2, (SupportStep)99, (SupportError)424242, TimeSpan.Zero);
        log.RunEnded((SupportOutcome)31337, 1, TimeSpan.Zero);
        log.Refused((SupportRefusal)1_000_000);
        Assert.Equal(
            "run 2026-12-02T10:15Z Other\nbegin 1/2 Unnamed\nstep 1/2 Unnamed Other 0\nend Other exit=1 0\nrefused "
                + "2026-12-02T10:15Z Unexpected\n",
            store.Text);
        Assert.DoesNotContain("12345", store.Text, StringComparison.Ordinal);
        AssertEveryLineIsInTheVocabulary(store.Text);
    }

    [Fact]
    public void NumbersAreHeldInRangeAndAnImpossibleStepIsDroppedNotWritten()
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        log.StepEnded(0, 5, SupportStep.CheckPc, SupportError.None, TimeSpan.Zero);          // no step 0
        log.StepEnded(6, 5, SupportStep.CheckPc, SupportError.None, TimeSpan.Zero);          // past the end
        log.StepEnded(int.MaxValue, int.MaxValue, SupportStep.CheckPc, SupportError.None, TimeSpan.Zero);
        Assert.Equal(0, store.Writes);
        log.StepEnded(1, 5, SupportStep.CheckPc, SupportError.None, TimeSpan.FromDays(400));   // a clock gone wrong is held to a day
        log.StepEnded(2, 5, SupportStep.CheckPc, SupportError.None, TimeSpan.FromMilliseconds(-50));
        log.RunEnded(SupportOutcome.Worked, 7, TimeSpan.Zero);                                 // exit codes are 0, 1 or 2
        Assert.Equal("step 1/5 CheckPc ok 86400000\nstep 2/5 CheckPc ok 0\nend Worked exit=1 0\n", store.Text);
    }

    [Theory]
    [InlineData(@"run 2026-12-02T10:15Z C:\Users\<you>\AppData")]
    [InlineData("run 2026-12-02T10:15Z SnowflakeSetup extra")]
    [InlineData("run 2026-12-02T10:15Z 1")]
    [InlineData("run 2026-12-02T10:15Z snowflakesetup")]
    [InlineData("run 2026-12-02T10:15:30Z SnowflakeSetup")]
    [InlineData("run yesterday SnowflakeSetup")]
    [InlineData("step 1/3 CheckPc ok")]
    [InlineData("step 1/3 CheckPc ok 12 S-1-5-21-1-2-3-1001")]
    [InlineData("step 1/3 CheckPc failed 12")]
    [InlineData("step 1/3 CheckPc None 12")]
    [InlineData("step 4/3 CheckPc ok 12")]
    [InlineData("step 0/3 CheckPc ok 12")]
    [InlineData("step 1/3 CheckPc ok -5")]
    [InlineData("step 1/3 CheckPc ok 99999999999")]
    [InlineData("step 1/3 DESKTOP-ALICE ok 12")]
    [InlineData("step 1/3 5 ok 12")]
    [InlineData("undo 1/3 CheckPc 7 12")]
    [InlineData("end Worked exit=3 1")]
    [InlineData("end Worked exit=-1 1")]
    [InlineData("end Worked exit=1")]
    [InlineData("end Worked 1 2")]
    [InlineData("refused 2026-12-02T10:15Z 192.168.1.5:8080")]
    [InlineData("refused 2026-12-02T10:15Z NotTheApp \u00e9")]
    [InlineData("hello world")]
    [InlineData("")]
    [InlineData("begin 1/3 CheckPc\t")]
    public void ALineThatIsNotExactlyOneOfTheShapesIsNotRead(string line)
    {
        Assert.False(SupportLogFormat.TryParse(line, out _));
    }

    [Fact]
    public void ALineLongerThanAnyShapeIsNotRead()
    {
        Assert.False(SupportLogFormat.TryParse("run 2026-12-02T10:15Z " + new string('A', 200), out _));
    }

    [Fact]
    public void AFileSomeoneEditedLosesEveryLineThatIsNotAnEntryAndKeepsTheRest()
    {
        string tampered = "run 2026-12-02T10:15Z SnowflakeSetup\r\n" +
            @"C:\Users\<you>\Documents\secret.txt" + "\n" +
            "step 1/3 CheckPc ok 12\n" +
            "password=hunter2 user=alice host=DESKTOP-ALICE 10.0.0.7:9001 S-1-5-21-111-222-333-1001\n" +
            "end Worked exit=0 30\n" +
            "\u00ff\u00fe binary \0\0 junk\n";
        MemoryStore store = new(Encoding.Latin1.GetBytes(tampered));
        using SupportLogFile log = new(store, () => At);
        log.Refused(SupportRefusal.NoRequest);   // the next write rewrites the whole file from what was read
        Assert.Equal("run 2026-12-02T10:15Z SnowflakeSetup\nstep 1/3 CheckPc ok 12\nend Worked exit=0 30\nrefused "
            + "2026-12-02T10:15Z NoRequest\n", store.Text);
        foreach (string leaked in new[] { "alice", "secret", "hunter2", "DESKTOP", "10.0.0.7", "S-1-5-21", "9001" })
        {
            Assert.DoesNotContain(leaked, store.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnOversizedOrEmptyFileIsStartedAfresh()
    {
        MemoryStore big = new(new byte[SupportLogFile.MaxBytes * 2 + 1]);
        using SupportLogFile log = new(big, () => At);
        log.Refused(SupportRefusal.NoRequest);
        Assert.Equal("refused 2026-12-02T10:15Z NoRequest\n", big.Text);
    }

    [Fact]
    public void TheFileNeverPassesItsCapAndTheOldestRunsGoWholeNeverTheNewest()
    {
        MemoryStore store = new();
        int run = 0;
        using SupportLogFile log = new(store, () => At.AddMinutes(run));
        for (; run < 600; run++)
        {
            log.RunStarted(SupportOp.SnowflakeSetup);
            for (int s = 1; s <= 8; s++)
            {
                log.StepBegan(s, 8, SupportStep.CheckPc);
                log.StepEnded(s, 8, SupportStep.CheckPc, SupportError.None, TimeSpan.FromMilliseconds(s));
            }
            log.RunEnded(SupportOutcome.Worked, 0, TimeSpan.FromSeconds(3));
            Assert.InRange(store.Bytes!.Length, 1, SupportLogFile.MaxBytes);
        }
        string[] lines = store.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("run ", lines[0], StringComparison.Ordinal);   // cut at a run boundary
        Assert.StartsWith("end Worked", lines[^1], StringComparison.Ordinal);
        // the newest is there
        Assert.Contains(At.AddMinutes(599).ToString("yyyy-MM-dd'T'HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture),
            store.Text, StringComparison.Ordinal);
        // the oldest is not
        Assert.DoesNotContain(At.ToString("yyyy-MM-dd'T'HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture),
            store.Text, StringComparison.Ordinal);
        // no run cut in half
        Assert.Equal(lines.Count(l => l.StartsWith("run ", StringComparison.Ordinal)),
            lines.Count(l => l.StartsWith("end ", StringComparison.Ordinal)));
        AssertEveryLineIsInTheVocabulary(store.Text);
    }

    [Fact]
    public void ARefusalWrittenInsideARunIsCutWithThatRunNeverLeavingHalfOfIt()
    {
        // The oldest run had a busy refusal written part-way through it; when it is cut, it goes whole, refusal and all
        List<SupportEntry> entries = SupportLogFormat.Read(Encoding.ASCII.GetBytes(
            "run 2026-12-01T09:00Z SnowflakeSetup\nbegin 1/2 CheckPc\nrefused 2026-12-01T09:00Z Busy\nstep 1/2 "
                + "CheckPc ok 5\nend Worked exit=0 40\n" +
            "refused 2026-12-01T10:00Z NotTheApp\n" +
            "run 2026-12-02T10:15Z SnowflakeRemove\nend Worked exit=0 7\n"));
        Assert.Equal(8, entries.Count);
        // 223 bytes in all: the oldest run must go, and only it
        string kept = Encoding.ASCII.GetString(SupportLogFormat.Write(entries, maxBytes: 170));
        Assert.Equal("refused 2026-12-01T10:00Z NotTheApp\nrun 2026-12-02T10:15Z SnowflakeRemove\nend Worked exit=0 7\n", kept);
    }

    [Fact]
    public void RefusalsAfterARunThatWasKilledAreCutOneAtATimeAndTheNewestIsKept()
    {
        // A killed run never ends, and only a busy refusal can be written inside a run, so these refusals each stand alone
        List<SupportEntry> entries = SupportLogFormat.Read(Encoding.ASCII.GetBytes(
            "run 2026-12-01T09:00Z SnowflakeSetup\nbegin 1/2 CheckPc\n" +
            "refused 2026-12-01T10:00Z NotTheApp\nrefused 2026-12-01T11:00Z NotTheApp\nrefused 2026-12-01T12:00Z NotTheApp\n"));
        Assert.Equal(5, entries.Count);
        // 163 bytes in all: the run and the oldest refusal go
        string kept = Encoding.ASCII.GetString(SupportLogFormat.Write(entries, maxBytes: 80));
        Assert.Equal("refused 2026-12-01T11:00Z NotTheApp\nrefused 2026-12-01T12:00Z NotTheApp\n", kept);
    }

    [Fact]
    public void TheNewestLineIsNeverCutEvenWhenItsRunAloneIsTooBig()
    {
        List<SupportEntry> entries =
            SupportLogFormat.Read(Encoding.ASCII.GetBytes("run 2026-12-01T09:00Z SnowflakeSetup\nbegin 1/2 CheckPc\n"));
        string kept = Encoding.ASCII.GetString(SupportLogFormat.Write(entries, maxBytes: 20));   // 55 bytes, all one run
        Assert.Equal("begin 1/2 CheckPc\n", kept);
    }

    [Fact]
    public void AnOlderLogIsKeptAndAddedTo()
    {
        MemoryStore store = new();
        using (SupportLogFile first = new(store, () => At))
        {
            first.RunStarted(SupportOp.SnowflakeRemove);
            first.RunEnded(SupportOutcome.Worked, 0, TimeSpan.FromMilliseconds(5));
        }
        using SupportLogFile second = new(store, () => At.AddHours(1));
        second.RunStarted(SupportOp.SnowflakeSettings);
        Assert.Equal("run 2026-12-02T10:15Z SnowflakeRemove\nend Worked exit=0 5\nrun 2026-12-02T11:15Z SnowflakeSettings\n", store.Text);
    }

    [Fact]
    public void ALogThatCannotBeWrittenStaysSilentAndNeverThrows()
    {
        MemoryStore store = new() { FailWrites = true };
        using SupportLogFile log = new(store, () => At);
        log.RunStarted(SupportOp.SnowflakeSetup);   // the write fails: no exception, whatever the store says
        store.FailWrites = false;
        log.RunEnded(SupportOutcome.Worked, 0, TimeSpan.Zero);
        Assert.Equal(0, store.Writes);   // and once broken it stays off for the rest of the run
    }

    [Fact]
    public void ALogWhoseStoreCannotBeReadStartsEmptyAndIsOff()
    {
        using SupportLogFile log = new(new ThrowingRead());
        log.RunStarted(SupportOp.SnowflakeSetup);   // no exception
    }

    private sealed class ThrowingRead : ISupportStore
    {
        public byte[]? Read() => throw new UnauthorizedAccessException("C:\\Users\\<you>");

        public void Write(byte[] bytes) => throw new InvalidOperationException("must not be called");

        public void Dispose()
        {
        }
    }

    [Fact]
    public void DisposingTheLogDisposesItsStore()
    {
        MemoryStore store = new();
        new SupportLogFile(store).Dispose();
        Assert.True(store.Disposed);
    }

    [Fact]
    public void TheNoLogTakesEverythingAndKeepsNothing()
    {
        NoSupportLog none = NoSupportLog.Instance;
        none.RunStarted(SupportOp.Other);
        none.StepBegan(1, 1, SupportStep.Unnamed);
        none.StepEnded(1, 1, SupportStep.Unnamed, SupportError.Other, TimeSpan.Zero);
        none.UndoEnded(1, 1, SupportStep.Unnamed, SupportError.Other, TimeSpan.Zero);
        none.RunEnded(SupportOutcome.Other, 1, TimeSpan.Zero);
        none.Refused(SupportRefusal.Unexpected);
    }

    [Fact]
    public void EveryWordOfTheVocabularyIsOneALineCanHoldAndReadsBackAsItself()
    {
        foreach (SupportOp op in Enum.GetValues<SupportOp>())
        {
            AssertRoundTrip(new SupportEntry(SupportEntryKind.Run, At, op, 0, 0, default, default, default, 0, default, 0));
        }
        foreach (SupportStep step in Enum.GetValues<SupportStep>())
        {
            AssertRoundTrip(new SupportEntry(SupportEntryKind.Begin, default, default, 2, 4, step, default, default, 0, default, 0));
        }
        foreach (SupportError error in Enum.GetValues<SupportError>())
        {
            AssertRoundTrip(new SupportEntry(SupportEntryKind.Step, default, default, 2, 4, SupportStep.CheckPc,
                error, default, 0, default, 9));
        }
        foreach (SupportOutcome outcome in Enum.GetValues<SupportOutcome>())
        {
            AssertRoundTrip(new SupportEntry(SupportEntryKind.End, default, default, 0, 0, default, default, outcome, 2, default, 9));
        }
        foreach (SupportRefusal why in Enum.GetValues<SupportRefusal>())
        {
            AssertRoundTrip(new SupportEntry(SupportEntryKind.Refused, At, default, 0, 0, default, default, default, 0, why, 0));
        }
    }

    private static void AssertRoundTrip(SupportEntry entry)
    {
        string line = SupportLogFormat.Render(entry);
        Assert.True(SupportLogFormat.TryParse(line, out SupportEntry back), line);
        Assert.Equal(line, SupportLogFormat.Render(back));
    }

    [Fact]
    public void NoStepAndNoOperationNameIsAnythingButAPlainWord()
    {
        Assert.All(Enum.GetNames<SupportStep>()
            .Concat(Enum.GetNames<SupportOp>())
            .Concat(Enum.GetNames<SupportError>())
            .Concat(Enum.GetNames<SupportOutcome>())
            .Concat(Enum.GetNames<SupportRefusal>()),
            name => Assert.Matches("^[A-Z][A-Za-z]{1,31}$", name));
    }
}
