// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sgc.TestSupport;

/// <summary>Walks a window's visual tree, for the tests of every app: what is in it, and what in it does not wear the family's style.</summary>
public static class Tree
{
    /// <summary>The key of the family's one scroll area style (DESIGN_SYSTEM section 7).</summary>
    public const string ScrollStyle = "Brand.Style.ScrollViewer";

    /// <summary>Every element of type <typeparamref name="T"/> under <paramref name="root"/> in its visual tree, depth first, the root itself not included.</summary>
    /// <param name="root">Where to start (laid out, so its templates are applied).</param>
    public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        ArgumentNullException.ThrowIfNull(root);
        Stack<DependencyObject> left = new();
        for (int i = VisualTreeHelper.GetChildrenCount(root) - 1; i >= 0; i--) { left.Push(VisualTreeHelper.GetChild(root, i)); }
        while (left.Count > 0)
        {
            DependencyObject next = left.Pop();
            if (next is T found) { yield return found; }
            for (int i = VisualTreeHelper.GetChildrenCount(next) - 1; i >= 0; i--) { left.Push(VisualTreeHelper.GetChild(next, i)); }
        }
    }

    /// <summary>
    /// The scroll areas a window puts in its own content without the family's style (a scroll area inside a control's template, such as a text box's, is the control's and
    /// is not counted). Each is named by its own name, or by its type and the name of the nearest named element above it.
    /// </summary>
    /// <param name="root">The window or element, laid out.</param>
    public static IReadOnlyList<string> UnstyledScrollAreas(FrameworkElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        object? brand = root.TryFindResource(ScrollStyle);
        if (brand is not Style family) { throw new InvalidOperationException($"{ScrollStyle} is not in reach of {root.GetType().Name}: the test did not give it the family's styles."); }
        List<string> found = [];
        foreach (ScrollViewer area in Descendants<ScrollViewer>(root))
        {
            if (area.TemplatedParent is not null) { continue; }
            if (Wears(area.Style, family)) { continue; }
            found.Add(NameOf(area));
        }
        return found;
    }

    private static bool Wears(Style? style, Style family)
    {
        for (Style? s = style; s is not null; s = s.BasedOn)
        {
            if (ReferenceEquals(s, family)) { return true; }
        }
        return false;
    }

    private static string NameOf(FrameworkElement element)
    {
        if (!string.IsNullOrEmpty(element.Name)) { return element.Name; }
        for (DependencyObject? up = VisualTreeHelper.GetParent(element); up is not null; up = VisualTreeHelper.GetParent(up))
        {
            if (up is FrameworkElement { Name: { Length: > 0 } name }) { return $"{element.GetType().Name} in {name}"; }
        }
        return element.GetType().Name;
    }
}
