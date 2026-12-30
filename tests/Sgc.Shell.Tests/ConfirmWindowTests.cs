// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Sgc.Shell.Tests;

/// <summary>The question every app asks in a window of its own, in place of Windows' message box, with neutral sample words.</summary>
[Trait("Tier", "Window")]
public sealed class ConfirmWindowTests
{
    private const string App = "Sample App";

    /// <summary>A question with nothing else: the one title and two buttons.</summary>
    private static ConfirmCopy Asks(string question, string yes, string no) => new(question, string.Empty, string.Empty, yes, no);

    /// <summary>A sentence with no question over it, and two buttons.</summary>
    private static ConfirmCopy Says(string line, string yes, string no) => new(string.Empty, line, string.Empty, yes, no);

    /// <summary>A question the way an app words one: a line that says what happens, Learn more for the rest,
    /// and a "no" that says more than "Changes nothing."</summary>
    private static ConfirmCopy Full { get; } = new("Remove the sample?", "The sample is deleted for good.",
        "More about what happens to the sample.", "Remove sample", "Keep it", "Keeps the sample.");

    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static string HelpOf(UIElement element) =>
        System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(element).GetHelpText();

    /// <summary>The text size of the question's title and of the Learn more header (the
    /// toggle in the disclosure's template), as drawn.</summary>
    private static (double Title, double Header) TitleAndHeaderSizes()
    {
        ConfirmWindow w = new(App, Full);
        Looks.ShowOutOfSight(w);
        ToggleButton header = (ToggleButton)w.AMore.Template.FindName("AHeader", w.AMore);
        (double, double) sizes = (w.AQuestion.FontSize, header.FontSize);
        w.Close();
        return sizes;
    }

    [Fact]
    public void EnterGoesAheadWhereTheActionIsTheMainButton() => Sta.Run(() =>
    {
        ConfirmWindow w = new(App, Full with { GoesAheadIsMain = true });
        Looks.ShowOutOfSight(w);
        try
        {
            Assert.True(w.AYes.IsDefault);
            ActionButton.AltHeldForTest = () => false;
            // as WPF does when another part of the window has the keyboard
            _ = AccessKeyManager.ProcessKey(PresentationSource.FromVisual(w)!, ActionButton.EnterKey, false);
            Assert.True(Sta.Until(() => w.Chosen), "Enter did not go ahead");
        }
        finally
        {
            ActionButton.AltHeldForTest = null;
            w.Close();
        }
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void WhereBothButtonsActOnlyAPressOfTheSecondIsNo(bool pressNo, bool declined) => Sta.Run(() =>
    {
        ConfirmWindow w = new(App, Asks("Keep the sample?", "Keep it", "Drop it") with { EscapeGoesBack = true });
        Looks.ShowOutOfSight(w);
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        Assert.False(w.ANo.IsCancel);
        if (pressNo) { Click(w.ANo); }
        else
        {
            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }
        Assert.Equal((true, false, declined), (closed, w.Chosen, w.Declined));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AltAndTheActionsFirstLetterGoesAheadAndTheLetterAloneDoesNothing(bool asksForPermission) => Sta.Run(() =>
    {
        ConfirmWindow w = new(App, Full with { AsksForPermission = asksForPermission });
        Looks.ShowOutOfSight(w);
        try
        {
            Assert.Equal("Remove sample", w.AYes.Content);         // the label is unchanged: only its drawing marks the letter
            Assert.Equal("Remove sample", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AYes).GetName());
            PresentationSource source = PresentationSource.FromVisual(w)!;
            ActionButton.AltHeldForTest = () => false;
            // Esc has no letter to be read
            Assert.DoesNotContain(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.ANo).GetAccessKey(),
                char.IsControl);
            // a screen reader is told the letter
            Assert.Contains("R", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AYes).GetAccessKey(),
                StringComparison.Ordinal);
            _ = AccessKeyManager.ProcessKey(source, "R", false);
            _ = Sta.Until(() => w.Chosen, TimeSpan.FromMilliseconds(200));
            Assert.False(w.Chosen, "one letter alone went ahead");
            ActionButton.AltHeldForTest = () => true;
            Assert.False(AccessKeyManager.IsKeyRegistered(source, "K"), "the way out has a letter");
            Assert.True(AccessKeyManager.IsKeyRegistered(source, "R"));
            _ = AccessKeyManager.ProcessKey(source, "R", false);
            Assert.True(Sta.Until(() => w.Chosen), "Alt and the letter did not go ahead");
        }
        finally
        {
            ActionButton.AltHeldForTest = null;
            w.Close();
        }
    });

    [Fact]
    public void ItShowsTheSentenceAndTwoButtonsThatSayWhatTheyDoAndTheTitleIsTheAppsName() => Sta.Run(() =>
    {
        ConfirmWindow w = new(App, Asks("Remove it?", "Remove sharing", "Keep it"));
        Assert.Equal("Remove it?", w.AQuestion.Text);          // a sentence that is only a question is the question
        Assert.Equal(Visibility.Collapsed, w.ALine.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AMore.Visibility);
        Assert.Equal("Remove sharing", w.AYes.Content);
        Assert.Equal("Keep it", w.ANo.Content);
        Assert.Equal("Remove sharing", AutomationProperties.GetName(w.AYes));
        Assert.Equal("Keep it", AutomationProperties.GetName(w.ANo));
        Assert.NotEmpty(AutomationProperties.GetHelpText(w.AYes));
        Assert.NotEmpty(AutomationProperties.GetHelpText(w.ANo));
        Assert.Equal(App, w.Title);
        Assert.Equal(App, AutomationProperties.GetName(w));
        Assert.Equal("The question, scrolling text", AutomationProperties.GetName(w.AScroll));
        w.Close();
        Assert.Throws<ArgumentException>(() => new ConfirmWindow(App, Asks(" ", "Yes", "No")));
        Assert.Throws<ArgumentException>(() => new ConfirmWindow(App, Asks("Sure?", "", "No")));
        Assert.Throws<ArgumentException>(() => new ConfirmWindow(" ", Asks("Sure?", "Yes", "No")));   // whose window is it: the caller says
        Assert.Throws<ArgumentException>(() => ConfirmWindow.Notice("", "It could not be opened."));
    });

    [Fact]
    public void EnterAndEscAreTheSafeButtonAndGoingAheadNeedsTheOtherOne() => Sta.Run(() =>
    {
        ConfirmWindow w = new(App, Asks("Remove it?", "Remove sharing", "Keep it"));
        Assert.True(w.ANo.IsDefault && w.ANo.IsCancel);          // as the message box was: the default is no
        Assert.False(w.AYes.IsDefault || w.AYes.IsCancel);
        Looks.ShowOutOfSight(w);
        Assert.Same(w.ANo, Looks.Focused(w));                    // the keyboard starts on the safe button
        Assert.False(w.Chosen);
        Click(w.AYes);
        Assert.True(w.Chosen);
        Assert.True(Looks.DialogEndedByKey(new ConfirmWindow(App, Asks("Remove it?", "Remove sharing", "Keep it")), Looks.Esc));
        ConfirmWindow entered = new(App, Asks("Remove it?", "Remove sharing", "Keep it"));
        Assert.True(Looks.DialogEndedByKey(entered, Looks.Enter));
        Assert.False(entered.Chosen);                            // Enter said no
    });

    [Fact]
    public void ANoticeHasTheOneButtonAndNoQuestion() => Sta.Run(() =>
    {
        ConfirmWindow w = ConfirmWindow.Notice(App, "It could not be opened.");
        Assert.True(w.IsNotice);
        Assert.Equal(App, w.Title);
        Assert.Equal(Visibility.Collapsed, w.AYes.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AQuestion.Visibility);
        Assert.Equal("It could not be opened.", w.ALine.Text);   // said whole, nothing behind Learn more
        Assert.Equal(Visibility.Collapsed, w.AMore.Visibility);
        Assert.Equal("Close", w.ANo.Content);                    // a verb, never "OK" (DESIGN_SYSTEM.md section 11)
        Assert.Equal(ConfirmWindow.CloseLabel, w.ANo.Content);
        Assert.True(w.ANo.IsDefault && w.ANo.IsCancel);
        Assert.Equal("The message, scrolling text", AutomationProperties.GetName(w.AScroll));
        w.Close();
    });

    /// <summary>A notice with a fix (DESIGN_SYSTEM.md section 11, every fix is a button): its statement is the title, the fix is the main
    /// button and has Enter and the keyboard, Close keeps Esc.</summary>
    [Fact]
    public void ANoticeWithAFixHasItsStatementAndTheFixAsTheMainButton() => Sta.Run(() =>
    {
        ConfirmWindow w = ConfirmWindow.Notice(App, "It was not removed", "Remove it from Windows' list of apps.", "Open installed apps");
        Assert.True(w.IsNotice);
        Assert.Equal("It was not removed", w.AQuestion.Text);
        Assert.Equal(Visibility.Visible, w.AQuestion.Visibility);
        Assert.Equal(AutomationHeadingLevel.Level1, AutomationProperties.GetHeadingLevel(w.AQuestion));
        Assert.Equal("Remove it from Windows' list of apps.", w.ALine.Text);
        Assert.Equal(Visibility.Visible, w.AYes.Visibility);
        Assert.Equal("Open installed apps", w.AYes.Content);
        Assert.Equal("Close", w.ANo.Content);
        Assert.Same(w.TryFindResource("Brand.Style.Button.Primary"), w.AYes.Style);
        Assert.Same(w.TryFindResource("Brand.Style.Button.Secondary"), w.ANo.Style);
        Assert.True(w.AYes.IsDefault && !w.AYes.IsCancel);
        Assert.True(w.ANo.IsCancel && !w.ANo.IsDefault);
        Assert.Equal(ConfirmWindow.FixesHelp, AutomationProperties.GetHelpText(w.AYes));
        Assert.Equal(ConfirmWindow.ClosesNoticeHelp, AutomationProperties.GetHelpText(w.ANo));
        Assert.Equal("The message, scrolling text", AutomationProperties.GetName(w.AScroll));
        Assert.Equal("It was not removed Remove it from Windows' list of apps.", w.Copy.Spoken);
        Looks.ShowOutOfSight(w);
        Assert.Same(w.AYes, Looks.Focused(w));
        // the blue button is rightmost, as in a question: Close, then the fix
        Assert.True(w.ANo.TranslatePoint(new Point(0, 0), w).X < w.AYes.TranslatePoint(new Point(0, 0), w).X);
        Click(w.AYes);
        Assert.True(w.Chosen);
        ConfirmWindow escaped = ConfirmWindow.Notice(App, "It was not removed",
            "Remove it from Windows' list of apps.", "Open installed apps");
        Assert.True(Looks.DialogEndedByKey(escaped, Looks.Esc));
        Assert.False(escaped.Chosen);                            // Esc is Close
        ConfirmWindow entered = ConfirmWindow.Notice(App, "It was not removed",
            "Remove it from Windows' list of apps.", "Open installed apps");
        Assert.True(Looks.DialogEndedByKey(entered, Looks.Enter));
        Assert.True(entered.Chosen);                             // Enter is the fix
        ConfirmWindow plain = ConfirmWindow.Notice(App, "It was not removed", "Open it to check.", null);
        Assert.Equal(Visibility.Collapsed, plain.AYes.Visibility);
        Assert.True(plain.ANo.IsDefault && plain.ANo.IsCancel);
        plain.Close();
        Assert.Throws<ArgumentException>(() => ConfirmWindow.Notice(App, "Stated", "Said.", " "));
    });

    /// <summary>A question whose yes removes something wears the quiet-danger button for it, as a removal does wherever else it is offered;
    /// the safe button stays the main one.</summary>
    [Fact]
    public void AQuestionThatRemovesShowsItsYesAsADangerButton() => Sta.Run(() =>
    {
        ConfirmWindow removes = new(App, Asks("Remove it?", "Remove sharing", "Keep it") with { Removes = true });
        Assert.Same(removes.TryFindResource("Brand.Style.Button.QuietDanger"), removes.AYes.Style);
        Assert.Same(removes.TryFindResource("Brand.Style.Button.Primary"), removes.ANo.Style);
        Assert.True(removes.ANo.IsDefault && removes.ANo.IsCancel);
        removes.Close();
        ConfirmWindow keeps = new(App, Asks("Update it?", "Update", "Not now"));
        Assert.Same(keeps.TryFindResource("Brand.Style.Button.Secondary"), keeps.AYes.Style);
        keeps.Close();
    });

    /// <summary>
    /// A question whose yes is the safe, expected action (an update, a put-back, a save) makes it the one main button: blue, rightmost,
    /// with Enter and the keyboard, and the way out ("Not now") is the quiet button before it that Esc presses.
    /// Without the flag the safe-first shape is unchanged (the tests above).
    /// </summary>
    [Fact]
    public void AQuestionWhoseYesIsTheExpectedActionMakesItTheMainButtonAndTheWayOutIsQuiet() => Sta.Run(() =>
    {
        ConfirmCopy update = Asks("Update it?", "Update", "Not now") with { GoesAheadIsMain = true };
        ConfirmWindow w = new(App, update);
        Assert.Same(w.TryFindResource("Brand.Style.Button.Primary"), w.AYes.Style);
        Assert.Same(w.TryFindResource("Brand.Style.Button.Secondary"), w.ANo.Style);
        Assert.True(w.AYes.IsDefault && !w.AYes.IsCancel);
        Assert.True(w.ANo.IsCancel && !w.ANo.IsDefault);
        Assert.Equal(ConfirmWindow.GoesAheadHelp, AutomationProperties.GetHelpText(w.AYes));   // it still says what it does
        Assert.Equal(ConfirmWindow.ChangesNothingHelp, AutomationProperties.GetHelpText(w.ANo));
        Looks.ShowOutOfSight(w);
        Assert.Same(w.AYes, Looks.Focused(w));
        // the blue button is rightmost
        Assert.True(w.ANo.TranslatePoint(new Point(0, 0), w).X < w.AYes.TranslatePoint(new Point(0, 0), w).X);
        Click(w.AYes);
        Assert.True(w.Chosen);
        ConfirmWindow escaped = new(App, update);
        Assert.True(Looks.DialogEndedByKey(escaped, Looks.Esc));
        Assert.False(escaped.Chosen);                            // Esc is "Not now"
        ConfirmWindow entered = new(App, update);
        Assert.True(Looks.DialogEndedByKey(entered, Looks.Enter));
        Assert.True(entered.Chosen);                             // Enter is the action
        // a removal is never the main button (DESIGN_SYSTEM.md section 5): the two flags together are refused
        Assert.Throws<ArgumentException>(() => new ConfirmWindow(App, update with { Removes = true }));
    });

    [Fact]
    public void TheTextFollowsWindowsTextSizeAndScrollsReachablyWhenTooLong() => Sta.Run(() =>
    {
        double at100 = new ConfirmWindow(App, Says("x", "Yes", "No")).ALine.FontSize;
        using (TextScale.Force(200))
        {
            ConfirmWindow big = new(App, Says("x", "Yes", "No"));
            Assert.Equal(at100 * 2, big.ALine.FontSize, 0.01);
            Assert.Equal(at100 * 2, big.AYes.FontSize, 0.01);
            big.Close();
        }
        (double title100, double header100) = TitleAndHeaderSizes();
        using (TextScale.Force(200))
        {
            (double title200, double header200) = TitleAndHeaderSizes();
            Assert.Equal(title100 * 2, title200, 0.01);     // the question's own title scales too
            Assert.Equal(header100 * 2, header200, 0.01);   // and so does the Learn more header
        }
        ConfirmWindow w = new(App, Says(string.Join(" ", Enumerable.Repeat("A very long sentence that goes on.", 200)), "Yes", "No"));
        w.MaxHeight = 300;
        Looks.ShowOutOfSight(w);
        Assert.True(w.AScroll.ScrollableHeight > 0);
        Assert.True(w.AScroll.IsTabStop);                         // the keyboard can scroll it
        Rect line = Looks.Placed(w.ALine, w.AScroll);
        Assert.Equal((28, 28), (line.Left, w.AScroll.ActualWidth - line.Right));   // the bar lies in the margin: nothing moves sideways
        w.Close();
    });

    [Fact]
    public void AnAddressInANoticeIsHeardWithItAndCanBeSelected() => Sta.Run(() =>
    {
        ConfirmWindow w = ConfirmWindow.Notice(App, "The page did not open", "In your browser, go to", null, "example.com/downloads");
        Looks.ShowOutOfSight(w);
        Assert.Equal("The page did not open In your browser, go to example.com/downloads", AutomationProperties.GetName(w.AQuestion));
        Assert.True(w.AAddress.IsVisible && w.AAddress.IsReadOnly && w.AAddress.IsTabStop);
        w.AAddress.SelectAll();
        Assert.Equal("example.com/downloads", w.AAddress.SelectedText);
        Assert.Same(w.ANo, FocusManager.GetFocusedElement(w));   // the keyboard still starts on Close
        w.Close();
        ConfirmWindow plain = ConfirmWindow.Notice(App, "The page did not open", "Try again.", null);
        Assert.Equal(Visibility.Collapsed, plain.AAddress.Visibility);
        plain.Close();
    });

    [Fact]
    public void ItsPageHasTheMarginsOfTheProgressWindowThatTakesItsPlace() => Sta.Run(() =>
    {
        ConfirmWindow question = new(App, Full);
        ProgressWindow progress = new();
        Assert.Equal(((FrameworkElement)progress.AScroll.Content).Margin, ((FrameworkElement)question.AScroll.Content).Margin);
        progress.Close();
        question.Close();
    });

    [Fact]
    public void ItShowsTheQuestionOneLineAndLearnMoreClosedAndEveryWordIsTheCopys() => Sta.Run(() =>
    {
        ConfirmWindow w = new(App, Full);
        Assert.Equal(Full.Question, w.AQuestion.Text);
        Assert.Equal(AutomationHeadingLevel.Level1, AutomationProperties.GetHeadingLevel(w.AQuestion));
        Assert.Equal(Full.Line, w.ALine.Text);
        Assert.Equal(Visibility.Visible, w.AMore.Visibility);
        Assert.False(w.AMore.IsExpanded);                          // closed until the person opens it
        Assert.Equal("Learn more", w.AMore.Header);
        Assert.Equal("Learn more", AutomationProperties.GetName(w.AMore));
        Assert.Equal(Full.More, w.AMoreText.Text);
        Assert.Equal(Full.Yes, w.AYes.Content);
        Assert.Equal(Full.No, w.ANo.Content);
        Assert.Same(w.TryFindResource("Brand.Style.Button.Primary"), w.ANo.Style);     // the safe button is the main one
        Assert.Same(w.TryFindResource("Brand.Style.Button.Secondary"), w.AYes.Style);
        Assert.Equal(new Thickness(0, 8, 0, 0), w.ALine.Margin);                       // on the 4 px grid
        Assert.Equal(new Thickness(0, 8, 0, 0), w.AMore.Margin);
        Assert.Equal(new Thickness(0), w.AYes.Margin);                                 // the gap is the footer row's, across and down
        Assert.Equal(8, Assert.IsType<ButtonRow>(w.AYes.Parent).Gap);
        w.Close();
    });

    [Theory]
    [InlineData(System.Windows.Input.Key.Enter)]
    [InlineData(System.Windows.Input.Key.Space)]
    public void EnterAndSpaceOnLearnMoreOpenAndCloseItAndNeverPressTheSafeButtonThatIsTheWindowsDefaultAndCancel(
        System.Windows.Input.Key key) =>
        Sta.Run(() =>
        {
            ConfirmWindow w = new(App, Full);
            Looks.ShowOutOfSight(w);
            Assert.True(w.ANo.IsDefault && w.ANo.IsCancel);
            ToggleButton header = (ToggleButton)w.AMore.Template.FindName("AHeader", w.AMore);
            _ = header.Focus();
            Assert.Same(header, Looks.Focused(w));
            Assert.True(Looks.Press(w, key));
            Assert.True(w.AMore.IsExpanded);
            Assert.False(w.Chosen);
            // the window is still there: the safe button (default and cancel) was not pressed, so the person can read on
            Assert.True(w.IsVisible);
            Assert.True(Looks.Press(w, key));
            Assert.False(w.AMore.IsExpanded);
            Assert.True(w.IsVisible);
            w.Close();
        });

    [Fact]
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out
    public void TheQuestionIsHeardAsTheWindowOpensAndTheButtonsSayOnlyWhatTheyDo() => Sta.Run(() =>
    {
        ConfirmWindow w = new(App, Full);
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            Looks.ShowOutOfSight(w);
            Assert.True(Sta.Until(() => said.Count >= 1), "the question was not announced as the window opened");
            _ = Sta.Until(() => said.Count > 1, TimeSpan.FromMilliseconds(400));   // and nothing follows it
        }
        string spoken = Full.Question + " " + Full.Line;
        Assert.Equal(spoken, Full.Spoken);
        // what a screen reader gets: ONE live announcement as it opens, and not the same words again as the window's description
        Assert.Equal(string.Empty, HelpOf(w));
        Assert.Equal([(UIElement)w.AQuestion], said);
        Assert.Equal(spoken, System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AQuestion).GetName());
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.AQuestion));
        Assert.Equal(ConfirmWindow.GoesAheadHelp, HelpOf(w.AYes));
        Assert.Equal("Keeps the sample.", HelpOf(w.ANo));         // a copy's own help for the "no" button
        Assert.Same(w.ANo, Looks.Focused(w));
        w.Close();
        ConfirmWindow plain = new(App, Asks("Sure?", "Yes", "No"));
        Assert.Equal(ConfirmWindow.ChangesNothingHelp, HelpOf(plain.ANo));
        plain.Close();

        ConfirmWindow notice = ConfirmWindow.Notice(App, "It could not be opened.");
        List<UIElement> noticeSaid = [];
        using (LiveRegion.Watch(noticeSaid))
        {
            Looks.ShowOutOfSight(notice);
            Assert.True(Sta.Until(() => noticeSaid.Count >= 1), "the notice was not announced as the window opened");
        }
        Assert.Equal([(UIElement)notice.ALine], noticeSaid);   // a notice is its sentence, said as it opens
        Assert.Equal(ConfirmWindow.ClosesNoticeHelp, HelpOf(notice.ANo));
        Assert.Equal(string.Empty, HelpOf(notice));
        notice.Close();
    });

    [Fact]
    public void TheSpokenWordsAreTheQuestionAndItsLineAndSkipWhatIsEmpty()
    {
        Assert.Equal("Sure? It is.", new ConfirmCopy("Sure?", "It is.", "", "Yes", "No").Spoken);
        Assert.Equal("Sure?", Asks("Sure?", "Yes", "No").Spoken);
        Assert.Equal("It is.", Says("It is.", "Yes", "No").Spoken);
    }

    [Fact]
    public void TheLibraryLeavesNoWindowsMessageBoxInTheWindowsItGives()
    {
        string source = File.ReadAllText(Path.Join(RepoRoot, "src", "Sgc.Shell", "ConfirmWindow.xaml.cs"));
        Assert.DoesNotContain("MessageBox", source, StringComparison.Ordinal);   // Windows' box ignores Text size
    }

    private static string RepoRoot
    {
        get
        {
            string? dir = AppContext.BaseDirectory;
            while (dir is not null && !File.Exists(Path.Join(dir, "AGENTS.md"))) { dir = Path.GetDirectoryName(dir); }
            return dir ?? throw new InvalidOperationException("The repository root was not found.");
        }
    }
}
