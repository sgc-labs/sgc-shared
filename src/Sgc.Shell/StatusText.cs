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

namespace Sgc.Shell;

/// <summary>
/// A read-only status or error line (Settings, About) that a person can select and copy, such as About's address of a page it could not open.
/// A plain read-only <see cref="TextBox"/> is an Edit to UI Automation, so readers list it as a field to type in. This one is Text, named by its text,
/// with no Value or Text pattern, and is announced as live by the live setting where it is used.
/// <para>Cost: readers cannot review it by character or announce the selection, though it stays a tab stop and Ctrl+C copies. UI Automation clients
/// see the class name "StatusText", not "TextBox". A Narrator and NVDA pass (design document, section 11.2) decides whether this suits copying by ear;
/// if not, give the peer the Text pattern back, which makes it an Edit again.</para>
/// </summary>
public sealed class StatusText : TextBox
{
    // It looks as a TextBox does (the one a person already saw here): without this a control of a new type has no template at all and draws nothing.
    static StatusText() => DefaultStyleKeyProperty.OverrideMetadata(typeof(StatusText), new FrameworkPropertyMetadata(typeof(TextBox)));

    /// <summary>Makes the box read-only; it is still a keyboard stop, so the keyboard can reach it to select and copy.</summary>
    public StatusText() => IsReadOnly = true;

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new StatusTextPeer(this);

    private sealed class StatusTextPeer(StatusText owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(StatusText);

        protected override bool IsContentElementCore() => true;

        /// <summary>The name set on the box when there is one, else what it says.</summary>
        protected override string GetNameCore()
        {
            string name = base.GetNameCore();
            return string.IsNullOrEmpty(name) ? owner.Text : name;
        }
    }
}
