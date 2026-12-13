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
using Sgc.Core;
using Sgc.Shell.Design;

namespace Sgc.Shell;

/// <summary>
/// The progress window every app shows while its elevated helper works (issue sgc-labs/PuddleJumper#24): the step in one sentence and a hairline bar, no buttons until
/// the run ends, then the state's emblem (done, or did not finish) with one statement, the reason (a long one as a short line, the whole of it behind a closed "Learn more") and a Close button. The end is always told to a screen reader. It shows what an
/// <see cref="ElevatedProgressModel"/> says; the app feeds the model from <see cref="ElevatedLauncher"/>. It wears the family's look: the app's own
/// when the application holds it, else one of its own (the colours Windows asks for now), so every app that shows it gets the same window.
/// </summary>
public partial class ProgressWindow : Window
{
    /// <summary>The window's title once the run has done everything: what a screen reader says about the window then (issue sgc-labs/Chappaai#194).</summary>
    public const string DoneTitle = "Done";

    /// <summary>The window's title once the run ended without finishing.</summary>
    public const string FailedTitle = "It did not finish";

    private readonly ElevatedProgressModel _model = new();
    private readonly bool _ownLook;
    private IDisposable? _following;
    private string _appName = "";

    /// <summary>Creates the window, waiting for approval.</summary>
    public ProgressWindow()
    {
        BrandMode mode = BrandTheme.Current;   // high contrast included: the same answer the title bar and the follow take
        _ownLook = Application.Current?.TryFindResource("Brand.Style.Window") is null;
        if (_ownLook) { BrandTheme.Use(this, mode); }   // an app without the look (or a test) gets one of its own
        InitializeComponent();
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "What is happening, scrolling text");
        AClose.Click += (_, _) => Close();
        Show(_model);
    }

    /// <summary>Creates the window titled with the app's name, so the person knows whose window it is (the plain "Working" is for an app that gives none).</summary>
    /// <param name="appName">The app's name.</param>
    public ProgressWindow(string appName)
        : this()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);
        _appName = appName;
        Title = appName;
    }

    /// <summary>A step was announced (call on the window's thread).</summary>
    public void Step(ElevatedProgress progress)
    {
        _model.Step(progress);
        Show(_model);
    }

    /// <summary>
    /// The run ended (call on the window's thread): the bar fills on done, the reason shows on failure, and Close appears. When the refusal has a
    /// fix, its button appears too and takes the keyboard; pressing it closes this window and calls <paramref name="onFix"/>.
    /// </summary>
    /// <param name="result">What the run came to.</param>
    /// <param name="fix">The button that fixes a refusal, or null.</param>
    /// <param name="onFix">What to do when the button is pressed; without it no button is shown.</param>
    public void End(ElevatedResult result, ElevatedFix? fix = null, Action<ElevatedFix>? onFix = null)
    {
        _model.End(result);
        if (!result.Done && fix is not null && onFix is not null)
        {
            _fix = fix;
            AFix.Content = fix.ButtonText;
            AutomationProperties.SetName(AFix, fix.ButtonText);
            AutomationProperties.SetHelpText(AFix, fix.HelpText);
            AFix.IsDefault = true;
            AClose.IsDefault = false;
            AClose.SetResourceReference(StyleProperty, "Brand.Style.Button.Secondary");   // the fix is the one primary button; Close stays, quieter
            AFix.Click += (_, _) =>
            {
                Close();
                onFix(fix);
            };
        }
        Show(_model);
    }

    private ElevatedFix? _fix;

    private void Show(ElevatedProgressModel model)
    {
        bool wasFinished = AClose.Visibility == Visibility.Visible;
        ShowEnd(model, announce: !wasFinished);
        if (model.Finished) { Title = (_appName.Length > 0 ? _appName + ": " : "") + (model.Succeeded ? DoneTitle : FailedTitle); }   // the title follows the sentence: a finished window is not "Working"
        AFooter.Visibility = model.Finished ? Visibility.Visible : Visibility.Collapsed;
        AClose.Visibility = model.Finished ? Visibility.Visible : Visibility.Collapsed;
        AFix.Visibility = model.Finished && _fix is not null ? Visibility.Visible : Visibility.Collapsed;
        ABar.Value = model.Fraction;
        // A reason too long to be on show is shown as a short line, but a screen reader is told all of it: what it hears is the whole reason.
        if (model.Detail is null) { ASay.ClearValue(AutomationProperties.NameProperty); }
        else { AutomationProperties.SetName(ASay, model.Detail); }
        LiveRegion.Say(ASay, model.OnShow);   // a screen reader is told each new sentence; the window has nothing the keyboard could be on until it ends
        if (model.Finished && !wasFinished) { _ = (_fix is null ? AClose : AFix).Focus(); }   // the run ended: Enter presses the fix when there is one, otherwise Close; Esc closes
    }

    /// <summary>
    /// What the window shows once the run ends: the emblem and its statement (a circle and "Done", or a diamond and "It did not finish": a shape as well as a colour), the reason
    /// under a failure as plain text (a long one as a short line, with the whole reason behind "Learn more"), and no bar. While it runs, the step and the bar only.
    /// The end is told to a screen reader here, whatever else is on show: the statement is the one thing that changes on a success (the sentence is hidden then, and
    /// what is not shown is not in what a screen reader sees), so it is announced itself, after it is on show.
    /// </summary>
    private void ShowEnd(ElevatedProgressModel model, bool announce)
    {
        if (!model.Finished) { return; }
        AHero.Level = model.Succeeded ? SummaryLevel.Good : SummaryLevel.Problem;
        AHero.Status = model.Succeeded ? FinishedStatus : NotFinishedStatus;   // what ended, not whether something is working: "Working" would be said of a window that has stopped
        AHero.Headline = model.Succeeded ? DoneTitle : FailedTitle;
        AHero.Breathes = false;   // the gate's halo breathes while something goes on; nothing does now
        AHero.Visibility = Visibility.Visible;
        ABar.Visibility = Visibility.Collapsed;
        if (model.Succeeded)
        {
            ASay.Visibility = Visibility.Collapsed;   // the statement says it; the sentence is still set, for what reads the window's text
        }
        else
        {
            ASay.SetResourceReference(StyleProperty, "Brand.Style.Text.Body");   // a reason is read, not a step: the body size, centred under the emblem
            ASay.HorizontalAlignment = HorizontalAlignment.Center;
            ASay.TextAlignment = TextAlignment.Center;
            AWhy.Text = model.Detail ?? string.Empty;
            AMore.Visibility = model.Detail is null ? Visibility.Collapsed : Visibility.Visible;
        }
        if (announce) { LiveRegion.Announce(AHero); }
    }

    /// <summary>What a screen reader hears as the status of the statement once the run is done.</summary>
    public const string FinishedStatus = "Finished";

    /// <summary>What a screen reader hears as the status of the statement once the run ended without finishing.</summary>
    public const string NotFinishedStatus = "Not finished";

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        BrandTitleBar.Apply(this, BrandTheme.Current);   // the title bar in the band's colour (Windows 11), with its title (the window has no band of its own): in the set Windows asks for now, not when the window was made
        // Windows' theme or high contrast switched while the window is open (it is open for the length of Windows' permission prompt and the helper's steps): the title bar is
        // Windows' own or the brand's at once, and a window that wears a look of its own (the app has none) gets the colours Windows asks for now. An app that holds the look
        // has its body followed by the app.
        _following = BrandTheme.FollowWhile(_ownLook ? Resources : null, mode => BrandTitleBar.Apply(this, mode));
    }

    /// <summary>
    /// While true, the window refuses to close (Alt+F4, the title bar's Close): it is showing a run that has not ended, and closing it would lose the one place that says how
    /// it ends. <see cref="ElevatedFlow"/> sets it for the length of a run; a window made on its own (a picture, a test) closes as any window does.
    /// </summary>
    internal bool HeldOpen { get; set; }

    /// <inheritdoc />
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (HeldOpen && !_model.Finished) { e.Cancel = true; }
        base.OnClosing(e);
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _following?.Dispose();
        _following = null;
        base.OnClosed(e);
    }
}
