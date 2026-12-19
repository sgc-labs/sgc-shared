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
/// Marks a button as one that removes something, so its template can draw a cue that is a shape and not a colour: a second line inside the edge, drawn only where
/// the look asks for it (<c>Brand.DangerInset</c>, a thickness that is 0 in light and dark and 1 in high contrast, where colour is gone). Set by
/// <c>Brand.Style.Button.QuietDanger</c>; an app never sets it.
/// </summary>
public static class RemovalCue
{
    /// <summary>Whether the button removes something.</summary>
    public static readonly DependencyProperty IsOnProperty =
        DependencyProperty.RegisterAttached("IsOn", typeof(bool), typeof(RemovalCue), new PropertyMetadata(false));

    /// <summary>Whether <paramref name="element"/> is a removal button.</summary>
    public static bool GetIsOn(DependencyObject element) => (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(IsOnProperty);

    /// <summary>Marks <paramref name="element"/> as a removal button, or not.</summary>
    public static void SetIsOn(DependencyObject element, bool value) => (element ?? throw new ArgumentNullException(nameof(element))).SetValue(IsOnProperty, value);
}
