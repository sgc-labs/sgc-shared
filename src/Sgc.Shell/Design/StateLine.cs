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
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>
/// A small window's one statement: the state's shape and headline, and under them one line with "Learn more" beside it. The words are centred and wrap; a link that
/// does not fit beside the line goes under it. A screen reader hears the headline and the line once, as the statement, and again when they change.
/// </summary>
public sealed class StateLine : Control
{
    /// <summary>Which shape stands before the headline.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(StateLine), new PropertyMetadata(SummaryLevel.Paused));

    /// <summary>No shape: the state is not known yet, or the words are a question. A screen reader then hears "Checking" unless <see cref="Status"/> says otherwise.</summary>
    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(StateLine), new PropertyMetadata(false, OnWords));

    /// <summary>The state in a few words.</summary>
    public static readonly DependencyProperty HeadlineProperty =
        DependencyProperty.Register(nameof(Headline), typeof(string), typeof(StateLine), new PropertyMetadata(string.Empty, null, BrandParts.Words));

    /// <summary>One short line under the headline; empty for none.</summary>
    public static readonly DependencyProperty LineProperty =
        DependencyProperty.Register(nameof(Line), typeof(string), typeof(StateLine), new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What a screen reader hears in place of <see cref="Line"/>; empty for the line itself.</summary>
    public static readonly DependencyProperty SpokenLineProperty =
        DependencyProperty.Register(nameof(SpokenLine), typeof(string), typeof(StateLine), new PropertyMetadata(string.Empty, null, BrandParts.Words));

    /// <summary>What a screen reader hears as the state; empty for the words of <see cref="Level"/>.</summary>
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(string), typeof(StateLine), new PropertyMetadata(string.Empty, null, BrandParts.Words));

    /// <summary>The words of a link that puts something right, before "Learn more"; empty for none.</summary>
    public static readonly DependencyProperty FixProperty =
        DependencyProperty.Register(nameof(Fix), typeof(string), typeof(StateLine), new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What that link does, for a screen reader, where its words do not say it.</summary>
    public static readonly DependencyProperty FixHelpProperty =
        DependencyProperty.Register(nameof(FixHelp), typeof(string), typeof(StateLine), new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What there is to learn more about, as in "Learn more about sharing"; empty for no "Learn more".</summary>
    public static readonly DependencyProperty AboutProperty =
        DependencyProperty.Register(nameof(About), typeof(string), typeof(StateLine), new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>Set while the window has no button to start on: the keyboard then stops on the statement.</summary>
    public static readonly DependencyProperty AloneProperty =
        DependencyProperty.Register(nameof(Alone), typeof(bool), typeof(StateLine), new PropertyMetadata(false, OnWords));

    /// <summary>Which shape stands before the headline.</summary>
    public SummaryLevel Level
    {
        get => (SummaryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>No shape: the state is not known yet, or the words are a question. A screen reader then hears "Checking" unless <see cref="Status"/> says otherwise.</summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
    }

    /// <summary>The state in a few words.</summary>
    public string Headline
    {
        get => (string)GetValue(HeadlineProperty);
        set => SetValue(HeadlineProperty, value);
    }

    /// <summary>One short line under the headline; empty for none.</summary>
    public string Line
    {
        get => (string)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    /// <summary>What a screen reader hears in place of <see cref="Line"/>; empty for the line itself.</summary>
    public string SpokenLine
    {
        get => (string)GetValue(SpokenLineProperty);
        set => SetValue(SpokenLineProperty, value);
    }

    /// <summary>What a screen reader hears as the state; empty for the words of <see cref="Level"/>.</summary>
    public string Status
    {
        get => (string)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <summary>The words of a link that puts something right, before "Learn more"; empty for none.</summary>
    public string Fix
    {
        get => (string)GetValue(FixProperty);
        set => SetValue(FixProperty, value);
    }

    /// <summary>What that link does, for a screen reader, where its words do not say it.</summary>
    public string FixHelp
    {
        get => (string)GetValue(FixHelpProperty);
        set => SetValue(FixHelpProperty, value);
    }

    /// <summary>What there is to learn more about, as in "Learn more about sharing"; empty for no "Learn more".</summary>
    public string About
    {
        get => (string)GetValue(AboutProperty);
        set => SetValue(AboutProperty, value);
    }

    /// <summary>Set while the window has no button to start on: the keyboard then stops on the statement.</summary>
    public bool Alone
    {
        get => (bool)GetValue(AloneProperty);
        set => SetValue(AloneProperty, value);
    }

    private StatusHero? _statement;
    private CentredRow? _row;
    private TextBlock? _line;
    private Button? _fix;
    private Button? _more;

    /// <summary>Creates the part with its own look.</summary>
    public StateLine()
    {
        Style = BrandParts.Style("StateLine");
        BrandParts.PressOnce(this);
    }

    /// <summary>The link <see cref="Fix"/> was pressed.</summary>
    public event EventHandler? FixPressed;

    /// <summary>"Learn more" was pressed.</summary>
    public event EventHandler? MorePressed;

    /// <summary>The statement itself, for a window whose keyboard starts on it (<see cref="Alone"/>).</summary>
    public UIElement? Statement
    {
        get
        {
            _ = ApplyTemplate();
            return _statement;
        }
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _statement = GetTemplateChild("AStatement") as StatusHero;
        _row = GetTemplateChild("ARow") as CentredRow;
        _line = GetTemplateChild("ALine") as TextBlock;
        _fix = GetTemplateChild("AFix") as Button;
        _more = GetTemplateChild("AMore") as Button;
        if (GetTemplateChild("ASeen") is SaidByStatement seen) { seen.SaidBy = _statement; }
        if (_fix is not null) { _fix.Click += (_, _) => FixPressed?.Invoke(this, EventArgs.Empty); }
        if (_more is not null) { _more.Click += (_, _) => MorePressed?.Invoke(this, EventArgs.Empty); }
        Put();
    }

    private static void OnWords(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((StateLine)d).Put();

    private void Put()
    {
        if (_statement is null || _row is null || _line is null || _fix is null || _more is null) { return; }
        _statement.Focusable = _statement.IsTabStop = Alone;
        bool line = Line.Length > 0, fix = Fix.Length > 0, more = About.Length > 0;
        _line.Text = line ? Together(Line) : NoBreak.ToString();   // while checking the line's place is kept, so nothing moves when the answer comes
        ((UIElement)_line.Parent).Visibility = Shown(line || (Checking && !fix && !more));
        AutomationProperties.SetHelpText(_fix, FixHelp);
        AutomationProperties.SetName(_more, "Learn more about " + About);
        bool row = line || fix || more || Checking;
        if (row) { _row.Visibility = Visibility.Visible; }
        BrandParts.Show((_fix, fix), (_more, more));
        if (!row) { _row.Visibility = Visibility.Collapsed; }
    }

    private const char NoBreak = (char)0xA0;

    private static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The last three words stay together, so a line never ends in one lone word.</summary>
    internal static string Together(string line)
    {
        char[] words = line.ToCharArray();
        for (int i = words.Length - 1, kept = 0; i > 0 && kept < 2; i--)
        {
            if (words[i] == ' ') { words[i] = NoBreak; kept++; }
        }
        return new string(words);
    }
}
