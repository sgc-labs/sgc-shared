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
/// ring for a note, disc for good, triangle for a warning.
/// </summary>
public sealed class StateMark : Control
{
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(StateMark), new PropertyMetadata(SummaryLevel.Paused));

    public SummaryLevel Level
    {
        get => (SummaryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(StateMark), new PropertyMetadata(false));

    /// <summary>
    /// An open ring while this line of a list is still being found out (DESIGN_SYSTEM.md section 12). Never beside a statement, which has
    /// no shape then.
    /// </summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
    }

    public static readonly DependencyProperty OnHeaderProperty =
        DependencyProperty.Register(nameof(OnHeader), typeof(bool), typeof(StateMark), new PropertyMetadata(false));

    /// <summary>
    /// It sits on the band (<c>Brand.Header</c>) and takes the <c>Brand.*OnHeader</c> colours, to stand out in light and in dark.
    /// </summary>
    public bool OnHeader
    {
        get => (bool)GetValue(OnHeaderProperty);
        set => SetValue(OnHeaderProperty, value);
    }

    /// <summary>None: the words beside it say the state.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
