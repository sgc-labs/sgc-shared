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
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Sgc.Shell;

/// <summary>
/// The box an app's mark is drawn in. A plain Viewbox has no automation peer, so a screen reader never hears its name; this one
/// is an image named by AutomationProperties.Name, with the shapes inside it hidden from the tree.
/// </summary>
public sealed class MarkView : Viewbox
{
    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new MarkViewAutomationPeer(this);

    private sealed class MarkViewAutomationPeer(MarkView owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(MarkView);

        protected override bool IsContentElementCore() => true;   // what the window shows, read out with its text

        protected override bool IsControlElementCore() => true;

        protected override List<AutomationPeer>? GetChildrenCore() => null;   // the shapes are one picture
    }
}
