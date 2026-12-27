// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Sgc.Shell;
using static Sgc.Setup.Tests.SetupWindows;

namespace Sgc.Setup.Tests;

/// <summary>While setup works: where the keyboard is, what the bar shows, and what is said aloud, once each.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SetupWindowRunTests
{
    /// <summary>The keyboard starts on the blue button, which on the removal's question is Cancel;
    /// while a job runs, on Cancel; while the PC is looked at, on the statement.</summary>
    [Fact]
    public void TheKeyboardStartsOnTheBlueButtonOrOnCancelWhileAJobRuns() => Sta.Run(() =>
    {
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
        {
            SetupWindow w = Shown(step, job, refusal);
            try
            {
                Control expected = step switch { SetupStep.Checking => w.AHero, SetupStep.Working => w.ASecondary, _ => w.APrimary };
                Assert.Same(expected, FocusManager.GetFocusedElement(w));
                if (step == SetupStep.Ready && job == SetupJob.Remove) { Assert.Equal(Words.CancelButton, w.APrimary.Content); }
            }
            finally
            {
                w.MayClose = true;
                w.Close();
            }
        }
    });

    /// <summary>On a page that follows a job and offers Try again the keyboard is on Close:
    /// an Enter meant for Cancel, as the page changes, must not start the job again.</summary>
    [Theory]
    [InlineData(SetupStep.Cancelled, true)]
    [InlineData(SetupStep.Failed, true)]
    [InlineData(SetupStep.Failed, false)]
    public void AfterAJobTheKeyboardIsOnCloseNotOnTryAgain(SetupStep end, bool cancelPressed) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Working, SetupJob.Install, SetupRefusal.None);
        try
        {
            if (cancelPressed) { w.Cancelling(); }
            w.Present(SetupScreens.For(end, SetupJob.Install, SetupRefusal.None, Words, 1602));
            Assert.Equal(SetupButton.TryAgain, w.Screen.Primary);
            Assert.Same(w.ASecondary, FocusManager.GetFocusedElement(w));
            Assert.Equal(Words.CloseButton, w.ASecondary.Content);
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            w.Present(SetupScreens.For(SetupStep.Done, SetupJob.Install, SetupRefusal.None, Words));
            Assert.Same(w.APrimary, FocusManager.GetFocusedElement(w));   // Open, which starts no job
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    /// <summary>A second Enter on Install must not press the Cancel that took its place,
    /// nor one meant for Cancel the button that comes after it.</summary>
    [Fact]
    public void ASecondPressOfAKeyDoesNotReachTheButtonThatTookThePlace() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        TimeSpan now = TimeSpan.FromMinutes(1);
        w.Clock = () => now;
        List<SetupButton> pressed = [];
        w.Pressed += pressed.Add;
        try
        {
            w.Present(SetupScreens.For(SetupStep.Checking, SetupJob.Install, SetupRefusal.None, Words));
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));   // by this test's clock
            now += SetupWindow.Settle;
            _ = Looks.Press(w, Key.Enter);
            Assert.Equal([SetupButton.Go], pressed);
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            foreach (Key key in new[] { Key.Enter, Key.Space })
            {
                now += TimeSpan.FromMilliseconds(200);
                Assert.True(Looks.Press(w, key));   // taken by the window, and nothing pressed
                Assert.Single(pressed);
            }
            now += SetupWindow.Settle;
            _ = Looks.Press(w, Key.Enter);
            Assert.Equal([SetupButton.Go, SetupButton.Cancel], pressed);   // meant now
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    /// <summary>Nor the second click of a double click; the window's close box still counts at once.</summary>
    [Fact]
    public void ASecondClickDoesNotReachTheButtonThatTookThePlace() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        TimeSpan now = TimeSpan.FromMinutes(1);
        w.Clock = () => now;
        List<SetupButton> pressed = [];
        w.Pressed += pressed.Add;
        try
        {
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            Click(w.ASecondary);
            Assert.Empty(pressed);
            w.Close();
            Assert.Equal([SetupButton.Cancel], pressed);
            now += SetupWindow.Settle;
            Click(w.ASecondary);
            Assert.Equal([SetupButton.Cancel, SetupButton.Cancel], pressed);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }

        static void Click(System.Windows.Controls.Button button) =>
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    });

    [Fact]
    public void BehindWindowsQuestionAndJustAfterItNoPressCounts() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Working, SetupJob.Install, SetupRefusal.None);
        TimeSpan now = TimeSpan.FromMinutes(1);
        w.Clock = () => now;
        List<SetupButton> pressed = [];
        w.Pressed += pressed.Add;
        try
        {
            w.Away = true;
            PressEverything();
            w.Away = false;
            PressEverything();
            now += SetupWindow.AfterQuestion;
            _ = Looks.Press(w, Key.Enter);
            Assert.Equal([SetupButton.Cancel], pressed);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }

        void PressEverything()
        {
            _ = Looks.Press(w, Key.Enter);
            _ = Looks.Press(w, Key.Escape);
            w.ASecondary.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            w.Close();
            Assert.Empty(pressed);
            Assert.True(w.IsVisible);
        }
    });

    /// <summary>The look at the PC is a bar with nothing in it: how long it takes is not known. A new job starts it empty again.</summary>
    [Fact]
    public void TheBarIsEmptyWhileThePcIsLookedAtAndAtTheStartOfEachJob() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Checking, SetupJob.Install, SetupRefusal.None);
        try
        {
            Assert.True(w.ABar.IsVisible && !w.AStep.IsVisible);
            Assert.Equal(0, w.ABar.Value);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));
            Assert.False(w.ABar.IsVisible);
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            w.Progress(70);
            w.Present(SetupScreens.For(SetupStep.Failed, SetupJob.Install, SetupRefusal.None, Words, 1603));
            Assert.False(w.ABar.IsVisible || w.AStep.IsVisible);
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            Assert.True(w.ABar.IsVisible && w.AStep.IsVisible);
            Assert.Equal(0, w.ABar.Value);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    /// <summary>Once a job can only be finished its Cancel is off and closing the window leaves it open;
    /// the next page has its buttons on again.</summary>
    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    [InlineData(SetupJob.Remove)]
    public void CancelIsOffOnceTheJobCanOnlyBeFinished(SetupJob job) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Working, job, SetupRefusal.None);
        try
        {
            Assert.True(w.ASecondary.IsEnabled);
            w.TooLateToCancel(dropped: false);
            Assert.False(w.ASecondary.IsEnabled);
            w.Close();
            Assert.True(w.IsVisible, "the close box closed the window while the job ran");

            w.Waiting(false);
            w.Present(SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, Words, 0));
            Assert.True(w.APrimary.IsEnabled);
            Assert.True(w.ASecondary.IsEnabled);
            w.TooLateToCancel(dropped: false);   // said late, it must not touch the last page
            Assert.True(w.ASecondary.IsEnabled);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void TheWorkingStepEndsInAnEllipsis() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Working, SetupJob.Install, SetupRefusal.None);
        try
        {
            Assert.Equal("Installing files…", w.AStep.Text);
            w.Step("Removing the old copy...");
            Assert.Equal("Removing the old copy…", w.AStep.Text);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void EachNewStepIsAnnouncedOnceAndTheSameOneIsNot() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        List<UIElement> said = [];
        try
        {
            using (LiveRegion.Watch(said))
            {
                w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words, 0));
                Assert.Same(w.AStep, Assert.Single(said));      // Preparing, as the bar appears
                Assert.True(w.ABar.Visibility == Visibility.Visible && w.AStep.Visibility == Visibility.Visible && w.AStep.Text.Length > 0);
                w.Step(Words.Preparing);
                Assert.Single(said);                            // the run says it again: nothing new
                w.Step("Installing files");
                w.Step("Installing files...");
                Assert.Equal([w.AStep, w.AStep], said);
            }
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.AStep));
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void ACancelIsSaidOnceInTheStepsPlaceAndStaysUntilTheRunHasEnded() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Working, SetupJob.Install, SetupRefusal.None);
        List<UIElement> said = [];
        try
        {
            using (LiveRegion.Watch(said))
            {
                w.Cancelling();
                w.Cancelling();                                 // pressed again
                Assert.Equal("Cancelling…", w.AStep.Text);
                w.Step("Installing files");                     // the run's own next step does not take its place
                Assert.Equal("Cancelling…", w.AStep.Text);
                Assert.Same(w.AStep, Assert.Single(said));
                w.Waiting(true);                                // the job was done before it could stop: its last step shows again
                w.Step("Saving");
                Assert.Equal("Saving…", w.AStep.Text);
            }
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    /// <summary>A cancel that was not passed on stops nothing: the job's own step is on show again, the latest one, and later ones follow.
    /// One that was passed on stays said.</summary>
    [Theory]
    [InlineData(true, "Installing files…", "Saving…")]
    [InlineData(false, "Cancelling…", "Cancelling…")]
    public void ACancelThatWasNotPassedOnGivesTheStepItsPlaceBack(bool dropped, string then, string later) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Working, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.Cancelling();
            w.Step("Installing files");
            Assert.Equal("Cancelling…", w.AStep.Text);
            w.TooLateToCancel(dropped);
            Assert.Equal(then, w.AStep.Text);
            w.Step("Saving");
            Assert.Equal(later, w.AStep.Text);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void ACancelNotPassedOnBeforeTheFirstStepShowsThePreparingLineAgain() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            w.Cancelling();
            w.TooLateToCancel(dropped: true);
            Assert.Equal("Getting ready…", w.AStep.Text);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void ACancelOfOneRunIsNotOnShowInTheNext() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.Cancelling();                                     // nothing runs: nothing to say
            Assert.NotEqual("Cancelling…", w.AStep.Text);
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            w.Cancelling();
            w.Present(SetupScreens.For(SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, Words));
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            Assert.Equal("Getting ready…", w.AStep.Text);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void AQuestionThatFollowsTheCheckAtOnceIsSaidOnce() => Sta.Run(() =>
    {
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        SetupWindow w = new(Facts);
        try
        {
            w.Present(SetupScreens.For(SetupStep.Checking, SetupJob.Remove, SetupRefusal.None, Words));
            Looks.ShowOutOfSight(w);
            // loaded, and still opening however slow the PC is: the opening's timer runs at Background, below this
            w.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            Assert.True(w.AHero.IsLoaded);
            Assert.Same(w.AHero, FocusManager.GetFocusedElement(w));
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None, Words));
            Assert.Same(w.APrimary, FocusManager.GetFocusedElement(w));      // Cancel, the blue one
            Assert.True(Sta.Until(() => said.Count > 0), "the question was not said");
            _ = Sta.Until(() => said.Count > 1, TimeSpan.FromSeconds(1));
            Assert.Same(w.AHero, Assert.Single(said));
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void TheRemovalQuestionIsSaidAsSetupOpensAndTheWindowIsNamedAsTheSetup() => Sta.Run(() =>
    {
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        // the keyboard is on Cancel, so only this says the question
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None);
        try
        {
            Assert.Equal(SampleSetup.App + " setup", w.Title);
            Assert.True(Sta.Until(() => said.Count > 0), "the question was not said");
            _ = Sta.Until(() => said.Count > 1, TimeSpan.FromSeconds(1));
            Assert.Same(w.AHero, Assert.Single(said));
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });
}
