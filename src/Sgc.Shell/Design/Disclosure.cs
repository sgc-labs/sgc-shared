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

/// <summary>
/// A "Learn more" expander that a screen reader and the keyboard meet once, as its header. A stock expander is a group holding a button of
/// the same name, so a reader heard the name twice. A style cannot fix that because the expander makes its own automation peer. Use it
/// wherever <c>Brand.Style.Disclosure</c> is used.
/// </summary>
public sealed class Disclosure : Expander
{
    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new DisclosurePeer(this);

    private sealed class DisclosurePeer(Disclosure owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(Disclosure);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        // the header is the control, and says its name: a second element of that name, however it is marked, is read twice
        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;

        protected override bool IsKeyboardFocusableCore() => false;

        protected override string GetNameCore() => string.Empty;

        // not the expander's own ExpandCollapse: the header's is the one
        public override object? GetPattern(PatternInterface patternInterface) => null;
    }
}
