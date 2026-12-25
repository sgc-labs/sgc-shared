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
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>What a <see cref="StatusCard"/> says. Whatever is empty takes no room.</summary>
public sealed record StatusFacts
{
    /// <summary>What it is about, above the state.</summary>
    public string About { get; init; } = string.Empty;

    /// <summary>The state in a few words.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>The state's shape; null for none, while it is not known yet.</summary>
    public SummaryLevel? Level { get; init; }

    /// <summary>The figures, one to a row.</summary>
    public IReadOnlyList<TrayFigure> Figures { get; init; } = [];

    /// <summary>What to do about it, a sentence or two.</summary>
    public string Advice { get; init; } = string.Empty;

    /// <summary>A second figure of another kind, under a line.</summary>
    public TrayFigure? Second { get; init; }

    /// <summary>A line about the second figure.</summary>
    public string SecondNote { get; init; } = string.Empty;

    /// <summary>What else there is to know, last.</summary>
    public string Notice { get; init; } = string.Empty;

    /// <summary>All of it in the order it is read.</summary>
    internal string Words => string.Join(". ", new[]
    {
        About, State, string.Join(", ", Figures.Select(Row)), Advice, Second is null ? string.Empty : Row(Second), SecondNote, Notice,
    }.Where(static part => part.Length > 0).Select(static part => part.TrimEnd('.')));

    private static string Row(TrayFigure figure) => figure.Label + " " + figure.Value;
}

/// <summary>
/// The card that shows while the pointer rests on something small, such as a meter. It never takes the keyboard and holds nothing to press.
/// </summary>
public sealed class StatusCard : Control
{
    /// <summary>What it says.</summary>
    public static readonly DependencyProperty FactsProperty =
        DependencyProperty.Register(nameof(Facts), typeof(StatusFacts), typeof(StatusCard),
            new PropertyMetadata(new StatusFacts(), OnFacts, static (_, value) => value ?? new StatusFacts()));

    /// <summary>A picture under the figures, or null. A screen reader is not told of it.</summary>
    public static readonly DependencyProperty FootProperty =
        DependencyProperty.Register(nameof(Foot), typeof(UIElement), typeof(StatusCard),
            new PropertyMetadata(null, static (d, _) => ((StatusCard)d).Fill()));

    private const double Wide = 280, Widest = 2;

    /// <summary>Creates the card with its own look.</summary>
    public StatusCard()
    {
        Style = BrandParts.Style("StatusCard", "TrafficParts.xaml");
        TextScale.SetFontSize(this, 14);   // only to hear of a new text size
    }

    /// <summary>What it says.</summary>
    public StatusFacts Facts { get => (StatusFacts)GetValue(FactsProperty); set => SetValue(FactsProperty, value); }

    /// <summary>A picture under the figures, or null. A screen reader is not told of it.</summary>
    public UIElement? Foot { get => (UIElement?)GetValue(FootProperty); set => SetValue(FootProperty, value); }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Fill();
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        double wide = Math.Min(Wide * Math.Min(TextScale.Factor, Widest), constraint.Width);
        return new Size(wide, base.MeasureOverride(new Size(wide, constraint.Height)).Height);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private static void OnFacts(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        AutomationProperties.SetName(d, ((StatusFacts)e.NewValue).Words);
        ((StatusCard)d).Fill();
    }

    /// <summary>What there is nothing to say of is not there, and its space neither.</summary>
    private void Fill()
    {
        StatusFacts facts = Facts;
        Shown("AAbout", facts.About.Length > 0);
        Shown("AState", facts.State.Length > 0);
        Shown("AFirstLine", facts.Level is not null);
        if (facts.Level is { } level && GetTemplateChild("AShape") is StateMark shape) { shape.Level = level; }
        Shown("AFigures", facts.Figures.Count > 0);
        Shown("AFoot", Foot is not null);
        Shown("AAdvice", facts.Advice.Length > 0);
        Shown("ASecond", facts.Second is not null);
        Shown("ASecondNote", facts.SecondNote.Length > 0);
        Shown("ANotice", facts.Notice.Length > 0);
    }

    private void Shown(string name, bool on)
    {
        if (GetTemplateChild(name) is UIElement element) { element.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
    }

    private sealed class Peer(StatusCard owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ToolTip;

        protected override string GetClassNameCore() => nameof(StatusCard);

        protected override List<AutomationPeer>? GetChildrenCore() => null;   // the name says all of it, once
    }
}
