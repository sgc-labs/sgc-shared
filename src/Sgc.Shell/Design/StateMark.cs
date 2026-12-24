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
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>
/// The small state shape beside a line of words, growing with the text, so a state is never shown by colour alone: diamond for a problem,
/// ring for a note, disc for good, triangle for a warning. The words beside it say the same, so it is hidden from screen readers. Style:
/// <c>Brand.Style.StateMark</c>.
/// </summary>
public sealed class StateMark : Control
{
    /// <summary>Which shape it shows.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(StateMark), new PropertyMetadata(SummaryLevel.Paused));

    /// <summary>Which shape it shows: a ring (<see cref="SummaryLevel.Paused"/>) unless set.</summary>
    public SummaryLevel Level
    {
        get => (SummaryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>Whether this line's state is still being found out: an open ring in place of the shape.</summary>
    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(StateMark), new PropertyMetadata(false));

    /// <summary>
    /// True while this line of a list is still being found out (DESIGN_SYSTEM.md section 12). Never beside a statement, which has no shape
    /// then.
    /// </summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
    }

    /// <summary>Whether it sits on the band (<c>Brand.Header</c>), where it takes the <c>Brand.*OnHeader</c> colours.</summary>
    public static readonly DependencyProperty OnHeaderProperty =
        DependencyProperty.Register(nameof(OnHeader), typeof(bool), typeof(StateMark), new PropertyMetadata(false));

    /// <summary>True on the band (About's), so the shape stands out from it in light and in dark; false on the window or a card.</summary>
    public bool OnHeader
    {
        get => (bool)GetValue(OnHeaderProperty);
        set => SetValue(OnHeaderProperty, value);
    }

    /// <summary>No peer: the words beside it say the state, and a shape with no name would only be noise to a screen reader.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
