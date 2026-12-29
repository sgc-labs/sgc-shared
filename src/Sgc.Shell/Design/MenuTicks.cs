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
/// Keeps a menu item's tick column only if its menu has a tickable entry, so a plain menu like the tray's has no empty gutter.
/// </summary>
public sealed class MenuTicks : IMultiValueConverter
{
    public static readonly MenuTicks Instance = new();

    [ThreadStatic] static bool _refreshing;

    /// <summary>
    /// Whether the item or a sibling is checkable or checked: some menus mark the current choice without
    /// <see cref="MenuItem.IsCheckable"/>.
    /// </summary>
    public static bool HasColumn(MenuItem? item)
    {
        if (item is null) { return false; }
        if (Ticks(item)) { return true; }
        ItemsControl? menu = ItemsControl.ItemsControlFromItemContainer(item);
        return menu is not null && menu.Items.OfType<MenuItem>().Any(Ticks);
    }

    static bool Ticks(MenuItem item) => item.IsCheckable || item.IsChecked;

    /// <summary>Each call asks the neighbours again, so labels stay lined up when a tick moves or an entry is added.</summary>
    /// <param name="values">The item, then its IsCheckable and IsChecked, bound only so that a change to either runs this again.</param>
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        MenuItem? item = values is { Length: > 0 } ? values[0] as MenuItem : null;
        bool column = HasColumn(item);
        if (item is not null && !_refreshing) { AskNeighbours(item); }
        return column ? Visibility.Visible : Visibility.Collapsed;
    }

    static void AskNeighbours(MenuItem item)
    {
        if (ItemsControl.ItemsControlFromItemContainer(item) is not ItemsControl menu) { return; }
        _refreshing = true;
        try
        {
            foreach (MenuItem other in menu.Items.OfType<MenuItem>())
            {
                if (ReferenceEquals(other, item) || other.Template?.FindName("ATickColumn", other) is not FrameworkElement column)
                {
                    continue;
                }
                BindingOperations.GetMultiBindingExpression(column, UIElement.VisibilityProperty)?.UpdateTarget();
            }
        }
        finally { _refreshing = false; }
    }

    /// <inheritdoc />
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
