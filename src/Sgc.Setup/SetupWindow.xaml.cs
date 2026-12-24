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
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Setup;

/// <summary>
/// The family's setup window (DESIGN_SYSTEM.md section 10). It draws the screen it is given (<see cref="Present"/>) and says which button was pressed
/// (<see cref="Pressed"/>); what a run does is <see cref="SetupApplication"/>'s, and which screen comes when is <see cref="SetupScreens"/>'.
/// </summary>
public sealed partial class SetupWindow : Window
{
    private readonly SetupFacts _facts;
    private SetupWords _words;
    private SetupScreen? _screen;
    private UIElement? _focusOnLoad;
    private readonly List<CheckBox> _choices = [], _additions = [];
    private IReadOnlyList<string> _notSaved = [];
    private bool _offered, _pageOpening;

    /// <summary>Makes the window for an app, on the checking screen.</summary>
    /// <param name="facts">The app's name, mark, craft and words.</param>
    public SetupWindow(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        _facts = facts;
        _words = facts.Words;
        BrandWindow.Prepare(this);
        InitializeComponent();
        Title = facts.AppName + " setup";   // in the title bar, in the taskbar and to a screen reader: the app's own window may be beside it
        WindowBar.Give(this, facts.Mark, moves: false, BarOver.Picture);   // the function, not the picture: the bar makes the mark again when Windows' theme or high contrast changes
        APicture.Craft = Safe(facts.Craft);
        ALineSaid.SaidBy = ASaid.SaidBy = ANotSaved.SaidBy = AHero;
        ShowLinkWords();
        ALicence.Click += (_, _) => PressLink(SetupLink.Licence);
        APrivacy.Click += (_, _) => PressLink(SetupLink.Privacy);
        AMore.Turned += (_, _) => Fold(AMore, AOptions, AParagraphs);
        AOptions.Turned += (_, _) => Fold(AOptions, AMore, ATicks);
        if (facts.Options is { } options)
        {
            AOptions.Content = options.Button;
            foreach (SetupChoice choice in options.Choices) { _choices.Add(Tick(ATicks, choice.Label, choice.Line, out _)); }
            foreach (SetupAddition addition in options.Additions) { _additions.Add(Tick(ATicks, addition.Label, addition.Line, out _)); }
        }
        if (facts.Removal is { } removal)
        {
            _removal = Tick(ARemoval, removal.Label, removal.Line, out _removalLine);
            _removalKept = new TextBlock();
            _removalKept.SetResourceReference(StyleProperty, "Brand.Style.Text.Secondary");
            // both lines keep their room, so the box stays under the pointer when it is turned over
            Panel words = (Panel)_removalLine!.Parent;
            words.Children.Remove(_removalLine);
            _ = words.Children.Add(new Grid { Children = { _removalLine, _removalKept } });
            _removal.Checked += (_, _) => SayRemoval();
            _removal.Unchecked += (_, _) => SayRemoval();
        }
        Loaded += (_, _) =>
        {
            if (_focusOnLoad is { } target) { _ = target.Focus(); }
            _focusOnLoad = null;
        };
        PreviewKeyDown += (_, e) => e.Handled |= e.Key is Key.Enter or Key.Space && _changed is { } at && Clock() - at < Settle;
        APrimary.Click += (_, _) => Press(_screen?.Primary ?? SetupButton.None);
        ASecondary.Click += (_, _) => Press(_screen?.Secondary ?? SetupButton.None);
        ADanger.Click += (_, _) => Press(_screen?.Danger ?? SetupButton.None);
        Closing += OnClosing;
        AScroll.SizeChanged += (_, e) => AFill.MinHeight = Math.Floor(e.NewSize.Height);   // whole units: the exact height can round past the view, and a bar with nothing to scroll would stay
        ScrollAccess.FitToScreen(this);   // never taller than the screen it is on (DESIGN_SYSTEM.md section 5): at large text the page scrolls and the footer stays in view
        ScrollAccess.KeyboardReachable(AScroll, facts.AppName + " setup, scrolling text");   // and the keyboard can scroll it when there is something to scroll to
        Present(SetupScreens.For(SetupStep.Checking, SetupJob.Install, SetupRefusal.None, facts.Words));
    }

    /// <summary>How long Enter and Space press nothing after the buttons change what they do: a second press meant for the button before must not press the one that took its place.</summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    /// <summary>The time since some moment, which only goes on; a test sets its own.</summary>
    internal Func<TimeSpan> Clock { get; set; } = () => TimeSpan.FromSeconds(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

    private TimeSpan? _changed;

    /// <summary>A button was pressed, or the window's close box (as Cancel while a job runs, as Close otherwise).</summary>
    public event Action<SetupButton>? Pressed;

    /// <summary>A link that opens a page was pressed.</summary>
    public event Action<SetupLink>? LinkPressed;

    /// <summary>Takes the app's words anew, for the pages shown from now on.</summary>
    /// <param name="words">The words.</param>
    public void Use(SetupWords words)
    {
        ArgumentNullException.ThrowIfNull(words);
        _words = words;
        ShowLinkWords();
    }

    private void ShowLinkWords()
    {
        AMore.Content = _words.LearnMoreButton;
        ALicence.Content = _words.LicenceLink;
        APrivacy.Content = _words.PrivacyLink;
    }

    /// <summary>The screen on show.</summary>
    public SetupScreen Screen => _screen ?? throw new InvalidOperationException("No screen yet.");

    /// <summary>The window may close: set once the run is over, so the close box closes instead of cancelling.</summary>
    public bool MayClose { get; set; } = true;

    /// <summary>Where the tick boxes under Options stand; null when the window does not offer them.</summary>
    public SetupPicks? Picks => _offered ? new([.. _choices.Select(box => box.IsChecked == true)], [.. _additions.Select(box => box.IsChecked == true)]) : null;

    /// <summary>
    /// Offers Options on the page before a first install, with each of <see cref="SetupOptions.Choices"/> standing as the person last chose and nothing added.
    /// Null offers nothing, as does an app with no <see cref="SetupFacts.Options"/>.
    /// </summary>
    /// <param name="choices">The person's choices so far, one for each of the app's, in its order.</param>
    public void Offer(IReadOnlyList<bool>? choices)
    {
        _offered = choices is not null && _facts.Options is not null && choices.Count == _choices.Count;
        for (int i = 0; i < _choices.Count; i++) { _choices[i].IsChecked = _offered && choices![i]; }
        foreach (CheckBox box in _additions) { box.IsChecked = false; }
        // drawn as they stand while they are still out of sight, or a box that is ticked would be seen ticking itself as Options opens (DESIGN_SYSTEM.md section 9.2)
        foreach (CheckBox box in _choices) { _ = box.ApplyTemplate(); }
        ShowOptions();
    }

    /// <summary>Whether what the Remove page asks about is to go too; null when it was not asked.</summary>
    public bool? RemovalPicked => _removalOffered ? _removal!.IsChecked == true : null;

    /// <summary>Asks on the Remove page about what the app made (<see cref="SetupFacts.Removal"/>), or does not. Call it before the page is shown.</summary>
    /// <param name="kept">What the page says while the box is not ticked; null when the thing is not on this PC.</param>
    /// <param name="ticked">How the box stands: ticked, unless the person decided otherwise in an earlier try.</param>
    public void OfferRemoval(string? kept, bool ticked = true)
    {
        _removalOffered = !string.IsNullOrWhiteSpace(kept) && _removal is not null;
        if (_removal is not { } box) { return; }
        _removalKept!.Text = kept ?? string.Empty;
        box.IsChecked = ticked;
        _ = box.ApplyTemplate();   // drawn as it stands, not seen ticking itself (DESIGN_SYSTEM.md section 9.2)
        SayRemoval();
        ShowOptions();
    }

    private CheckBox? _removal;
    private TextBlock? _removalLine, _removalKept, _removalMore;
    private bool _removalOffered;

    private void SayRemoval()
    {
        if (_removal is not { } box || _facts.Removal is not { } removal) { return; }
        bool goes = box.IsChecked == true;
        _removalLine!.Visibility = Kept(goes);
        _removalKept!.Visibility = Kept(!goes);
        AutomationProperties.SetHelpText(box, goes ? removal.Line : _removalKept.Text);
        if (_removalMore is { } more) { more.Visibility = Kept(goes); }

        static Visibility Kept(bool on) => on ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>Says on the last page what could not be saved, and where to set it instead: one line for each.</summary>
    /// <param name="lines">The <see cref="SetupChoice.NotSaved"/> of each choice that was not saved.</param>
    public void SayNotSaved(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        _notSaved = lines;
        ShowOptions();
    }

    /// <summary>
    /// The links that open a page ask for nothing more while one is being opened. They stay on, since a control that is turned off loses the keyboard
    /// and leaves a screen reader nowhere.
    /// </summary>
    /// <param name="waiting">True while it is being opened.</param>
    public void PageOpening(bool waiting) => _pageOpening = waiting;

    /// <summary>Shows a page's address under the links and announces it, each time Windows would not open the page. The keyboard stays on the link.</summary>
    /// <param name="link">The link that was pressed.</param>
    public void ShowAddress(SetupLink link)
    {
        if (_screen is not { HasLinks: true } || _facts.PageOf(link) is not { Length: > 0 } address) { return; }   // another page is on show by now
        AAddress.Visibility = Visibility.Visible;   // first: a screen reader is told of what is there
        LiveRegion.Say(AAddress, address, always: true);
        Reveal(AAddress);
    }

    private void PressLink(SetupLink link)
    {
        if (!_pageOpening) { LinkPressed?.Invoke(link); }
    }

    // what a link opens is on show under the row while it is open. One at a time; Options stands in the place of the facts
    private void Fold(FoldLink link, FoldLink other, FrameworkElement opens)
    {
        if (link.IsOpen) { other.IsOpen = false; }
        BrandMotion.SetUnfolded(opens, link.IsOpen);   // as every Learn more of the family unfolds
        opens.Visibility = Shown(link.IsOpen);         // folded away at once: what it stood in the place of is back
        ShowFacts();
        if (link.IsOpen) { Reveal(opens); }
    }

    private void ShowFacts() => ASaid.Visibility = Shown(_screen is { Page.Facts.Count: > 0 } && !AOptions.IsOpen);

    // scrolls down to the end of what was just opened, but never so far that the row it was opened from is out of view: the keyboard is there
    private void Reveal(FrameworkElement opened) => _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
    {
        if (!opened.IsVisible) { return; }
        AScroll.UpdateLayout();
        double end = opened.TransformToAncestor(AFill).Transform(new Point(0, opened.ActualHeight)).Y;
        double row = ALinks.TransformToAncestor(AFill).Transform(default).Y;
        double to = Math.Min(end - AScroll.ViewportHeight, row);
        if (to > AScroll.VerticalOffset) { AScroll.ScrollToVerticalOffset(to); }
    });

    private static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    // a tick box: its words, and one short line under them when there is more to say
    private static CheckBox Tick(Panel into, string label, string line, out TextBlock? under)
    {
        StackPanel words = new();
        under = null;
        TextBlock said = new() { Text = label };
        said.SetResourceReference(StyleProperty, "Brand.Style.Text.Body");
        _ = words.Children.Add(said);
        if (line.Length > 0)
        {
            TextBlock more = new() { Text = line };
            more.SetResourceReference(StyleProperty, "Brand.Style.Text.Secondary");
            _ = words.Children.Add(more);
            under = more;
        }
        // the box's name and help text say these lines, so they are heard once and a point on them finds the box
        Sgc.Shell.Design.SaidByStatement heard = new() { Child = words };
        CheckBox box = new() { Content = heard, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4) };
        box.SetResourceReference(StyleProperty, "Brand.Style.CheckBox");
        heard.SaidBy = box;
        AutomationProperties.SetName(box, label);
        AutomationProperties.SetHelpText(box, line);
        _ = into.Children.Add(box);
        return box;
    }

    // the links of the page on show, and on the last page what could not be saved
    private void ShowOptions()
    {
        bool pages = _screen is { HasLinks: true };
        AMore.Visibility = Shown(_screen is { Page.LearnMore.Count: > 0 });
        AOptions.Visibility = Shown(_offered && _screen is { Step: SetupStep.Ready, Job: SetupJob.Install });
        ALicence.Visibility = Shown(pages && _facts.LicencePage.Length > 0);
        APrivacy.Visibility = Shown(pages && _facts.PrivacyPage.Length > 0);
        if (AOptions.Visibility != Visibility.Visible) { AOptions.IsOpen = false; }
        ARemoval.Visibility = Shown(_removalOffered && _screen is { Step: SetupStep.Ready, Job: SetupJob.Remove });
        ALinks.Visibility = Shown(ALinks.Children.Cast<UIElement>().Any(link => link.Visibility == Visibility.Visible));
        bool say = _notSaved.Count > 0 && _screen is { Step: SetupStep.Done };
        ANotSaved.Visibility = Shown(say);
        ANotSavedHeading.Text = _words.NotSavedHeading;
        ANotSavedLine.Text = string.Join(Environment.NewLine, _notSaved);
        if (say) { AHero.More = [.. _screen!.Page.Facts, _words.NotSavedHeading, .. _notSaved]; }   // heard with the statement, the heading first
    }

    /// <summary>Shows a screen.</summary>
    /// <param name="screen">The screen.</param>
    public void Present(SetupScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        SetupScreen? before = _screen;
        _screen = screen;
        _cancelling = false;
        if (before is not null && (before.Primary, before.Secondary) != (screen.Primary, screen.Secondary)) { _changed = Clock(); }
        SetupWords words = _words;
        AHero.Checking = screen.WithoutShape;
        AHero.Level = screen.Level;
        AHero.Headline = screen.Page.Headline;
        AHero.Line = ALine.Text = screen.ShowsProgress ? string.Empty : screen.Page.Line;   // while a job runs its line is its step
        AHero.Status = screen.Status;
        ALineSaid.Visibility = Shown(ALine.Text.Length > 0);
        // after a job its facts (the error number) are quieter than the line, as a note is; before one they are read. An install's are sentences, so they are read from the left
        AFacts.ItemTemplate = (DataTemplate)FindResource(!screen.WithoutShape ? "ADoneFact" : screen.Job == SetupJob.Install ? "AConsentFact" : "AFact");
        AFacts.ItemsSource = screen.Page.Facts;
        AHero.More = screen.Page.Facts;
        AStep.Visibility = Shown(screen.ShowsProgress);
        ABar.Visibility = Shown(screen.ShowsProgress || screen.Step == SetupStep.Checking);
        if (before?.Step != screen.Step) { ABar.Value = 0; }   // empty while the PC is looked at: how long that takes is not known
        if (screen.ShowsProgress && before?.Step != SetupStep.Working)
        {
            _step = words.Preparing;
            LiveRegion.Say(AStep, ProgressLine.Ongoing(words.Preparing), always: true);   // a new job, whatever the last one ended on
        }
        AParagraphs.Children.Clear();
        for (int i = 0; i < screen.Page.LearnMore.Count; i++)
        {
            // what opens is secondary text, as in every Learn more of the family; the consent facts stay on show above it, in Body
            TextBlock paragraph = DialogLook.Line(this, "Brand.Style.Text.Secondary", screen.Page.LearnMore[i], i == 0 ? 0 : 8);
            paragraph.TextWrapping = TextWrapping.Wrap;
            _ = AParagraphs.Children.Add(paragraph);
        }
        _removalMore = null;
        if (_removalOffered && _facts.Removal is { More.Length: > 0 } removal && screen is { Step: SetupStep.Ready, Job: SetupJob.Remove, Page.LearnMore.Count: > 0 })
        {
            _removalMore = DialogLook.Line(this, "Brand.Style.Text.Secondary", removal.More, 8);
            _removalMore.TextWrapping = TextWrapping.Wrap;
            _ = AParagraphs.Children.Add(_removalMore);
            SayRemoval();
        }
        if (before?.Page != screen.Page)
        {
            AMore.IsOpen = AOptions.IsOpen = false;
            AAddress.Visibility = Visibility.Collapsed;
            AScroll.ScrollToTop();
        }
        ShowOptions();
        ShowFacts();
        Dress(APrimary, screen.Primary, screen, words);
        Dress(ASecondary, screen.Secondary, screen, words);
        // the button that starts the job wears the UAC shield, as Windows' guideline asks: setup asks for permission as soon as it is pressed, for every job.
        // Try again does not wear it: Burn keeps the elevated engine it started until setup closes (wixtoolset/wix src/burn/engine/core.cpp elevates only
        // while there is no companion pipe), so a second try asks only when the first was refused permission, and only an action that always asks wears
        // the shield (DESIGN_SYSTEM.md section 6)
        ActionButton.Shield(APrimary, screen.Primary == SetupButton.Go);
        ActionButton.Shield(ASecondary, screen.Secondary == SetupButton.Go);
        // on the removal question Remove sits where a plain button would, so there it wears the quiet danger look, as the confirmation window's removal does
        ASecondary.SetResourceReference(StyleProperty, screen is { Job: SetupJob.Remove, Secondary: SetupButton.Go } ? "Brand.Style.Button.QuietDanger" : "Brand.Style.Button.Secondary");
        Dress(ADanger, screen.Danger, screen, words);
        MayClose = screen.Step != SetupStep.Working;
        if (before?.Step != screen.Step || before.Job != screen.Job) { FocusStart(screen, before?.Step == SetupStep.Working); }
    }

    /// <summary>
    /// Turns the buttons off while something a button asked for opens, so a second press asks for nothing twice; the window still moves, redraws
    /// and closes. Afterwards the keyboard goes to the primary button, since the pressed one may have been taken away.
    /// </summary>
    public void Waiting(bool waiting)
    {
        if (waiting) { _cancelling = false; }   // the job ended before a cancel could stop it: what comes now is a step again
        APrimary.IsEnabled = ASecondary.IsEnabled = ADanger.IsEnabled = !waiting;
        if (!waiting && IsLoaded) { _ = APrimary.Focus(); }
    }

    /// <summary>
    /// Turns Cancel off while the job runs on: it can no longer be stopped, only finished. The keyboard, if it was on Cancel, goes to the statement. The next screen
    /// has its buttons on again (<see cref="Waiting"/>).
    /// </summary>
    /// <param name="dropped">Whether a cancel was asked for but not passed on: the job's step shows again in the place of <see cref="Cancelling"/>.</param>
    public void TooLateToCancel(bool dropped)
    {
        if (_screen?.Step != SetupStep.Working) { return; }
        if (ASecondary.IsFocused) { _ = AHero.Focus(); }   // also while another window is in front: the keyboard comes back to where it was left
        ASecondary.IsEnabled = false;
        if (dropped && _cancelling)   // said last, so that the keyboard's move comes before it
        {
            _cancelling = false;
            Step(_step);
        }
    }

    /// <summary>Moves the progress bar.</summary>
    /// <param name="percent">0 to 100.</param>
    public void Progress(int percent) => ABar.Value = Math.Clamp(percent, 0, 100);

    /// <summary>Says which step of the job is running, above the progress bar, ending in an ellipsis as every progress line does, and announces a new one.</summary>
    /// <param name="step">The step's words.</param>
    public void Step(string step)
    {
        _step = step;
        if (!_cancelling) { LiveRegion.Say(AStep, ProgressLine.Ongoing(step)); }
    }

    /// <summary>
    /// Says that Cancel was heard, in the step's place, until the run's end is shown or <see cref="TooLateToCancel"/> takes it back: Windows stops a job only between its steps, and may take a while to put things back.
    /// </summary>
    public void Cancelling()
    {
        if (_screen is not { ShowsProgress: true }) { return; }
        LiveRegion.Say(AStep, ProgressLine.Ongoing(_words.Cancelling));
        _cancelling = true;
    }

    private bool _cancelling;
    private string _step = string.Empty;   // the job's last step, also while the line says that it is cancelling

    // the app's drawing is made as the window is drawn: one that fails leaves the ring alone, and never costs a person the window
    private static Func<CraftLook, Drawing>? Safe(Func<CraftLook, Drawing>? craft) => craft is null ? null : look =>
    {
#pragma warning disable CA1031   // whatever the drawing does wrong
        try { return craft(look) ?? new DrawingGroup(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return new DrawingGroup(); }
#pragma warning restore CA1031
    };

    private static void Dress(Button button, SetupButton what, SetupScreen screen, SetupWords words)
    {
        button.Visibility = Shown(what != SetupButton.None);
        string label = screen.Label(what, words);
        button.Content = label;
        AutomationProperties.SetName(button, what == SetupButton.AskRemove ? words.RemoveButtonSpoken : label);   // the button is short, and there is more than one thing to remove on a PC
        AutomationProperties.SetHelpText(button, what == SetupButton.Go ? words.GoHelp : string.Empty);
        button.IsCancel = what is SetupButton.Cancel or SetupButton.Close;   // Esc is always the safe way out, whichever button carries it
    }

    // the keyboard starts on the blue button, which on a removal's question is Cancel, the safe answer, and while a job runs on Cancel. Two exceptions, so that an Enter meant
    // for Cancel never starts a job as the page changes under it: while the PC is looked at it is on the statement, where Enter does nothing, and on a page that follows a
    // job and offers Try again it is on Close
    private void FocusStart(SetupScreen screen, bool afterJob)
    {
        UIElement target = screen.Step switch
        {
            SetupStep.Checking => AHero,
            SetupStep.Working => ASecondary,
            _ when afterJob && screen is { Primary: SetupButton.TryAgain, Secondary: SetupButton.Close } => ASecondary,
            _ => APrimary,
        };
        if (IsLoaded) { _ = target.Focus(); } else { _focusOnLoad = target; }   // the last screen's start, once, when the window has loaded
    }

    private void Press(SetupButton button)
    {
        if (button != SetupButton.None) { Pressed?.Invoke(button); }
    }

    // the close box: while a job runs it asks the job to stop and the window stays until the job says it has; at any other time it closes, as Close does
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (MayClose) { return; }
        e.Cancel = true;
        Press(SetupButton.Cancel);
    }
}
