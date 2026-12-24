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
using System.Windows.Documents;

namespace Sgc.Shell.Design;

/// <summary>
/// The bar at the foot of a small window: a figure at the start ("8 connections today"), which is a link to what it counts, and Settings
/// and About at the end. While there is no figure its words hold the room of the last one, so nothing moves when it comes back.
/// </summary>
public sealed class BottomBar : Control
{
    /// <summary>The figure as it is read, such as "1,284"; empty for no figure.</summary>
    public static readonly DependencyProperty FigureProperty =
        DependencyProperty.Register(nameof(Figure), typeof(string), typeof(BottomBar),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What the figure counts, such as "connections today".</summary>
    public static readonly DependencyProperty FigureWordsProperty =
        DependencyProperty.Register(nameof(FigureWords), typeof(string), typeof(BottomBar),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What pressing the figure does, for a screen reader.</summary>
    public static readonly DependencyProperty FigureHelpProperty =
        DependencyProperty.Register(nameof(FigureHelp), typeof(string), typeof(BottomBar),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>Whether the bar holds Settings.</summary>
    public static readonly DependencyProperty HasSettingsProperty =
        DependencyProperty.Register(nameof(HasSettings), typeof(bool), typeof(BottomBar), new PropertyMetadata(true, OnWords));

    /// <summary>Whether Settings wears Windows' shield: pressing it always ends in Windows' permission question.</summary>
    public static readonly DependencyProperty SettingsAsksProperty =
        DependencyProperty.Register(nameof(SettingsAsks), typeof(bool), typeof(BottomBar), new PropertyMetadata(false, OnWords));

    /// <summary>The figure as it is read, such as "1,284"; empty for no figure.</summary>
    public string Figure
    {
        get => (string)GetValue(FigureProperty);
        set => SetValue(FigureProperty, value);
    }

    /// <summary>What the figure counts, such as "connections today".</summary>
    public string FigureWords
    {
        get => (string)GetValue(FigureWordsProperty);
        set => SetValue(FigureWordsProperty, value);
    }

    /// <summary>What pressing the figure does, for a screen reader.</summary>
    public string FigureHelp
    {
        get => (string)GetValue(FigureHelpProperty);
        set => SetValue(FigureHelpProperty, value);
    }

    /// <summary>Whether the bar holds Settings.</summary>
    public bool HasSettings
    {
        get => (bool)GetValue(HasSettingsProperty);
        set => SetValue(HasSettingsProperty, value);
    }

    /// <summary>Whether Settings wears Windows' shield: pressing it always ends in Windows' permission question.</summary>
    public bool SettingsAsks
    {
        get => (bool)GetValue(SettingsAsksProperty);
        set => SetValue(SettingsAsksProperty, value);
    }

    private Button? _figure;
    private Button? _settings;
    private Run? _number;
    private Run? _words;
    private Run? _keep;
    private Run? _keepNumber;
    private Button? _about;
    private UIElement? _shield;

    /// <summary>Creates the part with its own look.</summary>
    public BottomBar()
    {
        Style = BrandParts.Style("BottomBar");
        BrandParts.PressOnce(this);
    }

    /// <summary>The figure was pressed.</summary>
    public event EventHandler? FigurePressed;

    /// <summary>Settings was pressed.</summary>
    public event EventHandler? SettingsPressed;

    /// <summary>About was pressed.</summary>
    public event EventHandler? AboutPressed;

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _figure = GetTemplateChild("AFigure") as Button;
        _settings = GetTemplateChild("ASettings") as Button;
        _number = GetTemplateChild("ANumber") as Run;
        _words = GetTemplateChild("AWords") as Run;
        _keep = GetTemplateChild("AKeepWords") as Run;
        _keepNumber = GetTemplateChild("AKeepNumber") as Run;
        _about = GetTemplateChild("AAbout") as Button;
        _shield = GetTemplateChild("AShield") as UIElement;
        if (_figure is not null) { _figure.Click += (_, _) => FigurePressed?.Invoke(this, EventArgs.Empty); }
        if (_settings is not null) { _settings.Click += (_, _) => SettingsPressed?.Invoke(this, EventArgs.Empty); }
        if (_about is not null) { _about.Click += (_, _) => AboutPressed?.Invoke(this, EventArgs.Empty); }
        Put();
    }

    private static void OnWords(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((BottomBar)d).Put();

    private void Put()
    {
        if (_figure is null || _settings is null || _about is null || _number is null || _words is null
            || _keep is null || _keepNumber is null)
        {
            return;
        }
        _number.Text = Figure + " ";
        // the room of the last figure: with large text a wide one takes two lines
        if (Figure.Length > 0) { _keepNumber.Text = _number.Text; }
        // the only place a figure too wide for the window may break is before its words
        _words.Text = _keep.Text = FigureWords.Replace(' ', (char)0xA0);
        AutomationProperties.SetName(_figure, Figure + " " + FigureWords);
        AutomationProperties.SetHelpText(_figure, FigureHelp);
        if (_shield is not null)
        {
            _shield.Visibility = SettingsAsks && UacShield.Picture is not null ? Visibility.Visible : Visibility.Collapsed;
        }
        BrandParts.Show((_figure, Figure.Length > 0), (_settings, HasSettings), (_about, true));
    }
}
