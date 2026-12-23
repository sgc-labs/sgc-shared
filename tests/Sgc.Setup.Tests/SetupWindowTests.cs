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
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Setup.Tests;

/// <summary>
/// The real setup window, drawn (DESIGN_SYSTEM.md sections 5, 10 and 12): every screen of every job with neutral sample words. The band says the app's name
/// and carries its mark, the buttons sit in the footer inside the window, the one primary button is the rightmost, and at the largest text size the footer stays in view
/// while the page scrolls. With <c>SGC_LOOKS_DIR</c> set to a folder each screen is written there as <c>setup-{step}-{job}-{set}.png</c> and <c>…-150.png</c>, in the light,
/// dark and high contrast sets; otherwise nothing is written.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SetupWindowTests
{
    // the sample app's words and mark, and the list of screens, are SampleSetup's: the .NET Framework 4.8 run of this window uses the same (Net48RunTests)
    private static SetupWords Words => SampleSetup.Words;

    private static SetupFacts Facts => SampleSetup.Facts;

    /// <summary>Every screen the window can show: each step of each job, and every refusal.</summary>
    public static TheoryData<SetupStep, SetupJob, SetupRefusal> Screens()
    {
        TheoryData<SetupStep, SetupJob, SetupRefusal> all = [];
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens) { all.Add(step, job, refusal); }
        return all;
    }

    private static SetupWindow Shown(SetupStep step, SetupJob job, SetupRefusal refusal)
    {
        SetupWindow w = new(Facts);
        // the folder the real setup gives a finished install, update or repair (SetupApplication), so the pictures show the line that says where the app is
        string folder = step == SetupStep.Done && job != SetupJob.Remove ? Facts.InstallFolderIn(@"C:\Program Files\") : "";
        // a newer version installed is drawn with its program there, so the page offers to open it as the real setup does
        w.Present(SetupScreens.For(step, job, refusal, Words, 1603, programThere: refusal == SetupRefusal.NewerInstalled, installFolder: folder));
        if (step == SetupStep.Working) { w.Progress(40); w.Step(Words.Working[job].Line); }
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        return w;
    }

    /// <summary>A screen reader says what a control is for: nothing that can be used, and no progress bar, is left without a name (the walk is over the automation peers it is given).</summary>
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
            if ((type == AutomationControlType.ProgressBar || peer.IsKeyboardFocusable()) && string.IsNullOrWhiteSpace(peer.GetName())) { unnamed.Add(screen + ": " + type); }
            foreach (AutomationPeer child in peer.GetChildren() ?? []) { Walk(screen, child); }
        }
    });

    /// <summary>The button that starts a job wears the UAC shield (DESIGN_SYSTEM.md section 10): Windows asks for permission the moment it is pressed. The label stays its content and its spoken name; no other button wears one.</summary>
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
                    Assert.True(shouldWear == (button.ContentTemplate is not null), $"{step} {job} {refusal}: {what} button, shield expected {shouldWear}");
                    if (what == SetupButton.None) { continue; }
                    Assert.Equal(screen.Label(what, Words), button.Content);
                    Assert.Equal(screen.Label(what, Words), UIElementAutomationPeer.CreatePeerForElement(button).GetName());
                    if (shouldWear) { shielded++; }
                }
            }
            finally { w.MayClose = true; w.Close(); }
        }
        if (shieldAvailable) { Assert.True(shielded > 0, "no button wore the shield"); }
    });

    /// <summary>The privacy link reads as a link before anyone points at it: its words are underlined at rest (DESIGN_SYSTEM.md section 4).</summary>
    [Fact]
    public void ThePrivacyLinkIsUnderlinedAtRest() => Sta.Run(() =>
    {
        SetupFacts facts = SampleSetup.OptionsFacts with
        {
            Options = SampleSetup.Options with { PrivacyPage = "https://github.com/sgc-labs/sample-app/blob/main/docs/PRIVACY.md" },
        };
        SetupWindow w = new(facts);
        try
        {
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words, 0));
            w.Offer([true, true]);
            w.AOptions.IsExpanded = true;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Assert.Equal(Visibility.Visible, w.APrivacy.Visibility);
            TextBlock words = Descendants<TextBlock>(w.APrivacy).First(t => t.Text.Length > 0);
            Assert.Contains(words.TextDecorations, d => d.Location == TextDecorationLocation.Underline);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) { yield return found; }
            foreach (T deeper in Descendants<T>(child)) { yield return deeper; }
        }
    }

    // where an element is in the window's client area
    private static Rect Box(SetupWindow w, FrameworkElement e) => e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));

    [Fact]
    public void ThePrivacyAddressSitsPageWideBelowTheTickBoxesAndMovesNone() => Sta.Run(() =>
    {
        SetupFacts facts = SampleSetup.OptionsFacts with
        {
            Options = SampleSetup.Options with { PrivacyPage = "https://github.com/sgc-labs/sample-app/blob/main/docs/PRIVACY.md" },
        };
        SetupWindow w = new(facts);
        try
        {
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words, 0));
            w.Offer([true, true]);
            w.AOptions.IsExpanded = true;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Rect before = Box(w, w.ATicks);
            w.ShowPrivacyAddress();
            Looks.Settle(w);
            Assert.Equal(before, Box(w, w.ATicks));
            Rect address = Box(w, w.APrivacyAddress);
            // under the tick boxes and the link, the whole page wide, so a long address stays on one line at the normal text size
            Rect page = Box(w, w.APrivacyAddress.Parent as FrameworkElement ?? w.APrivacyAddress);
            Assert.True(address.Left >= page.Left - 0.5 && address.Right <= page.Right + 0.5, $"{address} runs outside the page {page}");
            Assert.True(address.Top >= before.Bottom - 0.5, $"{address} is not below the tick boxes {before}");
            Assert.True(address.Width > before.Width, $"{address} is no wider than the tick boxes {before}");
            Assert.True(w.APrivacyAddress.ActualHeight < w.APrivacyAddress.FontSize * 2, $"the address takes more than one line ({w.APrivacyAddress.ActualHeight})");
            Assert.True(w.APrivacyAddress.Margin.Bottom >= 8);
            if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } folder)
            {
                Save(Looks.Picture(w, 1, Colors.Magenta), System.IO.Path.Combine(folder, "setup-ready-install-light-choice-address.png"));
                Save(Looks.Picture(w, 1.5, Colors.Magenta), System.IO.Path.Combine(folder, "setup-ready-install-light-choice-address-150.png"));
            }
        }
        finally { w.MayClose = true; w.Close(); }
    });

    /// <summary>Once a job can only be finished its Cancel is off and closing the window leaves it open; the next page has its buttons on again.</summary>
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
        finally { w.MayClose = true; w.Close(); }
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
        finally { w.MayClose = true; w.Close(); }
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
                Assert.True(w.AWorking.Visibility == Visibility.Visible && w.AStep.Text.Length > 0);
                w.Step(Words.Preparing);
                Assert.Single(said);                            // the run says it again: nothing new
                w.Step("Installing files");
                w.Step("Installing files...");
                Assert.Equal([w.AStep, w.AStep], said);
            }
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.AStep));
        }
        finally { w.MayClose = true; w.Close(); }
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
        finally { w.MayClose = true; w.Close(); }
    });

    /// <summary>A cancel that was not passed on stops nothing: the job's own step is on show again, the latest one, and later ones follow. One that was passed on stays said.</summary>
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
        finally { w.MayClose = true; w.Close(); }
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
        finally { w.MayClose = true; w.Close(); }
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
        finally { w.MayClose = true; w.Close(); }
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
            w.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);   // loaded, and still opening however slow the PC is: the opening's timer runs at Background, below this
            Assert.True(w.AHero.IsLoaded);
            Assert.Same(w.AHero, FocusManager.GetFocusedElement(w));
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None, Words));
            Assert.IsType<Button>(FocusManager.GetFocusedElement(w));   // the keyboard went from the statement to Cancel
            Assert.True(Sta.Until(() => said.Count > 0), "the question was not said");
            _ = Sta.Until(() => said.Count > 1, TimeSpan.FromSeconds(1));
            Assert.Same(w.AHero, Assert.Single(said));
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Fact]
    public void TheRemovalQuestionIsSaidAsSetupOpensAndTheWindowIsNamedAsTheSetup() => Sta.Run(() =>
    {
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None);   // the keyboard is on Cancel, so only this says the question
        try
        {
            Assert.Equal(SampleSetup.App + " setup", w.Title);
            Assert.True(Sta.Until(() => said.Count > 0), "the question was not said");
            _ = Sta.Until(() => said.Count > 1, TimeSpan.FromSeconds(1));
            Assert.Same(w.AHero, Assert.Single(said));
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Remove)]
    public void TheWorkingBarStandsClearOfTheStatementAndTheEdges(SetupJob job) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Working, job, SetupRefusal.None);
        try
        {
            ProgressBar bar = Assert.IsType<ProgressBar>(w.FindName("ABar"));
            Rect hero = Box(w, w.AHero), line = Box(w, bar);
            Assert.True(line.Top - hero.Bottom >= 24, $"the bar is {line.Top - hero.Bottom} px under the statement");
            Assert.True(line.Left >= 28 + 32 && w.ActualWidth - line.Right >= 28 + 32, $"the bar runs from {line.Left} to {line.Right}");
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Theory]
    [MemberData(nameof(Screens))]
    public void EveryScreenHasTheBandTheStatementAndItsButtonsInTheFooterInsideTheWindow(SetupStep step, SetupJob job, SetupRefusal refusal) => Sta.Run(() =>
    {
        SetupWindow w = Shown(step, job, refusal);
        try
        {
            Assert.Equal(SampleSetup.App, w.AHeader.Title);
            Assert.NotNull(w.AHeader.Mark);
            Assert.False(string.IsNullOrWhiteSpace(w.AHero.Headline));
            Assert.Equal(step is SetupStep.Checking or SetupStep.Working, w.AHero.Checking);   // the shape-less ring while it checks or works (DESIGN_SYSTEM.md section 12), a state's shape otherwise
            // what a screen reader hears as the state is the setup's own words, never an app's "Working" or "Not helping right now"
            Assert.False(string.IsNullOrWhiteSpace(w.AHero.Status));
            Assert.Equal(w.AHero.Status, UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetItemStatus());
            Size client = Looks.ClientSize(w);
            Button[] shown = [.. new[] { w.ADanger, w.ASecondary, w.APrimary }.Where(b => b.Visibility == Visibility.Visible)];
            Assert.NotEmpty(shown);
            foreach (Button b in shown)
            {
                Rect box = Box(w, b);
                Assert.True(box.Left >= 0 && box.Right <= client.Width + 0.5 && box.Bottom <= client.Height + 0.5, $"{step} {job}: \"{b.Content}\" is not inside the window ({box}, client {client})");
                Assert.True(b.ActualWidth + b.Margin.Left + b.Margin.Right + 0.5 >= b.DesiredSize.Width,   // DesiredSize holds the margin too
                     $"{step} {job}: \"{b.Content}\" is cut off");
            }
            // everything on the page is centred under the centred statement: Learn more by its box, the facts and the step by their text
            double middle = (Box(w, w.AHero).Left + Box(w, w.AHero).Right) / 2;
            if (w.AMore.Visibility == Visibility.Visible)
            {
                Rect more = Box(w, w.AMore);
                Assert.True(Math.Abs(((more.Left + more.Right) / 2) - middle) <= 1, $"{step} {job}: Learn more is not centred under the statement ({more}, middle {middle})");
            }
            Assert.Equal(TextAlignment.Center, w.AStep.TextAlignment);
            foreach (TextBlock fact in Tree.Descendants<TextBlock>(w.AFacts)) { Assert.Equal(TextAlignment.Center, fact.TextAlignment); }
            // a screen with something to decide or open has its one primary button, rightmost; while it checks or works there is only Cancel
            bool decides = step is not (SetupStep.Checking or SetupStep.Working);
            Assert.Equal(decides ? Visibility.Visible : Visibility.Collapsed, w.APrimary.Visibility);
            Assert.Equal(decides ? 1 : 0, WindowRules.MainButtons(w).Count);
            Button rightmost = decides ? w.APrimary : w.ASecondary;
            Assert.Equal(shown.Max(b => Box(w, b).Right), Box(w, rightmost).Right);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    [InlineData(SetupJob.Remove)]
    public void TheButtonThatStartsAJobSaysWhatComesNextAndAnEllipsisIsNotSpoken(SetupJob job) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, job, SetupRefusal.None);
        try
        {
            // removal is never the primary button: on its question Remove sits beside Cancel
            Button go = job == SetupJob.Remove ? w.ASecondary : w.APrimary;
            Assert.Equal(Words.GoHelp, AutomationProperties.GetHelpText(go));
            foreach (Button other in new[] { w.APrimary, w.ASecondary, w.ADanger }.Where(b => b != go)) { Assert.Equal(string.Empty, AutomationProperties.GetHelpText(other)); }
            if (w.ADanger.Visibility == Visibility.Visible)
            {
                // "Remove Sample App…" on the page, "Remove Sample App" to a screen reader
                Assert.Equal(Words.RemoveButton, w.ADanger.Content);
                Assert.Equal("Remove Sample App", AutomationProperties.GetName(w.ADanger));
            }
        }
        finally { w.MayClose = true; w.Close(); }
    });

    // the statement is what a screen reader is told of a page, so its name carries what the page says beneath it, and that is heard there only
    [Theory]
    [InlineData(SetupStep.Ready, SetupJob.Install)]
    [InlineData(SetupStep.Done, SetupJob.Install)]
    public void TheStatementsNameSaysThePagesFactsAndTheyAreHeardOnce(SetupStep step, SetupJob job) => Sta.Run(() =>
    {
        SetupWindow w = Shown(step, job, SetupRefusal.None);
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
            Assert.Same(UIElementAutomationPeer.CreatePeerForElement(w.AHero), UIElementAutomationPeer.CreatePeerForElement(w.ASaid).GetPeerFromPoint(middle));
        }
        finally { w.MayClose = true; w.Close(); }
    });

    // every name a screen reader can walk to from here
    internal static List<string> Walked(AutomationPeer peer)
    {
        List<string> names = [peer.GetName()];
        foreach (AutomationPeer child in peer.GetChildren() ?? []) { names.AddRange(Walked(child)); }
        return names;
    }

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
        finally { w.MayClose = true; w.Close(); }
    });

    [Theory]
    [InlineData("Remove Sample App…", "Remove Sample App")]
    [InlineData("Remove Sample App...", "Remove Sample App")]
    [InlineData("Remove Sample App …", "Remove Sample App")]
    [InlineData("Install", "Install")]
    [InlineData("Wait… then go", "Wait… then go")]
    public void ASpokenNameLeavesOutOnlyATrailingEllipsis(string label, string spoken) => Assert.Equal(spoken, SetupWindow.SpokenName(label));

    [Theory]
    [InlineData(SetupJob.Install, false, 1603)]
    [InlineData(SetupJob.Remove, false, 1603)]
    [InlineData(SetupJob.Update, true, 1603)]   // stopped part way: its own page, with the error among its facts
    [InlineData(SetupJob.Install, false, SetupFlow.PermissionBlocked)]   // Windows did not give the permission
    [InlineData(SetupJob.Update, true, SetupFlow.PolicyForbidden)]   // Windows Installer refused it by policy
    [InlineData(SetupJob.Install, true, SetupFlow.InstallerBusy)]   // Windows Installer was busy with another installation
    public void AFailedJobsErrorIsQuieterThanItsLineAsAFinishedJobsFactsAre(SetupJob job, bool begun, int code) => Sta.Run(() =>
    {
        // the error number among the page's facts, as an app's pages have it (the sample keeps it behind Learn more)
        static IReadOnlyDictionary<SetupJob, SetupPage> WithError(IReadOnlyDictionary<SetupJob, SetupPage> pages) =>
            pages.ToDictionary(page => page.Key, page => page.Value with { Facts = ["Windows stopped it (error {code})."] });
        SetupWords words = Words with { Failed = WithError(Words.Failed), FailedMidJob = WithError(Words.FailedMidJob), Blocked = WithError(Words.Blocked), Busy = WithError(Words.Busy) };
        SetupWindow failed = new(Facts);
        failed.Present(SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, words, code, begun: begun, programThere: true));
        Looks.ShowOutOfSight(failed);
        Looks.Settle(failed);
        try
        {
            TextBlock[] facts = [.. Tree.Descendants<TextBlock>(failed.AFacts)];
            Assert.NotEmpty(facts);   // the error number
            Assert.Contains(facts, f => f.Text.Contains(code.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
            Assert.All(facts, f => Assert.Same(failed.FindResource("Brand.Style.Text.Secondary"), f.Style));   // not darker than the line above it
        }
        finally { failed.MayClose = true; failed.Close(); }
    });

    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    public void AFinishedJobsFactsAreQuieterThanItsLineAndAnInstallsConsentFactsAreNot(SetupJob job) => Sta.Run(() =>
    {
        SetupWindow done = Shown(SetupStep.Done, job, SetupRefusal.None);
        Style secondary = (Style)done.FindResource("Brand.Style.Text.Secondary");
        try
        {
            TextBlock[] facts = [.. Tree.Descendants<TextBlock>(done.AFacts)];
            Assert.NotEmpty(facts);   // where the app is
            Assert.All(facts, f => Assert.Same(secondary, f.Style));
        }
        finally { done.MayClose = true; done.Close(); }
        if (job != SetupJob.Install) { return; }
        SetupWindow ready = Shown(SetupStep.Ready, job, SetupRefusal.None);
        Style body = (Style)ready.FindResource("Brand.Style.Text.Body");   // each window has the family's styles of its own
        try
        {
            TextBlock[] facts = [.. Tree.Descendants<TextBlock>(ready.AFacts)];
            Assert.NotEmpty(facts);
            Assert.All(facts, f => Assert.Same(body, f.Style));
        }
        finally { ready.MayClose = true; ready.Close(); }
    });

    /// <summary>An update or a repair cancelled or failed once Windows began changing the PC, with the app's program there to open and without it.</summary>
    public static TheoryData<SetupStep, SetupJob, bool> BegunScreens()
    {
        TheoryData<SetupStep, SetupJob, bool> all = [];
        foreach ((SetupStep step, SetupJob job, bool there) in SampleSetup.BegunScreens) { all.Add(step, job, there); }
        return all;
    }

    private static SetupWindow ShownBegun(SetupStep step, SetupJob job, bool programThere)
    {
        SetupWindow w = new(Facts);
        w.Present(SetupScreens.For(step, job, SetupRefusal.None, Words, 1603, begun: true, programThere: programThere));
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        return w;
    }

    [Theory]
    [MemberData(nameof(BegunScreens))]
    public void OnceWindowsBeganChangingThePcTheStoppedPageOffersToOpenTheAppWhenItIsThere(SetupStep step, SetupJob job, bool programThere) => Sta.Run(() =>
    {
        SetupWindow w = ShownBegun(step, job, programThere);
        try
        {
            Assert.Equal((step == SetupStep.Failed ? Words.FailedMidJob : Words.CancelledMidJob)[job].Headline, w.AHero.Headline);
            Assert.Equal(step == SetupStep.Failed ? SummaryLevel.Problem : SummaryLevel.Paused, w.AHero.Level);
            Assert.Equal(Visibility.Visible, w.APrimary.Visibility);
            Assert.Equal(Visibility.Collapsed, w.ADanger.Visibility);
            _ = Assert.Single(WindowRules.MainButtons(w));
            if (programThere)
            {
                // Open is the primary button, rightmost, named for a screen reader by its words; Close beside it
                Assert.Equal("Open Sample App", w.APrimary.Content);
                Assert.Equal("Open Sample App", AutomationProperties.GetName(w.APrimary));
                Assert.Equal(Visibility.Visible, w.ASecondary.Visibility);
                Assert.Equal(Words.CloseButton, w.ASecondary.Content);
                Assert.True(Box(w, w.APrimary).Left > Box(w, w.ASecondary).Right, $"{step} {job}: Open is not to the right of Close");
            }
            else
            {
                // nothing to open: the job can be run again, with Close beside it
                Assert.Equal(Words.TryAgainButton, w.APrimary.Content);
                Assert.Equal(Visibility.Visible, w.ASecondary.Visibility);
                Assert.Equal(Words.CloseButton, w.ASecondary.Content);
            }
            Size client = Looks.ClientSize(w);
            foreach (Button b in new[] { w.ASecondary, w.APrimary }.Where(b => b.Visibility == Visibility.Visible))
            {
                Rect box = Box(w, b);
                Assert.True(box.Left >= 0 && box.Right <= client.Width + 0.5 && box.Bottom <= client.Height + 0.5, $"{step} {job}: \"{b.Content}\" is not inside the window");
            }
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Theory]
    [InlineData(SetupStep.Cancelled)]
    [InlineData(SetupStep.Failed)]
    public void AStoppedOrFailedRemovalOffersToOpenTheAppBesideClose(SetupStep step) => Sta.Run(() =>
    {
        SetupWindow w = ShownBegun(step, SetupJob.Remove, programThere: true);
        try
        {
            Assert.Equal("Open Sample App", w.APrimary.Content);
            Assert.Equal(Visibility.Visible, w.ASecondary.Visibility);
            Assert.Equal(Words.CloseButton, w.ASecondary.Content);
            Assert.True(Box(w, w.APrimary).Left > Box(w, w.ASecondary).Right, $"{step}: Open is not to the right of Close");
            Assert.True(Box(w, w.APrimary).Right <= Looks.ClientSize(w).Width + 0.5, $"{step}: Open is not inside the window");
            Assert.Equal(step == SetupStep.Failed ? Visibility.Visible : Visibility.Collapsed, w.ADanger.Visibility);
            if (step == SetupStep.Failed)
            {
                Assert.Equal(Words.TryAgainButton, w.ADanger.Content);   // on the quiet removal button, at the left
                Assert.True(Box(w, w.ADanger).Right < Box(w, w.ASecondary).Left, "Try again is not to the left of Close");
            }
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Theory]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Remove)]
    public void AtTheLargestTextTheStoppedPageWithOpenKeepsItsButtonsInView(SetupJob job) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            SetupWindow w = ShownBegun(SetupStep.Failed, job, programThere: true);
            try
            {
                w.AMore.IsExpanded = true;
                Looks.Settle(w);
                Size client = Looks.ClientSize(w);
                Assert.Equal(job == SetupJob.Remove, w.ADanger.IsVisible);
                foreach (Button b in new[] { w.ADanger, w.ASecondary, w.APrimary }.Where(b => b.IsVisible))
                {
                    Rect box = Box(w, b);
                    Assert.True(box.Left >= 0 && box.Right <= client.Width + 0.5 && box.Bottom <= client.Height + 0.5, $"at 225%: \"{b.Content}\" is out of the window ({box}, client {client})");
                    Assert.True(b.ActualWidth + b.Margin.Left + b.Margin.Right + 0.5 >= b.DesiredSize.Width, $"at 225%: \"{b.Content}\" is cut off");
                }
            }
            finally { w.MayClose = true; w.Close(); }
        }
    });

    [Theory]
    [InlineData(SetupStep.Ready, SetupJob.Install)]
    [InlineData(SetupStep.Ready, SetupJob.Repair)]
    [InlineData(SetupStep.Working, SetupJob.Update)]
    [InlineData(SetupStep.Failed, SetupJob.Remove)]
    public void AtTheLargestTextTheFooterStaysInViewAndThePageScrolls(SetupStep step, SetupJob job) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            SetupWindow w = Shown(step, job, SetupRefusal.None);
            try
            {
                w.AMore.IsExpanded = true;
                Looks.Settle(w);
                Size client = Looks.ClientSize(w);
                Rect primary = Box(w, w.APrimary);
                Assert.True(primary.Bottom <= client.Height + 0.5, $"{step} {job} at 225%: the footer is out of the window ({primary}, client {client})");
                Assert.True(w.ActualHeight <= (ScreenLimits.ScreenOf(w) ?? ScreenLimits.RoomyScreen).Height + 0.5,   // the screen it is on: out of sight, the roomy one in either run
                     $"{step} {job} at 225%: the window is taller than its screen");
                Assert.True(w.AScroll.ExtentHeight <= w.AScroll.ViewportHeight + 0.5 || w.AScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible,
                    $"{step} {job} at 225%: the page is longer than its room and cannot be scrolled");
            }
            finally { w.MayClose = true; w.Close(); }
        }
    });

    [Fact]
    public void OnASmallScreenTheWindowKeepsToItThePageScrollsByKeyboardAndTheButtonsStayInView() => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, 330));   // a small screen at high scaling
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.AMore.IsExpanded = true;
            Looks.Settle(w);
            Assert.True(w.ActualHeight <= 330.5, $"{w.ActualHeight} tall on a screen 330 tall");
            Assert.True(w.AScroll.ScrollableHeight > 0);
            Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);   // Tab reaches the page, then the arrow and Page keys scroll it
            Assert.True(Box(w, w.APrimary).Bottom <= Looks.ClientSize(w).Height + 0.5);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Fact]
    public void TheWheelOverAnyPartOfThePageScrollsIt() => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, 330));   // small enough that the page scrolls
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.AMore.IsExpanded = true;
            Looks.Settle(w);
            Assert.True(w.AScroll.ScrollableHeight > 0);
            // the statement, a fact, the margin beside it and the Learn more: what is under each point is what Windows gives the wheel to, and the page must move
            Point[] points = [Centre(w, w.AHero), Centre(w, w.AFacts), new(6, Centre(w, w.AFacts).Y), Centre(w, w.AMore)];
            foreach (Point at in points)
            {
                w.AScroll.ScrollToTop();
                Looks.Settle(w);
                if (w.InputHitTest(at) is not UIElement under) { Assert.Fail($"nothing at {at} takes the mouse"); return; }
                under.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.MouseWheelEvent });
                Looks.Settle(w);
                Assert.True(w.AScroll.VerticalOffset > 0, $"the wheel over {under.GetType().Name} at {at} did not scroll the page");
            }
        }
        finally { w.MayClose = true; w.Close(); }
    });

    // the middle of an element, in the window's coordinates, kept inside the part of the page that is in view
    private static Point Centre(SetupWindow w, FrameworkElement e)
    {
        Rect box = Box(w, e);
        Rect view = Box(w, w.AScroll);
        return new Point(box.Left + (box.Width / 2), Math.Clamp(box.Top + Math.Min(box.Height / 2, 10), view.Top + 1, view.Bottom - 1));
    }

    [Fact]
    public void ThePicturesOfEveryScreenInEverySetAt100And150() => Sta.Run(() =>
    {
        string? folder = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } f ? f : null;
        Func<BrandMode> was = BrandTheme.Reader;
        try
        {
            foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast })
            {
                BrandTheme.Reader = () => mode;
                bool high = mode == BrandMode.HighContrast;
                using IDisposable contrast = Contrast.Force(high);   // as if Windows were in high contrast, for what asks (the mark's edge)
                foreach (object[] row in Screens())
                {
                    (SetupStep step, SetupJob job, SetupRefusal refusal) = ((SetupStep)row[0], (SetupJob)row[1], (SetupRefusal)row[2]);
                    SetupWindow w = Shown(step, job, refusal);
                    try
                    {
                        if (high)
                        {
                            // a real contrast theme cannot be switched on from a test: the stand-in gives the system colour keys "High contrast black"'s colours
                            ContrastStandIn.Set(w.Resources, on: true);
                            Looks.Settle(w);
                            Assert.Equal(Colors.Black, Assert.IsType<SolidColorBrush>(w.TryFindResource("Brand.Window")).Color);
                        }
                        BitmapSource at100 = Looks.Picture(w, 1, Colors.Magenta);
                        Looks.Pixels pixels = new(at100);
                        Assert.Equal(0, pixels.Count(Colors.Magenta));   // the window paints all of itself, in every set
                        if (folder is null) { continue; }
                        string name = string.Create(CultureInfo.InvariantCulture,
                            $"setup-{step}-{(refusal == SetupRefusal.None ? job.ToString() : refusal.ToString())}-{Slug(mode)}").ToLowerInvariant();
                        Save(at100, System.IO.Path.Combine(folder, name + ".png"));
                        BitmapSource at150 = Looks.Picture(w, 1.5, Colors.Magenta);
                        Assert.True(at150.PixelWidth >= at100.PixelWidth * 1.45, $"{name}: the 150% picture is not drawn larger");
                        Save(at150, System.IO.Path.Combine(folder, name + "-150.png"));
                    }
                    finally { w.MayClose = true; w.Close(); }
                }
                foreach ((SetupStep step, SetupJob job, bool there) in SampleSetup.BegunScreens.Concat(SampleSetup.RemovalScreens))
                {
                    SetupWindow w = ShownBegun(step, job, there);
                    try
                    {
                        if (high)
                        {
                            ContrastStandIn.Set(w.Resources, on: true);
                            Looks.Settle(w);
                            Assert.Equal(Colors.Black, Assert.IsType<SolidColorBrush>(w.TryFindResource("Brand.Window")).Color);
                        }
                        BitmapSource at100 = Looks.Picture(w, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = SampleSetup.BegunName(step, job, there) + "-" + Slug(mode).ToLowerInvariant();
                        Save(at100, System.IO.Path.Combine(folder, name + ".png"));
                        BitmapSource at150 = Looks.Picture(w, 1.5, Colors.Magenta);
                        Assert.True(at150.PixelWidth >= at100.PixelWidth * 1.45, $"{name}: the 150% picture is not drawn larger");
                        Save(at150, System.IO.Path.Combine(folder, name + "-150.png"));
                    }
                    finally { w.MayClose = true; w.Close(); }
                }
                // a job Windows refused its permission: its own page, a problem with only Close
                foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
                {
                    SetupWindow blocked = new(Facts);
                    try
                    {
                        blocked.Present(SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, SetupFlow.PermissionBlocked));
                        Looks.ShowOutOfSight(blocked);
                        if (high) { ContrastStandIn.Set(blocked.Resources, on: true); }
                        Looks.Settle(blocked);
                        Assert.Equal(Words.Blocked[job].Headline, blocked.AHero.Headline);
                        Assert.Equal(Words.CloseButton, blocked.APrimary.Content);
                        BitmapSource at100 = Looks.Picture(blocked, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = "setup-failed-" + job.ToString().ToLowerInvariant() + "-" + Slug(mode).ToLowerInvariant() + "-blocked";
                        Save(at100, System.IO.Path.Combine(folder, name + ".png"));
                        Save(Looks.Picture(blocked, 1.5, Colors.Magenta), System.IO.Path.Combine(folder, name + "-150.png"));
                    }
                    finally { blocked.MayClose = true; blocked.Close(); }
                }
                // a job that needs a restart to finish: its own waiting page, with only Close
                foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
                {
                    SetupWindow restart = new(Facts);
                    try
                    {
                        restart.Present(SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, Words, SetupFlow.RestartRequired, restartRequired: true));
                        Looks.ShowOutOfSight(restart);
                        if (high) { ContrastStandIn.Set(restart.Resources, on: true); }
                        Looks.Settle(restart);
                        Assert.Equal(Words.RestartNeeded[job].Headline, restart.AHero.Headline);
                        Assert.Equal(SummaryLevel.Paused, restart.AHero.Level);
                        Assert.Equal(Words.CloseButton, restart.APrimary.Content);
                        Assert.Equal(Visibility.Collapsed, restart.ASecondary.Visibility);
                        BitmapSource at100 = Looks.Picture(restart, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = "setup-done-" + job.ToString().ToLowerInvariant() + "-" + Slug(mode).ToLowerInvariant() + "-restart";
                        Save(at100, System.IO.Path.Combine(folder, name + ".png"));
                        Save(Looks.Picture(restart, 1.5, Colors.Magenta), System.IO.Path.Combine(folder, name + "-150.png"));
                    }
                    finally { restart.MayClose = true; restart.Close(); }
                }
                // SetupFacts.Options: the page before a first install with them open, at the largest text too, and the last page when a choice could not be saved
                foreach ((SetupStep step, int size) in new[] { (SetupStep.Ready, 100), (SetupStep.Ready, 225), (SetupStep.Done, 100) })
                {
                    using IDisposable text = TextScale.Force(size);
                    SetupWindow choice = new(SampleSetup.OptionsFacts);
                    try
                    {
                        bool done = step == SetupStep.Done;
                        choice.Present(SetupScreens.For(step, SetupJob.Install, SetupRefusal.None, Words, 0, installFolder: done ? Facts.InstallFolderIn(@"C:\Program Files\") : ""));
                        choice.Offer([true, true]);
                        if (done) { choice.SayNotSaved([SampleSetup.Choice.NotSaved]); }
                        else { choice.AOptions.IsExpanded = true; }
                        Looks.ShowOutOfSight(choice);
                        if (high) { ContrastStandIn.Set(choice.Resources, on: true); }
                        Looks.Settle(choice);
                        Assert.True((done ? choice.ANotSaved : (FrameworkElement)choice.ATicks).IsVisible);
                        BitmapSource at100 = Looks.Picture(choice, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = "setup-" + step.ToString().ToLowerInvariant() + "-install-" + Slug(mode) + (done ? "-choice-not-saved" : "-choice")
                            + (size == 100 ? "" : "-text" + size.ToString(CultureInfo.InvariantCulture));
                        Save(at100, System.IO.Path.Combine(folder, name + ".png"));
                        Save(Looks.Picture(choice, 1.5, Colors.Magenta), System.IO.Path.Combine(folder, name + "-150.png"));
                    }
                    finally { choice.MayClose = true; choice.Close(); }
                }
            }
        }
        finally { BrandTheme.Reader = was; }
    });

    [Fact]
    public void WhatLearnMoreOpensIsSecondaryTextAsInTheRestOfTheFamily() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            TextBlock[] paragraphs = [.. w.AParagraphs.Children.OfType<TextBlock>()];
            Assert.NotEmpty(paragraphs);
            Assert.All(paragraphs, p => Assert.Same(w.FindResource("Brand.Style.Text.Secondary"), p.Style));   // DESIGN_SYSTEM section 3
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Fact]
    public void AtTheBiggestTextInANarrowWindowTheFooterButtonsWrapAndNeverTouch() => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(225);
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Repair, SetupRefusal.None);   // three buttons: remove, cancel, repair
        try
        {
            w.SizeToContent = SizeToContent.Manual;
            w.Width = 420;
            Looks.Settle(w);
            Assert.IsType<ButtonRow>(w.APrimary.Parent);
            Rect[] boxes = [.. new[] { w.ADanger, w.ASecondary, w.APrimary }.Where(b => b.IsVisible).Select(b => Box(w, b))];
            Assert.Equal(3, boxes.Length);
            Assert.True(boxes.Select(b => b.Top).Distinct().Count() > 1, "the buttons did not wrap in a narrow window");
            for (int i = 0; i < boxes.Length; i++)
            {
                for (int j = i + 1; j < boxes.Length; j++)
                {
                    Rect a = boxes[i], b = boxes[j];
                    double across = Math.Max(b.Left - a.Right, a.Left - b.Right), down = Math.Max(b.Top - a.Bottom, a.Top - b.Bottom);
                    Assert.True(across >= 7.5 || down >= 7.5, $"two footer buttons are closer than 8 px: {a} and {b}");
                }
            }
            Rect row = Box(w, (FrameworkElement)w.APrimary.Parent);
            Assert.True(boxes.All(b => b.Left >= row.Left - 0.5 && b.Right <= row.Right + 0.5), "a button runs off the footer");
            Assert.Equal(boxes.Max(b => b.Right), Box(w, w.APrimary).Right, 1);   // the primary one is still at the end
        }
        finally { w.MayClose = true; w.Close(); }
    });

    private static string Slug(BrandMode mode) => mode switch { BrandMode.Light => "light", BrandMode.Dark => "dark", _ => "high-contrast" };

    private static void Save(BitmapSource picture, string path)
    {
        _ = Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(path);
        png.Save(file);
    }
}
