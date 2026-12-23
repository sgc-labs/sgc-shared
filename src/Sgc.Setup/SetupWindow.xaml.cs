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
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;

namespace Sgc.Setup;

/// <summary>
/// The family's setup window (DESIGN_SYSTEM.md section 10). It draws the screen it is given (<see cref="Present"/>) and says which button was pressed
/// (<see cref="Pressed"/>); what a run does is <see cref="SetupApplication"/>'s, and which screen comes when is <see cref="SetupScreens"/>'.
/// </summary>
public sealed partial class SetupWindow : Window
{
    private readonly SetupFacts _facts;
    private SetupScreen? _screen;
    private UIElement? _focusOnLoad;
    private readonly List<CheckBox> _choices = [], _additions = [];
    private IReadOnlyList<string> _notSaved = [];
    private bool _offered, _privacyOpening;

    /// <summary>Makes the window for an app, on the checking screen.</summary>
    /// <param name="facts">The app's name, mark and words.</param>
    public SetupWindow(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        _facts = facts;
        BrandWindow.Prepare(this);
        InitializeComponent();
        Title = facts.AppName + " setup";   // in the taskbar and to a screen reader, where the app's own window may be beside it; the band shows the name alone
        ASaid.SaidBy = AHero;
        ANotSaved.SaidBy = AHero;
        AHeader.Title = facts.AppName;
        AHeader.Mark = facts.Mark();
        AMore.Header = facts.Words.LearnMoreButton;
        if (facts.Options is { } options)
        {
            AOptions.Header = options.Button;
            foreach (SetupChoice choice in options.Choices) { _choices.Add(Tick(choice.Label, choice.Line)); }
            foreach (SetupAddition addition in options.Additions) { _additions.Add(Tick(addition.Label, addition.Line)); }
            if (!string.IsNullOrWhiteSpace(options.PrivacyPage))
            {
                APrivacy.Content = options.PrivacyLabel;
                APrivacyAddress.Text = options.PrivacyPage;
                APrivacy.Visibility = Visibility.Visible;
                APrivacy.Click += (_, _) => { if (!_privacyOpening) { PrivacyPressed?.Invoke(); } };
            }
        }
        // the band says the name; the title bar is coloured to match it, and again when Windows' colours change, and the mark is drawn again then, since an app's
        // mark draws its high contrast edge or not when it is made (as every branded window of the apps does)
        DialogLook.Follow(this, hideTitle: true, () => AHeader.Mark = _facts.Mark());
        Loaded += (_, _) =>
        {
            if (_focusOnLoad is { } target) { _ = target.Focus(); }
            _focusOnLoad = null;
        };
        APrimary.Click += (_, _) => Press(_screen?.Primary ?? SetupButton.None);
        ASecondary.Click += (_, _) => Press(_screen?.Secondary ?? SetupButton.None);
        ADanger.Click += (_, _) => Press(_screen?.Danger ?? SetupButton.None);
        Closing += OnClosing;
        ScrollAccess.FitToScreen(this);   // never taller than the screen it is on (DESIGN_SYSTEM.md section 5): at large text the page scrolls and the footer stays in view
        ScrollAccess.KeyboardReachable(AScroll, facts.AppName + " setup, scrolling text");   // and the keyboard can scroll it when there is something to scroll to
        Present(SetupScreens.For(SetupStep.Checking, SetupJob.Install, SetupRefusal.None, facts.Words));
    }

    /// <summary>A button was pressed, or the window's close box (as Cancel while a job runs, as Close otherwise).</summary>
    public event Action<SetupButton>? Pressed;

    /// <summary>The link to the privacy policy was pressed.</summary>
    public event Action? PrivacyPressed;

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
        ShowOptions();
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
    /// The privacy link asks for nothing more while its page is being opened. It stays on, since a control that is turned off loses the keyboard
    /// and leaves a screen reader nowhere.
    /// </summary>
    /// <param name="waiting">True while it is being opened.</param>
    public void PrivacyOpening(bool waiting) => _privacyOpening = waiting;

    /// <summary>Shows the privacy policy's address and announces it, each time Windows would not open the page.</summary>
    public void ShowPrivacyAddress()
    {
        APrivacyAddress.Visibility = Visibility.Visible;   // first: a screen reader is told of what is there
        LiveRegion.Say(APrivacyAddress, APrivacyAddress.Text, always: true);
    }

    // a tick box under Options: its words, and one short line under them when there is more to say
    private CheckBox Tick(string label, string line)
    {
        StackPanel words = new();
        TextBlock said = new() { Text = label };
        said.SetResourceReference(StyleProperty, "Brand.Style.Text.Body");
        _ = words.Children.Add(said);
        if (line.Length > 0)
        {
            TextBlock more = new() { Text = line };
            more.SetResourceReference(StyleProperty, "Brand.Style.Text.Secondary");
            _ = words.Children.Add(more);
        }
        // the box's name and help text say these lines, so they are heard once and a point on them finds the box
        Sgc.Shell.Design.SaidByStatement heard = new() { Child = words };
        CheckBox box = new() { Content = heard, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        box.SetResourceReference(StyleProperty, "Brand.Style.CheckBox");
        heard.SaidBy = box;
        AutomationProperties.SetName(box, label);
        AutomationProperties.SetHelpText(box, line);
        _ = ATicks.Children.Add(box);
        return box;
    }

    private void ShowOptions()
    {
        AOptions.Visibility = _offered && _screen is { Step: SetupStep.Ready, Job: SetupJob.Install } ? Visibility.Visible : Visibility.Collapsed;
        bool say = _notSaved.Count > 0 && _screen is { Step: SetupStep.Done };
        ANotSaved.Visibility = say ? Visibility.Visible : Visibility.Collapsed;
        ANotSaved.Margin = new Thickness(0, ASaid.Visibility == Visibility.Visible ? 8 : 16, 0, 0);   // 16 units either way: a fact has 8 below it
        ANotSavedHeading.Text = _facts.Words.NotSavedHeading;
        ANotSavedLine.Text = string.Join(Environment.NewLine, _notSaved);
        if (say) { AHero.More = [.. _screen!.Page.Facts, _facts.Words.NotSavedHeading, .. _notSaved]; }   // heard with the statement, the heading first
    }

    /// <summary>Shows a screen. The ring locks in (DESIGN_SYSTEM.md section 9.3) when a job has just finished well, once.</summary>
    /// <param name="screen">The screen.</param>
    public void Present(SetupScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        SetupScreen? before = _screen;
        _screen = screen;
        _cancelling = false;
        SetupWords words = _facts.Words;
        AHero.Checking = screen.Checking;
        AHero.Level = screen.Level;
        AHero.Headline = screen.Page.Headline;
        AHero.Line = screen.ShowsProgress ? string.Empty : screen.Page.Line;   // while a job runs its line is the step under the bar
        AHero.Status = screen.Status;
        // after a job, its facts (where the app is, the error number) are quieter than the statement's line, as a note is; before one, an install's consent facts are read
        AFacts.ItemTemplate = (DataTemplate)FindResource(screen.Step is SetupStep.Done or SetupStep.Failed ? "ADoneFact" : "AFact");
        AFacts.ItemsSource = screen.Page.Facts;
        AHero.More = screen.Page.Facts;
        ASaid.Visibility = screen.Page.Facts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AWorking.Visibility = screen.ShowsProgress ? Visibility.Visible : Visibility.Collapsed;
        if (screen.ShowsProgress && before?.Step != SetupStep.Working)
        {
            ABar.Value = 0;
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
        AMore.Visibility = screen.Page.LearnMore.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowOptions();
        if (before?.Page != screen.Page) { AMore.IsExpanded = AOptions.IsExpanded = false; }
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
        if (screen.Step == SetupStep.Done && before is { Step: not SetupStep.Done }) { _ = AHero.LockIn(); }   // the signature moment, once, when the job has just finished
        if (before?.Step != screen.Step || before.Job != screen.Job) { FocusStart(screen); }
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
        if (ASecondary.IsKeyboardFocused) { _ = AHero.Focus(); }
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

    /// <summary>Says which step of the job is running, under the progress bar, ending in an ellipsis as every progress line does, and announces a new one.</summary>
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
        LiveRegion.Say(AStep, ProgressLine.Ongoing(_facts.Words.Cancelling));
        _cancelling = true;
    }

    private bool _cancelling;
    private string _step = string.Empty;   // the job's last step, also while the line says that it is cancelling

    private static void Dress(Button button, SetupButton what, SetupScreen screen, SetupWords words)
    {
        button.Visibility = what == SetupButton.None ? Visibility.Collapsed : Visibility.Visible;
        string label = screen.Label(what, words);
        button.Content = label;
        AutomationProperties.SetName(button, SpokenName(label));   // the ellipsis is for the eye: a screen reader says the words
        AutomationProperties.SetHelpText(button, what == SetupButton.Go ? words.GoHelp : string.Empty);
        button.IsCancel = what is SetupButton.Cancel or SetupButton.Close;   // Esc is always the safe way out, whichever button carries it
    }

    /// <summary>A button's words without a trailing ellipsis ("…" or "..."), as its name for a screen reader.</summary>
    /// <param name="label">The words on the button.</param>
    internal static string SpokenName(string label)
    {
        string name = label.TrimEnd();
        foreach (string dots in new[] { "…", "..." })
        {
            if (name.EndsWith(dots, StringComparison.Ordinal)) { return name.Substring(0, name.Length - dots.Length).TrimEnd(); }
        }
        return name;
    }

    // the keyboard starts on the safe choice (DESIGN_SYSTEM.md section 12): on Cancel before a removal (the primary button there), on the statement before
    // any other job (Enter there does nothing), on the primary button once there is nothing left to decide
    private void FocusStart(SetupScreen screen)
    {
        UIElement target = screen.Step switch
        {
            SetupStep.Ready when screen.Job == SetupJob.Remove => APrimary,
            SetupStep.Checking or SetupStep.Ready or SetupStep.Working => AHero,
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
