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
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell;
using Sgc.Shell.Design;
using static Sgc.Setup.Tests.SetupWindows;

namespace Sgc.Setup.Tests;

/// <summary>
/// The real setup window, drawn (DESIGN_SYSTEM.md sections 5, 10 and 12): every screen of every job with neutral sample words. The title
/// bar says the app's name and carries its mark, the picture stands above the words, the buttons sit in the footer inside the window, the
/// one primary button is the rightmost, and at the largest text size the footer stays in view while the page scrolls. With
/// <c>SGC_LOOKS_DIR</c> set to a folder each screen is written there as <c>setup-{step}-{job}-{set}.png</c> and <c>…-150.png</c>, in the
/// light, dark and high contrast sets; otherwise nothing is written.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SetupWindowTests
{
    /// <summary>A screen reader says what a control is for: nothing that can be used, and no progress bar, is left without a name (the walk
    /// is over the automation peers it is given).</summary>
    [Fact]
    public void EveryControlOnEveryScreenHasANameForAScreenReader() => Sta.Run(() =>
    {
        List<string> unnamed = [];
        int bars = 0;
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
        {
            SetupWindow w = Shown(step, job, refusal);
            Walk($"{step} {job} {refusal}", UIElementAutomationPeer.CreatePeerForElement(w));
            w.Close();
        }
        Assert.True(bars > 0, "no progress bar was walked: the working screens were not built");
        Assert.True(unnamed.Count == 0, "controls with no name:\n" + string.Join("\n", unnamed));

        void Walk(string screen, AutomationPeer peer)
        {
            AutomationControlType type = peer.GetAutomationControlType();
            if (type == AutomationControlType.ScrollBar) { return; }   // Windows names a scroll bar and its parts itself, from their type
            if (type == AutomationControlType.ProgressBar) { bars++; }
            if ((type == AutomationControlType.ProgressBar || peer.IsKeyboardFocusable()) && string.IsNullOrWhiteSpace(peer.GetName()))
            {
                unnamed.Add(screen + ": " + type);
            }
            foreach (AutomationPeer child in peer.GetChildren() ?? []) { Walk(screen, child); }
        }
    });

    /// <summary>The button that starts a job wears the UAC shield (DESIGN_SYSTEM.md section 10): Windows asks for permission the moment it
    /// is pressed. The label stays its content and its spoken name; no other button wears one.</summary>
    [Fact]
    public void OnlyTheButtonThatStartsAJobWearsTheShieldAndItsNameIsUnchanged() => Sta.Run(() =>
    {
        bool shieldAvailable = UacShield.Picture is not null;
        int shielded = 0;
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
        {
            SetupScreen screen = SetupScreens.For(step, job, refusal, Words, 1603, programThere: refusal == SetupRefusal.NewerInstalled);
            SetupWindow w = Shown(step, job, refusal);
            try
            {
                foreach ((Button button, SetupButton what) in new[] { (w.APrimary, screen.Primary), (w.ASecondary, screen.Secondary) })
                {
                    bool shouldWear = shieldAvailable && what == SetupButton.Go;
                    Assert.True(shouldWear == (button.ContentTemplate is not null),
                        $"{step} {job} {refusal}: {what} button, shield expected {shouldWear}");
                    if (what == SetupButton.None) { continue; }
                    Assert.Equal(screen.Label(what, Words), button.Content);
                    Assert.Equal(screen.Label(what, Words), UIElementAutomationPeer.CreatePeerForElement(button).GetName());
                    if (shouldWear) { shielded++; }
                }
            }
            finally
            {
                w.MayClose = true;
                w.Close();
            }
        }
        if (shieldAvailable) { Assert.True(shielded > 0, "no button wore the shield"); }
    });

    [Fact]
    public void AnAppsOwnPictureStandsInTheRingsPlaceNoHigherThanItMayBe() => Sta.Run(() =>
    {
        Border picture = new() { MaxHeight = 110 };
        SetupWindow w = new(Facts with { Picture = () => picture });
        w.Present(SetupScreens.For(SetupStep.Done, SetupJob.Install, SetupRefusal.None, Words));
        Looks.ShowOutOfSight(w);
        try
        {
            Looks.Settle(w);
            Assert.False(w.APicture.IsVisible);
            Assert.InRange(picture.ActualHeight, 46, 110);
            Assert.Equal(((FrameworkElement)w.AScroll.Parent).ActualWidth, picture.ActualWidth, 0.5);
            Assert.Equal(0, w.AScroll.ScrollableHeight);
            Assert.True(Box(w, picture).Bottom <= Box(w, w.AHero).Top);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(SetupStep.Ready, SetupJob.Install)]
    [InlineData(SetupStep.Working, SetupJob.Install)]
    [InlineData(SetupStep.Done, SetupJob.Install)]
    [InlineData(SetupStep.Ready, SetupJob.Remove)]
    [InlineData(SetupStep.Failed, SetupJob.Update)]
    public void TheWordsStandStraightUnderAnAppsOwnPicture(SetupStep step, SetupJob job) => Sta.Run(() =>
    {
        Border picture = new() { MinHeight = 56, MaxHeight = 156 };
        SetupWindow w = new(Facts with { Picture = () => picture });
        w.Present(SetupScreens.For(step, job, SetupRefusal.None, Words));
        Looks.ShowOutOfSight(w);
        try
        {
            Looks.Settle(w);
            Assert.Equal(Box(w, picture).Bottom + 8, Box(w, w.AHero).Top, 1.0);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(true, 1, true)]
    [InlineData(true, 2, false)]
    [InlineData(false, 1, false)]
    public void OneSentenceAloneIsTheLineUnderAnAppsOwnPicture(bool own, int sentences, bool isLine) => Sta.Run(() =>
    {
        string[] facts = [.. Enumerable.Range(1, sentences).Select(n => $"It shows thing {n}.")];
        SetupWords words = Words with { Install = Words.Install with { Line = "", Facts = facts } };
        SetupOptions options = SampleSetup.Options;
        SetupWindow w = new(Facts with { Words = words, Options = options, Picture = own ? static () => new Border() : null });
        w.Offer([.. options.Choices.Select(_ => true)]);
        w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, words));
        Looks.ShowOutOfSight(w);
        try
        {
            Looks.Settle(w);
            Assert.Equal(isLine ? facts[0] : "", w.ALine.Text);
            Assert.Equal(!isLine, w.ASaid.IsVisible);
            w.AOptions.IsOpen = true;
            Looks.Settle(w);
            Assert.Equal(isLine, w.ALineSaid.IsVisible);
            Assert.Equal(!isLine, w.ASaid.IsVisible);
            string heard = UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName();
            Assert.All(facts, fact => Assert.Equal(2, heard.Split([fact], StringSplitOptions.None).Length));
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTitleBarHasThePicturesColourUntilThePictureIsScrolledOff(bool own) => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(225);   // the page is long, however far Learn more has opened
        SetupWindow w = new(Facts with { Picture = own ? static () => new Border { MinHeight = 56, MaxHeight = 160 } : null });
        w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));
        Looks.ShowOutOfSight(w);
        try
        {
            WindowBar bar = WindowBar.GetBar(w)!;
            bool Has(string token) => ((SolidColorBrush)w.FindResource("Brand." + token)).Color == ((SolidColorBrush)bar.Background).Color;
            w.AMore.IsOpen = true;
            Looks.Settle(w);
            Assert.True(w.AScroll.ScrollableHeight > w.APictureRow.ActualHeight);
            Assert.Equal((true, false), (Has("TitleBarSky"), Has("TitleBar")));
            w.AScroll.ScrollToBottom();
            Looks.Settle(w);
            Assert.Equal((own, !own, !own), (Has("TitleBarSky"), Has("TitleBar"), WindowBar.GetScrolled(w)));
            w.AScroll.ScrollToTop();
            Looks.Settle(w);
            Assert.Equal((true, false), (Has("TitleBarSky"), WindowBar.GetScrolled(w)));
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void AnAppsOwnPictureIsNeverScrolledOutOfViewInPart() => Sta.Run(() =>
    {
        Border picture = new() { MinHeight = 56, MaxHeight = 160 };
        SetupWindow w = new(Facts with { Picture = () => picture });
        w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));
        Looks.ShowOutOfSight(w);
        try
        {
            w.Height = 300;   // less than the words want
            w.AMore.IsOpen = true;
            Looks.Settle(w);
            Assert.True(w.AScroll.ScrollableHeight > 0);
            Assert.Equal(56, picture.ActualHeight, 0.5);
            w.AScroll.ScrollToBottom();
            Looks.Settle(w);
            Assert.Equal(Box(w, picture).Bottom, Box(w, w.AScroll).Top, 0.5);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void TheAppsPictureHearsWhenTheAppIsInstalled() => Sta.Run(() =>
    {
        List<bool> heard = [];
        Border picture = new();
        SetupWindow w = new(Facts with
        {
            Picture = () => picture,
            PictureInstalled = (told, installed) => { Assert.Same(picture, told); heard.Add(installed); },
        });
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            heard.Clear();
            Show(SetupStep.Ready, job);
            Show(SetupStep.Working, job);
            Show(SetupStep.Failed, job);
            Show(SetupStep.Done, job, restart: true);
            Assert.Empty(heard);
            Show(SetupStep.Done, job);
            Show(SetupStep.Done, job);
            Show(SetupStep.Ready, SetupJob.Remove);
            Show(SetupStep.Done, SetupJob.Remove);
            Assert.Equal([true, false], heard);
        }
        w.MayClose = true;
        w.Close();

        void Show(SetupStep step, SetupJob job, bool restart = false) =>
            w.Present(SetupScreens.For(step, job, SetupRefusal.None, Words, restartRequired: restart));
    });

    [Fact]
    public void TheRingAndTheAppsOwnPictureFillAsTheBarDoesButNotForARemoval() => Sta.Run(() =>
    {
        List<double> heard = [];
        SetupWindow w = new(Facts with { Picture = () => new Border(), PictureProgress = (_, part) => heard.Add(part) });
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
        {
            heard.Clear();
            Show(SetupStep.Ready, job);
            w.Progress(90);   // nothing runs yet
            Show(SetupStep.Working, job);
            w.Progress(40);
            Assert.Equal(job == SetupJob.Remove ? RingState.Off : RingState.Filling, w.APicture.State);
            if (job != SetupJob.Remove) { Assert.Equal(0.4, w.APicture.Fill); }
            w.Progress(120);
            Show(SetupStep.Done, job);
            Assert.Equal(job == SetupJob.Remove ? [] : [0, 0.4, 1], heard);
        }
        w.MayClose = true;
        w.Close();

        void Show(SetupStep step, SetupJob job) => w.Present(SetupScreens.For(step, job, SetupRefusal.None, Words));
    });

    [Fact]
    public void APictureThatCannotBeMadeLeavesTheRing() => Sta.Run(() =>
    {
        SetupWindow w = new(Facts with { Picture = () => throw new InvalidOperationException() });
        Assert.Equal(Visibility.Visible, w.APicture.Visibility);
        w.MayClose = true;
        w.Close();
    });

    /// <summary>One size for every page, wider from 150% text, and never taller than the screen:
    /// the window does not jump from page to page.</summary>
    [Theory]
    [InlineData(100, 420, 440)]
    [InlineData(149, 420, 0)]
    [InlineData(150, 630, 0)]
    [InlineData(225, 630, 0)]
    public void EveryPageIsTheSameSize(int text, double width, double height) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        HashSet<Size> sizes = [];
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
        {
            SetupWindow w = Shown(step, job, refusal);
            try
            {
                _ = sizes.Add(new Size(w.ActualWidth, w.ActualHeight));
                if (text == 100) { Assert.True(w.AScroll.ScrollableHeight < 0.5, $"{step} {job} {refusal} scrolls at normal text"); }
                Assert.True(w.APicture.ActualHeight >= 45.5, $"{step} {job} {refusal}: the picture is only {w.APicture.ActualHeight} high");
            }
            finally
            {
                w.MayClose = true;
                w.Close();
            }
        }
        Size one = Assert.Single(sizes);
        Assert.Equal(width, one.Width);
        if (height > 0) { Assert.Equal(height, one.Height); }
    });

    /// <summary>An app's drawing that fails leaves the ring alone in the picture: the window is there, and says what it says.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACraftThatCannotBeDrawnCostsThePictureOnly(bool throws) => Sta.Run(() =>
    {
        SetupWindow w = new(Facts with { Craft = _ => throws
            ? throw new InvalidOperationException("the drawing was made to fail")
            : null! });
        try
        {
            Looks.ShowOutOfSight(w);
            w.UpdateLayout();
            _ = Looks.Picture(w, 1, Colors.White);
            Assert.True(w.AHero.IsVisible);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Remove)]
    public void TheWorkingBarStandsUnderTheStepFromMarginToMargin(SetupJob job) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Working, job, SetupRefusal.None);
        try
        {
            ProgressBar bar = Assert.IsType<ProgressBar>(w.FindName("ABar"));
            Rect hero = Box(w, w.AHero), step = Box(w, w.AStep), line = Box(w, bar);
            Assert.True(step.Top >= hero.Bottom + 3.5, $"the step at {step} is on the statement at {hero}");
            Assert.Equal(16, line.Top - step.Bottom, 1.0);
            Assert.True(line.Left >= 28 && Looks.ClientSize(w).Width - line.Right >= 28, $"the bar runs from {line.Left} to {line.Right}");
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [MemberData(nameof(Screens), MemberType = typeof(SetupWindows))]
    public void EveryScreenHasTheTitleBarTheStatementAndItsButtonsInTheFooterInsideTheWindow(SetupStep step, SetupJob job,
        SetupRefusal refusal) => Sta.Run(() =>
    {
        SetupWindow w = Shown(step, job, refusal);
        try
        {
            string name = SampleSetup.App + " setup";
            Assert.Equal(w.Screen.WithoutShape ? name : $"{w.AHero.Headline} - {name}", w.Title);
            WindowBar bar = Assert.IsType<WindowBar>(WindowBar.GetBar(w));
            Assert.Contains(Tree.Descendants<TextBlock>(bar), t => t.Text == name);
            Assert.Contains(Tree.Descendants<Image>(bar), i => i.Source is not null);   // the app's mark
            // the ring fills with the bar and is lit once the app is there. The craft stays on the ground: the app is not at work
            RingState ring = w.Screen.IsInstalled ? RingState.Whole
                : step == SetupStep.Working && job != SetupJob.Remove ? RingState.Filling
                : RingState.Off;
            Assert.Equal(ring, w.APicture.State);
            Assert.True(w.APicture.IsVisible && w.APicture.Craft is not null);
            Assert.False(string.IsNullOrWhiteSpace(w.AHero.Headline));
            // no shape before a question or while work goes on, a state's shape otherwise
            Assert.Equal(step is SetupStep.Checking or SetupStep.Ready or SetupStep.Working, w.AHero.Checking);
            // what a screen reader hears as the state is the setup's own words, never an app's "Working" or "Not helping right now"
            Assert.False(string.IsNullOrWhiteSpace(w.AHero.Status));
            Assert.Equal(w.AHero.Status, UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetItemStatus());
            Size client = Looks.ClientSize(w);
            Button[] shown = [.. new[] { w.ADanger, w.ASecondary, w.APrimary }.Where(b => b.Visibility == Visibility.Visible)];
            Assert.NotEmpty(shown);
            foreach (Button b in shown)
            {
                Rect box = Box(w, b);
                Assert.True(box.Left >= 0 && box.Right <= client.Width + 0.5 && box.Bottom <= client.Height + 0.5,
                    $"{step} {job}: \"{b.Content}\" is not inside the window ({box}, client {client})");
                // DesiredSize holds the margin too
                Assert.True(b.ActualWidth + b.Margin.Left + b.Margin.Right + 0.5 >= b.DesiredSize.Width,
                     $"{step} {job}: \"{b.Content}\" is cut off");
            }
            // everything on the page is centred under the centred statement: the links by their row, the line, the facts and the step by
            // their text. What is agreed to before an install is whole sentences, read from the left
            double middle = (Box(w, w.AHero).Left + Box(w, w.AHero).Right) / 2;
            Button[] links = [.. new Button[] { w.AMore, w.AOptions, w.ALicence, w.APrivacy }.Where(b => b.IsVisible)];
            if (links.Length > 0)
            {
                double from = links.Min(b => Box(w, b).Left), to = links.Max(b => Box(w, b).Right);
                Assert.True(Math.Abs(((from + to) / 2) - middle) <= 1,
                    $"{step} {job}: the links are not centred under the statement ({from} to {to}, middle {middle})");
            }
            Assert.Equal(TextAlignment.Center, w.ALine.TextAlignment);
            Assert.Equal(TextAlignment.Center, w.AStep.TextAlignment);
            foreach (TextBlock fact in Tree.Descendants<TextBlock>(w.AFacts))
            {
                Assert.Equal(step == SetupStep.Ready && job == SetupJob.Install ? TextAlignment.Left : TextAlignment.Center,
                    fact.TextAlignment);
            }
            // a screen with something to decide or open has its one primary button, rightmost;
            // while it checks or works there is only Cancel
            bool decides = step is not (SetupStep.Checking or SetupStep.Working);
            Assert.Equal(decides ? Visibility.Visible : Visibility.Collapsed, w.APrimary.Visibility);
            Assert.Equal(decides ? 1 : 0, WindowRules.MainButtons(w).Count);
            Button rightmost = decides ? w.APrimary : w.ASecondary;
            Assert.Equal(shown.Max(b => Box(w, b).Right), Box(w, rightmost).Right);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    [InlineData(SetupJob.Remove)]
    public void TheButtonThatStartsAJobSaysWhatComesNextAndTheShortRemoveIsHeardWithTheAppsName(SetupJob job) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, job, SetupRefusal.None);
        try
        {
            // removal is never the primary button: on its question Remove sits beside Cancel
            Button go = job == SetupJob.Remove ? w.ASecondary : w.APrimary;
            Assert.Equal(Words.GoHelp, AutomationProperties.GetHelpText(go));
            foreach (Button other in new[] { w.APrimary, w.ASecondary, w.ADanger }.Where(b => b != go))
            {
                Assert.Equal(string.Empty, AutomationProperties.GetHelpText(other));
            }
            if (w.ADanger.Visibility == Visibility.Visible)
            {
                Assert.Equal("Remove…", w.ADanger.Content);
                Assert.Equal("Remove Sample App…", AutomationProperties.GetName(w.ADanger));
            }
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    // the statement is what a screen reader is told of a page,
    // so its name carries what the page says beneath it, and that is heard there only
    [Theory]
    [InlineData(SetupStep.Ready, SetupJob.Install)]
    [InlineData(SetupStep.Done, SetupJob.Install)]
    public void TheStatementsNameSaysThePagesFactsAndTheyAreHeardOnce(SetupStep step, SetupJob job) => Sta.Run(() =>
    {
        SetupWindow w = ShownWithFacts(step, job);
        try
        {
            Assert.NotEmpty(w.Screen.Page.Facts);
            string said = UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName();
            List<string> walked = Walked(UIElementAutomationPeer.CreatePeerForElement(w));
            Assert.Contains(said, walked);
            foreach (string fact in w.Screen.Page.Facts)
            {
                Assert.Contains(fact, said, StringComparison.Ordinal);
                Assert.DoesNotContain(fact, walked);
            }
            Assert.DoesNotContain("..", said, StringComparison.Ordinal);
            // and pointing at the lines finds the statement, not an unnamed group
            Point middle = w.AFacts.PointToScreen(new Point(w.AFacts.ActualWidth / 2, w.AFacts.ActualHeight / 2));
            Assert.Same(UIElementAutomationPeer.CreatePeerForElement(w.AHero),
                UIElementAutomationPeer.CreatePeerForElement(w.ASaid).GetPeerFromPoint(middle));
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void RemoveWearsTheQuietDangerLookOnTheRemovalQuestionOnly() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None);
        try
        {
            Assert.Same(w.FindResource("Brand.Style.Button.QuietDanger"), w.ASecondary.Style);
            Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.APrimary.Style);   // Cancel, the safe choice
            // the same window goes on to other screens: the button that stands there next is a plain one again
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Remove, SetupRefusal.None, Words, 0));
            Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.ASecondary.Style);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Repair, SetupRefusal.None, Words, 0));
            Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.ASecondary.Style);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });
}
