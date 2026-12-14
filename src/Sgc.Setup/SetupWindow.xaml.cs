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
using System.Windows.Media;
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
    private bool _offered, _notSaved;

    /// <summary>Makes the window for an app, on the checking screen.</summary>
    /// <param name="facts">The app's name, mark and words.</param>
    public SetupWindow(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        _facts = facts;
        BrandWindow.Prepare(this);
        InitializeComponent();
        Title = facts.AppName;
        ASaid.SaidBy = AHero;
        ANotSaved.SaidBy = AHero;
        AChoiceText.SaidBy = ASwitch;
        AHeader.Title = facts.AppName;
        AHeader.Mark = facts.Mark();
        AMore.Header = facts.Words.LearnMoreButton;
        if (facts.Choice is { } choice)
        {
            AChoiceLabel.Text = choice.Label;
            AChoiceLine.Text = choice.Line;
            AutomationProperties.SetName(ASwitch, choice.Label);
            AutomationProperties.SetHelpText(ASwitch, choice.Line);   // a screen reader says the line with the switch
            ANotSavedLine.Text = choice.NotSaved;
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
        AScroll.ScrollChanged += (_, _) => DrawFooterLine();
        Present(SetupScreens.For(SetupStep.Checking, SetupJob.Install, SetupRefusal.None, facts.Words));
    }

    /// <summary>A button was pressed, or the window's close box (as Cancel while a job runs, as Close otherwise).</summary>
    public event Action<SetupButton>? Pressed;

    /// <summary>The screen on show.</summary>
    public SetupScreen Screen => _screen ?? throw new InvalidOperationException("No screen yet.");

    /// <summary>The window may close: set once the run is over, so the close box closes instead of cancelling.</summary>
    public bool MayClose { get; set; } = true;

    /// <summary>Where the switch of <see cref="SetupFacts.Choice"/> stands; null when the window does not offer it.</summary>
    public bool? Choice => _offered ? ASwitch.IsChecked == true : null;

    /// <summary>
    /// Offers the switch on the page before a first install, standing as the person last chose. Null offers nothing, as does an app with no
    /// <see cref="SetupFacts.Choice"/>.
    /// </summary>
    /// <param name="on">The person's choice so far.</param>
    public void Offer(bool? on)
    {
        _offered = on is not null && _facts.Choice is not null;
        _ = ASwitch.ApplyTemplate();   // built while it is still out of view, so a switch that is on is drawn so, and is not seen sliding there (section 9.2)
        ASwitch.IsChecked = on == true;
        ShowChoice();
    }

    /// <summary>Says on the last page that the choice of <see cref="SetupFacts.Choice"/> could not be saved, and where to set it instead.</summary>
    public void SayNotSaved()
    {
        _notSaved = _facts.Choice is not null;
        ShowChoice();
    }

    private void ShowChoice()
    {
        AChoice.Visibility = _offered && _screen is { Step: SetupStep.Ready, Job: SetupJob.Install } ? Visibility.Visible : Visibility.Collapsed;
        bool say = _notSaved && _screen is { Step: SetupStep.Done };
        ANotSaved.Visibility = say ? Visibility.Visible : Visibility.Collapsed;
        ANotSaved.Margin = new Thickness(0, ASaid.Visibility == Visibility.Visible ? 8 : 16, 0, 0);   // 16 units either way: a fact has 8 below it
        if (say) { AHero.More = [.. _screen!.Page.Facts, _facts.Choice!.NotSaved]; }   // heard with the statement
        DrawFooterLine();
    }

    // The switch wears the footer's look at the foot of the page: while the whole page is in view the two are one bar with one line above it. While the page
    // scrolls, the switch is a part of the page, with no surface of its own (one would stop short of the scroll bar), and the buttons have their own line.
    // The 8 units under the switch are its focus ring's room, taken from the footer's top while the two are one bar, so nothing moves. The footer is then 8
    // units shorter than on its own, so a page that begins to scroll keeps scrolling and one that fits keeps fitting: the two looks never take turns.
    // Asked of how much is out of view, not of the scroll bar, which comes and goes while a layout settles (ScrollAccess.NeedsScrolling)
    private void DrawFooterLine()
    {
        bool shown = AChoice.Visibility == Visibility.Visible;
        bool scrolls = ScrollAccess.NeedsScrolling(AScroll.ScrollableHeight);
        if (shown && !scrolls)
        {
            AFooter.BorderThickness = new Thickness(0);
            AFooter.Padding = new Thickness(28, 8, 28, 16);
        }
        else
        {
            AFooter.ClearValue(Border.BorderThicknessProperty);
            AFooter.ClearValue(Border.PaddingProperty);
        }
        if (shown && scrolls) { AChoice.Background = AChoice.BorderBrush = Brushes.Transparent; }
        else
        {
            AChoice.ClearValue(Border.BackgroundProperty);
            AChoice.ClearValue(Border.BorderBrushProperty);
        }
    }

    /// <summary>Shows a screen. The ring locks in (DESIGN_SYSTEM.md section 9.3) when a job has just finished well, once.</summary>
    /// <param name="screen">The screen.</param>
    public void Present(SetupScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        SetupScreen? before = _screen;
        _screen = screen;
        SetupWords words = _facts.Words;
        AHero.Checking = screen.Checking;
        AHero.Level = screen.Level;
        AHero.Headline = screen.Page.Headline;
        AHero.Line = screen.ShowsProgress ? string.Empty : screen.Page.Line;   // while a job runs its line is the step under the bar
        AHero.Status = screen.Status;
        AFacts.ItemTemplate = (DataTemplate)FindResource(screen.Step == SetupStep.Done ? "ADoneFact" : "AFact");
        AFacts.ItemsSource = screen.Page.Facts;
        AHero.More = screen.Page.Facts;
        ASaid.Visibility = screen.Page.Facts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AWorking.Visibility = screen.ShowsProgress ? Visibility.Visible : Visibility.Collapsed;
        if (screen.ShowsProgress && before?.Step != SetupStep.Working)
        {
            ABar.Value = 0;
            AStep.Text = words.Preparing;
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
        ShowChoice();
        if (before?.Page != screen.Page) { AMore.IsExpanded = false; }
        Dress(APrimary, screen.Primary, screen, words);
        Dress(ASecondary, screen.Secondary, screen, words);
        // on the removal question Remove sits where a plain button would, so there it wears the quiet danger look, as the confirmation window's removal does
        ASecondary.SetResourceReference(StyleProperty, screen is { Job: SetupJob.Remove, Secondary: SetupButton.Go } ? "Brand.Style.Button.QuietDanger" : "Brand.Style.Button.Secondary");
        Dress(ADanger, screen.Danger, screen, words);
        MayClose = screen.Step != SetupStep.Working;
        if (screen.Step == SetupStep.Done && before is { Step: not SetupStep.Done }) { _ = AHero.LockIn(); }   // the signature moment, once, when the job has just finished
        if (before?.Step != screen.Step || before.Job != screen.Job) { FocusStart(screen); }
    }

    /// <summary>
    /// While something a button asked for is being opened, the buttons wait: they are off, so a second press asks for nothing twice, and the window still
    /// answers (it moves, redraws and closes). Once they are back, the keyboard is on the primary button, as the pressed one may have been taken away.
    /// </summary>
    /// <param name="waiting">True while it is being opened.</param>
    public void Waiting(bool waiting)
    {
        APrimary.IsEnabled = ASecondary.IsEnabled = ADanger.IsEnabled = !waiting;
        if (!waiting && IsLoaded) { _ = APrimary.Focus(); }
    }

    /// <summary>Moves the progress bar.</summary>
    /// <param name="percent">0 to 100.</param>
    public void Progress(int percent) => ABar.Value = Math.Clamp(percent, 0, 100);

    /// <summary>Says which step of the job is running, under the progress bar.</summary>
    /// <param name="step">The step's words.</param>
    public void Step(string step) => AStep.Text = step;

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
