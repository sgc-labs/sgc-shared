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

/// <summary>
/// The first row of a tray menu: the state's shape and words, which the arrow keys pass by. A Separator, because that is the one thing a
/// menu takes as it is without making an item of it.
/// </summary>
public sealed class TrayState : Separator
{
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(TrayState), new PropertyMetadata(SummaryLevel.Paused));

    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(TrayState), new PropertyMetadata(false));

    public static readonly DependencyProperty WordsProperty =
        DependencyProperty.Register(nameof(Words), typeof(string), typeof(TrayState),
            new PropertyMetadata(string.Empty, null, BrandParts.Words));

    public static readonly DependencyProperty AdviceProperty =
        DependencyProperty.Register(nameof(Advice), typeof(string), typeof(TrayState),
            new PropertyMetadata(string.Empty, null, BrandParts.Words));

    public SummaryLevel Level
    {
        get => (SummaryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>The state is not known yet, so it has no shape.</summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
    }

    /// <summary>In the words of the main window.</summary>
    public string Words
    {
        get => (string)GetValue(WordsProperty);
        set => SetValue(WordsProperty, value);
    }

    /// <summary>What to do about the state, under it; nothing when it is empty.</summary>
    public string Advice
    {
        get => (string)GetValue(AdviceProperty);
        set => SetValue(AdviceProperty, value);
    }

    /// <summary>
    /// Puts the row on top of a menu and the state in the menu's name: a screen reader says the name as the menu opens, and the arrow keys
    /// pass the row by.
    /// </summary>
    /// <param name="menu">The menu, already named.</param>
    public void Head(ContextMenu menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        menu.Items.Insert(0, this);
        AutomationProperties.SetName(menu, AutomationProperties.GetName(menu) + ", " + Spoken);
    }

    private string Spoken => Advice.Length > 0 ? Words + ". " + Advice : Words;

    public TrayState() => Style = BrandParts.Style("TrayState");

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(TrayState owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(TrayState);

        protected override string GetNameCore() => ((TrayState)Owner).Spoken;

        protected override bool IsEnabledCore() => true;   // the menu switches a separator off; words are not dimmed

        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}
