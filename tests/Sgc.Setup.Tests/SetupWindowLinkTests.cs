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
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using static Sgc.Setup.Tests.SetupWindows;

namespace Sgc.Setup.Tests;

/// <summary>The setup window's links and what they open: the licence and privacy lines, Learn more and what else a removal takes.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SetupWindowLinkTests
{
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) { yield return found; }
            foreach (T deeper in Descendants<T>(child)) { yield return deeper; }
        }
    }

    /// <summary>The licence and the privacy policy stand before an install, an update and a repair,
    /// and read as links before anyone points at them (DESIGN_SYSTEM.md section 4).</summary>
    [Fact]
    public void TheLicenceAndPrivacyLinksStandBeforeAJobThatPutsTheAppOnThisPc() => Sta.Run(() =>
    {
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
        {
            SetupWindow w = Shown(step, job, refusal);
            try
            {
                bool there = step == SetupStep.Ready && job != SetupJob.Remove;
                Assert.Equal((there, there), (w.ALicence.IsVisible, w.APrivacy.IsVisible));
                if (!there) { continue; }
                Assert.Equal((Words.LicenceLink, Words.PrivacyLink), (w.ALicence.Content, w.APrivacy.Content));
                foreach (Button link in new[] { w.ALicence, w.APrivacy })
                {
                    TextBlock words = Descendants<TextBlock>(link).First(t => t.Text.Length > 0);
                    Assert.Contains(words.TextDecorations, d => d.Location == TextDecorationLocation.Underline);
                    Assert.Equal("Opens in your browser.", AutomationProperties.GetHelpText(link));
                }
            }
            finally
            {
                w.MayClose = true;
                w.Close();
            }
        }
        SetupWindow none = new(Facts with { LicencePage = "", PrivacyPage = "" });   // an app that gives no page has no link
        try
        {
            none.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Update, SetupRefusal.None, Words));
            Looks.ShowOutOfSight(none);
            Assert.False(none.ALicence.IsVisible || none.APrivacy.IsVisible);
            Assert.True(none.AMore.IsVisible);
        }
        finally
        {
            none.MayClose = true;
            none.Close();
        }
    });

    [Theory]
    [InlineData(SetupLink.Licence)]
    [InlineData(SetupLink.Privacy)]
    public void ALinkSaysItWasPressedAndTheAddressIsShownUnderTheRowWhenThePageDidNotOpen(SetupLink link) => Sta.Run(() =>
    {
        const string address = "https://github.com/sgc-labs/sample-app/blob/main/docs/PRIVACY.md";
        SetupWindow w = new(link == SetupLink.Licence ? Facts with { LicencePage = address } : Facts with { PrivacyPage = address });
        try
        {
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Button button = link == SetupLink.Licence ? w.ALicence : w.APrivacy;
            List<SetupLink> pressed = [];
            w.LinkPressed += pressed.Add;
            void Press() => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            FocusManager.SetFocusedElement(w, button);
            Press();
            Assert.Equal([link], pressed);
            // while the page is opening the link keeps the keyboard, and a second press asks for nothing
            w.PageOpening(true);
            Assert.True(button.IsEnabled);
            Assert.Same(button, FocusManager.GetFocusedElement(w));
            Press();
            _ = Assert.Single(pressed);
            w.PageOpening(false);
            Press();
            Assert.Equal([link, link], pressed);

            // the address is announced once it is on show, and the keyboard can reach it to copy it
            Rect row = Box(w, w.ALinks);
            List<UIElement> said = [];
            using (LiveRegion.Watch(said))
            {
                w.ShowAddress(link);
                Assert.Same(w.AAddress, Assert.Single(said));
            }
            Looks.Settle(w);
            Assert.Same(button, FocusManager.GetFocusedElement(w));
            StatusText shown = Assert.IsType<StatusText>(w.AAddress);
            Assert.True(shown is { IsVisible: true, IsReadOnly: true, Focusable: true, IsTabStop: true });
            Assert.Equal(Words.PageNotOpened + "\n" + address, shown.Text);
            // an error, as in About: its colour, its mark, and said at once
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(shown));
            Assert.Same(w.FindResource("Brand.DangerText"), shown.Foreground);
            StateMark mark = Assert.Single(Descendants<StateMark>(VisualTreeHelper.GetParent(shown)));
            Assert.Equal((SummaryLevel.Problem, true), (mark.Level, mark.IsVisible));
            Assert.True(Box(w, mark).Right <= Box(w, shown).Left && Math.Abs(Box(w, mark).Top - Box(w, shown).Top) <= 2);
            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(shown);
            Assert.Equal((shown.Text, AutomationControlType.Text), (peer.GetName(), peer.GetAutomationControlType()));
            Rect at = Box(w, shown);
            Assert.True(at.Top >= Box(w, w.ALinks).Bottom - 0.5 && at.Left >= 28 - 0.5 && at.Right <= Looks.ClientSize(w).Width - 28 + 0.5,
                $"the address is at {at}, the links were at {row}");
            Assert.True(shown.ExtentHeight <= shown.ActualHeight + 0.5, "the address is cut off");
            if (link == SetupLink.Privacy && Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } folder)
            {
                Save(Looks.Picture(w, 1, Colors.Magenta), System.IO.Path.Join(folder, "setup-ready-install-light-address.png"));
            }

            // another page: the address went with the one it was asked on, and one that comes late is not shown there
            w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Install, SetupRefusal.None, Words));
            Assert.False(shown.IsVisible || mark.IsVisible);
            w.ShowAddress(link);
            Assert.False(shown.IsVisible || mark.IsVisible);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(ShellStartOutcome.Refused, true)]
    [InlineData(ShellStartOutcome.NoDesktopShell, true)]
    [InlineData(ShellStartOutcome.NoAnswer, true)]
    [InlineData(ShellStartOutcome.TimedOut, false)]   // it may still open
    [InlineData(ShellStartOutcome.Started, false)]
    public void APageThatDidNotOpenIsSaidUntilOneOpens(ShellStartOutcome outcome, bool said) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.PageAnswered(SetupLink.Licence, outcome);
            Assert.Equal(said, w.AAddress.IsVisible);
            foreach (SetupLink next in new[] { SetupLink.Licence, SetupLink.Privacy })
            {
                w.PageAnswered(SetupLink.Licence, ShellStartOutcome.Refused);
                Assert.True(w.AAddress.IsVisible);
                w.PageAnswered(next, outcome);
                Assert.Equal((said, said), (w.AAddress.IsVisible, w.AAddressRow.IsVisible));
            }
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    /// <summary>
    /// What the app made and may go with it (<see cref="SetupRemoval"/>) is asked on the Remove page itself, ticked, and only there; what
    /// stands under the box, in Learn more and in the box's help text goes with the tick. The keyboard still starts on Cancel.
    /// </summary>
    [Fact]
    public void TheRemovePageAsksWhatElseGoesAndSaysWhatFollows() => Sta.Run(() =>
    {
        // more lines than the other
        SetupRemoval asked = SampleSetup.Removal with { Line = string.Join(" ", Enumerable.Repeat(SampleSetup.Removal.Line, 3)) };
        SetupWords said = Words with { Remove = Words.Remove with { LearnMore = ["You can install Sample App again later."] } };
        SetupWindow w = new(SampleSetup.Facts with { Words = said, Removal = asked });
        try
        {
            w.OfferRemoval(SampleSetup.Kept);
            foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
            {
                w.Present(SetupScreens.For(step, job, refusal, said));
                Assert.Equal(step == SetupStep.Ready && job == SetupJob.Remove, w.ARemoval.Visibility == Visibility.Visible);
            }
            w.OfferRemoval(SampleSetup.Kept);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None, said));
            Looks.ShowOutOfSight(w);
            w.AMore.IsOpen = true;
            Looks.Settle(w);
            CheckBox box = Assert.IsType<CheckBox>(Assert.Single(w.ARemoval.Children));
            TextBlock more = Assert.IsType<TextBlock>(w.AParagraphs.Children[w.AParagraphs.Children.Count - 1]);
            Assert.Equal((true, asked.Label, asked.Line),
                (w.RemovalPicked, AutomationProperties.GetName(box), AutomationProperties.GetHelpText(box)));
            Assert.Equal((asked.More, true), (more.Text, more.IsVisible));
            Assert.True(FocusManager.GetFocusedElement(w) == w.APrimary);
            Assert.True(w.APrimary.IsCancel);

            Point stood = box.TranslatePoint(default, w);
            box.IsChecked = false;
            Looks.Settle(w);
            Assert.Equal(stood, box.TranslatePoint(default, w));   // a second click finds it where the first did
            Assert.Equal((false, SampleSetup.Kept, false), (w.RemovalPicked, AutomationProperties.GetHelpText(box), more.IsVisible));
            Assert.Equal([asked.Label, SampleSetup.Kept],
                Tree.Descendants<TextBlock>(w.ARemoval).Where(t => t.IsVisible && t.Text.Length > 0).Select(t => t.Text));

            w.OfferRemoval("Its files stay.", ticked: false);
            Assert.Equal("Its files stay.", AutomationProperties.GetHelpText(box));   // as it is now, not as it was when setup opened
            w.OfferRemoval(null);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None, said));
            Looks.Settle(w);
            Assert.Null(w.RemovalPicked);
            Assert.False(w.ARemoval.IsVisible);
            Assert.DoesNotContain(Tree.Descendants<TextBlock>(w.AParagraphs), t => t.Text == asked.More);
            w.OfferRemoval(SampleSetup.Kept);
            Assert.True(w.RemovalPicked);   // asked anew, it stands ticked again
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
        // what a person made and would miss
        SetupWindow made = new(SampleSetup.Facts with { Removal = asked with { Ticked = false, Variable = "" } });
        made.OfferRemoval(SampleSetup.Kept);
        Assert.Equal((false, SampleSetup.Kept),
            (made.RemovalPicked, AutomationProperties.GetHelpText((CheckBox)made.ARemoval.Children[0])));
        made.OfferRemoval(SampleSetup.Kept, ticked: true);
        Assert.True(made.RemovalPicked);
        made.Close();
        SetupWindow none = new(SampleSetup.Facts);
        none.OfferRemoval(SampleSetup.Kept);   // an app with nothing of the kind
        Assert.Null(none.RemovalPicked);
        none.Close();
        foreach (SetupRemoval bad in new[] { asked with { Label = " " }, asked with { Line = "" }, asked with { KeptLine = null! },
            asked with { Variable = " " } })
        {
            Assert.Throws<InvalidOperationException>(bad.Check);
        }
    });

    /// <summary>What a link opens stands under the row while it is open, one at a time, and a screen reader hears which it is;
    /// the new page starts with both closed.</summary>
    [Fact]
    public void OneLinkIsOpenAtATimeAndSaysSo() => Sta.Run(() =>
    {
        SetupWindow w = new(SampleSetup.OptionsFacts);
        try
        {
            w.Offer([true, true]);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            System.Windows.Automation.Provider.IExpandCollapseProvider more = Folds(w.AMore), options = Folds(w.AOptions);
            Assert.Equal((ExpandCollapseState.Collapsed, ExpandCollapseState.Collapsed),
                (more.ExpandCollapseState, options.ExpandCollapseState));
            Assert.Null(UIElementAutomationPeer.CreatePeerForElement(w.AMore).GetPattern(PatternInterface.Invoke));   // one way to press it
            Rect row = Box(w, w.ALinks), buttons = Box(w, w.APrimary);
            Size size = new(w.ActualWidth, w.ActualHeight);

            more.Expand();
            Looks.Settle(w);
            Assert.True(w.AParagraphs.IsVisible && w.AFacts.IsVisible && !w.ATicks.IsVisible);
            Assert.Equal(size, new Size(w.ActualWidth, w.ActualHeight));   // the window never moves under the pointer
            Assert.Equal(buttons, Box(w, w.APrimary));
            options.Expand();
            Looks.Settle(w);
            Assert.True(w.ATicks.IsVisible && !w.AParagraphs.IsVisible && w.AFacts.IsVisible);
            Assert.Equal((ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded),
                (more.ExpandCollapseState, options.ExpandCollapseState));
            options.Collapse();
            Looks.Settle(w);
            Assert.Equal(row, Box(w, w.ALinks));
            Assert.True(w.AFacts.IsVisible);

            // pressed, as the mouse and the keyboard press it
            _ = typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(w.AMore, null);
            Assert.True(w.AMore.IsOpen && w.AParagraphs.IsVisible);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Update, SetupRefusal.None, Words));
            Assert.False(w.AMore.IsOpen || w.AParagraphs.IsVisible);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }

        static System.Windows.Automation.Provider.IExpandCollapseProvider Folds(UIElement link) =>
            Assert.IsAssignableFrom<System.Windows.Automation.Provider.IExpandCollapseProvider>(
                UIElementAutomationPeer.CreatePeerForElement(link).GetPattern(PatternInterface.ExpandCollapse));
    });

    [Fact]
    public void EachLinkSaysWhatAPressDoes() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            Assert.Equal((LinkSignKind.Unfolds, LinkSignKind.OpensOutside, LinkSignKind.OpensOutside),
                (LinkSign.GetKind(w.AMore), LinkSign.GetKind(w.ALicence), LinkSign.GetKind(w.APrivacy)));
            Assert.All(new[] { w.AMore, w.ALicence, w.APrivacy }, link => Assert.True(Sign(link).IsVisible));
            Assert.All(new[] { w.ALicence, w.APrivacy },
                link => Assert.Equal(Words.BrowserHelp, AutomationProperties.GetHelpText(link)));
            Assert.False(BrandMotion.GetTurned(Sign(w.AMore)));
            w.AMore.IsOpen = true;
            Looks.Settle(w);
            Assert.True(BrandMotion.GetTurned(Sign(w.AMore)));
            w.AMore.IsOpen = false;
            Looks.Settle(w);
            Assert.False(BrandMotion.GetTurned(Sign(w.AMore)));
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }

        static System.Windows.Shapes.Path Sign(Button link) => (System.Windows.Shapes.Path)link.Template.FindName("ASign", link);
    });

    /// <summary>What a link opened ends with a link that puts it away, and gives the keyboard back to the first.</summary>
    [Theory]
    [InlineData(false, "Show less")]
    [InlineData(true, "Hide options")]
    public void WhatALinkOpensEndsWithTheWayBack(bool options, string says) => Sta.Run(() =>
    {
        SetupWindow w = new(SampleSetup.OptionsFacts);
        try
        {
            w.Offer([true, true]);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));
            Looks.ShowOutOfSight(w);
            FoldLink link = options ? w.AOptions : w.AMore;
            FrameworkElement opened = options ? w.ATicks : w.AParagraphs;
            Assert.False(w.APutAway.IsVisible);
            link.IsOpen = true;
            Looks.Settle(w);
            Assert.True(w.APutAway.IsVisible);
            Assert.Equal(says, w.APutAway.Content);
            Assert.True(Box(w, w.APutAway).Top >= Box(w, opened).Bottom);
            w.APutAway.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Looks.Settle(w);
            Assert.False(link.IsOpen || opened.IsVisible || w.APutAway.IsVisible);
            Assert.Same(link, System.Windows.Input.FocusManager.GetFocusedElement(w));
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    /// <summary>New words from the app reach the links too, on the page on show as on the next.</summary>
    [Fact]
    public void NewWordsReachTheLinks() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Repair, SetupRefusal.None);
        try
        {
            w.Use(Words with { LearnMoreButton = "More now", LicenceLink = "Licence now", PrivacyLink = "Privacy now" });
            Assert.Equal(["More now", "Licence now", "Privacy now"], new[] { w.AMore.Content, w.ALicence.Content, w.APrivacy.Content });
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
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
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });
}
