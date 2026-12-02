// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using Midway.Core;

namespace Midway.Shell;

/// <summary>
/// The progress window every app shows while its elevated helper works: one sentence and a bar, no buttons until the run ends, then a
/// Close button. It shows what an <see cref="ElevatedProgressModel"/> says; the app feeds the model from <see cref="ElevatedLauncher"/>.
/// </summary>
public partial class ProgressWindow : Window
{
    /// <summary>The window's title once the run has done everything: what a screen reader says about the window then (issue #194).</summary>
    public const string DoneTitle = "Done";

    /// <summary>The window's title once the run ended without finishing.</summary>
    public const string FailedTitle = "It did not finish";

    private readonly ElevatedProgressModel _model = new();
    private string _appName = "";

    /// <summary>Creates the window, waiting for approval.</summary>
    public ProgressWindow()
    {
        InitializeComponent();
        ScrollAccess.FitToScreen(this);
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
        if (model.Finished) { Title = (_appName.Length > 0 ? _appName + ": " : "") + (model.Succeeded ? DoneTitle : FailedTitle); }   // the title follows the sentence: a finished window is not "Working"
        AClose.Visibility = model.Finished ? Visibility.Visible : Visibility.Collapsed;
        AFix.Visibility = model.Finished && _fix is not null ? Visibility.Visible : Visibility.Collapsed;
        ABar.Value = model.Fraction;
        LiveRegion.Say(ASay, model.Say);   // a screen reader is told each new sentence; the window has nothing the keyboard could be on until it ends
        if (model.Finished && !wasFinished) { _ = (_fix is null ? AClose : AFix).Focus(); }   // the run ended: Enter presses the fix when there is one, otherwise Close; Esc closes
    }
}