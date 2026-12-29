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
/// Underlines a link button's words while it is pointed at, pressed or has the keyboard: a shape, so it is seen in high contrast too. Set
/// by <c>Brand.Style.Button.Header</c>; an app never sets it.
/// </summary>
public static class LinkCue
{
    public static readonly DependencyProperty IsUnderlinedProperty =
        DependencyProperty.RegisterAttached("IsUnderlined", typeof(bool), typeof(LinkCue), new PropertyMetadata(false));

    public static bool GetIsUnderlined(DependencyObject element) =>
        (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(IsUnderlinedProperty);

    public static void SetIsUnderlined(DependencyObject element, bool value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(IsUnderlinedProperty, value);
}
