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
/// The first row of a tray menu: the state's shape and words. It is text, not something to choose, so the arrow keys pass it by; a screen reader finds it as text. A
/// Separator underneath, because that is the one thing a menu takes as it is without making an item of it.
/// </summary>
public sealed class TrayState : Separator
{
    /// <summary>Which shape stands before the words.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(TrayState), new PropertyMetadata(SummaryLevel.Paused));

    /// <summary>No shape: the state is not known yet.</summary>
    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(TrayState), new PropertyMetadata(false));

    /// <summary>The state in the words of the main window.</summary>
    public static readonly DependencyProperty WordsProperty =
        DependencyProperty.Register(nameof(Words), typeof(string), typeof(TrayState), new PropertyMetadata(string.Empty, null, BrandParts.Words));

    /// <summary>Which shape stands before the words.</summary>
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
    public string Words
    {
        get => (string)GetValue(WordsProperty);
        set => SetValue(WordsProperty, value);
    }

    /// <summary>Creates the row with its own look.</summary>
    public TrayState() => Style = BrandParts.Style("TrayState");

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(TrayState owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(TrayState);

        protected override string GetNameCore() => ((TrayState)Owner).Words;

        protected override bool IsEnabledCore() => true;   // the menu switches a separator off; words are not dimmed

        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}
