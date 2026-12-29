// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sgc.TestSupport;

/// <summary>Walks a window's visual tree, for the tests of every app:
/// what is in it, and what in it does not wear the family's style.</summary>
public static class Tree
{
    /// <summary>The key of the family's one scroll area style (DESIGN_SYSTEM section 6).</summary>
    public const string ScrollStyle = "Brand.Style.ScrollViewer";

    /// <summary>Every element of type <typeparamref name="T"/> under <paramref name="root"/> in its visual tree, depth first, the root
    /// itself not included.</summary>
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

    /// <summary>The nearest element of type <typeparamref name="T"/> above <paramref name="part"/> in the visual tree.</summary>
    /// <param name="part">Where to start (laid out).</param>
    public static T Above<T>(DependencyObject part) where T : DependencyObject
    {
        DependencyObject? next = VisualTreeHelper.GetParent(part);
        while (next is not (null or T)) { next = VisualTreeHelper.GetParent(next); }
        return next as T ?? throw new InvalidOperationException($"no {typeof(T).Name} above {part}");
    }

    /// <summary>
    /// The scroll areas a window puts in its own content without the family's style (a scroll area inside a control's template, such as a
    /// text box's, is the control's and is not counted). Each is named by its own name,
    /// or by its type and the name of the nearest named element above it.
    /// </summary>
    /// <param name="root">The window or element, laid out.</param>
    public static IReadOnlyList<string> UnstyledScrollAreas(FrameworkElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        object? brand = root.TryFindResource(ScrollStyle);
        if (brand is not Style family)
        {
            throw new InvalidOperationException($"{ScrollStyle} is not in reach of {root.GetType().Name}: the test did "
                + "not give it the family's styles.");
        }
        List<string> found = [];
        foreach (ScrollViewer area in Descendants<ScrollViewer>(root))
        {
            if (area.TemplatedParent is not null) { continue; }
            if (Wears(area.Style, family)) { continue; }
            found.Add(NameOf(area));
        }
        return found;
    }

    /// <summary>
    /// The scroll areas a window puts in its own content where a mouse wheel turned over part of the area does not reach it: a point of the
    /// area, such as the gap between two lines or a margin, that has no element of the area under it (the window's own element is then what
    /// Windows gives the wheel to, and nothing scrolls). Each is named as <see cref="UnstyledScrollAreas"/> names it, with how many of the
    /// sampled points miss. A scroll area inside a control's template is the control's and is not counted.
    /// </summary>
    /// <param name="window">The window, shown and laid out.</param>
    public static IReadOnlyList<string> ScrollAreasThatMissTheWheel(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        const int across = 9;
        List<string> found = [];
        foreach (ScrollViewer area in Descendants<ScrollViewer>(window))
        {
            if (area.TemplatedParent is not null || !area.IsVisible || area.ActualWidth < 4 || area.ActualHeight < 4) { continue; }
            int missed = 0;
            for (int row = 0; row < across; row++)
            {
                for (int column = 0; column < across; column++)
                {
                    Point inArea = new(2 + ((area.ActualWidth - 4) * column / (across - 1)),
                        2 + ((area.ActualHeight - 4) * row / (across - 1)));
                    Point inWindow = area.TranslatePoint(inArea, window);
                    if (!IsInside(window.InputHitTest(inWindow) as DependencyObject, area)) { missed++; }
                }
            }
            if (missed > 0) { found.Add($"{NameOf(area)} ({missed} of {across * across} points)"); }
        }
        return found;
    }

    /// <summary>Marks a menu's row as the pointer or the arrows do, which a window nobody sees gets neither of.</summary>
    /// <param name="row">The row.</param>
    public static void Mark(MenuItem row)
    {
        ArgumentNullException.ThrowIfNull(row);
        FieldInfo key = typeof(MenuItem).GetField("IsHighlightedPropertyKey", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("IsHighlightedPropertyKey is not on MenuItem in this version of WPF");
        row.SetValue((DependencyPropertyKey)key.GetValue(null)!, true);
    }

    private static bool IsInside(DependencyObject? element, DependencyObject area)
    {
        for (DependencyObject? up = element; up is not null; up = up is Visual
            ? VisualTreeHelper.GetParent(up)
            : LogicalTreeHelper.GetParent(up))
        {
            if (ReferenceEquals(up, area)) { return true; }
        }
        return false;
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
