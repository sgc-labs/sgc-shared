// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;

namespace Sgc.Shell.Design;

/// <summary>
/// Marks a number box as holding something that cannot be used, so its template draws a second, heavier edge in the danger colour (a 2 px line in Windows' text colour
/// in high contrast, where colour is gone: a thicker edge is the cue that does not rest on colour). The sentence that says what is wrong sits directly under the box,
/// in <c>Brand.Style.Text.FieldError</c>, after a <c>d:StateMark</c> at its problem level. An app sets this and clears it; the look is the family's.
/// </summary>
public static class InputError
{
    /// <summary>Whether the box holds something that cannot be used.</summary>
    public static readonly DependencyProperty HasErrorProperty =
        DependencyProperty.RegisterAttached("HasError", typeof(bool), typeof(InputError), new PropertyMetadata(false));

    /// <summary>Whether <paramref name="element"/> holds something that cannot be used.</summary>
    public static bool GetHasError(DependencyObject element) => (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(HasErrorProperty);

    /// <summary>Marks <paramref name="element"/> as holding something that cannot be used, or not.</summary>
    public static void SetHasError(DependencyObject element, bool value) => (element ?? throw new ArgumentNullException(nameof(element))).SetValue(HasErrorProperty, value);
}
