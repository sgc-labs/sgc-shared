// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>The sentence and bar of the progress window.</summary>
public sealed class ElevatedProgressModelTests
{
    [Fact]
    public void ItStartsWaitingForApprovalWithAnEmptyBar()
    {
        ElevatedProgressModel m = new();
        Assert.Equal("Waiting for Windows' approval…", m.Say);
        Assert.Equal(0, m.Fraction);
        Assert.False(m.Finished);
    }

    [Fact]
    public void TheHintShowsOnlyWhileWindowsQuestionIsUnansweredAndNothingBringsItBack()
    {
        ElevatedProgressModel waiting = new();
        Assert.Null(waiting.Hint);                                     // not at the start
        waiting.WaitedLong();
        Assert.Equal(ElevatedProgressModel.WaitingHint, waiting.Hint);
        Assert.Equal(ElevatedProgressModel.WaitingLine, waiting.OnShow);   // the line is unchanged: the hint is under it
        Assert.Equal(0, waiting.Fraction);

        foreach (Action<ElevatedProgressModel> answered in new Action<ElevatedProgressModel>[]
        {
            m => m.Approved(),
            m => m.Step(ElevatedProgress.Approved),                    // what the launcher reports, through the callback
            m => m.Step(new ElevatedProgress(1, 3, "Checking")),
            m => m.End(new ElevatedResult(true, null, false)),
            m => m.End(new ElevatedResult(false, ElevatedRunner.PutBack, true)),
        })
        {
            ElevatedProgressModel shown = new();
            shown.WaitedLong();
            answered(shown);
            Assert.Null(shown.Hint);                                   // each clears it
            shown.WaitedLong();
            Assert.Null(shown.Hint);                                   // and the wait running out after it brings nothing back
            Assert.False(shown.Waiting);
            ElevatedProgressModel early = new();
            answered(early);
            early.WaitedLong();
            Assert.Null(early.Hint);                                   // answered before the wait ran out: never shown
        }
    }

    [Fact]
    public void BeingApprovedIsNotAStepAndChangesNeitherTheLineNorTheBar()
    {
        ElevatedProgressModel m = new();
        m.Step(ElevatedProgress.Approved);
        Assert.Equal((ElevatedProgressModel.WaitingLine, ElevatedProgressModel.WaitingLine, 0d, false),
            (m.Say, m.OnShow, m.Fraction, m.Finished));
        m.Step(new ElevatedProgress(2, 3, "Setting the speed limit"));
        Assert.Equal(("Setting the speed limit…", 1 / 3d), (m.OnShow, m.Fraction));
    }

    [Fact]
    public void TheHintSaysWhatToDoInFewWords()
    {
        // ten words; eleven at most, so it stays one short line under "Waiting for Windows'
        // approval…" at every text size the window is drawn at
        Assert.True(ElevatedProgressModel.Words(ElevatedProgressModel.WaitingHint) <= 11);
        Assert.EndsWith(".", ElevatedProgressModel.WaitingHint, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromSeconds(8), ElevatedProgressModel.WaitingHintAfter);
    }

    [Fact]
    public void AReasonOfThirteenWordsOrFewerIsOnShowWholeAndALongerOneIsAShortLineWithTheWholeBehindIt()
    {
        ElevatedProgressModel shortOne = new();
        shortOne.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal((ElevatedRunner.PutBack, null), (shortOne.OnShow, shortOne.Detail));
        Assert.Equal(11, ElevatedProgressModel.Words(ElevatedRunner.PutBack));
        string fourteen = "One two three four five six seven eight nine ten eleven twelve thirteen fourteen.";
        ElevatedProgressModel longOne = new();
        longOne.End(new ElevatedResult(false, fourteen, true));
        // a reason it does not know: the consequence alone, true of every reason
        Assert.Equal((ElevatedProgressModel.NothingChangedLine, fourteen), (longOne.OnShow, longOne.Detail));
        Assert.Equal(fourteen, longOne.Say);                      // the reason itself is still what the model says
        ElevatedProgressModel part = new();
        part.End(new ElevatedResult(false, fourteen, false));      // not every step was put back: the short line never says nothing changed
        Assert.Equal(ElevatedProgressModel.PartDoneLine, part.OnShow);
    }

    /// <summary>Every long sentence the runner, the launcher and the refusals give,
    /// with whether it put everything back as the code that gives it says.</summary>
    public static TheoryData<string, bool, ElevatedWhy> LongReasons()
    {
        TheoryData<string, bool, ElevatedWhy> all = new()
        {
            { ElevatedRunner.NotAllPutBack, false, ElevatedWhy.None },
            { ElevatedRunner.StoppedNotAllPutBack, false, ElevatedWhy.None },
            { ElevatedRunner.CouldNotGoAhead, true, ElevatedWhy.None },
            { ElevatedLauncher.LostTouch, false, ElevatedWhy.None },
            { ElevatedLauncher.NeedsAdministrator, true, ElevatedWhy.None },
            { ElevatedLauncher.AdministratorProtection, true, ElevatedWhy.None },
            { ElevatedLauncher.NotProtected, true, ElevatedWhy.None },
            { ElevatedLauncher.NotProtectedButInstalled, true, ElevatedWhy.None },
            { ElevatedLauncher.UnsupportedAccount, true, ElevatedWhy.None },
            { ElevatedLauncher.RefusedAfterApproval, true, ElevatedWhy.None },
            { ElevatedLauncher.ApprovedByAnother, true, ElevatedWhy.None },
            { ElevatedLauncher.DidNotStart, true, ElevatedWhy.None },
            { ElevatedLauncher.CouldNotStart, true, ElevatedWhy.None },
            // ElevatedFlow.DidNotFinish (Sgc.Shell)
            { "It did not finish. Press the same button to try again; " + ElevatedRunner.TroubleshootingAdvice, false, ElevatedWhy.None },
        };
        // the line of a busy Tor is the whole of it, next step too, so nothing is behind Learn more
        foreach (ElevatedWhy why in ElevatedReasons.All.Where(w => w != ElevatedWhy.RelayNotAnswering
            && !NoNextStep.ContainsKey(w) && !ReasonOnShow.ContainsKey(w)))
        {
            all.Add(ElevatedReasons.Say(why), true, why);
        }
        return all;
    }

    /// <summary>The refusals a person can do nothing about, with the reason each keeps on show:
    /// with "Nothing was changed." alone they would be told nothing.</summary>
    public static readonly IReadOnlyDictionary<ElevatedWhy, string> NoNextStep = new Dictionary<ElevatedWhy, string>
    {
        [ElevatedWhy.ProxyExists] = "Sharing is already on this PC.",
        [ElevatedWhy.NoProxy] = "Sharing is not on this PC.",
        [ElevatedWhy.SpeedLimitInTheWay] = "A speed limit named SgcLabs-SampleProxy is in the way.",
        [ElevatedWhy.NotThisProxy] = "Sample App did not recognise the sharing on this PC.",
        [ElevatedWhy.TorBridgeFound] = "Tor is on this PC.",
        [ElevatedWhy.TorFoundNotChecked] = "Tor is on this PC.",
        [ElevatedWhy.RelayNotFound] = "No Tor relay was found on this PC.",
        [ElevatedWhy.RelayNeedsRestart] = "This change needs a restart of the relay.",
        [ElevatedWhy.RelaySettingsNotAccepted] = "Tor did not accept the new settings.",
        [ElevatedWhy.RelayPortTaken] = "That port cannot be used.",
        [ElevatedWhy.RelayFoldersNotProtected] = "The relay's folders could not be protected.",
        [ElevatedWhy.RelayOtherTor] = "Another Tor is already on this PC.",
        [ElevatedWhy.RelayBridgeAlready] = "This PC has a bridge already.",
    };

    /// <summary>The refusals whose reason is on show after "Nothing was changed.":
    /// they have only someone to ask, or to wait, which is behind Learn more.</summary>
    public static readonly IReadOnlyDictionary<ElevatedWhy, string> ReasonOnShow = new Dictionary<ElevatedWhy, string>
    {
        [ElevatedWhy.NameInUse] = "Something else uses the name Sample App needs.",
        [ElevatedWhy.OtherProxy] = "Another program is set up to share this way.",
        [ElevatedWhy.RelayNotRecognised] = "Sample App did not recognise the relay on this PC.",
        [ElevatedWhy.RelaySettingsNotRead] = "The relay's settings file could not be read.",
        [ElevatedWhy.RelayPaused] = "The relay is not taking connections now.",
        [ElevatedWhy.RelayFilesNotOpened] = "The relay's files may be in use.",
        [ElevatedWhy.RelayFirewallManaged] = "Your organisation controls Windows Firewall.",
        [ElevatedWhy.RelayFirewallBlocksAll] = "Windows Firewall blocks all incoming connections.",
        [ElevatedWhy.RelayFirewallRuleInTheWay] = "Another Windows Firewall rule is in the way.",
        [ElevatedWhy.RelayNoFiguresYet] = "The relay has no figures yet.",
        [ElevatedWhy.RelayDownloadNotTaken] = "The new Tor could not be checked.",
        [ElevatedWhy.RelayFolderTaken] = "Something else is in the bridge's folder.",
    };

    [Fact]
    public void ARefusalWithNothingToPressKeepsItsReasonOnShow()
    {
        foreach ((ElevatedWhy why, string reason) in ReasonOnShow)
        {
            ElevatedProgressModel m = new();
            m.End(new ElevatedResult(false, ElevatedReasons.Say(why), Undone: true, why));
            Assert.Equal("Nothing was changed. " + reason, m.OnShow);
            Assert.InRange(ElevatedProgressModel.Words(m.OnShow), 1, ElevatedProgressModel.MostWordsOnShow);
            Assert.Equal(ElevatedReasons.Say(why), m.Detail);
            Assert.True(SaysWhatToDo(ElevatedReasons.Say(why)), ElevatedReasons.Say(why));
            // a button to press belongs on show
            Assert.DoesNotContain("press ", ElevatedReasons.Say(why), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ARefusalWithNoNextStepKeepsItsReasonOnShowAndThatNothingWasChanged()
    {
        foreach ((ElevatedWhy why, string reason) in NoNextStep)
        {
            ElevatedProgressModel m = new();
            m.End(new ElevatedResult(false, ElevatedReasons.Say(why), Undone: true, why));
            Assert.Equal(reason + " Nothing was changed.", m.OnShow);
            Assert.InRange(ElevatedProgressModel.Words(m.OnShow), 1, ElevatedProgressModel.MostWordsOnShow);
            // one that gains a next step leaves this list, and its line gives that step
            Assert.False(SaysWhatToDo(ElevatedReasons.Say(why)), ElevatedReasons.Say(why));
            Assert.Equal(ElevatedReasons.SaysMoreThanItsLine(why) ? ElevatedReasons.Say(why) : null, m.Detail);
        }
    }

    [Fact]
    public void LearnMoreIsThereOnlyWhenTheWholeReasonSaysMoreThanTheLine()
    {
        // these eleven differ from their lines only in "so": Learn more would open on what was just read
        Assert.Equal([ElevatedWhy.ProxyExists, ElevatedWhy.SpeedLimitInTheWay, ElevatedWhy.NotThisProxy,
            ElevatedWhy.NoProxy, ElevatedWhy.RelayNotFound,
            ElevatedWhy.RelayNeedsRestart, ElevatedWhy.RelaySettingsNotAccepted, ElevatedWhy.RelayPortTaken,
            ElevatedWhy.RelayFoldersNotProtected,
            ElevatedWhy.RelayBridgeAlready, ElevatedWhy.RelayNotAnswering], ElevatedReasons.All.Where(w => !ElevatedReasons.SaysMoreThanItsLine(w)));
    }

    [Fact]
    public void AnAppsOwnSentenceInPlaceOfARefusalsIsShownAsAnyOtherReasonIs()
    {
        // an app that says it in its own words is not overruled by the library's line, as long as its words fit
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, "Press Update sharing first.", Undone: true, ElevatedWhy.Busy));
        Assert.Equal(("Press Update sharing first.", null), (m.OnShow, m.Detail));
    }

    /// <summary>The words that tell a person what to do.</summary>
    private static readonly string[] NextSteps = ["try again", "press ", "install", "open ", "ask ", "sign in", "stop sharing if", "check ",
        "wait", "look at", "restart the pc"];

    // "try again." keeps a no-break space (#202)
    private static bool SaysWhatToDo(string text) =>
        NextSteps.Any(s => text.Replace('\u00A0', ' ').Contains(s, StringComparison.OrdinalIgnoreCase));

    [Theory]
    [MemberData(nameof(LongReasons))]
    public void ALongReasonIsAShortLineThatSaysWhatHappenedToThePcAndWhatToDoNext(string reason, bool undone, ElevatedWhy why)
    {
        // What to do was only behind Learn more, and the line on show said only whether anything was changed
        // A refusal with a next step is here whatever its length:
        // a shorter reason must not lose the line that gives the step (sgc-labs/sgc-shared#239)
        if (why == ElevatedWhy.None) { Assert.True(ElevatedProgressModel.Words(reason) > ElevatedProgressModel.MostWordsOnShow, reason); }
        else { Assert.True(SaysWhatToDo(reason), reason); }
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, reason, undone, why));
        // the whole reason is behind Learn more
        Assert.Equal(reason, m.Detail);
        // the three lines that ask for the SGC Labs folder to be checked may use two more words
        // (ElevatedReasons.MostWordsAskingForTheFolder); every other keeps the budget
        int most = ElevatedReasons.AsksForTheFolder(why)
            ? ElevatedReasons.MostWordsAskingForTheFolder
            : ElevatedProgressModel.MostWordsOnShow;
        Assert.True(ElevatedProgressModel.Words(m.OnShow) <= most, m.OnShow);
        Assert.StartsWith(undone ? ElevatedProgressModel.NothingChangedLine : ElevatedProgressModel.PartDoneLine,
            m.OnShow, StringComparison.Ordinal);
        // never the consequence alone for a reason the app gives
        Assert.NotEqual(undone ? ElevatedProgressModel.NothingChangedLine : ElevatedProgressModel.PartDoneLine, m.OnShow);
        if (SaysWhatToDo(reason)) { Assert.True(SaysWhatToDo(m.OnShow), $"\"{m.OnShow}\" does not say what \"{reason}\" says to do"); }
        Assert.EndsWith(".", m.OnShow, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNextStepOnShowIsTheOneTheWholeReasonGives()
    {
        static string OnShow(string reason, bool undone, ElevatedWhy why = ElevatedWhy.None)
        {
            ElevatedProgressModel m = new();
            m.End(new ElevatedResult(false, reason, undone, why));
            return m.OnShow;
        }
        Assert.Equal("It may be only part done. Press the same button to try\u00A0again.", OnShow(ElevatedRunner.NotAllPutBack, false));
        Assert.Equal("Nothing was changed. Press the same button to try\u00A0again.", OnShow(ElevatedRunner.CouldNotGoAhead, true));
        Assert.Equal("Nothing was changed. Press the same button to try\u00A0again.", OnShow(ElevatedLauncher.CouldNotStart, true));
        Assert.Equal("It may be only part done. Check whether Sample App shows the change.", OnShow(ElevatedLauncher.LostTouch, false));
        Assert.Equal("Nothing was changed. Install Sample App again.",
            OnShow(ElevatedReasons.Say(ElevatedWhy.ProgramNotAsBuilt), true, ElevatedWhy.ProgramNotAsBuilt));
        Assert.Equal("Nothing was changed. Install Sample App again.",
            OnShow(ElevatedReasons.Say(ElevatedWhy.ListsMissing), true, ElevatedWhy.ListsMissing));
        Assert.Equal("Nothing was changed. This change cannot be made with Windows' Administrator protection on.",
            OnShow(ElevatedLauncher.AdministratorProtection, true));
        // a refusal whose undo did not all go back is not told "nothing was changed"
        Assert.Equal(ElevatedProgressModel.PartDoneLine,
            OnShow(ElevatedReasons.Say(ElevatedWhy.ProgramNotAsBuilt), false, ElevatedWhy.ProgramNotAsBuilt));
    }

    [Theory]
    [InlineData(ElevatedRunner.CouldNotFinish)]   // press the same button again
    [InlineData(ElevatedRunner.PutBack)]          // press the same button to try again
    [InlineData(ElevatedRunner.PutBackButRepairs)]
    public void TheReasonsWithinThirteenWordsAreOnShowWholeWithTheirNextStep(string reason)
    {
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, reason, reason == ElevatedRunner.PutBack));
        Assert.Equal((reason, null), (m.OnShow, m.Detail));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRestartThatIsNeededIsOnShowWhole(bool undone)
    {
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, ElevatedRunner.DidNotClose, undone));
        Assert.Equal((ElevatedRunner.DidNotClose, null), (m.OnShow, m.Detail));
        Assert.Equal(14, ElevatedProgressModel.Words(m.OnShow));
    }

    [Fact]
    public void AnotherProgramAnsweringThePermissionStepIsShownWholeNeverAsTheCalmLine()
    {
        // the line on show keeps the cause and the next step; the whole sentence, with "nothing was changed", is behind Learn more
        Assert.InRange(ElevatedProgressModel.Words(ElevatedProgressModel.NotTheHelperLine), 1, ElevatedProgressModel.MostWordsOnShow);
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, ElevatedLauncher.NotTheHelper, Undone: true));
        Assert.Equal((ElevatedProgressModel.NotTheHelperLine, ElevatedLauncher.NotTheHelper), (m.OnShow, m.Detail));
        Assert.NotEqual(ElevatedProgressModel.NothingChangedLine, m.OnShow);
        Assert.StartsWith("Windows' permission step went wrong.", m.OnShow, StringComparison.Ordinal);
    }

    [Fact]
    public void AStepIsOnShowAndAnEndedRunIsNotAStep()
    {
        ElevatedProgressModel m = new();
        m.Step(new ElevatedProgress(1, 2, "Looking for the list of countries"));
        Assert.Equal(("Looking for the list of countries…", null), (m.OnShow, m.Detail));
        m.End(new ElevatedResult(true, null, false));
        Assert.Equal((ElevatedProgressModel.DoneSentence, null), (m.OnShow, m.Detail));
    }

    [Fact]
    public void ALineSayingWhatIsHappeningHasNoFullStopAndAResultHasOne()
    {
        // one rule for this window (item 27): what is happening now is a short line ending in an ellipsis, not a full stop;
        // what the run came to is a sentence with one
        Assert.False(new ElevatedProgressModel().Say.EndsWith('.'));
        Assert.EndsWith(".", ElevatedProgressModel.DoneSentence, StringComparison.Ordinal);
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, null, false));
        Assert.Equal(ElevatedLauncher.LostTouch, m.Say);   // no reason given: how far it got is not known
        ElevatedProgressModel undone = new();
        undone.End(new ElevatedResult(false, null, true));
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, undone.Say);
    }

    [Fact]
    public void TheBarCountsFinishedStepsSoAnAnnouncedStepIsNotYetCounted()
    {
        ElevatedProgressModel m = new();
        m.Step(new ElevatedProgress(1, 4, "First"));
        Assert.Equal(("First…", 0.0), (m.Say, m.Fraction));
        m.Step(new ElevatedProgress(3, 4, "Third"));
        Assert.Equal(("Third…", 0.5), (m.Say, m.Fraction));
        m.Step(new ElevatedProgress(4, 4, "Fourth"));
        Assert.Equal(0.75, m.Fraction);   // never full until the helper says done
    }

    [Fact]
    public void TheBarNeverGoesBackwards()
    {
        ElevatedProgressModel m = new();
        m.Step(new ElevatedProgress(3, 4, "Third"));
        m.Step(new ElevatedProgress(2, 4, "Late second"));
        Assert.Equal(0.5, m.Fraction);
    }

    [Fact]
    public void DoneFillsTheBarAndFailureLeavesItWhereItStoppedWithTheReason()
    {
        ElevatedProgressModel ok = new();
        ok.Step(new ElevatedProgress(1, 2, "First"));
        ok.End(new ElevatedResult(true, null, false));
        Assert.Equal(("Done.", 1.0, true), (ok.Say, ok.Fraction, ok.Finished));   // a result is a sentence: it ends with a full stop

        ElevatedProgressModel bad = new();
        bad.Step(new ElevatedProgress(2, 4, "Second"));
        bad.End(new ElevatedResult(false, "Something went wrong, so the changes were put back.", true));
        Assert.Equal(("Something went wrong, so the changes were put back.", 0.25, true), (bad.Say, bad.Fraction, bad.Finished));
    }

    [Theory]
    // a long reason: the progress window's short line
    [InlineData(ElevatedRunner.NotAllPutBack, false, 13, "It may be only part done. Press the same button to try\u00A0again.")]
    [InlineData(ElevatedRunner.CouldNotGoAhead, true, 13, "Nothing was changed. Press the same button to try\u00A0again.")]
    [InlineData(ElevatedLauncher.LostTouch, false, 13, "It may be only part done. Check whether Sample App shows the change.")]
    // a place with less room: what is true of the PC alone
    [InlineData(ElevatedLauncher.LostTouch, false, 8, ElevatedProgressModel.PartDoneLine)]
    // thirteen words or fewer: the reason itself
    [InlineData(ElevatedRunner.PutBack, true, 13, ElevatedRunner.PutBack)]
    // eleven words: a place with less room shows what is true of the PC
    [InlineData(ElevatedRunner.PutBack, true, 8, ElevatedProgressModel.NothingChangedLine)]
    [InlineData(ElevatedRunner.PutBackButRepairs, false, 13, ElevatedRunner.PutBackButRepairs)]
    // never "Nothing was changed.": the repairs were
    [InlineData(ElevatedRunner.PutBackButRepairs, false, 8, ElevatedProgressModel.PartDoneLine)]
    [InlineData("It did not work.", false, 8, "It did not work.")]
    [InlineData("   ", true, 13, ElevatedProgressModel.NothingChangedLine)]                                  // spaces are no reason
    [InlineData("   ", false, 8, ElevatedProgressModel.PartDoneLine)]
    [InlineData(null, false, 13, ElevatedProgressModel.PartDoneLine)]
    // the cause and the next step in the progress window's own room
    [InlineData(ElevatedLauncher.NotTheHelper, true, 13, ElevatedProgressModel.NotTheHelperLine)]
    [InlineData(ElevatedLauncher.NotTheHelper, true, 8, ElevatedProgressModel.NothingChangedLine)]
    public void TheFailureLineIsTheOneTheProgressWindowShowsOrWhatIsTrueOfThePcWhenThePlaceHasLessRoom(string? reason,
        bool undone, int mostWords, string line)
    {
        ElevatedResult result = new(false, reason, undone);
        Assert.Equal(line, ElevatedProgressModel.FailureLine(result, mostWords));
        if (mostWords == ElevatedProgressModel.MostWordsOnShow && !string.IsNullOrWhiteSpace(reason))
        {
            ElevatedProgressModel window = new();
            window.End(result);
            Assert.Equal(window.OnShow, ElevatedProgressModel.FailureLine(result));   // the same words, wherever they are said
        }
    }

    [Fact]
    public void TheFailureLineOfARefusalIsItsOwnShortLineOnlyWhenNothingWasChanged()
    {
        ElevatedResult refused = new(false, ElevatedReasons.Say(ElevatedWhy.Busy), true, ElevatedWhy.Busy);
        Assert.Equal(ElevatedReasons.OnShow(ElevatedWhy.Busy), ElevatedProgressModel.FailureLine(refused));
        // 11 words: more than a place of eight holds
        Assert.Equal(ElevatedProgressModel.NothingChangedLine, ElevatedProgressModel.FailureLine(refused, 8));
        // a refusal's line says nothing was changed: only when that is so
        Assert.Equal(ElevatedProgressModel.PartDoneLine, ElevatedProgressModel.FailureLine(refused with { Undone = false }));
        Assert.Equal(ElevatedProgressModel.DoneSentence, ElevatedProgressModel.FailureLine(new ElevatedResult(true, null, false)));
        Assert.Throws<ArgumentNullException>(() => ElevatedProgressModel.FailureLine(null!));
    }

    [Fact]
    public void NothingChangesAfterTheEnd()
    {
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, ElevatedLauncher.NothingChanged, true));
        m.Step(new ElevatedProgress(1, 2, "Too late"));
        Assert.Equal(ElevatedLauncher.NothingChanged, m.Say);
    }
}