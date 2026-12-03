// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests;

/// <summary>The progress window an app shows while its elevated helper works (issue #165). Built, never shown.</summary>
public sealed class ProgressWindowTests
{
    [Fact]
    public void ItStartsWaitingForApprovalWithNoCloseButton() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        Assert.Equal("Waiting for Windows' approval", w.ASay.Text);
        Assert.Equal(0, w.ABar.Value);
        Assert.Equal(Visibility.Collapsed, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void ItShowsEachStepAndHowFarAlong() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        w.Step(new ElevatedProgress(2, 4, "Setting the speed limit"));
        Assert.Equal("Setting the speed limit", w.ASay.Text);
        Assert.Equal(0.25, w.ABar.Value);
        Assert.Equal(Visibility.Collapsed, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void TheWindowIsTitledWithTheAppsNameWhenItIsGivenOne() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Puddle Jumper");
        Assert.Equal("Puddle Jumper", w.Title);   // not just "Working": whose window is it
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
    public void WhenFailedTheReasonShowsTheBarStaysAndCloseAppears() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        w.Step(new ElevatedProgress(3, 4, "Third"));
        w.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal(ElevatedRunner.PutBack, w.ASay.Text);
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

        var named = new ProgressWindow("Puddle Jumper");
        Assert.Equal("Puddle Jumper", named.Title);
        named.End(new ElevatedResult(true, null, false));
        Assert.Equal("Puddle Jumper: Done", named.Title);   // still says whose window it is
        named.Close();
        var namedFailed = new ProgressWindow("Puddle Jumper");
        namedFailed.End(new ElevatedResult(false, "No.", false));
        Assert.Equal("Puddle Jumper: It did not finish", namedFailed.Title);
        namedFailed.Close();
    });

    // ---- the family's look (issue #230) ----

    private static Style Resolved(FrameworkElement owner, string key) => (Style)owner.FindResource(key);

    [Fact]
    public void WhileItWorksItShowsTheStepInTheSubtitleStyleAndAHairlineBarAndNothingElse() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Puddle Jumper");
        w.Step(new ElevatedProgress(2, 4, "Setting the speed limit"));
        Looks.ShowOutOfSight(w);
        Assert.Same(Resolved(w, "Brand.Style.Window"), w.Style);
        Assert.Same(Resolved(w, "Brand.Style.Text.Subtitle"), w.ASay.Style);
        Assert.Same(Resolved(w, "Brand.Style.ProgressBar"), w.ABar.Style);   // the hairline fills as the work goes
        Assert.Equal(Visibility.Collapsed, w.AHero.Visibility);              // the emblem is for the end
        Assert.Equal(Visibility.Collapsed, w.AFooter.Visibility);            // and nothing to press until it ends
        Assert.False(w.AClose.IsVisible || w.AFix.IsVisible);
        Assert.True(w.ABar.IsVisible && w.ASay.IsVisible);
        w.Close();
    });

    [Fact]
    public void WhenDoneItShowsTheCircleAndDoneAndCloseAndNoBarOrSentence() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Puddle Jumper");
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
        Assert.Same(Resolved(w, "Brand.Style.Button.Secondary"), w.AClose.Style);
        w.Close();
    });

    [Fact]
    public void WhenNotFinishedItShowsTheDiamondAndTheReasonUnderItInBodyTextAndCloseAndNoBar() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Puddle Jumper");
        w.Step(new ElevatedProgress(3, 4, "Third"));
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal(Visibility.Visible, w.AHero.Visibility);
        Assert.Equal(SummaryLevel.Problem, w.AHero.Level);
        Assert.Equal("It did not finish", w.AHero.Headline);
        Assert.Equal(ElevatedRunner.PutBack, w.ASay.Text);
        Assert.True(w.ASay.IsVisible);
        Assert.Same(Resolved(w, "Brand.Style.Text.Body"), w.ASay.Style);     // a reason is read, not a step
        Assert.Equal(TextAlignment.Center, w.ASay.TextAlignment);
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
        w.End(new ElevatedResult(false, "It did not work.", true), new ElevatedFix(ElevatedFixKind.GetInstaller, "https://example.test/"), _ => { });
        Assert.Same(Resolved(w, "Brand.Style.Button.Primary"), w.AFix.Style);
        Assert.Same(Resolved(w, "Brand.Style.Button.Secondary"), w.AClose.Style);
        Assert.True(w.AFix.IsVisible && w.AClose.IsVisible);
        Assert.IsType<System.Windows.Controls.WrapPanel>(w.AFix.Parent);       // the buttons wrap when the text is large, never run off the window
        w.Close();
    });

    [Fact]
    public void TheStateIsToldToAScreenReaderInWordsAndTheSentenceIsStillAnAnnouncedLiveRegion() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(true, null, false));
        System.Windows.Automation.Peers.AutomationPeer done = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHero);
        Assert.Equal("Done", done.GetName());
        Assert.Equal("Working", done.GetItemStatus());
        w.Close();
        var failed = new ProgressWindow();
        Looks.ShowOutOfSight(failed);
        failed.End(new ElevatedResult(false, "It did not work.", true));
        System.Windows.Automation.Peers.AutomationPeer notDone = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(failed.AHero);
        Assert.Equal("It did not finish", notDone.GetName());
        Assert.Equal("Not working", notDone.GetItemStatus());   // the diamond is a picture: the level is said in words
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(failed.AHero));
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(failed.ASay));
        failed.Close();
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    public void AnAppWithoutTheFamilysLookGetsItInTheColoursWindowsAsksFor(BrandMode mode) => Sta.Run(() =>
    {
        Assert.Null(Application.Current?.TryFindResource("Brand.Style.Window"));   // a test has no App.xaml, as Midway and MALP have none of the family's look yet
        using IDisposable forced = BrandTheme.Force(mode);
        var w = new ProgressWindow();
        System.Windows.Media.Color page = Assert.IsType<System.Windows.Media.SolidColorBrush>(w.Background).Color;
        Assert.Equal(Assert.IsType<System.Windows.Media.SolidColorBrush>(BrandTheme.Tokens(mode)["Brand.Window"]).Color, page);
        w.Close();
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
        var w = new ProgressWindow();
        w.MaxHeight = 330;   // a small screen at high scaling
        w.End(new ElevatedResult(false, string.Join(' ', Enumerable.Repeat("It could not finish, so nothing was changed.", 14)), true));
        Looks.ShowOutOfSight(w);
        Assert.True(w.AScroll.ScrollableHeight > 0);
        Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);              // Tab reaches the text, then the arrow and Page keys scroll it
        Assert.True(w.AClose.TransformToAncestor(w).TransformBounds(new Rect(w.AClose.RenderSize)).Bottom <= w.RenderSize.Height + 0.5);
        w.Close();
    });
}
