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
/// A line that says what went wrong or what was done (the error in Settings and in About): a read-only box, so a person can select it and copy from it (About's holds the
/// address of the page it could not open), but one that a screen reader is given as a line of text, not as a box to type in. A plain read-only <see cref="TextBox"/> is an
/// Edit to UI Automation, which a reader announces as something to type into and lists among the fields; this one is Text, with no value or text pattern, and is announced as a
/// live message by the live setting set on it where it is used (the name is its text).
/// <para>
/// What this costs, and why it is accepted: the peer has no Value or Text pattern, so a screen-reader user cannot review the line by character or hear what is selected in it (the box
/// is still a tab stop, and Ctrl+C copies the selection, but a reader announces no selection); and the class name a UI Automation client sees is "StatusText", not "TextBox", which a
/// script that finds the box by class has to know. Whether this is right for a person who wants to copy About's address by ear is for a pass with Narrator and NVDA to say (the app's design
/// document, section 11.2); if it is not, give the peer the Text pattern back, which makes it an Edit to a reader again.
/// </para>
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
