// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;
using Sgc.Setup;

namespace Sgc.Setup.Tests;

/// <summary>Which page, state and buttons each step of each job shows (DESIGN_SYSTEM.md sections 5, 10 and 12).</summary>
public sealed class SetupScreensTests
{
    internal static SetupPage Page(string name) => new(name, name + " line", [name + " fact"], [name + " more, code {code}"], name + " go");

    internal static readonly SetupWords Words = new()
    {
        Checking = Page("checking"),
        Install = Page("install"),
        Update = Page("update"),
        Repair = Page("repair"),
        Remove = Page("remove"),
        Working = Jobs("working"),
        Done = Jobs("done"),
        RestartNeeded = Jobs("restart"),
        Failed = Jobs("failed"),
        Cancelled = Page("cancelled"),
        CancelledMidJob = Jobs("cancelled mid"),
        FailedMidJob = Jobs("failed mid"),
        RemoveCancelled = Page("remove cancelled"),
        RemoveStoppedWithoutApp = "stopped without the app",
        Blocked = Jobs("blocked"),
        Busy = Jobs("busy"),
        WindowFailed = Page("no window"),
        FrameworkNeeded = Page("no framework"),
        NewerInstalled = Page("newer"),
        WindowsUpdates = Page("updates"),
        WindowsTooOld = Page("too old"),
        RestartFirst = Page("restart first"),
        FilesLost = Jobs("files lost"),
        RemoveEarlier = Page("earlier") with { Primary = "open apps" },
        Preparing = "preparing",
        CancelButton = "cancel",
        CloseButton = "close",
        RemoveButton = "remove…",
        RemoveButtonSpoken = "remove sample…",
        LearnMoreButton = "learn more",
        CheckingStatus = "checking status",
        NotOpened = "{name} not opened",
        NotOpenedYet = "{name} not opened yet",
        SettingsName = "settings",
    };

    private static Dictionary<SetupJob, SetupPage> Jobs(string name) =>
        Enum.GetValues<SetupJob>().ToDictionary(j => j, j => Page($"{name} {j}"));

    private static readonly SetupJob[] AllJobs = Enum.GetValues<SetupJob>();

    /// <summary>
    /// What <c>/?</c> shows is the family's own list unless an app gives its own, and it names only switches Burn 7.0.1 itself acts on
    /// (src/burn/engine/core.cpp, ParseCommandLine): a switch Burn hands on unread, such as <c>/norestart</c>, is never offered.
    /// </summary>
    [Fact]
    public void HelpListsOnlyTheSwitchesBurnActsOn()
    {
        Assert.Equal(SetupWords.SharedSwitches, Words.Switches);
        string[] offered = [.. SetupWords.SharedSwitches.Split('\n').Where(l => l.StartsWith('/')).Select(l => l.Split(' ', ':')[0])];
        Assert.Equal(["/repair", "/uninstall", "/passive", "/quiet", "/log", "/layout"], offered);
        Assert.DoesNotContain("restart", SetupWords.SharedSwitches, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CheckingShowsNoShapeItsStatusAndOnlyCancel()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Checking, SetupJob.Install, SetupRefusal.None, Words);
        Assert.Equal(SummaryLevel.Paused, s.Level);
        Assert.Equal("checking status", s.Status);
        Assert.Equal((SetupButton.None, SetupButton.Cancel, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        Assert.True(s.WithoutShape);   // whatever the level
    }

    private static readonly bool[] NoYes = [false, true];
    private static readonly int[] SomeCodes = [0, 1603, SetupFlow.PermissionBlocked];

    /// <summary>
    /// A question, and a page on which work goes on, has no state to show: a shape before the headline is for a result or a refusal.
    /// </summary>
    [Fact]
    public void NoShapeStandsBeforeAQuestionOrWhileWorkGoesOnAndOneDoesAtEveryOtherStep()
    {
        foreach (SetupStep step in Enum.GetValues<SetupStep>())
        {
            foreach (SetupJob job in AllJobs)
            {
                Assert.Equal(step is SetupStep.Checking or SetupStep.Ready or SetupStep.Working,
                    SetupScreens.For(step, job, SetupRefusal.RemoveEarlier, Words, 1603).WithoutShape);
            }
        }
    }

    /// <summary>
    /// A screen without its own state would read the level's words, which describe an app at work
    /// ("Not helping right now"), so every screen needs its own.
    /// </summary>
    [Fact]
    public void EveryScreenTellsAScreenReaderItsOwnState()
    {
        foreach (SetupStep step in Enum.GetValues<SetupStep>())
        {
            foreach (SetupJob job in AllJobs)
            {
                foreach (SetupRefusal refusal in Enum.GetValues<SetupRefusal>())
                {
                    foreach ((bool begun, bool there, bool restart, int code) in from begun in NoYes
                             from there in NoYes
                             from restart in NoYes
                             from code in SomeCodes
                             select (begun, there, restart, code))
                    {
                        string status = SetupScreens.For(step, job, refusal, Words, code, begun, there, restartRequired: restart).Status;
                        Assert.False(string.IsNullOrWhiteSpace(status),
                            $"{step} {job} {refusal} begun={begun} there={there} restart={restart} code={code}: no status");
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(SetupStep.Ready, SetupScreens.ReadyStatus)]
    [InlineData(SetupStep.Working, SetupScreens.WorkingStatus)]
    [InlineData(SetupStep.Done, SetupScreens.FinishedStatus)]
    [InlineData(SetupStep.Failed, SetupScreens.NotFinishedStatus)]
    [InlineData(SetupStep.Cancelled, SetupScreens.StoppedStatus)]
    public void TheStateSaidIsTheStepsOwn(SetupStep step, string status)
    {
        foreach (SetupJob job in AllJobs)
        {
            foreach (bool begun in new[] { false, true })
            {
                Assert.Equal(status, SetupScreens.For(step, job, SetupRefusal.None, Words, 1603, begun, programThere: true).Status);
            }
        }
    }

    [Fact]
    public void ARefusalAndARestartSayTheirOwnState()
    {
        Assert.All(Enum.GetValues<SetupRefusal>().Where(r => r != SetupRefusal.None),
            r => Assert.Equal(SetupScreens.RefusedStatus, SetupScreens.For(SetupStep.Refused, SetupJob.Install, r, Words).Status));
        Assert.Equal(SetupScreens.RestartStatus,
            SetupScreens.For(SetupStep.Done, SetupJob.Install, SetupRefusal.None, Words, restartRequired: true).Status);
    }

    [Fact]
    public void BeforeAnInstallUpdateOrRepairTheJobIsThePrimaryButtonAndCancelIsBesideIt()
    {
        foreach ((SetupJob job,
            string page) in new[] { (SetupJob.Install, "install"), (SetupJob.Update, "update"), (SetupJob.Repair, "repair") })
        {
            SetupScreen s = SetupScreens.For(SetupStep.Ready, job, SetupRefusal.None, Words);
            Assert.Equal(page, s.Page.Headline);
            Assert.Equal(SetupButton.Go, s.Primary);
            Assert.Equal(SetupButton.Cancel, s.Secondary);
            Assert.Equal(page + " go", s.Label(SetupButton.Go, Words));
        }
    }

    [Fact]
    public void ARepairOffersTheRemovalAsAQuietDangerButtonThatAsksFirst()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Ready, SetupJob.Repair, SetupRefusal.None, Words);
        Assert.Equal(SetupButton.AskRemove, s.Danger);
        Assert.Equal("remove…", s.Label(SetupButton.AskRemove, Words));
        Assert.All(AllJobs.Where(j => j != SetupJob.Repair),
            j => Assert.Equal(SetupButton.None, SetupScreens.For(SetupStep.Ready, j, SetupRefusal.None, Words).Danger));
    }

    [Fact]
    public void RemovalIsNeverThePrimaryButtonCancelIs()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None, Words);
        Assert.Equal("remove", s.Page.Headline);
        Assert.Equal(SetupButton.Cancel, s.Primary);
        Assert.Equal(SetupButton.Go, s.Secondary);
        Assert.Equal("remove go", s.Label(SetupButton.Go, Words));
        foreach (SetupStep step in Enum.GetValues<SetupStep>())
        {
            foreach (SetupJob job in AllJobs)
            {
                SetupScreen any = SetupScreens.For(step, job, SetupRefusal.NewerInstalled, Words);
                Assert.False(job == SetupJob.Remove && any.Primary == SetupButton.Go, $"{step} {job}: removal is the primary button");
                Assert.NotEqual(SetupButton.AskRemove, any.Primary);
            }
        }
    }

    [Fact]
    public void WorkingShowsTheProgressAndCancelAndNothingToDecide()
    {
        foreach (SetupJob job in AllJobs)
        {
            SetupScreen s = SetupScreens.For(SetupStep.Working, job, SetupRefusal.None, Words);
            Assert.True(s.ShowsProgress);
            Assert.Equal($"working {job}", s.Page.Headline);
            Assert.Equal((SetupButton.None, SetupButton.Cancel, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        }
        Assert.All(Enum.GetValues<SetupStep>().Where(st => st != SetupStep.Working),
            st => Assert.False(SetupScreens.For(st, SetupJob.Install, SetupRefusal.None, Words).ShowsProgress));
    }

    [Fact]
    public void DoneIsGoodAndOpensTheAppExceptAfterARemoval()
    {
        foreach (SetupJob job in AllJobs)
        {
            SetupScreen s = SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, Words);
            Assert.Equal(SummaryLevel.Good, s.Level);
            if (job == SetupJob.Remove)
            {
                Assert.Equal((SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary));
            }
            else
            {
                Assert.Equal((SetupButton.Open, SetupButton.Close), (s.Primary, s.Secondary));
                Assert.Equal($"done {job} go", s.Label(SetupButton.Open, Words));
            }
        }
    }

    [Fact]
    public void TheRemovalButtonAndTheLinksHaveWordsOrTheSetupDoesNotStart()
    {
        SetupScreens.CheckMidJobWords(Words);
        foreach (SetupWords bad in new[] { Words with { RemoveButtonSpoken = " " }, Words with { LicenceLink = "" },
            Words with { PrivacyLink = "" } })
        {
            Assert.Contains(nameof(SetupWords.PrivacyLink),
                Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(bad)).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheLicenceAndThePrivacyPolicyAreOfferedBeforeAnInstallAnUpdateAndARepairOnly()
    {
        foreach (SetupStep step in Enum.GetValues<SetupStep>())
        {
            foreach (SetupJob job in AllJobs)
            {
                Assert.Equal(step == SetupStep.Ready && job != SetupJob.Remove,
                    SetupScreens.For(step, job, SetupRefusal.NewerInstalled, Words, 1603).HasLinks);
            }
        }
    }

    [Theory]
    [InlineData("http://example.com/")]
    [InlineData("example.com")]
    [InlineData(null)]
    public void APageThatIsNotHttpsIsRefusedAsTheSetupStarts(string? page)
    {
        SampleSetup.Facts.CheckPages();
        (SampleSetup.Facts with { LicencePage = "", PrivacyPage = "" }).CheckPages();
        _ = Assert.Throws<InvalidOperationException>((SampleSetup.Facts with { LicencePage = page! }).CheckPages);
        _ = Assert.Throws<InvalidOperationException>((SampleSetup.Facts with { PrivacyPage = page! }).CheckPages);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("App.exe")]
    [InlineData(@"App\")]
    [InlineData(@"App\readme.txt")]
    [InlineData(@"\App\App.exe")]
    [InlineData(@"C:\App\App.exe")]
    [InlineData(@"..\App\App.exe")]
    [InlineData(@"App\..\App.exe")]
    [InlineData("App/App.exe")]
    public void AProgramThatIsNotInAFolderOfItsOwnIsRefusedAsTheSetupStarts(string? path)
    {
        SampleSetup.Facts.CheckProgram();
        _ = Assert.Throws<InvalidOperationException>((SampleSetup.Facts with { ProgramPath = path! }).CheckProgram);
    }

    [Fact]
    public void WordsThatCannotSayWhatWasNotOpenedAreRefusedWhenTheSetupIsBuilt()
    {
        Assert.Contains(nameof(SetupWords.NotOpened),
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { NotOpened = "not opened" })).Message,
            StringComparison.Ordinal);
        Assert.Contains(nameof(SetupWords.NotOpenedYet),
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { NotOpenedYet = null! })).Message,
            StringComparison.Ordinal);
        Assert.Contains(nameof(SetupWords.NotOpenedAgain),
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { NotOpenedAgain = "" })).Message,
            StringComparison.Ordinal);
        Assert.Contains(nameof(SetupWords.SettingsName),
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { SettingsName = " " })).Message,
            StringComparison.Ordinal);
        Assert.Contains(nameof(SetupWords.NotSavedHeading),
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { NotSavedHeading = " " })).Message,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SetupStep.Done, SetupJob.Install, SetupRefusal.None, false, "Sample not opened")]
    [InlineData(SetupStep.Done, SetupJob.Repair, SetupRefusal.None, true, "Sample not opened yet")]
    [InlineData(SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsUpdates, false, "settings not opened")]
    [InlineData(SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier, true, "settings not opened yet")]
    [InlineData(SetupStep.Failed, SetupJob.Update, SetupRefusal.None, false, "Sample not opened")]
    public void WhatCouldNotBeOpenedKeepsThePageAndItsStateSaysSoAndOffersOnlyClose(SetupStep step, SetupJob job,
        SetupRefusal refusal, bool timedOut, string line)
    {
        SetupScreen before = SetupScreens.For(step, job, refusal, Words, 1603, begun: step == SetupStep.Failed, programThere: true);
        string name = refusal == SetupRefusal.None ? "Sample" : Words.SettingsName;
        SetupScreen after = SetupScreens.NotOpened(before, name, timedOut, Words);
        Assert.Equal(line, after.Page.Line);
        Assert.Equal((SetupButton.Close, SetupButton.None, SetupButton.None), (after.Primary, after.Secondary, after.Danger));
        // the job's result has not changed: the same step, state, statement, facts and Learn more
        Assert.Equal((before.Step, before.Job, before.Level, before.Status, before.Page.Headline),
            (after.Step, after.Job, after.Level, after.Status, after.Page.Headline));
        Assert.Equal(before.Page.Facts, after.Page.Facts);
        Assert.Equal(before.Page.LearnMore, after.Page.LearnMore);
        Assert.False(after.ShowsProgress);
        Assert.Equal(Words.CloseButton, after.Label(after.Primary, Words));
    }

    [Fact]
    public void AnAppThatDidNotOpenAgainIsSaidOnThePageOfTheUpdateThatFailed()
    {
        SetupScreen before = SetupScreens.For(SetupStep.Failed, SetupJob.Update, SetupRefusal.None, Words, 1603, begun: true,
            programThere: true);
        SetupScreen after = SetupScreens.NotOpenedAgain(before, "Sample", Words);
        Assert.Equal(before with { Page = before.Page with { Line = "Sample did not open again." } }, after);
    }

    [Fact]
    public void AFailureIsAProblemWithItsCodeInLearnMoreAndOffersTryAgainOrClose()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Failed, SetupJob.Update, SetupRefusal.None, Words, 1603);
        Assert.Equal(SummaryLevel.Problem, s.Level);
        Assert.Equal(["failed Update more, code 1603"], s.Page.LearnMore);
        Assert.Equal((SetupButton.TryAgain, SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        Assert.Equal("Try again", s.Label(s.Primary, Words));
        // the words themselves are not changed
        Assert.Equal(["failed Update more, code {code}"], Words.Failed[SetupJob.Update].LearnMore);
    }

    /// <summary>A Windows older than any the app starts on is a problem no button of the setup can fix:
    /// the page says so and offers only Close.</summary>
    [Fact]
    public void AWindowsTooOldIsAProblemWithOnlyClose()
    {
        SetupScreen old = SetupScreens.For(SetupStep.Refused, SetupJob.Update, SetupRefusal.WindowsTooOld, Words, programThere: true);
        Assert.Equal("too old", old.Page.Headline);
        Assert.Equal(SummaryLevel.Problem, old.Level);
        Assert.Equal((SetupButton.Close, SetupButton.None), (old.Primary, old.Secondary));
    }

    [Fact]
    public void ARestartThatWaitsIsAWarningWithOnlyClose()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Refused, SetupJob.Update, SetupRefusal.RestartFirst, Words, programThere: true);
        Assert.Equal("restart first", s.Page.Headline);
        Assert.Equal(SummaryLevel.Warning, s.Level);
        Assert.Equal((SetupButton.Close, SetupButton.None, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
    }

    [Theory]
    [InlineData(SetupStep.Done, SetupJob.Install)]
    [InlineData(SetupStep.Done, SetupJob.Update)]
    [InlineData(SetupStep.Done, SetupJob.Repair)]
    [InlineData(SetupStep.Failed, SetupJob.Update)]
    [InlineData(SetupStep.Cancelled, SetupJob.Update)]
    public void FilesTheRestartTakesAwayAreAJobThatDidNotFinish(SetupStep step, SetupJob job)
    {
        SetupScreen s = SetupScreens.For(step, job, SetupRefusal.None, Words, begun: true, programThere: true,
            restartRequired: true, filesLost: true);
        Assert.Equal(Words.FilesLost[job], s.Page);
        Assert.Equal((SetupStep.Failed, SummaryLevel.Problem), (s.Step, s.Level));
        Assert.Equal((SetupButton.Close, SetupButton.None, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
    }

    [Fact]
    public void WordsWithoutAPageForLostFilesAreRefused()
    {
        SetupWords none = Words with { FilesLost = new Dictionary<SetupJob, SetupPage>() };
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(none));
        Assert.Equal("SetupWords.FilesLost has no page for Install.", e.Message);
    }

    /// <summary>A newer version installed is nothing wrong: the page is calm,
    /// opens that version when its program is there, and has only Close when not.</summary>
    [Fact]
    public void ANewerVersionInstalledIsCalmAndOpensIt()
    {
        SetupScreen there = SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.NewerInstalled, Words, programThere: true);
        SetupScreen gone = SetupScreens.For(SetupStep.Refused, SetupJob.Update, SetupRefusal.NewerInstalled, Words);
        SetupScreen noWords = SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.NewerInstalled,
            Words with { NewerInstalled = Words.NewerInstalled with { Primary = "" } }, programThere: true);
        Assert.All(new[] { there, gone, noWords }, s =>
        {
            Assert.Equal("newer", s.Page.Headline);
            Assert.Equal(SummaryLevel.Paused, s.Level);
        });
        Assert.Equal((SetupButton.Open, SetupButton.Close), (there.Primary, there.Secondary));
        Assert.Equal("newer go", there.Label(SetupButton.Open, Words));
        Assert.Equal((SetupButton.Close, SetupButton.None), (gone.Primary, gone.Secondary));
        Assert.Equal((SetupButton.Close, SetupButton.None), (noWords.Primary, noWords.Secondary));
    }

    /// <summary>Missing Windows updates are refused with the fix as a button (DESIGN_SYSTEM.md section 11):
    /// Windows Update, with Close beside it.</summary>
    [Fact]
    public void MissingUpdatesAreRefusedWithAButtonThatOpensWindowsUpdate()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsUpdates, Words);
        Assert.Equal("updates", s.Page.Headline);
        Assert.Equal(SummaryLevel.Problem, s.Level);
        Assert.Equal((SetupButton.OpenWindowsUpdate, SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        Assert.Equal("updates go", s.Label(SetupButton.OpenWindowsUpdate, Words));
        Assert.Equal("ms-settings:windowsupdate", WindowsUpdates.SettingsPage);
        // words without the button's label are refused when the setup is built, not drawn with a blank button
        SetupWords blank = Words with { WindowsUpdates = Page("updates") with { Primary = "" } };
        Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(blank));
        Assert.Throws<InvalidOperationException>(() => SetupScreens.For(SetupStep.Refused, SetupJob.Install,
            SetupRefusal.WindowsUpdates, blank));
    }

    [Fact]
    public void AnEarlierInstallIsRefusedWithAButtonThatOpensTheListWhereItIsRemoved()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier, Words);
        Assert.Equal("earlier", s.Page.Headline);
        Assert.Equal(SummaryLevel.Problem, s.Level);
        Assert.Equal((SetupButton.OpenAppsList, SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        Assert.Equal("open apps", s.Label(SetupButton.OpenAppsList, Words));
        // an app that names earlier upgrade codes must give the words, button and all:
        // a screen without them is refused at once, not drawn blank
        Assert.Throws<InvalidOperationException>(() => SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier,
            Words with { RemoveEarlier = null }));
        Assert.Throws<InvalidOperationException>(() => SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier,
            Words with { RemoveEarlier = Page("earlier") with { Primary = "" } }));
    }

    [Fact]
    public void ACancelledRunSaysSoAndOffersTryAgainOrClose()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, Words);
        Assert.Equal("cancelled", s.Page.Headline);
        Assert.Equal((SetupButton.TryAgain, SetupButton.Close), (s.Primary, s.Secondary));
    }

    /// <summary>A failed page says why on the page: the code is in the statement's line,
    /// the facts and Learn more, wherever the words put {code}.</summary>
    [Fact]
    public void AFailedPageNamesItsCodeWhereverTheWordsPutIt()
    {
        SetupWords words = Words with
        {
            Failed = new Dictionary<SetupJob, SetupPage>(Words.Failed)
            {
                [SetupJob.Repair] = Page("failed Repair") with { Line = "Windows stopped with error {code}.", Facts = ["Error {code}."],
                    LearnMore = ["Code {code} again."] },
            },
        };
        SetupScreen s = SetupScreens.For(SetupStep.Failed, SetupJob.Repair, SetupRefusal.None, words, 1603);
        Assert.Equal("Windows stopped with error 1603.", s.Page.Line);
        Assert.Equal(["Error 1603."], s.Page.Facts);
        Assert.Equal(["Code 1603 again."], s.Page.LearnMore);
    }

    /// <summary>
    /// A job that failed can be tried again: from the primary button, or after a removal from the quiet removal button, as a removal is
    /// never primary. A stopped removal, and a job that stopped part way with its app there to open, have no Try again.
    /// </summary>
    [Fact]
    public void AFailedJobOffersTryAgainAndAFailedRemovalOffersItOnlyAsTheQuietRemovalButton()
    {
        foreach (SetupStep step in new[] { SetupStep.Failed, SetupStep.Cancelled })
        {
            foreach (bool there in new[] { false, true })
            {
                SetupScreen removal = SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None, Words, 1603, programThere: there);
                Assert.Equal(step == SetupStep.Failed ? SetupButton.TryAgain : SetupButton.None, removal.Danger);
                Assert.DoesNotContain(SetupButton.TryAgain, new[] { removal.Primary, removal.Secondary });
                // words that give no Open button
                SetupScreen plain = SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None,
                    WithNoOpenAfterARemoval, 1603, programThere: there);
                Assert.Equal((SetupButton.Close, SetupButton.None, step == SetupStep.Failed ? SetupButton.TryAgain : SetupButton.None),
                    (plain.Primary, plain.Secondary, plain.Danger));
            }
            foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
            {
                SetupScreen s = SetupScreens.For(step, job, SetupRefusal.None, Words, 1603);
                Assert.Equal((SetupButton.TryAgain, SetupButton.Close), (s.Primary, s.Secondary));
            }
        }
        foreach (SetupJob job in new[] { SetupJob.Update, SetupJob.Repair })
        {
            SetupScreen mid = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, 1603, begun: true, programThere: true);
            Assert.DoesNotContain(SetupButton.TryAgain, new[] { mid.Primary, mid.Secondary, mid.Danger });
        }
    }

    private static SetupWords WithNoOpenAfterARemoval => Words with
    {
        Failed = Words.Failed.ToDictionary(p => p.Key, p => p.Key == SetupJob.Remove ? p.Value with { Primary = string.Empty } : p.Value),
        RemoveCancelled = Words.RemoveCancelled with { Primary = string.Empty },
    };

    /// <summary>
    /// A removal stopped once its package began never says "nothing was changed": its own steps may have run. Stopped before that (no at
    /// Windows' permission prompt, or an early Cancel), nothing ran, so it says so as every other job does,
    /// and still offers to open the app, which may have closed itself to be removed.
    /// </summary>
    [Fact]
    public void ACancelledRemovalSaysNothingChangedOnlyWhenItsPackageNeverBegan()
    {
        foreach (SetupWords words in new[] { Words, WithNoOpenAfterARemoval })
        {
            foreach (bool there in NoYes)
            {
                SetupScreen begun = SetupScreens.For(SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, words,
                    begun: true, programThere: there);
                Assert.Equal("remove cancelled", begun.Page.Headline);
                Assert.Equal(SummaryLevel.Warning, begun.Level);
                SetupScreen never = SetupScreens.For(SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, words,
                    begun: false, programThere: there);
                // its words and no others, with the program there or not
                Assert.Equal(words.Cancelled with { Primary = never.Page.Primary }, never.Page);
                Assert.Equal(SummaryLevel.Paused, never.Level);
                bool open = there && words.RemoveCancelled.Primary.Length > 0;
                foreach (SetupScreen s in new[] { begun, never })
                {
                    Assert.Equal(open
                        ? (SetupButton.Open, SetupButton.Close, SetupButton.None)
                        : (SetupButton.Close, SetupButton.None, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
                    if (open) { Assert.Equal(words.RemoveCancelled.Primary, s.Page.Primary); }
                }
            }
        }
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            Assert.Equal("cancelled", SetupScreens.For(SetupStep.Cancelled, job, SetupRefusal.None, Words).Page.Headline);
        }
    }

    /// <summary>
    /// A job Windows refused its permission (1260, before any package ran) changed nothing and has its own page, a problem with its code in
    /// Learn more and only Close. Any other code and a refusal once Windows began keep the failed pages; a no at the prompt (a cancel)
    /// keeps the stopped job's page.
    /// </summary>
    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    [InlineData(SetupJob.Remove)]
    public void AJobWindowsRefusedItsPermissionHasItsOwnPage(SetupJob job)
    {
        SetupScreen s = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, SetupFlow.PermissionBlocked);
        Assert.Equal($"blocked {job}", s.Page.Headline);
        Assert.Equal(SummaryLevel.Problem, s.Level);
        Assert.Equal([$"blocked {job} more, code 1260"], s.Page.LearnMore);
        Assert.Equal((SetupButton.Close, SetupButton.None, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        // the status the engine ends with when it cannot elevate: 0x800704ec
        Assert.Equal(1260, SetupFlow.ExitCodeFor(unchecked((int)0x800704EC), false));
        Assert.Equal($"failed {job}", SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, 1603).Page.Headline);
        string begun = job is SetupJob.Update or SetupJob.Repair ? $"failed mid {job}" : $"failed {job}";
        Assert.Equal(begun, SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, 1260, begun: true).Page.Headline);
        Assert.Equal("cancelled", SetupScreens.For(SetupStep.Cancelled, job, SetupRefusal.None, Words, 1260).Page.Headline);
    }

    /// <summary>
    /// The table of codes in DESIGN_SYSTEM.md section 10: this PC's settings refused a job when Windows refused the administrator's
    /// permission before any package ran (1260, every job) or Windows Installer refused it by policy (1625, all but a removal, begun or
    /// not). The Windows Installer service out of reach (1601), a remote session's refusal (1640, 1645), patch and transform policy (1643,
    /// 1644, 1649) and any other failure are not, nor is 1719, a message number that is no return code.
    /// </summary>
    [Fact]
    public void OnlyThePolicyCodesInTheTableAreARefusal()
    {
        foreach (SetupJob job in AllJobs)
        {
            foreach (bool begun in NoYes)
            {
                Assert.Equal(!begun, SetupScreens.RefusedByPolicy(1260, job, begun));
                Assert.Equal(job != SetupJob.Remove, SetupScreens.RefusedByPolicy(1625, job, begun));
                foreach (int other in new[] { 0, 1601, 1603, 1618, 1640, 1643, 1644, 1645, 1649, 1719 })
                {
                    Assert.False(SetupScreens.RefusedByPolicy(other, job, begun));
                }
            }
        }
        Assert.Equal((1260, 1625, 1618), (SetupFlow.PermissionBlocked, SetupFlow.PolicyForbidden, SetupFlow.InstallerBusy));
        // the status Burn ends with when Windows Installer refuses the package by policy
        Assert.Equal(1625, SetupFlow.ExitCodeFor(unchecked((int)0x80070659), false));
        Assert.Equal(1618, SetupFlow.ExitCodeFor(unchecked((int)0x80070652), false));   // and when another installation is running
    }

    /// <summary>
    /// Windows Installer refusing an install, an update or a repair by policy (1625) shows the refusal page, with its code and only Close,
    /// not the failed page's restart advice, whether or not the package had begun;
    /// a removal keeps its failed page, as the app's own removal steps may have run before the setup.
    /// </summary>
    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    public void AJobWindowsInstallerRefusedByPolicyHasTheRefusalPage(SetupJob job)
    {
        foreach (bool begun in NoYes)
        {
            SetupScreen s = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, SetupFlow.PolicyForbidden, begun);
            Assert.Equal($"blocked {job}", s.Page.Headline);
            Assert.Equal(SummaryLevel.Problem, s.Level);
            Assert.Equal([$"blocked {job} more, code 1625"], s.Page.LearnMore);
            Assert.Equal((SetupButton.Close, SetupButton.None, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
            Assert.Equal(SetupScreens.NotFinishedStatus, s.Status);
        }
        SetupScreen removal = SetupScreens.For(SetupStep.Failed, SetupJob.Remove, SetupRefusal.None, Words, SetupFlow.PolicyForbidden,
            begun: true, programThere: true);
        Assert.Equal(("failed Remove", SetupButton.Open), (removal.Page.Headline, removal.Primary));
        // policy would refuse a second try too, so none is offered or advised (DESIGN_SYSTEM.md section 10),
        // with an Open button on the page or without; any other failure has it
        SetupPage failedRemoval = Words.Failed[SetupJob.Remove] with { Facts = ["try again"] }, plain = failedRemoval with { Primary = "" };
        SetupWords open = Words with
        {
            Failed = new Dictionary<SetupJob, SetupPage>(Words.Failed) { [SetupJob.Remove] = failedRemoval },
            Blocked = new Dictionary<SetupJob, SetupPage>(Words.Blocked) { [SetupJob.Remove] =
                Words.Blocked[SetupJob.Remove] with { Facts = ["why Remove, code {code}"] } },
            RemoveCancelled = Words.RemoveCancelled with { Facts = ["may be lost"] },
        };
        SetupWords noOpen = open with { Failed = new Dictionary<SetupJob, SetupPage>(Words.Failed) { [SetupJob.Remove] = plain } };
        foreach (SetupWords words in new[] { open, noOpen })
        {
            foreach ((bool begun, bool there) in new[] { (true, true), (true, false), (false, true), (false, false) })
            {
                SetupScreen refused = SetupScreens.For(SetupStep.Failed, SetupJob.Remove, SetupRefusal.None, words,
                    SetupFlow.PolicyForbidden, begun, there);
                SetupScreen failed = SetupScreens.For(SetupStep.Failed, SetupJob.Remove, SetupRefusal.None, words, 1603, begun, there);
                Assert.Equal((SetupButton.None, SetupButton.TryAgain), (refused.Danger, failed.Danger));
                Assert.Equal(["blocked Remove more, code 1625"], refused.Page.LearnMore);
                Assert.Equal(["failed Remove more, code 1603"], failed.Page.LearnMore);
                // never the failed page's own, which may say to try again
                Assert.Equal(["why Remove, code 1625", "may be lost"], refused.Page.Facts);
                Assert.Equal(["try again"], failed.Page.Facts);
            }
        }
    }

    /// <summary>
    /// Windows Installer refuses as the package starts, after the setup closed the app's open copies: a refused or busy update's or
    /// repair's page then opens the app again when its program is there, with the words of the FailedMidJob page's Open button, and Close
    /// beside it; an install has no app of its own to open.
    /// </summary>
    [Theory]
    [InlineData(SetupJob.Update, SetupFlow.PolicyForbidden, "blocked")]
    [InlineData(SetupJob.Repair, SetupFlow.PolicyForbidden, "blocked")]
    [InlineData(SetupJob.Update, SetupFlow.InstallerBusy, "busy")]
    [InlineData(SetupJob.Repair, SetupFlow.InstallerBusy, "busy")]
    public void ARefusedUpdateOrRepairOpensTheAppTheSetupClosed(SetupJob job, int code, string page)
    {
        SetupScreen s = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, code, begun: true, programThere: true);
        Assert.Equal(($"{page} {job}", $"failed mid {job} go"), (s.Page.Headline, s.Page.Primary));
        Assert.Equal((SetupButton.Open, SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        Assert.Equal($"failed mid {job} go", s.Label(s.Primary, Words));
        SetupScreen install = SetupScreens.For(SetupStep.Failed, SetupJob.Install, SetupRefusal.None, Words, code,
            begun: true, programThere: true);
        Assert.NotEqual(SetupButton.Open, install.Primary);
    }

    /// <summary>
    /// Windows Installer busy with another installation (1618) is not a failure to restart for: an install, an update or a repair has its
    /// own page, waiting rather than a problem, with its code, Try again and Close. A removal keeps its failed page.
    /// </summary>
    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    public void AJobWindowsInstallerWasTooBusyForHasItsOwnPage(SetupJob job)
    {
        foreach (bool begun in NoYes)
        {
            SetupScreen s = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, SetupFlow.InstallerBusy, begun);
            Assert.Equal($"busy {job}", s.Page.Headline);
            Assert.Equal(SummaryLevel.Warning, s.Level);
            Assert.Equal([$"busy {job} more, code 1618"], s.Page.LearnMore);
            Assert.Equal((SetupButton.TryAgain, SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
            Assert.Equal(SetupScreens.NotFinishedStatus, s.Status);
        }
        SetupScreen removal = SetupScreens.For(SetupStep.Failed, SetupJob.Remove, SetupRefusal.None, Words, SetupFlow.InstallerBusy,
            begun: true, programThere: false);
        Assert.Equal(("failed Remove", SetupButton.Close), (removal.Page.Headline, removal.Primary));
    }

    /// <summary>Words missing the busy page of an install, an update or a repair are refused when the setup is built;
    /// a removal needs none.</summary>
    [Fact]
    public void ABusyPageMissingForAJobIsRefused()
    {
        Dictionary<SetupJob, SetupPage> pages = new(Words.Busy);
        pages.Remove(SetupJob.Remove);
        SetupScreens.CheckMidJobWords(Words with { Busy = pages });
        pages.Remove(SetupJob.Update);
        InvalidOperationException e =
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { Busy = pages }));
        Assert.Equal("SetupWords.Busy has no page for Update.", e.Message);
    }

    /// <summary>Words missing a job's blocked page are refused when the setup is built,
    /// not after a failure, on the window's thread.</summary>
    [Fact]
    public void ABlockedPageMissingForAJobIsRefused()
    {
        Dictionary<SetupJob, SetupPage> pages = new(Words.Blocked);
        pages.Remove(SetupJob.Repair);
        InvalidOperationException e =
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { Blocked = pages }));
        Assert.Equal("SetupWords.Blocked has no page for Repair.", e.Message);
    }

    /// <summary>
    /// A job Windows finishes only with a restart is not shown as done: its own page with the triangle, nothing to open, only Close,
    /// whether or not the program is there; and the run still ends with 3010.
    /// </summary>
    [Fact]
    public void AJobThatNeedsARestartToFinishHasItsOwnPageWithOnlyClose()
    {
        foreach (SetupJob job in AllJobs)
        {
            SetupScreen s = SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, Words, SetupFlow.RestartRequired,
                programThere: true, restartRequired: true);
            Assert.Equal($"restart {job}", s.Page.Headline);
            Assert.Equal(Words.RestartNeeded[job], s.Page);
            Assert.Equal(SummaryLevel.Warning, s.Level);
            Assert.Equal((SetupButton.Close, SetupButton.None, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
            // without it, done as before
            Assert.Equal(SummaryLevel.Good, SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, Words).Level);
        }
        // only a job that ended well: a failure or a cancel keeps its own page
        Assert.Equal("failed Install",
            SetupScreens.For(SetupStep.Failed, SetupJob.Install, SetupRefusal.None, Words, 3017, restartRequired: true).Page.Headline);
        Assert.Equal("cancelled",
            SetupScreens.For(SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, Words, restartRequired: true).Page.Headline);
        Assert.Equal(SetupFlow.RestartRequired, SetupFlow.ExitCodeFor(0, true));
    }

    /// <summary>Words missing a job's restart page are refused when the setup is built.</summary>
    [Fact]
    public void ARestartPageMissingForAJobIsRefused()
    {
        Dictionary<SetupJob, SetupPage> pages = new(Words.RestartNeeded);
        pages.Remove(SetupJob.Remove);
        InvalidOperationException e =
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { RestartNeeded = pages }));
        Assert.Equal("SetupWords.RestartNeeded has no page for Remove.", e.Message);
    }

    /// <summary>A passive run closes by itself only on a job done as asked:
    /// never on a cancel, a failure or a job that needs a restart to finish.</summary>
    [Theory]
    [InlineData(false, 0, false, true)]
    [InlineData(false, 0, true, false)]
    [InlineData(true, 0, false, false)]
    [InlineData(false, unchecked((int)0x80070643), false, false)]
    public void APassiveRunClosesItselfOnlyOnAJobDoneAsAsked(bool cancelled, int status, bool restartRequired, bool closes) =>
        Assert.Equal(closes, SetupFlow.PassiveCloses(cancelled, status, restartRequired));

    /// <summary>
    /// Once Windows began an update or repair, the app's installer may have closed the app. A cancel or failure
    /// then gets its own page, never "nothing was changed", with Open as primary and Close beside it when the program is there.
    /// </summary>
    [Fact]
    public void AnUpdateOrRepairStoppedOnceWindowsBeganChangingThePcHasItsOwnPageAndOpensTheApp()
    {
        foreach (SetupJob job in new[] { SetupJob.Update, SetupJob.Repair })
        {
            SetupScreen cancelled = SetupScreens.For(SetupStep.Cancelled, job, SetupRefusal.None, Words, begun: true, programThere: true);
            Assert.Equal($"cancelled mid {job}", cancelled.Page.Headline);
            Assert.Equal(SummaryLevel.Warning, cancelled.Level);   // stopped part way: something to look at
            Assert.Equal((SetupButton.Open, SetupButton.Close, SetupButton.None),
                (cancelled.Primary, cancelled.Secondary, cancelled.Danger));
            Assert.Equal($"cancelled mid {job} go", cancelled.Label(SetupButton.Open, Words));

            SetupScreen failed = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, 1603, begun: true, programThere: true);
            Assert.Equal($"failed mid {job}", failed.Page.Headline);
            Assert.Equal(SummaryLevel.Problem, failed.Level);
            // its code is in Learn more, as on every failed page
            Assert.Equal([$"failed mid {job} more, code 1603"], failed.Page.LearnMore);
            Assert.Equal((SetupButton.Open, SetupButton.Close, SetupButton.None), (failed.Primary, failed.Secondary, failed.Danger));
            Assert.Equal($"failed mid {job} go", failed.Label(SetupButton.Open, Words));
        }
    }

    /// <summary>When the app's program is not there to open (an earlier release kept it elsewhere),
    /// the same page offers to try again, with Close beside it.</summary>
    [Fact]
    public void WithoutTheProgramThereThePageAfterWindowsBeganChangingOffersTryAgainAndClose()
    {
        foreach (SetupJob job in new[] { SetupJob.Update, SetupJob.Repair })
        {
            foreach (SetupStep step in new[] { SetupStep.Cancelled, SetupStep.Failed })
            {
                SetupScreen s = SetupScreens.For(step, job, SetupRefusal.None, Words, 1603, begun: true, programThere: false);
                Assert.Equal($"{(step == SetupStep.Cancelled ? "cancelled" : "failed")} mid {job}", s.Page.Headline);
                Assert.Equal((SetupButton.TryAgain, SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
            }
        }
    }

    /// <summary>
    /// Before Windows began (no at the permission prompt, or Cancel while files were made ready) nothing was closed or changed,
    /// so those pages stand, with only Close, even if the program is there.
    /// </summary>
    [Fact]
    public void BeforeWindowsBeganChangingThePcTheCancelledAndFailedPagesStand()
    {
        foreach (SetupJob job in new[] { SetupJob.Update, SetupJob.Repair })
        {
            SetupScreen cancelled = SetupScreens.For(SetupStep.Cancelled, job, SetupRefusal.None, Words, begun: false, programThere: true);
            Assert.Equal("cancelled", cancelled.Page.Headline);
            Assert.Equal((SetupButton.TryAgain, SetupButton.Close), (cancelled.Primary, cancelled.Secondary));
            SetupScreen failed = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, 1603, begun: false, programThere: true);
            Assert.Equal($"failed {job}", failed.Page.Headline);
            Assert.Equal((SetupButton.TryAgain, SetupButton.Close), (failed.Primary, failed.Secondary));
        }
    }

    /// <summary>A stopped or failed removal opens the app again when its words give the button and the program is there;
    /// refused its permission outright, it closed nothing.</summary>
    [Fact]
    public void AStoppedOrFailedRemovalOpensTheAppWhenItsWordsGiveTheButton()
    {
        foreach (bool begun in new[] { false, true })
        {
            foreach (SetupStep step in new[] { SetupStep.Cancelled, SetupStep.Failed })
            {
                SetupScreen s = SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None, Words, 1603, begun, programThere: true);
                Assert.Equal((SetupButton.Open, SetupButton.Close), (s.Primary, s.Secondary));
                Assert.Equal(step == SetupStep.Failed ? "failed Remove" : begun ? "remove cancelled" : "cancelled", s.Page.Headline);
                SetupScreen gone = SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None, Words, 1603, begun, programThere: false);
                Assert.Equal((SetupButton.Close, SetupButton.None), (gone.Primary, gone.Secondary));
            }
        }
        SetupScreen blocked = SetupScreens.For(SetupStep.Failed, SetupJob.Remove, SetupRefusal.None, Words, SetupFlow.PermissionBlocked,
            begun: false, programThere: true);
        Assert.Equal((SetupButton.Close, "blocked Remove"), (blocked.Primary, blocked.Page.Headline));
        SetupScreen silent = SetupScreens.For(SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None,
            Words with { RemoveCancelled = Page("x") with { Primary = string.Empty } }, programThere: true);
        Assert.Equal((SetupButton.Close, SetupButton.None), (silent.Primary, silent.Secondary));
    }

    /// <summary>With no program there, a removal's page has only Close, so its line is the one that does not ask for the app to be opened;
    /// one that changed nothing has no such line.</summary>
    [Fact]
    public void AStoppedOrFailedRemovalWithNoProgramThereDoesNotAskForTheAppToBeOpened()
    {
        foreach (bool begun in new[] { false, true })
        {
            foreach (SetupStep step in new[] { SetupStep.Cancelled, SetupStep.Failed })
            {
                SetupScreen gone = SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None, Words, 1603, begun, programThere: false);
                bool untouched = step == SetupStep.Cancelled && !begun;
                Assert.Equal(untouched ? Words.Cancelled.Line : "stopped without the app", gone.Page.Line);
                Assert.Equal(step == SetupStep.Failed ? "failed Remove" : begun ? "remove cancelled" : "cancelled", gone.Page.Headline);
                Assert.Equal(step == SetupStep.Cancelled ? SetupScreens.StoppedStatus : SetupScreens.NotFinishedStatus, gone.Status);
                SetupScreen there = SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None, Words, 1603, begun, programThere: true);
                Assert.NotEqual("stopped without the app", there.Page.Line);
                // its code is in Learn more either way
                if (step == SetupStep.Failed) { Assert.Equal(["failed Remove more, code 1603"], gone.Page.LearnMore); }
            }
        }
    }

    /// <summary>No screen with only Close asks, in its headline or line, for the app to be opened: there is no button for it.</summary>
    [Fact]
    public void NoSampleRemovalPageWithOnlyCloseAsksForTheAppToBeOpened()
    {
        foreach (SetupStep step in new[] { SetupStep.Cancelled, SetupStep.Failed })
        {
            foreach (bool there in new[] { false, true })
            {
                SetupScreen s = SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None, SampleSetup.Words, 1603,
                    begun: true, programThere: there);
                Assert.Equal(there ? SetupButton.Open : SetupButton.Close, s.Primary);
                Assert.Equal(there, s.Page.Line.StartsWith("Open ", StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public void WordsWithoutTheLineForARemovalWithNoProgramAreRefused()
    {
        InvalidOperationException e =
            Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with { RemoveStoppedWithoutApp = null! }));
        Assert.Contains(nameof(SetupWords.RemoveStoppedWithoutApp), e.Message, StringComparison.Ordinal);
    }

    /// <summary>An install closes no app of its own and has none to open: its pages keep only Close.</summary>
    [Fact]
    public void AnInstallKeepsItsPagesOnceWindowsBeganChanging()
    {
        Assert.Equal("cancelled",
            SetupScreens.For(SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, Words, begun: true,
                programThere: true).Page.Headline);
        foreach (SetupJob job in new[] { SetupJob.Install })
        {
            Assert.Equal($"failed {job}",
                SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, 1603, begun: true, programThere: true).Page.Headline);
            foreach (SetupStep step in new[] { SetupStep.Cancelled, SetupStep.Failed })
            {
                SetupScreen s = SetupScreens.For(step, job, SetupRefusal.None, Words, 1603, begun: true, programThere: true);
                Assert.Equal((SetupButton.TryAgain, SetupButton.Close), (s.Primary, s.Secondary));
            }
        }
    }

    /// <summary>
    /// These pages follow the voice in DESIGN_SYSTEM.md section 11: one statement and a short line, which this test holds at eight words or
    /// fewer. They never say nothing was changed, since that is no longer known.
    /// </summary>
    [Fact]
    public void TheSamplePagesAfterWindowsBeganChangingKeepTheVoiceAndNeverSayNothingWasChanged()
    {
        foreach (SetupJob job in new[] { SetupJob.Update, SetupJob.Repair })
        {
            foreach (SetupPage page in new[] { SampleSetup.Words.CancelledMidJob[job], SampleSetup.Words.FailedMidJob[job] })
            {
                Assert.InRange(page.Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 1, 8);
                Assert.Equal("Open Sample App", page.Primary);
                foreach (string text in new[] { page.Headline, page.Line }.Concat(page.Facts).Concat(page.LearnMore))
                {
                    Assert.DoesNotContain("nothing", text, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("!", text, StringComparison.Ordinal);
                }
            }
        }
    }

    /// <summary>Words missing a page for an update or a repair stopped once Windows began changing, or one without the words of its Open
    /// button, are refused when the setup is built.</summary>
    [Fact]
    public void MidJobWordsThatWouldFailLaterAreRefusedWhenTheSetupIsBuilt()
    {
        SetupScreens.CheckMidJobWords(SampleSetup.Words);
        // earlier upgrade codes with no page for them, or a page with no words for its button
        SetupFacts earlier = SampleSetup.Facts with { EarlierUpgradeCodes = ["{00000000-0000-0000-0000-000000000001}"] };
        SetupScreens.CheckEarlier(earlier);
        SetupScreens.CheckEarlier(SampleSetup.Facts with { EarlierUpgradeCodes = [], Words = Words with { RemoveEarlier = null } });
        Assert.Throws<InvalidOperationException>(() =>
            SetupScreens.CheckEarlier(earlier with { Words = Words with { RemoveEarlier = null } }));
        Assert.Throws<InvalidOperationException>(() =>
            SetupScreens.CheckEarlier(earlier with { Words =
                Words with { RemoveEarlier = Words.RemoveEarlier! with { Primary = string.Empty } } }));
        // no Repair page
        Assert.Throws<InvalidOperationException>(() =>
            SetupScreens.CheckMidJobWords(Words with { CancelledMidJob =
                new Dictionary<SetupJob, SetupPage> { [SetupJob.Update] = Page("cancelled mid Update") } }));
        Assert.Throws<InvalidOperationException>(() => SetupScreens.CheckMidJobWords(Words with
        {
            FailedMidJob = new Dictionary<SetupJob, SetupPage>
            {
                [SetupJob.Update] = Page("x") with { Primary = "" },
                [SetupJob.Repair] = Page("y")
            }
        }));
    }

    /// <summary>An app whose page after Windows began changing has no words for its Open button is refused at once,
    /// not drawn with a blank button.</summary>
    [Fact]
    public void APageThatOpensTheAppWithoutTheWordsOfItsButtonIsRefused()
    {
        SetupWords blank =
            Words with { CancelledMidJob =
                new Dictionary<SetupJob, SetupPage> { [SetupJob.Update] = Page("cancelled mid Update") with { Primary = "" } } };
        Assert.Throws<InvalidOperationException>(() => SetupScreens.For(SetupStep.Cancelled, SetupJob.Update, SetupRefusal.None, blank,
            begun: true, programThere: true));
        // no button, no words needed
        Assert.Equal(SetupButton.TryAgain,
            SetupScreens.For(SetupStep.Cancelled, SetupJob.Update, SetupRefusal.None, blank, begun: true, programThere: false).Primary);
    }
}
