// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests.Design;

/// <summary>Shared parts for the checks of the family's styles:
/// a window that holds a control, and a way to find what it is made of.</summary>
internal static class BrandHost
{
    internal static Border Host(BrandMode mode, double width, params UIElement[] children)
    {
        Border host = new() { Width = width };
        BrandTheme.Use(host, mode);
        StackPanel panel = new();
        foreach (UIElement c in children) { _ = panel.Children.Add(c); }
        host.Child = panel;
        host.Measure(new Size(width, 800));
        host.Arrange(new Rect(0, 0, width, 800));
        host.UpdateLayout();
        return host;
    }

    internal static string Dump(DependencyObject n, int depth = 0) =>
        new string(' ', depth * 2) + n.GetType().Name + "|"
        + string.Concat(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(n))
            .Select(i => Dump(VisualTreeHelper.GetChild(n, i), depth + 1)));

    internal static T? Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) { return found; }
            if (Find<T>(child) is { } deeper) { return deeper; }
        }
        return null;
    }

    internal static (Border Host, StatTile Stat, FigureFit Fit, TextBlock Text) Tile(string figure, double tile,
        BrandMode mode = BrandMode.Light)
    {
        StatTile stat = new() { Header = "Today", Content = figure, Detail = "connections" };
        stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
        Border host = Host(mode, tile + 36 + 2, stat);   // the tile's own padding and edge are 36 and 2 wide
        FigureFit fit = Find<FigureFit>(stat) ?? throw new InvalidOperationException(Dump(stat));
        return (host, stat, fit, (TextBlock)fit.Child);
    }
}
