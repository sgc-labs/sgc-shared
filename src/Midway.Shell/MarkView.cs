// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Midway.Shell;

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
