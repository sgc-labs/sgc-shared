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
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Sgc.Shell.Design;

/// <summary>
/// Whether a menu item keeps the column its tick sits in: only in a menu with an entry that can be ticked, so the labels line up there, and a menu of plain
/// commands (the tray's) has no empty gutter before its words (DESIGN_SYSTEM section 8: no icons in tray items).
/// </summary>
public sealed class MenuTicks : IMultiValueConverter
{
    /// <summary>The one converter the menu item's template uses.</summary>
    public static readonly MenuTicks Instance = new();

    /// <summary>Whether <paramref name="item"/>, or any item beside it in its menu, can be ticked.</summary>
    /// <param name="item">The menu item.</param>
    public static bool HasColumn(MenuItem? item)
    {
        if (item is null) { return false; }
        if (item.IsCheckable) { return true; }
        ItemsControl? menu = ItemsControl.ItemsControlFromItemContainer(item);
        return menu is not null && menu.Items.OfType<MenuItem>().Any(i => i.IsCheckable);
    }

    /// <summary>Visible for an item whose menu has a tick, otherwise collapsed.</summary>
    /// <param name="values">The item, then its IsCheckable (there only so a change to it asks again).</param>
    /// <param name="targetType">Visibility.</param>
    /// <param name="parameter">Not used.</param>
    /// <param name="culture">Not used.</param>
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        HasColumn(values is { Length: > 0 } ? values[0] as MenuItem : null) ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
