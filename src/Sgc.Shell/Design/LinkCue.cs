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

namespace Sgc.Shell.Design;

/// <summary>
/// Tells a button's template to underline its words, the cue of a link that is reached (pointer over it, the keyboard on it, or pressed). It is a shape, so it is seen
/// in every look, high contrast included, where a change of colour is not. Set by <c>Brand.Style.Button.Header</c> while the link is reached; an app never sets it.
/// </summary>
public static class LinkCue
{
    /// <summary>Whether the button's words are underlined.</summary>
    public static readonly DependencyProperty IsUnderlinedProperty =
        DependencyProperty.RegisterAttached("IsUnderlined", typeof(bool), typeof(LinkCue), new PropertyMetadata(false));

    /// <summary>Whether <paramref name="element"/>'s words are underlined.</summary>
    public static bool GetIsUnderlined(DependencyObject element) => (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(IsUnderlinedProperty);

    /// <summary>Underlines <paramref name="element"/>'s words, or not.</summary>
    public static void SetIsUnderlined(DependencyObject element, bool value) => (element ?? throw new ArgumentNullException(nameof(element))).SetValue(IsUnderlinedProperty, value);
}
