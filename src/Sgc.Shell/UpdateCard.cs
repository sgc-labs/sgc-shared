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
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Core;

namespace Sgc.Shell;

/// <summary>
/// The card an app's main window shows about a newer version of itself (<c>DESIGN_SYSTEM.md</c> section 6): a notice with one sentence, a bar while it downloads,
/// and at most two buttons. It shows an <see cref="AppUpdate"/> and does nothing of its own accord: a download and a setup start only from its buttons.
/// Each state is said to a screen reader as it comes, without taking the keyboard. Collapsed while there is nothing to show.
/// </summary>
public sealed class UpdateCard : ContentControl
{
    /// <summary>
    /// For this long after the buttons change, a press is not taken: the second half of a double-click on Update would otherwise land on Cancel, which takes its place.
    /// Windows' own double-click time is 500 ms (Microsoft Learn, SetDoubleClickTime).
    /// </summary>
    internal static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(500);

    private readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _quiet = new();
    private readonly Button _main = new();
    private readonly ProgressBar _bar = new() { Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
    private AppUpdate? _update;
    private string _app = string.Empty;
    private Action _openPage = () => { };
    private UpdateStep _shown;
    private long _changed;

    /// <summary>An empty card; <see cref="Follow"/> gives it something to show.</summary>
    public UpdateCard()
    {
        SetResourceReference(StyleProperty, "Brand.Style.Notice");
        _text.SetResourceReference(StyleProperty, "Brand.Style.Text.Body");
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        _quiet.SetResourceReference(StyleProperty, "Brand.Style.Button.Quiet");
        ActionButton.Lead(_main, leads: true);
        _bar.SetResourceReference(StyleProperty, "Brand.Style.ProgressBar");
        AutomationProperties.SetName(_bar, "Download");
        _quiet.Click += (_, _) => Press(OnQuiet);
        _main.Click += (_, _) => Press(OnMain);
        PreviewKeyDown += (_, e) => e.Handled = e.IsRepeat && (e.Key is Key.Enter or Key.Space);   // a key held down presses once

        ButtonRow buttons = new() { Gap = 8 };
        _ = buttons.Children.Add(_quiet);
        _ = buttons.Children.Add(_main);
        EdgeRow row = new() { Gap = 12 };
        _ = row.Children.Add(_text);
        _ = row.Children.Add(buttons);
        StackPanel all = new();
        _ = all.Children.Add(row);
        _ = all.Children.Add(_bar);
        Content = all;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Raised after the card has changed what it shows: the window dresses its footer action by <see cref="Leads"/>.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when the button that had the keyboard is gone and the card has no other: the window gives the keyboard a place.</summary>
    public event EventHandler? KeyboardLeft;

    /// <summary>Whether the card asks for something, so its button is the window's main one and the footer action gives way (<see cref="ActionButton"/>).</summary>
    public bool Leads => Visibility == Visibility.Visible && _main.Visibility == Visibility.Visible;

    /// <summary>What the card says now.</summary>
    internal TextBlock Text => _text;

    /// <summary>Later, or Cancel.</summary>
    internal Button Quiet => _quiet;

    /// <summary>What the state asks for.</summary>
    internal Button Main => _main;

    /// <summary>How far the download is.</summary>
    internal ProgressBar Bar => _bar;

    /// <summary>The clock <see cref="SettleTime"/> is read from.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>Shows an update from now on, until <see cref="LetGo"/>.</summary>
    /// <param name="update">The app's update of itself.</param>
    /// <param name="app">The app's name, as its windows show it.</param>
    /// <param name="openPage">Opens the app's download page.</param>
    public void Follow(AppUpdate update, string app, Action openPage)
    {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentNullException.ThrowIfNull(openPage);
        LetGo();
        (_update, _app, _openPage) = (update, app, openPage);
        update.Changed += OnChanged;
        Show(update);
    }

    /// <summary>Stops following, as the window closes; the update goes on without it.</summary>
    public void LetGo()
    {
        if (_update is { } update) { update.Changed -= OnChanged; }
        _update = null;
    }

    private void OnChanged(object? sender, EventArgs e)
    {
        if (_update is { } update) { Show(update); }
    }

    private void Show(AppUpdate update)
    {
        UpdateStep step = update.CardWanted ? update.Step : UpdateStep.None;
        _bar.Value = step == UpdateStep.Downloading ? update.Percent / 100.0 : 0;
        string says = Says(step, update);
        if (step == _shown && says == _text.Text) { return; }   // only the bar moved
        bool hadKeyboard = HasKeyboard();
        _shown = step;
        _changed = Clock.GetTimestamp();   // not the time of day, which can be set back
        (string? main, string help) = step switch
        {
            UpdateStep.Found => ("Update", "Downloads from GitHub, then Windows asks for permission."),
            UpdateStep.Ready => ("Install", string.Empty),
            UpdateStep.Stopped or UpdateStep.FailedCheck or UpdateStep.NoSpace => ("Try again", string.Empty),
            UpdateStep.NotStarted or UpdateStep.PageOnly => ("Open the download page", "Opens in your browser."),
            _ => (null, string.Empty),
        };
        string? quiet = step switch
        {
            UpdateStep.None or UpdateStep.SetupStarting or UpdateStep.SetupOpen => null,
            UpdateStep.Downloading => "Cancel",
            _ => "Later",
        };
        Label(_main, main);
        AutomationProperties.SetHelpText(_main, help);
        Label(_quiet, quiet);
        _bar.Visibility = step == UpdateStep.Downloading ? Visibility.Visible : Visibility.Collapsed;
        Visibility = step == UpdateStep.None ? Visibility.Collapsed : Visibility.Visible;
        LiveRegion.Say(_text, says);
        Changed?.Invoke(this, EventArgs.Empty);
        if (hadKeyboard) { MoveKeyboard(); }
    }

    private string Says(UpdateStep step, AppUpdate update) => step switch
    {
        UpdateStep.Found => $"{_app} {update.Version?.Text} is out ({Megabytes(update.Size)}\u00A0MB).",
        UpdateStep.PageOnly => $"{_app} {update.Version?.Text} is out.",
        UpdateStep.Downloading => $"Downloading {_app} {update.Version?.Text}…",
        UpdateStep.Ready => $"{_app} {update.Version?.Text} is ready to install.",
        UpdateStep.SetupStarting => "Opening the setup…",
        UpdateStep.SetupOpen => "The setup window is open.",
        UpdateStep.Stopped => "The download stopped.",
        UpdateStep.FailedCheck => "The download failed a check. Nothing was installed.",
        UpdateStep.NoSpace => "Not enough space on this PC.",
        UpdateStep.NotStarted => "The update could not start.",
        _ => string.Empty,
    };

    /// <summary>A size as File Explorer and the download page show it: 1,048,576 bytes to the MB, never "0 MB".</summary>
    internal static string Megabytes(long bytes) => Math.Max(1, (bytes + (1 << 19)) >> 20).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static void Label(Button button, string? label)
    {
        if (label is not null) { button.Content = label; }
        button.Visibility = label is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Press(Action<AppUpdate> press)
    {
        if (_update is { } update && Clock.GetElapsedTime(_changed) >= SettleTime) { press(update); }
    }

    private void OnQuiet(AppUpdate update)
    {
        if (_shown == UpdateStep.Downloading) { update.Cancel(); }
        else { update.Later(); }
    }

    private async void OnMain(AppUpdate update)
    {
        switch (_shown)
        {
            case UpdateStep.NotStarted or UpdateStep.PageOnly: _openPage(); break;
            case UpdateStep.Ready: await update.InstallAsync(); break;
            default: await update.UpdateAsync(); break;
        }
    }

    // the window's own memory of who has the keyboard, which holds while another window is in front too
    private bool HasKeyboard() => FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this)) is { } at && (ReferenceEquals(at, _main) || ReferenceEquals(at, _quiet));

    /// <summary>Gives the keyboard to the button the state asks for, or the other one. Never brings the window to the front.</summary>
    private void MoveKeyboard()
    {
        Button? to = _main.Visibility == Visibility.Visible ? _main : _quiet.Visibility == Visibility.Visible ? _quiet : null;
        if (Visibility != Visibility.Visible || to is null)
        {
            KeyboardLeft?.Invoke(this, EventArgs.Empty);
            return;
        }
        FocusManager.SetFocusedElement(FocusManager.GetFocusScope(this), to);
        if (Window.GetWindow(this) is { IsActive: true }) { _ = to.Focus(); }
    }
}
