// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace Sgc.Core.Tests;

/// <summary>The log file the person saves and gives to whoever is helping:
/// made only from the log's vocabulary, whatever the file it is made from holds.</summary>
public sealed class SupportReportTests
{
    private static readonly DateTime At = new(2026, 12, 2, 10, 15, 0, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 12, 3, 8, 30, 0, DateTimeKind.Utc);

    private static byte[] LogOf(Action<SupportLogFile> write)
    {
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => At);
        write(log);
        return store.Bytes ?? [];
    }

    [Fact]
    public void ARunIsToldInOrderWithEachStepsNameResultAndTimeAndHowItEnded()
    {
        byte[] bytes = LogOf(log =>
        {
            log.RunStarted(SupportOp.SnowflakeSetup);
            log.StepBegan(1, 3, SupportStep.CheckPc);
            log.StepEnded(1, 3, SupportStep.CheckPc, SupportError.None, TimeSpan.FromMilliseconds(12));
            log.StepBegan(2, 3, SupportStep.MakeService);
            log.StepEnded(2, 3, SupportStep.MakeService, SupportError.AccessDenied, TimeSpan.FromMilliseconds(1500));
            log.UndoEnded(2, 3, SupportStep.MakeService, SupportError.None, TimeSpan.FromMilliseconds(3));
            log.RunEnded(SupportOutcome.PutBack, 1, TimeSpan.FromMilliseconds(2750));
        });
        string? report = SupportReport.Build(bytes, "Sample App", "0.9.0", Now);
        Assert.Equal(
            "Log file from Sample App, version 0.9.0\r\n" +
            "Made 3 Dec 2026 08:30 UTC\r\n" +
            "\r\n" +
            "This lists what the helper that makes changes on this PC did, in order, and how long each part took. It is made only from a "
                + "fixed list of words: it holds no names of files, folders, accounts or computers, and no addresses or ports.\r\n" +
            "\r\n" +
            "1 entry, newest last.\r\n" +
            "\r\n" +
            "Entry 1: Starting sharing for the first time, 2 Dec 2026 10:15 UTC\r\n" +
            "  Step 1 of 3 (Checking your computer): worked, 12 ms\r\n" +
            "  Step 2 of 3 (Adding sharing to Windows): did not work, Windows refused access, 1.5 s\r\n" +
            "  Putting step 2 of 3 (Adding sharing to Windows) back: done, 3 ms\r\n" +
            "  Ended: something went wrong, so the changes were undone (exit code 1), 2.8 s in all\r\n",
            report);
    }

    [Fact]
    public void ARefusalAndSeveralRunsAreListedNewestLast()
    {
        byte[] bytes = LogOf(log =>
        {
            log.Refused(SupportRefusal.NotTheApp);
            log.RunStarted(SupportOp.SnowflakeRemove);
            log.RunEnded(SupportOutcome.Worked, 0, TimeSpan.FromMilliseconds(40));
        });
        string report = SupportReport.Build(bytes, "Sample App", "0.9.0", Now)!;
        Assert.Contains("2 entries, newest last.", report, StringComparison.Ordinal);
        Assert.True(report.IndexOf("Entry 1: the helper did nothing",
            StringComparison.Ordinal) < report.IndexOf("Entry 2: Removing sharing", StringComparison.Ordinal));
        Assert.Contains("Something other than the app was at the other end, so the helper did not go on.",
            report, StringComparison.Ordinal);
        Assert.Contains("Ended: it worked (exit code 0), 40 ms in all", report, StringComparison.Ordinal);
    }

    [Fact]
    public void ABusyRefusalWrittenInTheMiddleOfARunIsToldAfterItAndTheRunIsToldWhole()
    {
        // A second helper, refused as busy, adds its line while the running helper is part-way through
        MemoryStore store = new();
        using (SupportLogFile running = new(store, () => At))
        using (SupportLogFile busy = new(store, () => At.AddSeconds(30)))
        {
            running.RunStarted(SupportOp.SnowflakeSetup);
            running.StepBegan(1, 2, SupportStep.CheckPc);
            busy.Refused(SupportRefusal.Busy);
            running.StepEnded(1, 2, SupportStep.CheckPc, SupportError.None, TimeSpan.FromMilliseconds(12));
            running.RunEnded(SupportOutcome.Worked, 0, TimeSpan.FromMilliseconds(40));
        }
        string report = SupportReport.Build(store.Bytes, "Sample App", "0.9.0", Now)!;
        Assert.Contains("2 entries, newest last.", report, StringComparison.Ordinal);
        Assert.Contains(
            "Entry 1: Starting sharing for the first time, 2 Dec 2026 10:15 UTC\r\n" +
            "  Step 1 of 2 (Checking your computer): worked, 12 ms\r\n" +
            "  Ended: it worked (exit code 0), 40 ms in all\r\n" +
            "\r\n" +
            "Entry 2: the helper did nothing, 2 Dec 2026 10:15 UTC\r\n",
            report, StringComparison.Ordinal);
        Assert.DoesNotContain("No ending was recorded", report, StringComparison.Ordinal);
    }

    [Fact]
    public void ARunWithNoEndingAndAStepThatNeverSaidItEndedAreToldAsThat()
    {
        byte[] bytes = LogOf(log =>
        {
            log.RunStarted(SupportOp.SnowflakeSettings);
            log.StepBegan(1, 6, SupportStep.CheckProxy);
            log.StepEnded(1, 6, SupportStep.CheckProxy, SupportError.None, TimeSpan.FromMilliseconds(5));
            log.StepBegan(2, 6, SupportStep.WaitReady);
        });
        string report = SupportReport.Build(bytes, "Sample App", "0.9.0", Now)!;
        Assert.Contains("Step 2 of 6 (Waiting for Sample App to be ready): was under way when the record stops",
            report, StringComparison.Ordinal);
        Assert.Contains("No ending was recorded: it may still be running, or something stopped it.", report, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnnamedStepIsToldByItsPlaceAlone()
    {
        byte[] bytes = LogOf(log =>
        {
            log.RunStarted(SupportOp.Other);
            log.StepEnded(1, 2, SupportStep.Unnamed, SupportError.Other, TimeSpan.Zero);
        });
        string report = SupportReport.Build(bytes, "Sample App", "0.9.0", Now)!;
        Assert.Contains("Something else, 2 Dec 2026 10:15 UTC", report, StringComparison.Ordinal);
        Assert.Contains("  Step 1 of 2: did not work, for another reason, 0 ms", report, StringComparison.Ordinal);
    }

    [Fact]
    public void ThereIsNoReportForALogThatHoldsNoRunOrRefusal()
    {
        Assert.Null(SupportReport.Build(null, "Sample App", "0.9.0", Now));
        Assert.Null(SupportReport.Build([], "Sample App", "0.9.0", Now));
        // lines with no run they belong to
        Assert.Null(SupportReport.Build(Encoding.ASCII.GetBytes("step 1/3 CheckPc ok 12\nend Worked exit=0 5\n"),
            "Sample App", "0.9.0", Now));
        Assert.Null(SupportReport.Build(Encoding.ASCII.GetBytes("nothing to see C:\\Users\\<you>\n"), "Sample App", "0.9.0", Now));
    }

    [Theory]
    [InlineData(@"C:\Users\<you>", "this app")]
    [InlineData("Sample App\r\nPassword: x", "this app")]
    [InlineData("DESKTOP-ALICE", "this app")]
    [InlineData("", "this app")]
    [InlineData("A", "this app")]
    [InlineData("Sample App", "Sample App")]
    [InlineData("Chappaai", "Chappaai")]
    public void TheAppNameIsPrintedOnlyWhenItIsPlainLetters(string name, string printed)
    {
        string report = SupportReport.Build(LogOf(l => l.Refused(SupportRefusal.NoRequest)), name, "0.9.0", Now)!;
        Assert.StartsWith($"Log file from {printed}, version 0.9.0\r\n", report, StringComparison.Ordinal);
        Assert.DoesNotContain("alice", report, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("0.9.0", "0.9.0")]
    [InlineData("10.2.3.4", "10.2.3.4")]
    [InlineData("0.9.0-beta.1", "0.9.0-beta.1")]
    [InlineData(@"0.9.0 C:\Users\<you>", "unknown")]
    [InlineData("0.9.0+abc123", "unknown")]
    [InlineData("S-1-5-21-1-2-3-1001", "unknown")]
    [InlineData("", "unknown")]
    public void TheVersionIsPrintedOnlyWhenItIsAVersion(string version, string printed)
    {
        string report = SupportReport.Build(LogOf(l => l.Refused(SupportRefusal.NoRequest)), "Sample App", version, Now)!;
        Assert.StartsWith($"Log file from Sample App, version {printed}\r\n", report, StringComparison.Ordinal);
    }

    [Fact]
    public void ATamperedLogMakesAReportWithNoneOfWhatWasAddedToIt()
    {
        string tampered = "run 2026-12-02T10:15Z SnowflakeSetup\n" +
            "begin 1/3 C:\\Users\\<you>\\secret\n" +
            "step 1/3 CheckPc ok 12 alice@DESKTOP-ALICE\n" +
            "step 1/3 CheckPc ok 12\n" +
            "Login: alice Password: hunter2 S-1-5-21-111-222-333-1001 192.168.1.5:8080\n" +
            "end Worked exit=0 30\n";
        string report = SupportReport.Build(Encoding.Latin1.GetBytes(tampered), "Sample App", "0.9.0", Now)!;
        foreach (string leaked in new[] { "alice", "secret", "hunter2", "DESKTOP", "S-1-5", "192.168", "8080", "Login", "Password" })
        {
            Assert.DoesNotContain(leaked, report, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("Step 1 of 3 (Checking your computer): worked, 12 ms", report, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWordOfTheVocabularyHasItsOwnSentenceInTheReport()
    {
        // A new member of an enum with no sentence of its own would be told as "something else": this fails first.
        static void Distinct<T>(Func<T, string> say, params T[] except) where T : struct, Enum
        {
            T[] members = [.. Enum.GetValues<T>().Where(m => !except.Contains(m))];
            string[] sentences = [.. members.Select(say)];
            Assert.All(sentences, s => Assert.False(string.IsNullOrWhiteSpace(s)));
            Assert.Equal(sentences.Length, sentences.Distinct().Count());
        }
        Distinct<SupportOp>(SupportReport.Say, SupportOp.Other);
        Assert.Equal("Something else", SupportReport.Say(SupportOp.Other));
        Distinct<SupportError>(SupportReport.Say, SupportError.None, SupportError.Other);
        Assert.Equal("for another reason", SupportReport.Say(SupportError.Other));
        Distinct<SupportOutcome>(SupportReport.Say, SupportOutcome.Other);
        Distinct<SupportRefusal>(SupportReport.Say, SupportRefusal.Unexpected);
        Assert.All(Enum.GetValues<SupportStep>().Where(s => s != SupportStep.Unnamed),
            s => Assert.NotEqual(string.Empty, SupportVocabulary.SentenceOf(s)));
    }

    [Fact]
    public void AnOlderSentenceOfAStepIsStillNamedButTheCurrentOneIsWhatTheReportSays()
    {
        const string Now = "Removing the sharing program's home network rule";
        const string Older = "Removing your home network protection";
        Assert.Equal(SupportStep.RemoveHomeNetworkBlock, SupportVocabulary.StepOf(Now));
        Assert.Equal(SupportStep.RemoveHomeNetworkBlock, SupportVocabulary.StepOf(Older));
        Assert.Equal(Now, SupportVocabulary.SentenceOf(SupportStep.RemoveHomeNetworkBlock));
        Assert.Contains(Now, SupportVocabulary.KnownStepSentences);
        Assert.DoesNotContain(Older, SupportVocabulary.KnownStepSentences);
        Assert.Equal(SupportStep.Unnamed, SupportVocabulary.StepOf("Removing something else"));
    }

    [Fact]
    public void NoSentenceOfTheReportCanHoldAPathOrAnAddress()
    {
        IEnumerable<string> all = Enum.GetValues<SupportOp>().Select(SupportReport.Say)
            .Concat(Enum.GetValues<SupportError>().Select(SupportReport.Say))
            .Concat(Enum.GetValues<SupportOutcome>().Select(SupportReport.Say))
            .Concat(Enum.GetValues<SupportRefusal>().Select(SupportReport.Say))
            .Concat(SupportVocabulary.KnownStepSentences);
        Assert.All(all, s =>
        {
            Assert.DoesNotContain('\\', s);
            Assert.DoesNotContain(':', s);
            Assert.DoesNotContain('@', s);
            Assert.DoesNotContain("S-1-", s, StringComparison.Ordinal);
            Assert.Matches("^[A-Za-z ,'.]+$", s);
        });
    }
}
