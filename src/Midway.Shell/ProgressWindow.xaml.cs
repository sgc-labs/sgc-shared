// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Midway.Core;

namespace Midway.Shell;

/// <summary>
/// The progress window every app shows while its elevated helper works: one sentence and a bar, no buttons until the run ends, then a
/// Close button. It shows what an <see cref="ElevatedProgressModel"/> says; the app feeds the model from <see cref="ElevatedLauncher"/>.
/// </summary>
public partial class ProgressWindow : Window
{
    private readonly ElevatedProgressModel _model = new();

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
        Title = appName;
    }

    /// <summary>A step was announced (call on the window's thread).</summary>
    public void Step(ElevatedProgress progress)
    {
        _model.Step(progress);
        Show(_model);
    }

    /// <summary>The run ended (call on the window's thread): the bar fills on done, the reason shows on failure, and Close appears.</summary>
    public void End(ElevatedResult result)
    {
        _model.End(result);
        Show(_model);
    }

    private void Show(ElevatedProgressModel model)
    {
        bool wasFinished = AClose.Visibility == Visibility.Visible;
        AClose.Visibility = model.Finished ? Visibility.Visible : Visibility.Collapsed;
        ABar.Value = model.Fraction;
        LiveRegion.Say(ASay, model.Say);   // a screen reader is told each new sentence; the window has nothing the keyboard could be on until it ends
        if (model.Finished && !wasFinished) { _ = AClose.Focus(); }   // the run ended: Enter or Esc closes it
    }
}