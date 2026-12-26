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
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Sgc.Shell.Design;

namespace Sgc.Setup;

/// <summary>
/// A link in setup's row that opens something under the row, and closes it again. It wears a chevron that turns over while it is open; a
/// screen reader hears "collapsed" or "expanded" after its name.
/// </summary>
internal sealed class FoldLink : Button
{
    private bool _isOpen;

    /// <summary>Raised when it opened or closed, by the person or by the window.</summary>
    internal event EventHandler? Turned;

    /// <summary>Whether what it opens is on show.</summary>
    internal bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (_isOpen == value) { return; }
            _isOpen = value;
            LinkSign.SetOpen(this, value);
            Turned?.Invoke(this, EventArgs.Empty);
            // only when something has asked for the control's peer: until then there is no one to tell
            (UIElementAutomationPeer.FromElement(this) as Peer)?.Tell(value);
        }
    }

    /// <inheritdoc />
    protected override void OnClick()
    {
        base.OnClick();
        IsOpen = !IsOpen;
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(FoldLink owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public ExpandCollapseState ExpandCollapseState => State(owner.IsOpen);

        // one way to press it, so a screen reader has one way to say it
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse ? this
                : patternInterface == PatternInterface.Invoke ? null
                : base.GetPattern(patternInterface);

        public void Expand() => Turn(true);

        public void Collapse() => Turn(false);

        internal void Tell(bool open) =>
            RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, State(!open), State(open));

        private void Turn(bool open)
        {
            if (!IsEnabled()) { throw new ElementNotEnabledException(); }
            owner.IsOpen = open;
        }

        private static ExpandCollapseState State(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
    }
}
