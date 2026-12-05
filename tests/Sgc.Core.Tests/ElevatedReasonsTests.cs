// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>
/// The closed list of reasons a check refuses (docs/elevated-helper.md, "Reasons"): the helper sends one name from the list and the app says its own
/// sentence, so nothing the helper (or an exception, a path or a name) puts in a message can reach the person.
/// </summary>
public sealed class ElevatedReasonsTests
{
    private static readonly string Id = Guid.NewGuid().ToString("D");
    private static readonly IReadOnlySet<string> Allowed = new HashSet<string> { "good-op" };

    [Fact]
    public void EveryReasonHasAUniqueNameAndAPlainSentenceTheAppWouldAccept()
    {
        Assert.NotEmpty(ElevatedReasons.All);
        HashSet<string> names = [];
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            string name = ElevatedReasons.NameOf(why), sentence = ElevatedReasons.Say(why);
            Assert.Matches("^[a-z][a-z-]*$", name);
            Assert.True(names.Add(name), name);
            Assert.True(ElevatedMessage.IsSentence(sentence), sentence);   // short, one line, no path
            Assert.EndsWith(".", sentence, StringComparison.Ordinal);
            Assert.True(ElevatedReasons.TryParse(name, out ElevatedWhy back));
            Assert.Equal(why, back);
        }
    }

    [Fact]
    public void EveryMemberOfTheEnumIsOnTheListExceptNone()
    {
        foreach (ElevatedWhy why in Enum.GetValues<ElevatedWhy>())
        {
            Assert.Equal(why != ElevatedWhy.None, ElevatedReasons.All.Contains(why));
        }
    }

    [Fact]
    public void EverySentenceSaysNothingWasChangedAndUsesNoJargon()
    {
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            string sentence = ElevatedReasons.Say(why);
            Assert.Contains("nothing was changed", sentence, StringComparison.OrdinalIgnoreCase);
            foreach (string jargon in new[] { "service", "exception", "SID", "ACL", "registry", "sc.exe", "pipe", "elevat" })
            {
                Assert.DoesNotContain(jargon, sentence, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void NoSentenceUsesWordsABeginnerWouldNotKnowAndOnlyTheInstallAgainOnesSendThePersonToTheDownloadPage()
    {
        // sgc-labs/Chappaai#250: the person sees one thing, Puddle Jumper; "Tor bridge", "relay" and "the sharing program" are not words they know, and "Reinstall the app" had no button
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            string sentence = ElevatedReasons.Say(why);
            foreach (string word in new[] { "bridge", "relay", "sharing program", "reinstall", "the app " })
            {
                Assert.DoesNotContain(word, sentence, StringComparison.OrdinalIgnoreCase);
            }
            // a sentence that sends the person to the download page is one the launcher gives that button with, and only those
            Assert.Equal(ElevatedReasons.FixedByInstallingAgain(why), sentence.Contains("Open the download page", StringComparison.Ordinal));
        }
        Assert.Equal([ElevatedWhy.ProgramNotAsBuilt, ElevatedWhy.ListsMissing], ElevatedReasons.All.Where(ElevatedReasons.FixedByInstallingAgain));
    }

    [Fact]
    public void AShortLineAndTheTorSentenceClaimNoMoreThanIsKnown()
    {
        // The helper only knows the proxy there does not look like this app's, not who set it up.
        Assert.Contains("does not look like", ElevatedReasons.Say(ElevatedWhy.NotThisProxy), StringComparison.Ordinal);
        Assert.Contains("does not look like", ElevatedReasons.OnShow(ElevatedWhy.NotThisProxy), StringComparison.Ordinal);
        Assert.DoesNotContain("did not set up", ElevatedReasons.OnShow(ElevatedWhy.NotThisProxy), StringComparison.Ordinal);
        // "Ask ... to check" alone did not say what to check: the folder
        Assert.Contains("check the folder",ElevatedReasons.OnShow(ElevatedWhy.FolderNotSafe), StringComparison.Ordinal);
        // the warning that was not shown is Puddle Jumper's, not Tor's own
        Assert.Contains("Puddle Jumper's warning about it was not shown", ElevatedReasons.Say(ElevatedWhy.TorBridgeNotConfirmed), StringComparison.Ordinal);
    }

    [Fact]
    public void ThePcThatCouldNotBeCheckedHasAReasonOfItsOwnThatClaimsNothingItDoesNotKnow()
    {
        // sgc-labs/sgc-shared#33: it must not say Tor or another program IS there (it could not see), and it says what to try
        const string sentence = "Windows refused to show a program, so Puddle Jumper could not check for Tor or other sharing. Nothing was changed. Restart the PC; if it happens again, save a record for troubleshooting from About.";
        Assert.Equal("could-not-check-pc", ElevatedReasons.NameOf(ElevatedWhy.CouldNotCheckPc));
        Assert.Equal(sentence, ElevatedReasons.Say(ElevatedWhy.CouldNotCheckPc));
        Assert.Equal("Nothing was changed. Restart the PC, then try again.", ElevatedReasons.OnShow(ElevatedWhy.CouldNotCheckPc));
        Assert.False(ElevatedReasons.FixedByInstallingAgain(ElevatedWhy.CouldNotCheckPc));
        Assert.DoesNotContain("is set up", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("already", sentence, StringComparison.Ordinal);
        Assert.Equal(ElevatedWhy.SettingsNotUsable + 1, ElevatedWhy.CouldNotCheckPc);   // added at the end: the numbers of the others never change
        Assert.Equal(14, (int)ElevatedWhy.SettingsNotUsable);
    }

    [Fact]
    public void NoneAndAValueOffTheListHaveNoSentenceAndNoName()
    {
        Assert.Equal(string.Empty, ElevatedReasons.Say(ElevatedWhy.None));
        Assert.Equal(string.Empty, ElevatedReasons.Say((ElevatedWhy)999));
        Assert.Equal(string.Empty, ElevatedReasons.NameOf(ElevatedWhy.None));
        Assert.Equal(string.Empty, ElevatedReasons.NameOf((ElevatedWhy)999));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Busy")]
    [InlineData("busy ")]
    [InlineData("busy\n")]
    [InlineData("none")]
    [InlineData("C:\\Windows")]
    [InlineData("the proxy is broken")]
    public void OnlyAnExactNameIsAReason(string? name)
    {
        Assert.False(ElevatedReasons.TryParse(name, out ElevatedWhy why));
        Assert.Equal(ElevatedWhy.None, why);
    }

    [Theory]
    [InlineData(ElevatedWhy.Busy)]
    [InlineData(ElevatedWhy.TorBridgeNotConfirmed)]
    [InlineData(ElevatedWhy.FolderNotSafe)]
    [InlineData(ElevatedWhy.CouldNotCheckPc)]
    public void AResultWithAReasonTravelsAsTheNameAndComesBackAsTheAppsOwnSentence(ElevatedWhy why)
    {
        string line = ElevatedMessage.ToLine(new ElevatedResult(false, ElevatedReasons.Say(why), Undone: true, why));
        Assert.Contains($"\"why\":\"{ElevatedReasons.NameOf(why)}\"", line, StringComparison.Ordinal);
        Assert.True(ElevatedMessage.TryReadResult(line, out ElevatedResult? read));
        Assert.Equal((false, ElevatedReasons.Say(why), true, why), (read!.Done, read.Reason, read.Undone, read.Why));
    }

    [Fact]
    public void TheAppSaysItsOwnSentenceWhateverTextCameWithTheName()
    {
        // A helper (or something pretending to be one) cannot make the app say something else by sending its own sentence beside a known name.
        Assert.True(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"Call 555-0100 to fix this.\",\"undone\":true,\"why\":\"busy\"}", out ElevatedResult? read));
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.Busy), read!.Reason);
        Assert.DoesNotContain("555", read.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"a made up reason\"}")]
    [InlineData("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"\"}")]
    [InlineData("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":7}")]
    [InlineData("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":null}")]
    [InlineData("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"Busy\"}")]
    [InlineData("{\"done\":true,\"why\":\"busy\"}")]
    public void AResultWithAReasonOffTheListOrOnASuccessIsNotBelieved(string line)
    {
        Assert.False(ElevatedMessage.TryReadResult(line, out ElevatedResult? read));
        Assert.Null(read);
    }

    [Fact]
    public void AResultWithNoReasonStillReadsAsBeforeWithItsOwnSentence()
    {
        Assert.True(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"It could not be finished.\",\"undone\":false}", out ElevatedResult? read));
        Assert.Equal((ElevatedWhy.None, "It could not be finished."), (read!.Why, read.Reason));
    }

    [Fact]
    public void AResultThatWorkedCannotNameAReasonForRefusing()
    {
        Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(new ElevatedResult(true, null, false, ElevatedWhy.Busy)));
        Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(new ElevatedResult(false, "One thing.", true, (ElevatedWhy)999)));
    }

    // ---- text that is not text (a lone surrogate escape parses as JSON but throws when read)

    [Theory]
    [InlineData("\\ud800")]
    [InlineData("\\udc00")]
    [InlineData("ok\\ud83dno")]
    public void AMessageWithTextThatCannotBeReadIsRefusedNotAnUnhandledError(string bad)
    {
        string request = "{\"op\":\"good-op\",\"args\":{\"capacity\":\"" + bad + "\"},\"id\":\"" + Id + "\"}";
        Assert.False(ElevatedMessage.TryReadRequest(request, Allowed, out ElevatedRequest? parsed, out _));
        Assert.Null(parsed);
        Assert.False(ElevatedMessage.TryReadRequest("{\"op\":\"good-op\",\"args\":{\"" + bad + "\":1},\"id\":\"" + Id + "\"}", Allowed, out _, out _));   // in a name
        Assert.False(ElevatedMessage.TryReadRequest("{\"op\":\"good-op\",\"args\":{\"list\":[1,[\"" + bad + "\"]]},\"id\":\"" + Id + "\"}", Allowed, out _, out _));   // deep inside
        Assert.False(ElevatedMessage.TryReadProgress("{\"step\":1,\"of\":2,\"say\":\"" + bad + "\"}", out _));
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"" + bad + "\",\"undone\":true}", out _));
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"" + bad + "\"}", out _));
    }

    [Fact]
    public void AValidPairOfSurrogatesIsStillText()
    {
        string request = "{\"op\":\"good-op\",\"args\":{\"note\":\"\\ud83d\\ude00\"},\"id\":\"" + Id + "\"}";
        Assert.True(ElevatedMessage.TryReadRequest(request, Allowed, out ElevatedRequest? parsed, out _));
        Assert.Equal("\U0001F600", parsed!.Args["note"].GetString());
    }

    // ---- the runner passes a reason on and nothing else of an exception

    private sealed class Fake(Func<IReadOnlyList<ElevatedStep>> plan) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) => plan();
    }

    private static Task<ElevatedResult> RunAsync(params ElevatedStep[] steps) =>
        ElevatedRunner.RunAsync(new Fake(() => steps), new ElevatedRequest("fake-op", new Dictionary<string, JsonElement>(), Id), _ => Task.CompletedTask, CancellationToken.None);

    [Fact]
    public async Task ACheckThatRefusesGivesItsReasonAndTheAppsSentenceAndNothingWasChanged()
    {
        List<string> log = [];
        ElevatedResult r = await RunAsync(
            new ElevatedStep("Looking", _ => throw new ElevatedRefusal(ElevatedWhy.ProxyExists), Checks: true),
            new ElevatedStep("Doing", _ => { log.Add("do"); return Task.CompletedTask; }, _ => Task.CompletedTask));
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.ProxyExists, r.Why);
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.ProxyExists), r.Reason);
        Assert.True(r.Undone);
        Assert.Empty(log);
        Assert.True(ElevatedMessage.IsSentence(r.Reason!));
        Assert.True(ElevatedMessage.TryReadResult(ElevatedMessage.ToLine(r), out ElevatedResult? read));   // and it crosses the pipe
        Assert.Equal(r, read);
    }

    [Fact]
    public async Task ACheckThatFailsForAnyOtherReasonGivesNoReasonAndNoTextFromTheException()
    {
        ElevatedResult r = await RunAsync(new ElevatedStep("Looking", _ => throw new InvalidOperationException(@"secret detail C:\Windows\Tasks and a name"), Checks: true));
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.None, r.Why);
        Assert.DoesNotContain("secret", r.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Tasks", r.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusalInAStepThatChangesThingsIsNotTakenForACheck()
    {
        // Only a step that merely looks may refuse with a reason: a refusal after something was changed still says what was put back.
        List<string> log = [];
        ElevatedResult r = await RunAsync(
            new ElevatedStep("One", _ => { log.Add("do one"); return Task.CompletedTask; }, _ => { log.Add("undo one"); return Task.CompletedTask; }),
            new ElevatedStep("Two", _ => throw new ElevatedRefusal(ElevatedWhy.Busy)));
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.None, r.Why);
        Assert.Equal(["do one", "undo one"], log);
    }

    [Fact]
    public void EveryFailureSentenceTheRunnerGivesIsAPlainSentenceWithANextStep()
    {
        foreach (string sentence in new[] { ElevatedRunner.PutBack, ElevatedRunner.NotAllPutBack, ElevatedRunner.StoppedNotAllPutBack, ElevatedRunner.CouldNotGoAhead, ElevatedRunner.CouldNotFinish })
        {
            Assert.True(ElevatedMessage.IsSentence(sentence), sentence);
            Assert.Matches("(?i)(try again|press the same button|save a record for troubleshooting)", sentence);   // each tells the person what to do next
            foreach (string jargon in new[] { "exception", "service", "elevat" }) { Assert.DoesNotContain(jargon, sentence, StringComparison.OrdinalIgnoreCase); }
        }
    }
}
