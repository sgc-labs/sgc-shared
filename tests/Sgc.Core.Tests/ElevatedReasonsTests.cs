// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>
/// The closed list of reasons a check refuses (docs/elevated-helper.md, "Reasons"): the helper sends one name from the list and the app
/// says its own sentence, so nothing the helper (or an exception, a path or a name) puts in a message can reach the person.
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
        foreach (string sentence in ElevatedReasons.All.Select(ElevatedReasons.Say))
        {
            Assert.Contains("nothing was changed", sentence, StringComparison.OrdinalIgnoreCase);
            foreach (string jargon in new[] { "service", "exception", "SID", "ACL", "registry", "sc.exe", "pipe", "elevat" })
            {
                Assert.DoesNotContain(jargon, sentence, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private static readonly ElevatedWhy[] ForARelay =
    [
        ElevatedWhy.RelayNotFound, ElevatedWhy.RelayNotRecognised, ElevatedWhy.RelayNotProtected, ElevatedWhy.RelaySettingsNotRead,
        ElevatedWhy.RelayBusy, ElevatedWhy.RelayNotRunning,
        ElevatedWhy.RelaySwitchedOff, ElevatedWhy.RelayPaused, ElevatedWhy.RelayNeedsRestart,
        ElevatedWhy.RelaySettingsNotAccepted, ElevatedWhy.RelayPortTaken,
        ElevatedWhy.RelayFoldersNotProtected, ElevatedWhy.RelayFilesNotOpened, ElevatedWhy.RelayNeedsWindowsRestart,
        ElevatedWhy.RelayFirewallManaged, ElevatedWhy.RelayFirewallBlocksAll,
        ElevatedWhy.RelayFirewallRuleInTheWay, ElevatedWhy.RelayNoFiguresYet, ElevatedWhy.RelayNoBridgeLineYet,
        ElevatedWhy.RelayDownloadNotTaken,
    ];

    /// <summary>The six of them that say what was refused without the word:
    /// Tor's own answer, a port, a restart of Windows, two of the firewall's, and a download.</summary>
    private static readonly ElevatedWhy[] ForARelayWithoutTheWord =
        [ElevatedWhy.RelaySettingsNotAccepted, ElevatedWhy.RelayPortTaken, ElevatedWhy.RelayNeedsWindowsRestart,
            ElevatedWhy.RelayFirewallBlocksAll, ElevatedWhy.RelayFirewallRuleInTheWay, ElevatedWhy.RelayDownloadNotTaken];

    [Fact]
    public void NoSentenceUsesWordsABeginnerWouldNotKnowAndOnlyTheInstallAgainOnesSendThePersonToTheDownloadPage()
    {
        // The person sees one thing, Sample App; "Tor bridge", "relay" and "the sharing program" are not words they know,
        // and "Reinstall the app" had no button
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            string sentence = ElevatedReasons.Say(why);
            foreach (string word in new[] { "sharing program", "reinstall", "the app " })
            {
                Assert.DoesNotContain(word, sentence, StringComparison.OrdinalIgnoreCase);
            }
            // four refusals are about a bridge and nothing else: the person asked for one, by the button's own words
            Assert.Equal(why is ElevatedWhy.RelayNoBridgeLineYet or ElevatedWhy.RelayBridgeAlready or ElevatedWhy.RelayOldBridgeLeft
                or ElevatedWhy.RelayFolderTaken, sentence.Contains("bridge", StringComparison.OrdinalIgnoreCase));
            // "relay" is only for the refusals of an app that looks after one, where it is the word its own window uses
            Assert.Equal(ForARelay.Except(ForARelayWithoutTheWord).Contains(why),
                sentence.Contains("relay", StringComparison.OrdinalIgnoreCase));
            // a sentence that sends the person to the download page is one the launcher gives that button with, and only those
            Assert.Equal(ElevatedReasons.FixedByInstallingAgain(why),
                sentence.Contains("Open the download page", StringComparison.Ordinal));
        }
        Assert.Equal([ElevatedWhy.ProgramNotAsBuilt, ElevatedWhy.ListsMissing],
            ElevatedReasons.All.Where(ElevatedReasons.FixedByInstallingAgain));
    }

    [Fact]
    public void AShortLineAndTheTorSentenceClaimNoMoreThanIsKnown()
    {
        // The helper only knows the proxy there was not recognised as this app's, not who set it up.
        Assert.Contains("did not recognise", ElevatedReasons.Say(ElevatedWhy.NotThisProxy), StringComparison.Ordinal);
        Assert.Contains("did not recognise", ElevatedReasons.OnShow(ElevatedWhy.NotThisProxy), StringComparison.Ordinal);
        Assert.DoesNotContain("did not set up", ElevatedReasons.OnShow(ElevatedWhy.NotThisProxy), StringComparison.Ordinal);
        // "Ask ... to check" alone did not say what to check, and "the folder" alone did not say which: the SGC Labs folder
        Assert.Contains("check the SGC Labs folder", ElevatedReasons.OnShow(ElevatedWhy.FolderNotSafe), StringComparison.Ordinal);
        // the warning that was not shown is Sample App's, not Tor's own
        Assert.Contains("Sample App's warning about Tor on this PC was not shown",
            ElevatedReasons.Say(ElevatedWhy.TorBridgeNotConfirmed), StringComparison.Ordinal);
    }

    /// <summary>The words that say more than the check behind them knows, or name a step that is not there when the sentence is.</summary>
    [Fact]
    public void ARefusalForSharingSaysOnlyWhatItsCheckKnowsAndAStepThatIsThere()
    {
        // a wrong owner, a link and permissions Windows would not show give the same refusal as a folder others can change
        foreach (ElevatedWhy why in new[] { ElevatedWhy.FolderNotSafe, ElevatedWhy.SharedFolderBlocks })
        {
            Assert.Contains("could not make sure", ElevatedReasons.Say(why), StringComparison.Ordinal);
            Assert.Contains("was not safe, or could not be checked", SupportReport.Say(why), StringComparison.Ordinal);
            foreach (string text in new[] { ElevatedReasons.Say(why), SupportReport.Say(why) })
            {
                Assert.DoesNotContain("other people", text, StringComparison.OrdinalIgnoreCase);
            }
        }
        // the app is open in front of the person: it is sharing that starts or stops, and a held file is neither
        Assert.Equal("Sharing is starting or stopping, so nothing was changed. Wait a minute, then try\u00A0again.",
            ElevatedReasons.Say(ElevatedWhy.ProxyBusy));
        Assert.Equal("sharing was starting or stopping (proxy-busy).", SupportReport.Say(ElevatedWhy.ProxyBusy));
        Assert.Equal("Another program may be using a file Sample App needs, so nothing was changed. Wait a minute, then try\u00A0again.",
            ElevatedReasons.Say(ElevatedWhy.FileInUse));
        Assert.Equal("Nothing was changed. Wait a minute, then try\u00A0again.", ElevatedReasons.OnShow(ElevatedWhy.FileInUse));
        Assert.Equal("a file Sample App needs was in use (file-in-use).", SupportReport.Say(ElevatedWhy.FileInUse));
        // met by a press of Start sharing, with sharing off and no Stop sharing to press, and by a press of Settings, with sharing on
        Assert.Equal("Sample App's saved settings could not be read, so nothing was changed. Stop sharing if it is "
            + "on, then press Start sharing.", ElevatedReasons.Say(ElevatedWhy.SettingsNotUsable));
        Assert.Equal("Nothing was changed. Stop sharing if it is on, then start it.",
            ElevatedReasons.OnShow(ElevatedWhy.SettingsNotUsable));
        foreach (string text in ElevatedReasons.All.SelectMany(w => new[] { ElevatedReasons.Say(w), ElevatedReasons.OnShow(w) }))
        {
            Assert.DoesNotContain("Stop sharing", text.Replace("Stop sharing if it is on", string.Empty, StringComparison.Ordinal),
                StringComparison.OrdinalIgnoreCase);
        }
        // the other program's sharing may be stopped or switched off: what is seen is that it is set up
        Assert.Equal("Another program on this PC is set up to share its internet connection this way, so nothing was changed. Ask whoever "
            + "looks after this PC to check\u00A0it.", ElevatedReasons.Say(ElevatedWhy.OtherProxy));
        Assert.Equal("another program on this PC was set up to share in the same way (other-proxy).",
            SupportReport.Say(ElevatedWhy.OtherProxy));
        // pressing the same button again cannot work on this account
        Assert.Equal("Another Windows account has Sample App's settings, so nothing was changed. Sign in to that account to open them.",
            ElevatedReasons.Say(ElevatedWhy.AnotherAccountHasSettings));
        Assert.Equal("Nothing was changed. Sign in to the account that has the settings.",
            ElevatedReasons.OnShow(ElevatedWhy.AnotherAccountHasSettings));
        Assert.Equal("another account on this PC had Sample App's settings (another-account-has-settings).",
            SupportReport.Say(ElevatedWhy.AnotherAccountHasSettings));
    }

    [Fact]
    public void ThePcThatCouldNotBeCheckedHasAReasonOfItsOwnThatClaimsNothingItDoesNotKnow()
    {
        // It must not say Tor or another program IS there (it could not see), and it says what to try
        const string sentence =
            "Some programs could not be checked for Tor or other sharing, so nothing was changed. Restart the PC; if it happens "
            + "again, save a log file from About.";
        Assert.Equal("could-not-check-pc", ElevatedReasons.NameOf(ElevatedWhy.CouldNotCheckPc));
        Assert.Equal(sentence, ElevatedReasons.Say(ElevatedWhy.CouldNotCheckPc));
        Assert.Equal("Nothing was changed. Restart the PC, then try\u00A0again.", ElevatedReasons.OnShow(ElevatedWhy.CouldNotCheckPc));
        Assert.False(ElevatedReasons.FixedByInstallingAgain(ElevatedWhy.CouldNotCheckPc));
        Assert.DoesNotContain("is set up", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("already", sentence, StringComparison.Ordinal);
        // added at the end: the numbers of the others never change
        Assert.Equal(ElevatedWhy.SettingsNotUsable + 1, ElevatedWhy.CouldNotCheckPc);
        Assert.Equal(14, (int)ElevatedWhy.SettingsNotUsable);
    }

    [Theory]
    [InlineData(ElevatedWhy.TorBridgeFound, "tor-bridge-found",
        "Tor was found on this PC, set up to give people whose internet is censored a private way into Tor, so nothing was changed.")]
    [InlineData(ElevatedWhy.TorFoundNotChecked, "tor-found-not-checked",
        "Tor is on this PC and could not be fully checked, so nothing was changed.")]
    public void EachKindOfTorFoundSaysWhatHappenedAndDoesNotSendThePersonBackToTheButton(ElevatedWhy why, string name, string sentence)
    {
        // The app asks again by itself, and the first warning shown is often "could not look at this PC",
        // so each kind only says what was found and that nothing was changed.
        Assert.Equal(name, ElevatedReasons.NameOf(why));
        Assert.True(ElevatedReasons.TryParse(name, out ElevatedWhy back));
        Assert.Equal(why, back);
        Assert.Equal(sentence, ElevatedReasons.Say(why));
        Assert.Equal("Tor is on this PC. Nothing was changed.", ElevatedReasons.OnShow(why));
        Assert.True(ElevatedProgressModel.Words(ElevatedReasons.OnShow(why)) <= ElevatedProgressModel.MostWordsOnShow);
        Assert.True(ElevatedReasons.FoundTor(why));
        Assert.False(ElevatedReasons.FixedByInstallingAgain(why));
        foreach (string text in new[] { ElevatedReasons.Say(why), ElevatedReasons.OnShow(why) })
        {
            foreach (string untrue in new[] { "Press", "Start sharing again", "Set up again", "after all", "was not shown",
                "not confirmed", "gate", "bridge" })
            {
                Assert.DoesNotContain(untrue, text, StringComparison.OrdinalIgnoreCase);
            }
        }

        // the progress window shows the short line, with the whole sentence behind Learn more, and only when nothing was changed
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, ElevatedReasons.Say(why), Undone: true, why));
        Assert.Equal((ElevatedReasons.OnShow(why), sentence), (m.OnShow, m.Detail));
        Assert.Equal(ElevatedReasons.OnShow(why),
            ElevatedProgressModel.FailureLine(new ElevatedResult(false, ElevatedReasons.Say(why), true, why)));
    }

    [Fact]
    public void TheTorKindsAreNewAtTheEndAndTheOldReasonStaysAsItWasForOlderHelpers()
    {
        Assert.Equal(ElevatedWhy.CouldNotCheckPc + 1, ElevatedWhy.TorBridgeFound);
        Assert.Equal(ElevatedWhy.CouldNotCheckPc + 2, ElevatedWhy.TorFoundNotChecked);
        Assert.Equal(15, (int)ElevatedWhy.CouldNotCheckPc);
        Assert.Equal(6, (int)ElevatedWhy.TorBridgeNotConfirmed);
        Assert.Equal("tor-bridge-not-confirmed", ElevatedReasons.NameOf(ElevatedWhy.TorBridgeNotConfirmed));
        Assert.Equal("Sample App's warning about Tor on this PC was not shown, so nothing was changed. Press "
            + "Start sharing again to see it.", ElevatedReasons.Say(ElevatedWhy.TorBridgeNotConfirmed));
        Assert.Equal("Nothing was changed. Press Start sharing again to see the warning.",
            ElevatedReasons.OnShow(ElevatedWhy.TorBridgeNotConfirmed));
        Assert.Equal([ElevatedWhy.TorBridgeNotConfirmed, ElevatedWhy.TorBridgeFound, ElevatedWhy.TorFoundNotChecked],
            ElevatedReasons.All.Where(ElevatedReasons.FoundTor));
        Assert.False(ElevatedReasons.FoundTor(ElevatedWhy.None));
        Assert.False(ElevatedReasons.FoundTor(ElevatedWhy.CouldNotCheckPc));   // could not look is not found
        Assert.False(ElevatedReasons.FoundTor((ElevatedWhy)999));
    }

    [Fact]
    public void EachKindOfTorFoundHasItsOwnLineInTheRecordForTroubleshooting()
    {
        Assert.Equal("Tor was found on this PC, set up to give people whose internet is censored a private "
            + "way into Tor (tor-bridge-found).", SupportReport.Say(ElevatedWhy.TorBridgeFound));
        Assert.Equal("Tor was found on this PC, and its settings could not be read or fully checked (tor-found-not-checked).",
            SupportReport.Say(ElevatedWhy.TorFoundNotChecked));
        Assert.Equal("Tor was set up on this PC and the warning about it was not confirmed (tor-bridge-not-confirmed).",
            SupportReport.Say(ElevatedWhy.TorBridgeNotConfirmed));
    }

    [Theory]
    [InlineData("tor-found")]
    [InlineData("tor-relay-found")]
    [InlineData("tor-bridge-found ")]
    [InlineData("Tor-Bridge-Found")]
    public void AKindOfTorFoundThisVersionDoesNotKnowIsNotBelievedAsAnyNameOffTheListIsNot(string name)
    {
        // a newer helper's kind reads here as it does today for any name off the list: no reason, and the result is not believed
        Assert.False(ElevatedReasons.TryParse(name, out ElevatedWhy why));
        Assert.Equal(ElevatedWhy.None, why);
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"" + name + "\"}",
            out ElevatedResult? read));
        Assert.Null(read);
    }

    [Fact]
    public void NoneAndAValueOffTheListHaveNoSentenceAndNoName()
    {
        Assert.Equal(string.Empty, ElevatedReasons.Say(ElevatedWhy.None));
        Assert.Equal(string.Empty, ElevatedReasons.Say((ElevatedWhy)999));
        Assert.Equal(string.Empty, ElevatedReasons.NameOf(ElevatedWhy.None));
        Assert.Equal(string.Empty, ElevatedReasons.NameOf((ElevatedWhy)999));
    }

    [Fact]
    public void AFolderInTheWayIsNotSentToUninstallWhichLeavesFilesItDoesNotRecogniseAndAsksForHelp()
    {
        // An app clears its own leftovers itself, so this reason is left for files it cannot show are its own;
        // uninstalling leaves those as they are
        Assert.Equal("Sample App's folder holds files it did not recognise, so nothing was changed. Ask whoever looks "
            + "after this PC to check\u00A0it.",
            ElevatedReasons.Say(ElevatedWhy.FolderInTheWay));
        Assert.Equal("Nothing was changed. Ask whoever looks after this PC to check the SGC Labs folder.",
            ElevatedReasons.OnShow(ElevatedWhy.FolderInTheWay));
        // two past the window's budget, for the folder lines only
        Assert.Equal(ElevatedReasons.MostWordsAskingForTheFolder,
            ElevatedProgressModel.Words(ElevatedReasons.OnShow(ElevatedWhy.FolderInTheWay)));
        Assert.Equal("folder-in-the-way", ElevatedReasons.NameOf(ElevatedWhy.FolderInTheWay));
        Assert.False(ElevatedReasons.FixedByInstallingAgain(ElevatedWhy.FolderInTheWay));
        Assert.Equal("the folder for Sample App's files held files it did not recognise (folder-in-the-way).",
            SupportReport.Say(ElevatedWhy.FolderInTheWay));
        foreach (string text in new[] { ElevatedReasons.Say(ElevatedWhy.FolderInTheWay), ElevatedReasons.OnShow(ElevatedWhy.FolderInTheWay),
            SupportReport.Say(ElevatedWhy.FolderInTheWay) })
        {
            Assert.DoesNotContain("install", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("delete", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ProgramData", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheSharedFolderSentenceAsksForHelpAndDeletesNothing()
    {
        Assert.Equal("Sample App could not make sure the SGC Labs folder is safe, so nothing was changed. Ask whoever looks after this PC "
            + "to check it. Once they have renamed it, in ProgramData, try\u00A0again.",
            ElevatedReasons.Say(ElevatedWhy.SharedFolderBlocks));
        // the same person as the full sentence
        Assert.Equal("Nothing was changed. Ask whoever looks after this PC to check the SGC Labs folder.",
            ElevatedReasons.OnShow(ElevatedWhy.SharedFolderBlocks));
        // two past the window's budget, for the folder lines only
        Assert.Equal(ElevatedReasons.MostWordsAskingForTheFolder,
            ElevatedProgressModel.Words(ElevatedReasons.OnShow(ElevatedWhy.SharedFolderBlocks)));
        foreach (string text in new[] { ElevatedReasons.Say(ElevatedWhy.SharedFolderBlocks),
            ElevatedReasons.OnShow(ElevatedWhy.SharedFolderBlocks) })
        {
            Assert.DoesNotContain("delete", text, StringComparison.OrdinalIgnoreCase);
        }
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
    [InlineData(ElevatedWhy.TorBridgeFound)]
    [InlineData(ElevatedWhy.TorFoundNotChecked)]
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
        // A helper (or something pretending to be one) cannot make the app say something
        // else by sending its own sentence beside a known name.
        Assert.True(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"Call 555-0100 to fix "
            + "this.\",\"undone\":true,\"why\":\"busy\"}", out ElevatedResult? read));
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
        Assert.True(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"It could not be finished.\",\"undone\":false}",
            out ElevatedResult? read));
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
        // in a name
        Assert.False(ElevatedMessage.TryReadRequest("{\"op\":\"good-op\",\"args\":{\"" + bad + "\":1},\"id\":\"" + Id + "\"}",
            Allowed, out _, out _));
        // deep inside
        Assert.False(ElevatedMessage.TryReadRequest("{\"op\":\"good-op\",\"args\":{\"list\":[1,[\"" + bad + "\"]]},\"id\":\"" + Id + "\"}",
            Allowed, out _, out _));
        Assert.False(ElevatedMessage.TryReadProgress("{\"step\":1,\"of\":2,\"say\":\"" + bad + "\"}", out _));
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"" + bad + "\",\"undone\":true}", out _));
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"" + bad + "\"}",
            out _));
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
        ElevatedRunner.RunAsync(new Fake(() => steps), new ElevatedRequest("fake-op", new Dictionary<string, JsonElement>(), Id),
            _ => Task.CompletedTask, CancellationToken.None);

    [Fact]
    public async Task ACheckThatRefusesGivesItsReasonAndTheAppsSentenceAndNothingWasChanged()
    {
        List<string> log = [];
        ElevatedResult r = await RunAsync(
            new ElevatedStep("Looking", _ => throw new ElevatedRefusal(ElevatedWhy.ProxyExists), Checks: true),
            new ElevatedStep("Doing", _ =>
            {
                log.Add("do");
                return Task.CompletedTask;
            }, _ => Task.CompletedTask));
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
        ElevatedResult r = await RunAsync(new ElevatedStep("Looking",
            _ => throw new InvalidOperationException(@"secret detail C:\Windows\Tasks and a name"), Checks: true));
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
            new ElevatedStep("One", _ =>
            {
                log.Add("do one");
                return Task.CompletedTask;
            }, _ =>
            {
                log.Add("undo one");
                return Task.CompletedTask;
            }),
            new ElevatedStep("Two", _ => throw new ElevatedRefusal(ElevatedWhy.Busy)));
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.None, r.Why);
        Assert.Equal(["do one", "undo one"], log);
    }

    [Fact]
    public void EveryFailureSentenceTheRunnerGivesIsAPlainSentenceWithANextStep()
    {
        foreach (string sentence in new[] { ElevatedRunner.PutBack, ElevatedRunner.PutBackButRepairs, ElevatedRunner.NotAllPutBack,
            ElevatedRunner.StoppedNotAllPutBack, ElevatedRunner.CouldNotGoAhead, ElevatedRunner.CouldNotFinish,
            ElevatedRunner.DidNotClose })
        {
            Assert.True(ElevatedMessage.IsSentence(sentence), sentence);
            Assert.Matches("(?i)(try[ \u00A0]again|press the same button|save a log file)", sentence);   // each tells the person what to do next
            foreach (string jargon in new[] { "exception", "service", "elevat" })
            {
                Assert.DoesNotContain(jargon, sentence, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void TheSpeedLimitIsNamedByTheAppAndTheLibraryNamesNone()
    {
        // The app gives the name of its speed limit as it gives its own name; the sentences read as they did with it
        Assert.Equal("SgcLabs-SampleProxy", AppIdentity.SpeedLimitName);   // as TestInit sets it
        Assert.Equal("A speed limit named SgcLabs-SampleProxy is in the way, so nothing was changed.",
            ElevatedReasons.Say(ElevatedWhy.SpeedLimitInTheWay));
        Assert.Equal("A speed limit named SgcLabs-SampleProxy is in the way. Nothing was changed.",
            ElevatedReasons.OnShow(ElevatedWhy.SpeedLimitInTheWay));
        Assert.Equal("a Windows speed limit named SgcLabs-SampleProxy was already there (speed-limit-in-the-way).",
            SupportReport.Say(ElevatedWhy.SpeedLimitInTheWay));
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            foreach (string text in new[] { ElevatedReasons.Say(why), ElevatedReasons.OnShow(why), SupportReport.Say(why) })
            {
                Assert.DoesNotContain("{", text, StringComparison.Ordinal);   // every slot filled
                Assert.DoesNotContain("Snowflake", text, StringComparison.Ordinal);   // no app's own name for a part of it
            }
        }
    }

    [Fact]
    public void UntilTheAppNamesItsSpeedLimitTheSentenceSaysItIsTheNameTheAppUses()
    {
        Assert.Equal("A speed limit with the name Sample App uses is in the way, so nothing was changed.",
            AppIdentity.Fill("A speed limit named {limit} is in the way, so nothing was changed.", "Sample App", string.Empty));
        Assert.Equal("A speed limit with the name Sample App uses is in the way. Nothing was changed.",
            AppIdentity.Fill("A speed limit named {limit} is in the way. Nothing was changed.", "Sample App", string.Empty));
        Assert.Equal("A speed limit named Limit-1 for Sample App.",
            AppIdentity.Fill("A speed limit named {limit} for {app}.", "Sample App", "Limit-1"));
        Assert.Throws<ArgumentException>(() => AppIdentity.SpeedLimitName = " ");
        Assert.Throws<ArgumentNullException>(() => AppIdentity.SpeedLimitName = null!);
        Assert.Equal("SgcLabs-SampleProxy", AppIdentity.SpeedLimitName);   // a refused name changes nothing
    }
}
