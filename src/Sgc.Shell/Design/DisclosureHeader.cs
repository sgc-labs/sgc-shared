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
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Sgc.Shell.Design;

/// <summary>
/// The header of a "Learn more": the only part the keyboard and a screen reader reach. A screen reader hears "expanded" or "collapsed" (the
/// ExpandCollapse pattern, not "on" and "off") under the expander's name.
/// <para>Enter never reaches the window's default button, or pressing it to read more could agree to something. A stock toggle button takes
/// Enter only while <see cref="KeyboardNavigation.AcceptsReturnProperty"/> is true for it, so the header handles Enter and Space
/// itself.</para>
/// </summary>
public sealed class DisclosureHeader : ToggleButton
{
    /// <inheritdoc />
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key is Key.Enter or Key.Space
            && (e.KeyboardDevice.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == ModifierKeys.None)
        {
            // Handled in the tunnelling half: the window's default button is offered the key in the bubbling half, and not if it was
            // handled.
            e.Handled = true;
            if (!BrandParts.StillHeld(e)) { IsChecked = IsChecked != true; }
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    /// <inheritdoc />
    protected override void OnChecked(RoutedEventArgs e)
    {
        base.OnChecked(e);
        Say(ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
    }

    /// <inheritdoc />
    protected override void OnUnchecked(RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        Say(ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new DisclosureHeaderPeer(this);

    /// <summary>For the tests: told each change of state that is passed on to a screen reader, on this thread.</summary>
    [ThreadStatic]
    private static List<(ExpandCollapseState Was, ExpandCollapseState Now)>? s_told;

    /// <summary>Records what is passed on to a screen reader on this thread until the returned object is disposed.</summary>
    internal static IDisposable Watch(List<(ExpandCollapseState Was, ExpandCollapseState Now)> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        List<(ExpandCollapseState, ExpandCollapseState)>? before = s_told;
        s_told = into;
        return new Undo(() => s_told = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    private void Say(ExpandCollapseState was, ExpandCollapseState now)
    {
        // only when something has asked for the control's peer: until then there is no one to tell
        if (UIElementAutomationPeer.FromElement(this) is not DisclosureHeaderPeer peer) { return; }
        s_told?.Add((was, now));
        peer.Raise(was, now);
    }

    private sealed class DisclosureHeaderPeer(DisclosureHeader owner) : ToggleButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        protected override string GetClassNameCore() => nameof(DisclosureHeader);

        // The name the window gave the expander ("Legal, and what is shared") wins over the header's own text: the expander is not a stop,
        // this is.
        protected override string GetNameCore() =>
            owner.TemplatedParent is Expander expander && AutomationProperties.GetName(expander) is { Length: > 0 } given
                ? given
                : base.GetNameCore();

        protected override string GetHelpTextCore() =>
            owner.TemplatedParent is Expander expander && AutomationProperties.GetHelpText(expander) is { Length: > 0 } given
                ? given
                : base.GetHelpTextCore();

        // Expanded or collapsed, not on or off: the toggle pattern is left out, so a screen reader has one way to say it.
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse ? this
                : patternInterface == PatternInterface.Toggle ? null
                : base.GetPattern(patternInterface);

        // The words are the name: the text inside the header, listed under it, would be said again.
        protected override List<AutomationPeer>? GetChildrenCore() => null;

        public ExpandCollapseState ExpandCollapseState =>
            owner.IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public void Expand()
        {
            if (!IsEnabled()) { throw new ElementNotEnabledException(); }
            owner.IsChecked = true;
        }

        public void Collapse()
        {
            if (!IsEnabled()) { throw new ElementNotEnabledException(); }
            owner.IsChecked = false;
        }

        internal void Raise(ExpandCollapseState was, ExpandCollapseState now) =>
            RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, was, now);
    }
}
