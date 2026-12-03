// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>The sentence and bar of the progress window (issue #165).</summary>
public sealed class ElevatedProgressModelTests
{
    [Fact]
    public void ItStartsWaitingForApprovalWithAnEmptyBar()
    {
        ElevatedProgressModel m = new();
        Assert.Equal("Waiting for Windows' approval", m.Say);
        Assert.Equal(0, m.Fraction);
        Assert.False(m.Finished);
    }

    [Fact]
    public void AReasonOfElevenWordsOrFewerIsOnShowWholeAndALongerOneIsAShortLineWithTheWholeBehindIt()
    {
        ElevatedProgressModel shortOne = new();
        shortOne.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal((ElevatedRunner.PutBack, null), (shortOne.OnShow, shortOne.Detail));
        Assert.Equal(11, ElevatedProgressModel.Words(ElevatedRunner.PutBack));
        string twelve = "One two three four five six seven eight nine ten eleven twelve.";
        ElevatedProgressModel longOne = new();
        longOne.End(new ElevatedResult(false, twelve, true));
        Assert.Equal((ElevatedProgressModel.NothingChangedLine, twelve), (longOne.OnShow, longOne.Detail));
        Assert.Equal(twelve, longOne.Say);                      // the reason itself is still what the model says
        ElevatedProgressModel part = new();
        part.End(new ElevatedResult(false, twelve, false));      // not every step was put back: the short line never says nothing changed
        Assert.Equal(ElevatedProgressModel.PartDoneLine, part.OnShow);
    }

    [Fact]
    public void AStepIsOnShowAsItIsAndAnEndedRunIsNotAStep()
    {
        ElevatedProgressModel m = new();
        m.Step(new ElevatedProgress(1, 2, "Looking for the list of countries"));
        Assert.Equal(("Looking for the list of countries", null), (m.OnShow, m.Detail));
        m.End(new ElevatedResult(true, null, false));
        Assert.Equal((ElevatedProgressModel.DoneSentence, null), (m.OnShow, m.Detail));
    }

    [Fact]
    public void ALineSayingWhatIsHappeningHasNoFullStopAndAResultHasOne()
    {
        // one rule for this window (#181, item 27): what is happening now is a short line with no full stop; what the run came to is a sentence with one
        Assert.False(new ElevatedProgressModel().Say.EndsWith('.'));
        Assert.EndsWith(".", ElevatedProgressModel.DoneSentence, StringComparison.Ordinal);
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, null, false));
        Assert.EndsWith(".", m.Say, StringComparison.Ordinal);   // no reason given: the launcher's own sentence
    }

    [Fact]
    public void TheBarCountsFinishedStepsSoAnAnnouncedStepIsNotYetCounted()
    {
        ElevatedProgressModel m = new();
        m.Step(new ElevatedProgress(1, 4, "First"));
        Assert.Equal(("First", 0.0), (m.Say, m.Fraction));
        m.Step(new ElevatedProgress(3, 4, "Third"));
        Assert.Equal(("Third", 0.5), (m.Say, m.Fraction));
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

    [Fact]
    public void NothingChangesAfterTheEnd()
    {
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, ElevatedLauncher.NothingChanged, true));
        m.Step(new ElevatedProgress(1, 2, "Too late"));
        Assert.Equal(ElevatedLauncher.NothingChanged, m.Say);
    }
}