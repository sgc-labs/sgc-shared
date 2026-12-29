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
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>One of today's figures on a <see cref="TrayCard"/>.</summary>
/// <param name="Label">What it counts, such as "Connections".</param>
/// <param name="Value">The figure as it is read, such as "1.2 GB".</param>
public sealed record TrayFigure(string Label, string Value)
{
    /// <summary>Whether the state is what it is because of this figure: a <see cref="StatusCard"/> makes it stand out.</summary>
    public bool IsCause { get; init; }
}

/// <summary>
/// The card that shows while the pointer rests on the tray icon: the app's name, the state in the main window's words, and today's figures.
/// It never takes the keyboard; everything on it is also in the main window.
/// </summary>
public sealed class TrayCard : Control
{
    /// <summary>The app's name.</summary>
    public static readonly DependencyProperty AppNameProperty =
        DependencyProperty.Register(nameof(AppName), typeof(string), typeof(TrayCard),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>Which shape stands before the state.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(TrayCard), new PropertyMetadata(SummaryLevel.Paused));

    /// <summary>No shape: the state is not known yet.</summary>
    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(TrayCard), new PropertyMetadata(false));

    /// <summary>The state in the words of the main window.</summary>
    public static readonly DependencyProperty StateProperty =
        DependencyProperty.Register(nameof(State), typeof(string), typeof(TrayCard),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>The app's name.</summary>
    public string AppName
    {
        get => (string)GetValue(AppNameProperty);
        set => SetValue(AppNameProperty, value);
    }

    /// <summary>Which shape stands before the state.</summary>
    public SummaryLevel Level
    {
        get => (SummaryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>No shape: the state is not known yet.</summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
    }

    /// <summary>The state in the words of the main window.</summary>
    public string State
    {
        get => (string)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>What the state is about, where its words alone do not say it.</summary>
    public static readonly DependencyProperty ReasonProperty =
        DependencyProperty.Register(nameof(Reason), typeof(string), typeof(TrayCard),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What the state is about, under it: a sentence of the main window's; '' for none.</summary>
    public string Reason
    {
        get => (string)GetValue(ReasonProperty);
        set => SetValue(ReasonProperty, value);
    }

    /// <summary>The line over the figures.</summary>
    public static readonly DependencyProperty FiguresTitleProperty =
        DependencyProperty.Register(nameof(FiguresTitle), typeof(string), typeof(TrayCard),
            new PropertyMetadata("Today", OnWords, BrandParts.Words));

    /// <summary>The line over the figures: "Today", the time they go up to where they are older than the card, or ''.</summary>
    public string FiguresTitle
    {
        get => (string)GetValue(FiguresTitleProperty);
        set => SetValue(FiguresTitleProperty, value);
    }

    /// <summary>Today's figures; none leaves out "Today" as well.</summary>
    public static readonly DependencyProperty FiguresProperty =
        DependencyProperty.Register(nameof(Figures), typeof(IReadOnlyList<TrayFigure>), typeof(TrayCard),
            new PropertyMetadata(null, OnWords));

    /// <summary>The app's own picture across the top of the card; none draws no picture.</summary>
    public static readonly DependencyProperty PictureProperty =
        DependencyProperty.Register(nameof(Picture), typeof(FrameworkElement), typeof(TrayCard), new PropertyMetadata(null, OnPicture));

    /// <summary>The app's own picture across the top of the card; none draws no picture.</summary>
    public FrameworkElement? Picture
    {
        get => (FrameworkElement?)GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    private const double Wide = 280, Bigger = 1.5;

    /// <summary>Creates the card with its own look.</summary>
    public TrayCard()
    {
        Style = BrandParts.Style("TrayCard");
        TextScale.SetFontSize(this, 14);   // only to hear of a new text size
    }

    /// <summary>Today's figures; none leaves out "Today" as well.</summary>
    public IReadOnlyList<TrayFigure>? Figures
    {
        get => (IReadOnlyList<TrayFigure>?)GetValue(FiguresProperty);
        set => SetValue(FiguresProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        double wide = Math.Min(Wide * (TextScale.Factor >= Bigger ? Bigger : 1), constraint.Width);
        Size asked = base.MeasureOverride(new Size(wide, constraint.Height));
        return new Size(wide, asked.Height);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private static void OnWords(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        TrayCard card = (TrayCard)d;
        string words = card.AppName + ", " + card.State;
        if (card.Reason.Length > 0) { words += ". " + card.Reason.TrimEnd('.'); }
        if (card.Figures is { Count: > 0 } figures)
        {
            string title = card.FiguresTitle.Length > 0 ? card.FiguresTitle + ": " : string.Empty;
            words += ". " + title + string.Join(", ", figures.Select(static f => f.Label + " " + f.Value));
        }
        AutomationProperties.SetName(card, words);
    }

    private static void OnPicture(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is FrameworkElement old) { old.SizeChanged -= RoundTop; }
        if (e.NewValue is not FrameworkElement picture) { return; }
        picture.SizeChanged += RoundTop;
        Round(picture);
    }

    private static void RoundTop(object sender, SizeChangedEventArgs e) => Round((FrameworkElement)sender);

    // the card's own corners, less its edge; the lower two lie below the picture, so its foot stays square
    private static void Round(FrameworkElement picture)
    {
        double corner = Math.Max(0, picture.TryFindResource("Brand.Radius.Card") is CornerRadius card ? card.TopLeft - 1 : 0);
        RectangleGeometry top = new(new Rect(0, 0, picture.ActualWidth, picture.ActualHeight + corner), corner, corner);
        top.Freeze();
        picture.Clip = top;
    }

    private sealed class Peer(TrayCard owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ToolTip;

        protected override string GetClassNameCore() => nameof(TrayCard);

        protected override List<AutomationPeer>? GetChildrenCore() => null;   // the name says all of it, once
    }
}
