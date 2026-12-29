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
using System.Windows.Controls;

namespace Sgc.Shell.Design;

/// <summary>
/// The words of a <see cref="Switch"/> that stand apart from it, as in a row with a number box or an info glyph between the two. A press on
/// them turns the switch, and they are greyed with it.
/// </summary>
public static class SwitchWords
{
    /// <summary>The switch the words belong to. Set once.</summary>
    public static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached("Of", typeof(Switch), typeof(SwitchWords),
        new PropertyMetadata(null, OnOf));

    /// <summary>Gives the words their switch.</summary>
    /// <param name="words">The words.</param>
    /// <param name="value">The switch.</param>
    public static void SetOf(TextBlock words, Switch? value)
    {
        ArgumentNullException.ThrowIfNull(words);
        words.SetValue(OfProperty, value);
    }

    /// <summary>The switch the words belong to.</summary>
    /// <param name="words">The words.</param>
    public static Switch? GetOf(TextBlock words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return (Switch?)words.GetValue(OfProperty);
    }

    private static void OnOf(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock words || e.NewValue is not Switch of || e.OldValue is not null) { return; }
        void Ink() => words.SetResourceReference(TextBlock.ForegroundProperty, of.IsEnabled ? "Brand.Text" : "Brand.TextDisabled");
        Ink();
        of.IsEnabledChanged += (_, _) => Ink();
        bool down = false;   // a press that began elsewhere, or left the words, is not one on them
        words.MouseLeftButtonDown += (_, _) =>
        {
            down = of.IsEnabled;
            _ = of.Focus();
        };
        words.MouseLeave += (_, _) => down = false;
        words.MouseLeftButtonUp += (_, _) =>
        {
            if (down) { of.Press(); }
            down = false;
        };
    }
}
