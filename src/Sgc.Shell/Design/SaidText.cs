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

namespace Sgc.Shell.Design;

/// <summary>Words inside a part's template that a screen reader must meet while they are shown: WPF leaves a template's plain TextBlock out of what a reader walks through.</summary>
internal sealed class SaidText : TextBlock
{
    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(SaidText owner) : TextBlockAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => Owner.IsVisible;

        protected override bool IsContentElementCore() => Owner.IsVisible;
    }
}
