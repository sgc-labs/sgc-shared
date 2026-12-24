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

namespace Sgc.Shell.Design;

/// <summary>
/// Holds lines that are on show beneath a statement whose name says them (<see cref="StatusHero.More"/>): a screen reader does not meet
/// them, so they are heard once, and a point on them finds the statement.
/// </summary>
public sealed class SaidByStatement : Decorator
{
    /// <summary>The statement whose name says these lines: what pointing at them finds.</summary>
    public UIElement? SaidBy { get; set; }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(SaidByStatement owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(SaidByStatement);

        protected override bool IsContentElementCore() => false;

        protected override bool IsControlElementCore() => false;

        protected override List<AutomationPeer>? GetChildrenCore() => null;   // the words are the statement's name

        protected override AutomationPeer? GetPeerFromPointCore(Point point)
        {
            AutomationPeer? here = base.GetPeerFromPointCore(point);   // this group when the point is on the lines, else nothing
            if (here is null || owner.SaidBy is null) { return here; }
            return UIElementAutomationPeer.CreatePeerForElement(owner.SaidBy) ?? here;
        }
    }
}
