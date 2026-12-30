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
/// The family's setup window (DESIGN_SYSTEM.md section 10). It only draws: <see cref="SetupApplication"/> runs the job, and
/// <see cref="SetupScreens"/> says which screen comes when.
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

    /// <param name="facts">The app's name, mark, craft and words.</param>
    public SetupWindow(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        _facts = facts;
        _words = facts.Words;
        BrandWindow.Prepare(this);
        InitializeComponent();
        // the function, not the picture: the bar makes the mark again when Windows' theme or high contrast changes
        WindowBar.Give(this, facts.Mark, moves: false, BarOver.Picture, facts.AppName + " setup");
        APicture.Craft = Safe(facts.Craft);
        // whole units: the exact height can round past the view, and a bar with nothing to scroll would stay
        _picture = Made(facts.Picture);
        if (_picture is not null) { PutPicture(_picture); }
        else { AScroll.SizeChanged += (_, e) => AFill.MinHeight = Math.Floor(e.NewSize.Height); }
        ALineSaid.SaidBy = ASaid.SaidBy = ANotSaved.SaidBy = AHero;
        ShowLinkWords();
        ALicence.Click += (_, _) => PressLink(SetupLink.Licence);
        APrivacy.Click += (_, _) => PressLink(SetupLink.Privacy);
        AMore.Turned += (_, _) => Fold(AMore, AOptions, AParagraphs);
        AOptions.Turned += (_, _) => Fold(AOptions, AMore, ATicks);
        APutAway.Click += (_, _) => PutAway(AOptions.IsOpen ? AOptions : AMore);
        if (facts.Options is { } options)
        {
            AOptions.Content = options.Button;
            Panel into = options.Choices.Count + options.Additions.Count == 1 ? AOne : ATicks;
            foreach (SetupChoice choice in options.Choices) { _choices.Add(Tick(into, choice.Label, choice.Line, out _)); }
            foreach (SetupAddition addition in options.Additions) { _additions.Add(Tick(into, addition.Label, addition.Line, out _)); }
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
        PreviewKeyDown += (_, e) => e.Handled |= e.Key is Key.Enter or Key.Space && Settling;
        APrimary.Click += (_, _) => Click(_screen?.Primary ?? SetupButton.None);
        ASecondary.Click += (_, _) => Click(_screen?.Secondary ?? SetupButton.None);
        ADanger.Click += (_, _) => Click(_screen?.Danger ?? SetupButton.None);
        Closing += OnClosing;
        ScrollAccess.FitToScreen(this);   // at large text the page scrolls and the footer stays in view (DESIGN_SYSTEM.md section 5)
        ScrollAccess.KeyboardReachable(AScroll, facts.AppName + " setup, scrolling text");
        Present(SetupScreens.For(SetupStep.Checking, SetupJob.Install, SetupRefusal.None, facts.Words));
    }

    /// <summary>
    /// No button counts for this long after the buttons change, by key, mouse or touch: a second press meant for the button before must not
    /// press the one that took its place.
    /// </summary>
    internal static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    private bool Settling => _changed is { } at && Clock() - at < Settle;

    /// <summary>About as long as Windows itself would keep the window disabled after its question.</summary>
    internal static readonly TimeSpan AfterQuestion = TimeSpan.FromSeconds(1);

    internal Func<TimeSpan> Clock { get; set; } = () => TimeSpan.FromSeconds(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

    private TimeSpan? _changed, _back;
    private bool _away;

    /// <summary>
    /// The window is enabled behind Windows' question. No press counts then, nor for <see cref="AfterQuestion"/>: the second click of a
    /// double click on Yes, or the key that answered, must not press what stands here.
    /// </summary>
    internal bool Away
    {
        get => _away;
        set
        {
            if (_away && !value) { _back = Clock(); }
            _away = value;
        }
    }

    /// <summary>The window's close box counts as Cancel while a job runs, and as Close otherwise.</summary>
    public event Action<SetupButton>? Pressed;

    public event Action<SetupLink>? LinkPressed;

    /// <summary>For the pages shown from now on.</summary>
    public void Use(SetupWords words)
    {
        ArgumentNullException.ThrowIfNull(words);
        _words = words;
        ShowLinkWords();
    }

    private void ShowLinkWords()
    {
        AMore.Content = _words.LearnMoreButton;
        ShowPutAway();
        ALicence.Content = _words.LicenceLink;
        APrivacy.Content = _words.PrivacyLink;
        AutomationProperties.SetHelpText(ALicence, _words.BrowserHelp);
        AutomationProperties.SetHelpText(APrivacy, _words.BrowserHelp);
    }

    public SetupScreen Screen => _screen ?? throw new InvalidOperationException("No screen yet.");

    /// <summary>Set once the run is over, so the close box closes instead of cancelling.</summary>
    public bool MayClose { get; set; } = true;

    /// <summary>Where the choices' tick boxes stand; null when the window does not offer them.</summary>
    public SetupPicks? Picks =>
        _offered ? new([.. _choices.Select(box => box.IsChecked == true)], [.. _additions.Select(box => box.IsChecked == true)]) : null;

    /// <summary>
    /// Offers the tick boxes on the page before a first install, with nothing added. Null offers nothing, as does an app with no
    /// <see cref="SetupFacts.Options"/>.
    /// </summary>
    /// <param name="choices">How the person last chose, one for each of <see cref="SetupOptions.Choices"/>, in its order.</param>
    public void Offer(IReadOnlyList<bool>? choices)
    {
        _offered = choices is not null && _facts.Options is not null && choices.Count == _choices.Count;
        for (int i = 0; i < _choices.Count; i++) { _choices[i].IsChecked = _offered && choices![i]; }
        foreach (CheckBox box in _additions) { box.IsChecked = false; }
        // drawn while they are out of sight, or a ticked box would be seen ticking itself as Options opens (DESIGN_SYSTEM.md section 9.2)
        foreach (CheckBox box in _choices) { _ = box.ApplyTemplate(); }
        ShowOptions();
    }

    /// <summary>Null when the Remove page did not ask.</summary>
    public bool? RemovalPicked => _removalOffered ? _removal!.IsChecked == true : null;

    /// <summary>
    /// Asks on the Remove page about what the app made (<see cref="SetupFacts.Removal"/>), or does not. Call it before the page is shown.
    /// </summary>
    /// <param name="kept">What the page says while the box is not ticked; null when the thing is not on this PC.</param>
    /// <param name="ticked">What the person decided in an earlier try; null for how the app has the box stand.</param>
    public void OfferRemoval(string? kept, bool? ticked = null)
    {
        _removalOffered = !string.IsNullOrWhiteSpace(kept) && _removal is not null;
        if (_removal is not { } box) { return; }
        _removalKept!.Text = kept ?? string.Empty;
        box.IsChecked = ticked ?? _facts.Removal!.Ticked;
        _ = box.ApplyTemplate();   // not seen ticking itself, as above
        SayRemoval();
        ShowOptions();
    }

    private readonly CheckBox? _removal;
    private readonly TextBlock? _removalLine, _removalKept;
    private TextBlock? _removalMore;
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

    /// <summary>
    /// For the last page: one line for each choice that was not saved (<see cref="SetupChoice.NotSaved"/>), with where to set it instead.
    /// </summary>
    public void SayNotSaved(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        _notSaved = lines;
        ShowOptions();
    }

    /// <summary>
    /// While one page is being opened the links ask for nothing more. They stay on, since a control that is turned off loses the keyboard
    /// and leaves a screen reader nowhere.
    /// </summary>
    public void PageOpening(bool waiting) => _pageOpening = waiting;

    /// <summary>
    /// What came of opening a page: a failure is shown until one opens. A start with no answer in time may still open it.
    /// </summary>
    public void PageAnswered(SetupLink link, Sgc.Core.ShellStartOutcome outcome)
    {
        if (outcome is Sgc.Core.ShellStartOutcome.Started or Sgc.Core.ShellStartOutcome.TimedOut)
        {
            AAddressRow.Visibility = Visibility.Collapsed;
            return;
        }
        ShowAddress(link);
    }

    /// <summary>
    /// For when Windows would not open the page: that goes under the links with its address, and is announced. The keyboard stays on the link.
    /// </summary>
    public void ShowAddress(SetupLink link)
    {
        // another page is on show by now
        if (_screen is not { HasLinks: true } || _facts.PageOf(link) is not { Length: > 0 } address) { return; }
        AAddressRow.Visibility = Visibility.Visible;   // shown before it is said
        LiveRegion.Say(AAddress, _words.PageNotOpened + "\n" + address, always: true);   // on its own line an address does not break
        Reveal(AAddressRow);
    }

    private void PressLink(SetupLink link)
    {
        if (!_pageOpening) { LinkPressed?.Invoke(link); }
    }

    // one at a time
    private void Fold(FoldLink link, FoldLink other, FrameworkElement opens)
    {
        if (link.IsOpen) { other.IsOpen = false; }
        BrandMotion.SetUnfolded(opens, link.IsOpen);
        opens.Visibility = Shown(link.IsOpen);
        ShowPutAway();
    }

    private void ShowPutAway()
    {
        APutAway.Content = AOptions.IsOpen ? _facts.Options?.HideButton : _words.ShowLessButton;
        APutAway.Visibility = Shown(AMore.IsOpen || AOptions.IsOpen);
    }

    // the link that was pressed is gone: the keyboard goes to the one that opens it again
    private static void PutAway(FoldLink link)
    {
        _ = link.Focus();
        link.IsOpen = false;
    }

    // to the end of an address just shown, but never so far that the row it was asked for in is out of view: the keyboard is there.
    // A fold does not scroll: the page stays at its top and the scroll bar says there is more.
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

    private void ShowOptions()
    {
        bool pages = _screen is { HasLinks: true };
        AMore.Visibility = Shown(_screen is { Page.LearnMore.Count: > 0 });
        bool choose = _offered && _screen is { Step: SetupStep.Ready, Job: SetupJob.Install };
        AOne.Visibility = Shown(choose && AOne.Children.Count > 0);
        AOptions.Visibility = Shown(choose && ATicks.Children.Count > 0);
        ALicence.Visibility = Shown(pages && _facts.LicencePage.Length > 0);
        APrivacy.Visibility = Shown(pages && _facts.PrivacyPage.Length > 0);
        if (AOptions.Visibility != Visibility.Visible) { AOptions.IsOpen = false; }
        ARemoval.Visibility = Shown(_removalOffered && _screen is { Step: SetupStep.Ready, Job: SetupJob.Remove });
        ALinks.Visibility = Shown(ALinks.Children.Cast<UIElement>().Any(link => link.Visibility == Visibility.Visible));
        bool say = _notSaved.Count > 0 && _screen is { Step: SetupStep.Done };
        ANotSaved.Visibility = Shown(say);
        ANotSavedHeading.Text = _words.NotSavedHeading;
        ANotSavedLine.Text = string.Join(Environment.NewLine, _notSaved);
        // heard with the statement, the heading first
        if (say) { AHero.More = [.. _screen!.Page.Facts, _words.NotSavedHeading, .. _notSaved]; }
    }

    public void Present(SetupScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        SetupScreen? before = _screen;
        _screen = screen;
        _cancelling = false;
        if (before is not null && (before.Primary, before.Secondary) != (screen.Primary, screen.Secondary)) { _changed = Clock(); }
        // the app's own window may be beside it. How the job ended comes first, for a person who comes back to the window
        string name = _facts.AppName + " setup";
        Title = screen.WithoutShape ? name : $"{screen.Page.Headline} - {name}";
        if (screen.ShowsProgress && before?.Step != screen.Step) { FillPicture(0); }
        APicture.State = RingOf(screen);
        TellPicture(screen.IsInstalled);
        SetupWords words = _words;
        AHero.Checking = screen.WithoutShape;
        AHero.Level = screen.Level;
        AHero.Headline = screen.Page.Headline;
        IReadOnlyList<string> facts = screen.Page.Facts;
        string line = screen.ShowsProgress ? string.Empty : screen.Page.Line;   // while a job runs its line is its step
        // under an app's own picture one sentence alone is the page's line, not a list of one
        if (_picture is not null && screen is { WithoutShape: true, ShowsProgress: false } && line.Length == 0 && facts.Count == 1)
        {
            (line, facts) = (facts[0], []);
        }
        AHero.Line = ALine.Text = line;
        AHero.Status = screen.Status;
        ALineSaid.Visibility = Shown(ALine.Text.Length > 0);
        // after a job its facts (the error number) are quieter than the line, as a note is; before one they are read. An install's are
        // sentences, so they are read from the left
        AFacts.ItemTemplate = (DataTemplate)FindResource(!screen.WithoutShape ? "ADoneFact"
            : screen.Job == SetupJob.Install ? "AConsentFact"
            : "AFact");
        AFacts.ItemsSource = facts;
        AHero.More = facts;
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
        if (_removalOffered
            && _facts.Removal is { More.Length: > 0 } removal
            && screen is { Step: SetupStep.Ready, Job: SetupJob.Remove, Page.LearnMore.Count: > 0 })
        {
            _removalMore = DialogLook.Line(this, "Brand.Style.Text.Secondary", removal.More, 8);
            _removalMore.TextWrapping = TextWrapping.Wrap;
            _ = AParagraphs.Children.Add(_removalMore);
            SayRemoval();
        }
        if (before?.Page != screen.Page)
        {
            AMore.IsOpen = AOptions.IsOpen = false;
            AAddressRow.Visibility = Visibility.Collapsed;
            AScroll.ScrollToTop();
        }
        ShowOptions();
        ASaid.Visibility = Shown(AFacts.HasItems);
        Dress(APrimary, screen.Primary, screen, words);
        Dress(ASecondary, screen.Secondary, screen, words);
        // The button that starts the job wears the UAC shield, as Windows' guideline asks: setup asks for permission as soon as it is
        // pressed. Try again does not wear it: Burn keeps the elevated engine it started until setup closes, so a second try asks only when
        // the first was refused permission.
        ActionButton.Shield(APrimary, screen.Primary == SetupButton.Go);
        ActionButton.Shield(ASecondary, screen.Secondary == SetupButton.Go);
        // on the removal question Remove sits where a plain button would, so it wears the quiet danger look, as the confirmation window's
        // removal does
        ASecondary.SetResourceReference(StyleProperty,
            screen is { Job: SetupJob.Remove, Secondary: SetupButton.Go or SetupButton.Delete }
                ? "Brand.Style.Button.QuietDanger"
                : "Brand.Style.Button.Secondary");
        Dress(ADanger, screen.Danger, screen, words);
        MayClose = screen.Step != SetupStep.Working;
        if (before?.Step != screen.Step || before.Job != screen.Job) { FocusStart(screen, before?.Step == SetupStep.Working); }
    }

    /// <summary>
    /// While something a button asked for opens, so a second press asks for nothing twice; the window still moves, redraws and closes.
    /// Afterwards the keyboard goes to the primary button, since the pressed one may have been taken away.
    /// </summary>
    public void Waiting(bool waiting)
    {
        if (waiting) { _cancelling = false; }   // the job ended before a cancel could stop it: what comes now is a step again
        APrimary.IsEnabled = ASecondary.IsEnabled = ADanger.IsEnabled = !waiting;
        if (!waiting && IsLoaded) { _ = APrimary.Focus(); }
    }

    /// <summary>
    /// The job can no longer be stopped, only finished. The keyboard, if it was on Cancel, goes to the statement. The next screen has its
    /// buttons on again (<see cref="Waiting"/>).
    /// </summary>
    /// <param name="dropped">Whether a cancel was asked for but not passed on: the job's step shows again in the place of
    /// <see cref="Cancelling"/>.</param>
    public void TooLateToCancel(bool dropped)
    {
        if (_screen?.Step != SetupStep.Working) { return; }
        // also while another window is in front: the keyboard comes back to where it was left
        if (ASecondary.IsFocused) { _ = AHero.Focus(); }
        ASecondary.IsEnabled = false;
        if (dropped && _cancelling)   // said last, so that the keyboard's move comes before it
        {
            _cancelling = false;
            Step(_step);
        }
    }

    /// <param name="percent">0 to 100.</param>
    public void Progress(int percent)
    {
        ABar.Value = Math.Clamp(percent, 0, 100);
        FillPicture(ABar.Value / 100);
    }

    /// <summary>Shown above the progress bar with an ellipsis, as every progress line is, and announced when it is new.</summary>
    public void Step(string step)
    {
        _step = step;
        if (!_cancelling) { LiveRegion.Say(AStep, ProgressLine.Ongoing(step)); }
    }

    /// <summary>
    /// In the step's place, until the run's end is shown or <see cref="TooLateToCancel"/> takes it back: Windows stops a job only between
    /// its steps, and may take a while to put things back.
    /// </summary>
    public void Cancelling()
    {
        if (_screen is not { ShowsProgress: true }) { return; }
        LiveRegion.Say(AStep, ProgressLine.Ongoing(_words.Cancelling));
        _cancelling = true;
    }

    private bool _cancelling;
    private string _step = string.Empty;   // kept while the line says that it is cancelling

    private static void Dress(Button button, SetupButton what, SetupScreen screen, SetupWords words)
    {
        button.Visibility = Shown(what != SetupButton.None);
        string label = screen.Label(what, words);
        button.Content = label;
        // there is more than one thing to remove on a PC
        AutomationProperties.SetName(button, what == SetupButton.AskRemove ? words.RemoveButtonSpoken : label);
        AutomationProperties.SetHelpText(button, what == SetupButton.Go ? words.GoHelp : string.Empty);
        // Esc is always the safe way out, whichever button carries it
        button.IsCancel = what is SetupButton.Cancel or SetupButton.Close or SetupButton.Keep;
    }

    // The blue button, which on a removal's question is Cancel, the safe answer; while a job runs, Cancel. Two exceptions, so that an Enter
    // meant for Cancel never starts a job as the page changes under it: while the PC is looked at it is the statement, where Enter does
    // nothing, and on a page that follows a job and offers Try again it is Close.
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

    private void Click(SetupButton button)
    {
        if (!Settling) { Press(button); }
    }

    private void Press(SetupButton button)
    {
        if (Away || (_back is { } at && Clock() - at < AfterQuestion)) { return; }
        if (button != SetupButton.None) { Pressed?.Invoke(button); }
    }

    // while a job runs the close box asks it to stop, and the window stays until the job says it has
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (MayClose) { return; }
        e.Cancel = true;
        Press(SetupButton.Cancel);
    }
}
