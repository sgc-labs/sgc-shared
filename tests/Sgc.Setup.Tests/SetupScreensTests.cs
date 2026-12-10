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
        Failed = Jobs("failed"),
        Cancelled = Page("cancelled"),
        RemoveCancelled = Page("remove cancelled"),
        WindowFailed = Page("no window"),
        FrameworkNeeded = Page("no framework"),
        NewerInstalled = Page("newer"),
        WindowsUpdates = Page("updates"),
        RemoveEarlier = Page("earlier") with { Primary = "open apps" },
        Preparing = "preparing",
        CancelButton = "cancel",
        CloseButton = "close",
        RemoveButton = "remove…",
        LearnMoreButton = "learn more",
        CheckingStatus = "checking status",
    };

    private static Dictionary<SetupJob, SetupPage> Jobs(string name) => Enum.GetValues<SetupJob>().ToDictionary(j => j, j => Page($"{name} {j}"));

    private static readonly SetupJob[] AllJobs = Enum.GetValues<SetupJob>();

    [Fact]
    public void CheckingShowsTheShapelessRingItsStatusAndOnlyCancel()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Checking, SetupJob.Install, SetupRefusal.None, Words);
        Assert.Equal(SummaryLevel.Paused, s.Level);
        Assert.Equal("checking status", s.Status);
        Assert.Equal((SetupButton.None, SetupButton.Cancel, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        Assert.True(s.Checking);   // the hero draws the ring with no shape in it, whatever the level
        foreach (SetupStep step in Enum.GetValues<SetupStep>().Where(x => x != SetupStep.Checking))
        {
            Assert.False(SetupScreens.For(step, SetupJob.Install, SetupRefusal.RemoveEarlier, Words, 1603).Checking);   // and only while checking
        }
    }

    [Fact]
    public void BeforeAnInstallUpdateOrRepairTheJobIsThePrimaryButtonAndCancelIsBesideIt()
    {
        foreach ((SetupJob job, string page) in new[] { (SetupJob.Install, "install"), (SetupJob.Update, "update"), (SetupJob.Repair, "repair") })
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
        Assert.All(AllJobs.Where(j => j != SetupJob.Repair), j => Assert.Equal(SetupButton.None, SetupScreens.For(SetupStep.Ready, j, SetupRefusal.None, Words).Danger));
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
        Assert.All(Enum.GetValues<SetupStep>().Where(st => st != SetupStep.Working), st => Assert.False(SetupScreens.For(st, SetupJob.Install, SetupRefusal.None, Words).ShowsProgress));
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
    public void AFailureIsAProblemWithItsCodeInLearnMoreAndOnlyClose()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Failed, SetupJob.Update, SetupRefusal.None, Words, 1603);
        Assert.Equal(SummaryLevel.Problem, s.Level);
        Assert.Equal(["failed Update more, code 1603"], s.Page.LearnMore);
        Assert.Equal((SetupButton.Close, SetupButton.None, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        Assert.Equal(["failed Update more, code {code}"], Words.Failed[SetupJob.Update].LearnMore);   // the words themselves are not changed
    }

    [Fact]
    public void ARefusalSaysWhichOneAndOffersOnlyClose()
    {
        SetupScreen newer = SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.NewerInstalled, Words);
        SetupScreen updates = SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsUpdates, Words);
        Assert.Equal("newer", newer.Page.Headline);
        Assert.Equal("updates", updates.Page.Headline);
        Assert.All(new[] { newer, updates }, s =>
        {
            Assert.Equal(SummaryLevel.Problem, s.Level);
            Assert.Equal((SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary));
        });
    }

    [Fact]
    public void AnEarlierInstallIsRefusedWithAButtonThatOpensTheListWhereItIsRemoved()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier, Words);
        Assert.Equal("earlier", s.Page.Headline);
        Assert.Equal(SummaryLevel.Problem, s.Level);
        Assert.Equal((SetupButton.OpenAppsList, SetupButton.Close, SetupButton.None), (s.Primary, s.Secondary, s.Danger));
        Assert.Equal("open apps", s.Label(SetupButton.OpenAppsList, Words));
        // an app that names earlier upgrade codes must give the words, button and all: a screen without them is refused at once, not drawn blank
        Assert.Throws<InvalidOperationException>(() => SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier, Words with { RemoveEarlier = null }));
        Assert.Throws<InvalidOperationException>(() => SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier, Words with { RemoveEarlier = Page("earlier") with { Primary = "" } }));
    }

    [Fact]
    public void ACancelledRunSaysSoAndOffersClose()
    {
        SetupScreen s = SetupScreens.For(SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, Words);
        Assert.Equal("cancelled", s.Page.Headline);
        Assert.Equal(SetupButton.Close, s.Primary);
    }

    /// <summary>
    /// A removal that was stopped (Cancel, or no to Windows' permission prompt) never says "nothing was changed": the app may have removed parts of itself
    /// before it started the setup, and those stay removed. Every other job's cancel keeps its own page.
    /// </summary>
    [Fact]
    public void ACancelledRemovalHasItsOwnPageNeverTheOneThatSaysNothingChanged()
    {
        SetupScreen removal = SetupScreens.For(SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, Words);
        Assert.Equal("remove cancelled", removal.Page.Headline);
        Assert.Equal(SetupButton.Close, removal.Primary);
        Assert.Equal(SetupButton.None, removal.Secondary);
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            Assert.Equal("cancelled", SetupScreens.For(SetupStep.Cancelled, job, SetupRefusal.None, Words).Page.Headline);
        }
    }
}
