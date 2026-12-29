// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests;

/// <summary>The progress window an app shows while its elevated helper works. Built, never shown.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ProgressWindowTests
{
    [Fact]
    public void ItStartsWaitingForApprovalWithNoCloseButton() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        Assert.Equal("Waiting for Windows' approval…", w.ASay.Text);
        Assert.Equal(0, w.ABar.Value);
        Assert.Equal(Visibility.Collapsed, w.AClose.Visibility);
        w.Close();
    });

    private static ProgressWindow Waiting(ManualClock clock, List<UIElement> said)
    {
        var w = new ProgressWindow("Sample App") { Clock = clock };
        // shown: Windows' question is being asked, and the wait starts
        Looks.ShowOutOfSight(w);
        Assert.Equal(1, clock.Set);
        Assert.Equal(Visibility.Collapsed, w.AHint.Visibility);
        Assert.DoesNotContain(w.AHint, said);
        return w;
    }

    [Fact]
    public void AfterALongWaitItSaysOnceWhereWindowsQuestionIsAndKeepsItsLine() => Sta.Run(() =>
    {
        ManualClock clock = new();
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            var w = Waiting(clock, said);
            clock.Advance(ElevatedProgressModel.WaitingHintAfter - TimeSpan.FromMilliseconds(100));
            Looks.Settle(w);
            Assert.Equal(Visibility.Collapsed, w.AHint.Visibility);         // not yet
            clock.Advance(TimeSpan.FromMilliseconds(100));
            Looks.Settle(w);
            Assert.Equal(Visibility.Visible, w.AHint.Visibility);
            Assert.Equal("Not seeing Windows' question? Click the shield on the taskbar.", w.AHint.Text);
            Assert.Equal("Waiting for Windows' approval…", w.ASay.Text);   // the line stays; the hint is under it, quieter
            Assert.Equal(0, w.ABar.Value);
            clock.Advance(TimeSpan.FromMinutes(5));
            Looks.Settle(w);
            Assert.Single(said, e => ReferenceEquals(e, w.AHint));           // told once, never again
            Assert.Equal(0, clock.Set);
            int before = said.Count;
            w.Step(ElevatedProgress.Approved);                               // answered: it goes, with nothing said
            Looks.Settle(w);
            Assert.Equal(Visibility.Collapsed, w.AHint.Visibility);
            Assert.Equal("Waiting for Windows' approval…", w.ASay.Text);   // and the line stays until the first step
            Assert.Equal(before, said.Count);
            w.Close();
        }
    });

    [Fact]
    public void AnAnswerBeforeTheWaitRunsOutMeansTheHintNeverShows() => Sta.Run(() =>
    {
        ManualClock clock = new();
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            var w = Waiting(clock, said);
            clock.Advance(TimeSpan.FromSeconds(3));
            w.Step(ElevatedProgress.Approved);
            Assert.Equal(0, clock.Set);                                       // the wait is stopped
            clock.Advance(TimeSpan.FromMinutes(1));
            Looks.Settle(w);
            Assert.Equal(Visibility.Collapsed, w.AHint.Visibility);
            Assert.DoesNotContain(w.AHint, said);
            w.Close();
        }
    });

    [Fact]
    public void AStepOrTheEndTakesTheHintAwayAndClosingStopsTheWait() => Sta.Run(() =>
    {
        ManualClock clock = new();
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            var stepped = Waiting(clock, said);
            clock.Advance(ElevatedProgressModel.WaitingHintAfter);
            Looks.Settle(stepped);
            Assert.True(stepped.AHint.IsVisible);
            // a helper that never reported the yes still takes the hint away
            stepped.Step(new ElevatedProgress(1, 3, "Checking"));
            Assert.Equal(Visibility.Collapsed, stepped.AHint.Visibility);
            Assert.Equal("Checking…", stepped.ASay.Text);
            stepped.Close();

            ManualClock endClock = new();
            var ended = Waiting(endClock, said);
            ended.End(new ElevatedResult(false, ElevatedLauncher.NothingChanged, true));
            Assert.Equal(0, endClock.Set);
            endClock.Advance(TimeSpan.FromMinutes(1));
            Looks.Settle(ended);
            Assert.Equal(Visibility.Collapsed, ended.AHint.Visibility);       // a finished window never points to a question
            Assert.DoesNotContain(ended.AHint, said);
            ended.Close();

            ManualClock closeClock = new();
            var closed = Waiting(closeClock, said);
            closed.Close();
            Assert.Equal(0, closeClock.Set);
        }
    });

    [Fact]
    public void ItShowsEachStepAndHowFarAlong() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        w.Step(new ElevatedProgress(2, 4, "Setting the speed limit"));
        Assert.Equal("Setting the speed limit…", w.ASay.Text);
        Assert.Equal(0.25, w.ABar.Value);
        Assert.Equal(Visibility.Collapsed, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void TheWindowIsTitledWithTheAppsNameWhenItIsGivenOne() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Sample App");
        Assert.Equal("Sample App", w.Title);   // not just "Working": whose window is it
        w.Close();
        var plain = new ProgressWindow();
        Assert.Equal("Working", plain.Title);
        plain.Close();
        Assert.Throws<ArgumentException>(() => new ProgressWindow(" "));
    });

    [Fact]
    public void WhenDoneTheBarIsFullAndCloseAppears() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        w.Step(new ElevatedProgress(1, 2, "First"));
        w.End(new ElevatedResult(true, null, false));
        Assert.Equal("Done.", w.ASay.Text);
        Assert.Equal(1, w.ABar.Value);
        Assert.Equal(Visibility.Visible, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void WhatIsStillToBeLookedAtStandsBesideWhatIsDoneWithTheWarningsShape() => Sta.Run(() =>
    {
        const string note = "Port 9001 is not open over IPv6 on this PC.";
        ProgressWindow w = new() { Headlines = new ProgressHeadlines("The settings are saved", "The settings were not saved") };
        w.End(new ElevatedResult(true, null, false), note: note);
        Assert.Equal((SummaryLevel.Warning, "The settings are saved", note), (w.AHero.Level, w.AHero.Headline, w.AHero.Line));
        w.Close();

        ProgressWindow plain = new();
        plain.End(new ElevatedResult(true, null, false), note: " ");
        Assert.Equal((SummaryLevel.Good, string.Empty), (plain.AHero.Level, plain.AHero.Line));
        plain.Close();

        ProgressWindow failed = new();
        // the reason says it of a run that did not finish
        failed.End(new ElevatedResult(false, ElevatedRunner.PutBack, true), note: note);
        Assert.Equal((SummaryLevel.Problem, ElevatedRunner.PutBack), (failed.AHero.Level, failed.AHero.Line));
        failed.Close();
    });

    [Fact]
    public void WhatStopsSomethingEndsWithItsOwnShapeAndLine() => Sta.Run(() =>
    {
        ProgressHeadlines stops = new("Sharing has stopped", "Sharing did not stop") { DoneLevel = SummaryLevel.Paused, DoneLine = "Start it again here." };
        ProgressWindow w = new() { Headlines = stops };
        w.End(new ElevatedResult(true, null, false));
        Assert.Equal((SummaryLevel.Paused, "Start it again here."), (w.AHero.Level, w.AHero.Line));
        w.Close();

        ProgressWindow failed = new() { Headlines = stops };
        failed.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal((SummaryLevel.Problem, ElevatedRunner.PutBack), (failed.AHero.Level, failed.AHero.Line));
        failed.Close();
    });

    [Fact]
    public void WhenFailedTheReasonShowsTheBarStaysAndCloseAppears() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        w.Step(new ElevatedProgress(3, 4, "Third"));
        w.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal(ElevatedRunner.PutBack, w.AHero.Line);
        Assert.Equal(0.5, w.ABar.Value);
        Assert.Equal(Visibility.Visible, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void TheTitleFollowsTheRunSoAFinishedWindowIsNotCalledWorking() => Sta.Run(() =>
    {
        var done = new ProgressWindow();
        Assert.Equal("Working", done.Title);
        done.Step(new ElevatedProgress(1, 2, "First"));
        Assert.Equal("Working", done.Title);   // still running
        done.End(new ElevatedResult(true, null, false));
        Assert.Equal(ProgressWindow.DoneTitle, done.Title);
        done.Close();

        var failed = new ProgressWindow();
        failed.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal(ProgressWindow.FailedTitle, failed.Title);
        failed.Close();

        var named = new ProgressWindow("Sample App");
        Assert.Equal("Sample App", named.Title);
        named.End(new ElevatedResult(true, null, false));
        Assert.Equal("Sample App: Done", named.Title);   // still says whose window it is
        named.Close();
        var namedFailed = new ProgressWindow("Sample App");
        namedFailed.End(new ElevatedResult(false, "No.", false));
        Assert.Equal("Sample App: It did not finish", namedFailed.Title);
        namedFailed.Close();
    });

    [Fact]
    public void AJobsHeadlinesNameWhatWasDoneOrNotInTheStatementAndTheTitle() => Sta.Run(() =>
    {
        ProgressHeadlines job = new("Sharing has started", "Sharing did not start");
        var done = new ProgressWindow("Sample App") { Headlines = job };
        done.End(new ElevatedResult(true, null, false));
        Assert.Equal("Sharing has started", done.AHero.Headline);
        Assert.Equal("Sample App: Sharing has started", done.Title);
        Assert.Equal(ProgressWindow.FinishedStatus, done.AHero.Status);   // a screen reader still hears that it ended
        done.Close();

        var failed = new ProgressWindow("Sample App") { Headlines = job };
        failed.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal("Sharing did not start", failed.AHero.Headline);
        Assert.Equal("Sample App: Sharing did not start", failed.Title);
        Assert.Equal(ElevatedRunner.PutBack, failed.AHero.Line);          // the reason and its next step are still under it
        failed.Close();

        var plain = new ProgressWindow();
        Assert.Same(ProgressHeadlines.Plain, plain.Headlines);              // an app that names no job keeps the plain pair
        Assert.Equal((ProgressWindow.DoneTitle, ProgressWindow.FailedTitle),
            (ProgressHeadlines.Plain.Done, ProgressHeadlines.Plain.Failed));
        Assert.Throws<ArgumentNullException>(() => plain.Headlines = null!);
        plain.Close();
        Assert.Throws<ArgumentException>(() => new ProgressHeadlines(" ", "Not done"));
        Assert.Throws<ArgumentException>(() => new ProgressHeadlines("Done", ""));
    });

    // ---- the family's look ----

    private static Style Resolved(FrameworkElement owner, string key) => (Style)owner.FindResource(key);

    [Fact]
    public void WhileItWorksItShowsTheStepInTheSubtitleStyleAndAHairlineBarAndNothingElse() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Sample App");
        w.Step(new ElevatedProgress(2, 4, "Setting the speed limit"));
        Looks.ShowOutOfSight(w);
        Assert.Same(Resolved(w, "Brand.Style.Window"), w.Style);
        Assert.Same(Resolved(w, "Brand.Style.Text.Subtitle"), w.ASay.Style);
        Assert.Same(Resolved(w, "Brand.Style.ProgressBar"), w.ABar.Style);   // the hairline fills as the work goes
        Assert.Equal(Visibility.Collapsed, w.AHero.Visibility);              // the statement is for the end
        Assert.Equal(Visibility.Collapsed, w.AFooter.Visibility);            // and nothing to press until it ends
        Assert.False(w.AClose.IsVisible || w.AFix.IsVisible);
        Assert.True(w.ABar.IsVisible && w.ASay.IsVisible);
        w.Close();
    });

    [Fact]
    public void WhenDoneItShowsTheCircleAndDoneAndCloseAndNoBarOrSentence() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Sample App");
        w.Step(new ElevatedProgress(2, 4, "Setting the speed limit"));
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(true, null, false));
        Assert.Equal(Visibility.Visible, w.AHero.Visibility);
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);
        Assert.Equal("Done", w.AHero.Headline);
        Assert.Equal(string.Empty, w.AHero.Line);                           // one statement, nothing under it
        Assert.False(w.ABar.IsVisible);
        Assert.False(w.ASay.IsVisible);                                      // "Done." is said once, by the statement
        Assert.Equal(ElevatedProgressModel.DoneSentence, w.ASay.Text);       // the sentence is still the window's text, for what reads it
        Assert.True(w.AFooter.IsVisible && w.AClose.IsVisible);
        Assert.Same(Resolved(w, "Brand.Style.Button.Primary"), w.AClose.Style);   // Close on its own is the one expected choice
        w.Close();
    });

    [Fact]
    public void WhenNotFinishedItShowsTheDiamondAndTheReasonAsTheStatementsLineAndCloseAndNoBar() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Sample App");
        w.Step(new ElevatedProgress(3, 4, "Third"));
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal(Visibility.Visible, w.AHero.Visibility);
        Assert.Equal(SummaryLevel.Problem, w.AHero.Level);
        Assert.Equal("It did not finish", w.AHero.Headline);
        // the statement's own line, drawn as the main window's line under its headline is
        Assert.Equal(ElevatedRunner.PutBack, w.AHero.Line);
        Assert.False(w.ASay.IsVisible);                                      // one way to draw a headline and its line, in every window
        w.UpdateLayout();
        System.Windows.Controls.TextBlock line = w.ALine;
        Assert.True(line.IsVisible);
        Assert.Equal(StateLine.Together(ElevatedRunner.PutBack), line.Text);   // no word is left alone on its last line
        Assert.Equal(TextAlignment.Center, line.TextAlignment);
        // a long reason wraps under the statement, never runs off the window
        Assert.Equal(TextWrapping.Wrap, line.TextWrapping);
        Assert.False(w.ABar.IsVisible);
        Assert.True(w.AClose.IsVisible);
        Assert.Equal(0.5, w.ABar.Value);                                    // where it stopped, for anything that reads the bar
        w.Close();
    });

    [Fact]
    public void ARefusalWithAFixMakesTheFixTheMainButtonAndCloseTheQuietOne() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(false, "It did not work.", true),
            new ElevatedFix(ElevatedFixKind.GetInstaller, "https://example.test/"), _ => { });
        Assert.Same(Resolved(w, "Brand.Style.Button.Primary"), w.AFix.Style);
        Assert.Same(Resolved(w, "Brand.Style.Button.Secondary"), w.AClose.Style);
        Assert.True(w.AFix.IsVisible && w.AClose.IsVisible);
        var row = Assert.IsType<ButtonRow>(w.AFix.Parent);       // the buttons wrap when the text is large, never run off the window
        w.UpdateLayout();
        // the primary one is rightmost (DESIGN_SYSTEM section 5)
        Assert.True(row.Children.IndexOf(w.AClose) < row.Children.IndexOf(w.AFix));
        Assert.True(w.AFix.TranslatePoint(new Point(0, 0), row).X > w.AClose.TranslatePoint(new Point(0, 0), row).X);
        w.Close();
    });

    [Fact]
    public void TheStateIsToldToAScreenReaderInWordsWithTheReasonAfterIt() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(true, null, false));
        System.Windows.Automation.Peers.AutomationPeer done =
            System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHero);
        Assert.Equal("Done", done.GetName());
        // what ended: not "Working", which says the opposite of a window that has stopped
        Assert.Equal("Finished", done.GetItemStatus());
        w.Close();
        var failed = new ProgressWindow();
        Looks.ShowOutOfSight(failed);
        failed.End(new ElevatedResult(false, "It did not work.", true));
        System.Windows.Automation.Peers.AutomationPeer notDone =
            System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(failed.AHero);
        Assert.Equal("It did not finish. It did not work.", notDone.GetName());   // what it is, then why
        // the diamond is a picture: the state is said in words, and not as "Not working", which a person takes for the app being broken
        Assert.Equal("Not finished", notDone.GetItemStatus());
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite,
            System.Windows.Automation.AutomationProperties.GetLiveSetting(failed.AHero));
        failed.Close();
    });

    // ---- the end of a run is always told to a screen reader (the sentence is hidden on success,
    // and what is hidden is not in what a screen reader sees) ----

    /// <summary>Waits until what the window opened on was said, so that what is heard from here on is an ordinary step or end.</summary>
    private static void HearTheOpening(List<UIElement> heard)
    {
        Assert.True(Sta.Until(() => heard.Count == 1), "what the window opens on was not said");
        heard.Clear();
    }

    [Fact]
    public void TheEndOfASuccessfulRunIsAnnouncedOnceByTheStatementAfterItIsOnShow() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Sample App");
        Looks.ShowOutOfSight(w);
        w.Step(new ElevatedProgress(1, 2, "Setting the speed limit"));
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        HearTheOpening(heard);
        UIElement onShow = new System.Windows.Controls.Border();   // marks the moment the statement appears among what is heard
        w.AHero.IsVisibleChanged += (_, _) => heard.Add(onShow);
        w.End(new ElevatedResult(true, null, false));
        _ = Sta.Until(() => false, LiveRegion.OpeningStep + LiveRegion.OpeningStep);   // long enough for a second one to be heard
        Assert.Equal(1, heard.Count(e => ReferenceEquals(e, w.AHero)));          // told once, not never and not twice
        Assert.True(heard.IndexOf(onShow) >= 0 && heard.IndexOf(onShow) < heard.IndexOf(w.AHero),
            "announced before it was on show: an element that is not shown is not in what a screen reader sees");
        Assert.True(w.AHero.IsVisible);
        // and what it says is "Done"
        Assert.Equal("Done", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName());
        Assert.False(w.ALineSaid.IsVisible);                                        // done, and nothing under it
        w.Close();
    });

    [Fact]
    public void TheEndOfAFailedRunIsAnnouncedWithItsReasonAfterIt() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Sample App");
        Looks.ShowOutOfSight(w);
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        HearTheOpening(heard);
        w.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        _ = Sta.Until(() => false, LiveRegion.OpeningStep + LiveRegion.OpeningStep);
        Assert.Equal(1, heard.Count(e => ReferenceEquals(e, w.AHero)));      // what it is, then why, in one announcement
        Assert.Equal(0, heard.Count(e => ReferenceEquals(e, w.ASay)));       // the hidden sentence is not told as well
        Assert.Equal("It did not finish. " + ElevatedRunner.PutBack,
            System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName());
        w.Close();
    });

    [Fact]
    public void EachStepIsAnnouncedOnceAndNothingIsHeardTwiceWhenTheEndIsReportedAgain() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        Looks.ShowOutOfSight(w);
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            HearTheOpening(heard);
            w.Step(new ElevatedProgress(1, 3, "First"));
            w.Step(new ElevatedProgress(1, 3, "First"));      // the same again: nothing new to say
            w.Step(new ElevatedProgress(2, 3, "Second"));
            w.End(new ElevatedResult(true, null, false));
            w.End(new ElevatedResult(true, null, false));     // a second end changes nothing and says nothing
        }
        Assert.Equal(1, heard.Count(e => ReferenceEquals(e, w.AHero)));
        Assert.Equal(2, heard.Count(e => ReferenceEquals(e, w.ASay)));   // First, Second: the end is told by the statement, once
        w.Close();
    });

    [Fact]
    public void AStepThatComesAsTheWindowOpensIsSaidByTheOpeningAlone() => Sta.Run(() =>
    {
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        var w = new ProgressWindow();
        Looks.ShowOutOfSight(w);
        w.Step(new ElevatedProgress(1, 3, "First"));
        Assert.True(Sta.Until(() => heard.Count > 0));
        _ = Sta.Until(() => heard.Count > 1, LiveRegion.OpeningStep + LiveRegion.OpeningStep);
        Assert.Same(w.ASay, Assert.Single(heard));
        Assert.StartsWith("First", w.ASay.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void AWindowThatOpensOnItsEndTellsItOnce() => Sta.Run(() =>
    {
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        var w = new ProgressWindow();
        w.End(new ElevatedResult(true, null, false));
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => heard.Count > 0));
        _ = Sta.Until(() => heard.Count > 1, LiveRegion.OpeningStep + LiveRegion.OpeningStep);
        Assert.Same(w.AHero, Assert.Single(heard));
        w.Close();
    });

    [Fact]
    public void ARunThatEndsAsTheWindowOpensIsToldOnceByItsStatement() => Sta.Run(() =>
    {
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        var w = new ProgressWindow();
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(true, null, false));
        Assert.Empty(heard);                                      // not at once: in a new program nobody may be listening yet
        Assert.True(Sta.Until(() => heard.Count > 0));
        _ = Sta.Until(() => heard.Count > 1, LiveRegion.OpeningStep + LiveRegion.OpeningStep);
        Assert.Same(w.AHero, Assert.Single(heard));
        w.Close();
    });

    // ---- the title bar ----

    [Fact]
    public void TheTitleBarIsTheBrandsSurfaceWithItsTitleShownAndFollowsHighContrastWhileTheWindowIsOpen() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = BrandTitleBar.Watch(set);
        using IDisposable off = Contrast.Force(false);
        var w = new ProgressWindow("Sample App");
        int following;
        try
        {
            Looks.ShowOutOfSight(w);
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            int Last(int attribute) => set.Last(s => s.Window == handle && s.Attribute == attribute).Value;
            void Branded(string when)
            {
                bool dark = BrandTheme.Current == BrandMode.Dark;
                Assert.True(Sta.Until(() => Last(BrandTitleBar.AttributeCaptionColor) == (dark
                    ? BrandTitleBar.Surface
                    : BrandTitleBar.LightPage), TimeSpan.FromSeconds(5)), $"{when}: the title bar is not the brand's surface");
                // no band of its own: the title bar says whose window it is
                Assert.Equal(dark ? BrandTitleBar.Text : BrandTitleBar.LightText, Last(BrandTitleBar.AttributeTextColor));
                Assert.Equal(dark ? BrandTitleBar.Edge : BrandTitleBar.Default, Last(BrandTitleBar.AttributeBorderColor));
                // Windows' buttons for that surface
                Assert.Equal(dark ? 1 : 0, Last(BrandTitleBar.AttributeUseImmersiveDarkMode));
            }
            Branded("opened");
            following = BrandTheme.FollowerCount;
            // through Windows' real subscription (the one shared by everything that follows the look), as Windows' own message would
            System.Reflection.FieldInfo field = typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged),
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            Delegate mine = Assert.Single(((Delegate)field.GetValue(null)!).GetInvocationList(),
                d => d.Method.DeclaringType == typeof(BrandTheme));
            void Switched() =>
                _ = mine.DynamicInvoke(null, new System.ComponentModel.PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
            using (Contrast.Force(true))
            {
                Switched();
                Assert.True(Sta.Until(() => Last(BrandTitleBar.AttributeCaptionColor) == BrandTitleBar.Default, TimeSpan.FromSeconds(5)),
                    "the title bar was not given back to Windows");
                Assert.Equal(BrandTitleBar.Default, Last(BrandTitleBar.AttributeTextColor));
                Assert.Equal(BrandTitleBar.Default, Last(BrandTitleBar.AttributeBorderColor));
                // Windows' own title bar, light or dark as the contrast theme draws it
                Assert.Equal(0, Last(BrandTitleBar.AttributeUseImmersiveDarkMode));
            }
            Switched();   // and switched off again while it is still open
            Branded("high contrast switched off");
        }
        finally { w.Close(); }   // a failed check does not leave the window open, following Windows, for the tests after it
        Assert.Equal(following - 1, BrandTheme.FollowerCount);   // and it lets go when it closes
    });

    [Fact]
    public void HighContrastSwitchedOnBetweenMakingTheWindowAndShowingItIsWhatItsTitleBarShows() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = BrandTitleBar.Watch(set);
        using IDisposable off = Contrast.Force(false);
        var w = new ProgressWindow("Sample App");   // made in the brand's set
        try
        {
            // high contrast is switched on before the window is shown (the app makes it, then Windows' permission prompt comes first), with
            // no report reaching it yet
            using IDisposable on = Contrast.Force(true);
            Looks.ShowOutOfSight(w);
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            // Windows' own title bar, not the brand's
            Assert.Equal(BrandTitleBar.Default,
                set.Last(s => s.Window == handle && s.Attribute == BrandTitleBar.AttributeCaptionColor).Value);
            Assert.Equal(0, set.Last(s => s.Window == handle && s.Attribute == BrandTitleBar.AttributeUseImmersiveDarkMode).Value);
        }
        finally { w.Close(); }
    });

    [Fact]
    public void AWindowThatWearsALookOfItsOwnFollowsWindowsToDarkAndBackWhileItIsOpen() => Sta.Run(() =>
    {
        Func<BrandMode> was = BrandTheme.Reader;
        try
        {
            BrandMode now = BrandMode.Light;
            BrandTheme.Reader = () => now;
            var w = new ProgressWindow("Sample App");
            Looks.ShowOutOfSight(w);
            System.Windows.Media.Color Page() => Assert.IsType<System.Windows.Media.SolidColorBrush>(w.Background).Color;
            System.Windows.Media.Color light = Page();
            foreach (BrandMode mode in new[] { BrandMode.Dark, BrandMode.HighContrast, BrandMode.Light })
            {
                now = mode;
                BrandTheme.WindowsChanged();
                System.Windows.Media.Color expected =
                    Assert.IsType<System.Windows.Media.SolidColorBrush>(BrandTheme.Tokens(mode)["Brand.Window"]).Color;
                Assert.True(Sta.Until(() => Page() == expected, TimeSpan.FromSeconds(10)), $"{mode}: the body is {Page()}, not {expected}");
            }
            Assert.Equal(light, Page());
            w.Close();
        }
        finally { BrandTheme.Reader = was; }
    });

    // ---- a reason longer than the window's word budget sits behind a closed "Learn more" ----

    [Fact]
    public void AShortReasonIsShownWholeAndAnythingLongerSitsBehindAClosedLearnMore() => Sta.Run(() =>
    {
        var shortOne = new ProgressWindow();
        Looks.ShowOutOfSight(shortOne);
        shortOne.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal(ElevatedRunner.PutBack, shortOne.AHero.Line);
        Assert.False(shortOne.AMore.IsVisible);
        shortOne.Close();

        string whole = ElevatedLauncher.NotProtected;                 // 33 words
        var longOne = new ProgressWindow();
        Looks.ShowOutOfSight(longOne);
        longOne.End(new ElevatedResult(false, whole, true));
        // what matters most, true of every such reason, and the short line adds the next step
        Assert.StartsWith(ElevatedProgressModel.NothingChangedLine, longOne.AHero.Line);
        Assert.Equal("Nothing was changed. Install the app with its installer first.", longOne.AHero.Line);
        Assert.True(longOne.AMore.IsVisible);
        Assert.False(longOne.AMore.IsExpanded);
        Assert.False(longOne.AWhy.IsVisible);                           // closed: not on show
        Assert.Equal(whole, longOne.AWhy.Text);                         // and all of it is behind it
        // what Learn more opens is secondary text (DESIGN_SYSTEM section 3)
        Assert.Same(Resolved(longOne, "Brand.Style.Text.Secondary"), longOne.AWhy.Style);
        longOne.AMore.IsExpanded = true;
        longOne.UpdateLayout();
        Assert.True(longOne.AWhy.IsVisible);
        Assert.Equal(TextAlignment.Left, longOne.AWhy.TextAlignment);
        Assert.Equal(28, longOne.AWhy.TranslatePoint(default, longOne.AScroll).X, 0.5);
        longOne.Close();

        var partly = new ProgressWindow();
        partly.End(new ElevatedResult(false, ElevatedRunner.NotAllPutBack, false));
        // not every change was put back: the line says so and the next step, and it never says "nothing was changed"
        Assert.Equal("It may be only part done. Press the same button to try\u00A0again.", partly.AHero.Line);
        Assert.Equal(ElevatedRunner.NotAllPutBack, partly.AWhy.Text);
        partly.Close();
    });

    [Fact]
    public void AScreenReaderIsToldTheWholeReasonWhateverIsOnShow() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(false, ElevatedLauncher.NotProtected, true));
        Assert.Equal("Nothing was changed. Install the app with its installer first.", w.AHero.Line);
        // the whole reason, not the short line, after the statement
        Assert.Equal("It did not finish. " + ElevatedLauncher.NotProtected,
            System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName());
        w.Close();
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    public void AnAppWithoutTheFamilysLookGetsItInTheColoursWindowsAsksFor(BrandMode mode) => Sta.Run(() =>
    {
        // a test has no App.xaml, as Chappa'ai and MALP have none of the family's look yet
        Assert.Null(Application.Current?.TryFindResource("Brand.Style.Window"));
        using IDisposable forced = BrandTheme.Force(mode);
        var w = new ProgressWindow();
        System.Windows.Media.Color page = Assert.IsType<System.Windows.Media.SolidColorBrush>(w.Background).Color;
        Assert.Equal(Assert.IsType<System.Windows.Media.SolidColorBrush>(BrandTheme.Tokens(mode)["Brand.Window"]).Color, page);
        w.Close();
    });

    [Fact]
    public void TheTitleBarCloseIsGreyWhileHeldAndWorksOnceItEnds() => Sta.Run(() =>
    {
        var w = new ProgressWindow { HeldOpen = true };   // held before it is made, as a run does
        Looks.ShowOutOfSight(w);
        Assert.True(w.CloseCommandGreyed);
        w.Close();
        Assert.True(w.IsVisible);   // Alt+F4 and the title bar are refused too
        w.End(new ElevatedResult(true, null, false));
        Assert.False(w.CloseCommandGreyed);
        w.HeldOpen = false;
        Assert.False(w.CloseCommandGreyed);
        w.Close();
        var plain = new ProgressWindow();
        Looks.ShowOutOfSight(plain);
        Assert.False(plain.CloseCommandGreyed);   // a window not held closes as any other
        plain.Close();
    });

    [Fact]
    public void InHighContrastTheWindowIsWindowsOwnColoursNotTheBrands() => Sta.Run(() =>
    {
        using IDisposable high = Contrast.Force(true);
        var w = new ProgressWindow();
        w.End(new ElevatedResult(true, null, false));
        Looks.ShowOutOfSight(w);
        Assert.Equal(SystemColors.WindowColor, Assert.IsType<System.Windows.Media.SolidColorBrush>(w.Background).Color);
        w.Close();
    });

    [Fact]
    public void ALongReasonScrollsAndTheKeyboardCanReachItWhileCloseStaysInView() => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, 330));   // a small screen at high scaling
        var w = new ProgressWindow();
        w.End(new ElevatedResult(false, string.Join(' ', Enumerable.Repeat("It could not finish, so nothing was changed.", 14)), true));
        w.AMore.IsExpanded = true;   // closed, only a short line is on show, and that fits
        Looks.ShowOutOfSight(w);
        Assert.Equal(330, w.MaxHeight);                                        // the screen's, from the moment it is shown
        Assert.True(w.ActualHeight <= 330.5, $"{w.ActualHeight} tall on a screen 330 tall");
        Assert.True(w.AScroll.ScrollableHeight > 0);
        // Tab reaches the text, then the arrow and Page keys scroll it
        Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);
        Rect more = Looks.Placed(w.AMore, w.AScroll);
        Assert.Equal((28, 28), (more.Left, w.AScroll.ActualWidth - more.Right));   // the bar lies in the margin: nothing moves sideways
        Assert.True(w.AClose.TransformToAncestor(w).TransformBounds(new Rect(w.AClose.RenderSize)).Bottom <= w.RenderSize.Height + 0.5);
        w.Close();
    });
}
