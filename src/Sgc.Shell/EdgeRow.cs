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

namespace Sgc.Shell;

/// <summary>
/// A footer row (issue sgc-labs/PuddleJumper#27): the first child at the start, the rest (the buttons) at the end, all on one line while they fit. When
/// they do not (a long translation, bigger text, a narrow window) the first child keeps its line and the buttons go on the lines
/// below it, still at the end, wrapping among themselves. Nothing is ever cut off, whatever the labels say. A collapsed child takes no room. Children of
/// different heights are centred on their line.
/// </summary>
public sealed class EdgeRow : Panel
{
    /// <summary>The space between the children, across and down.</summary>
    public static readonly DependencyProperty GapProperty =
        DependencyProperty.Register(nameof(Gap), typeof(double), typeof(EdgeRow),
            new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange), v => v is double d && d >= 0);

    /// <summary>The space between the children, across and down.</summary>
    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <summary>Put the rest below the first child though they would fit: <see cref="EdgeRowList"/> sets it so its rows match.</summary>
    internal static readonly DependencyProperty StackedProperty =
        DependencyProperty.Register("Stacked", typeof(bool), typeof(EdgeRow),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    private bool _stacked;
    private List<List<UIElement>> _lines = [];

    private IEnumerable<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        UIElement[] shown = [.. Shown];
        foreach (UIElement child in InternalChildren) { child.Measure(new Size(double.PositiveInfinity, availableSize.Height)); }
        if (shown.Length == 0) { _stacked = false; _lines = []; return new Size(0, 0); }

        UIElement first = shown[0];
        UIElement[] rest = [.. shown.Skip(1)];
        double gap = Gap;
        double across = first.DesiredSize.Width + rest.Sum(c => gap + c.DesiredSize.Width);
        _stacked = !double.IsInfinity(availableSize.Width) && (across > availableSize.Width + 0.01 || (rest.Length > 0 && (bool)GetValue(StackedProperty)));
        if (!_stacked)
        {
            _lines = [[.. shown]];
            return new Size(across, shown.Max(c => c.DesiredSize.Height));
        }

        // the first child gets the whole line, so what it says wraps at the window's edge, not where the buttons would have been
        first.Measure(new Size(availableSize.Width, availableSize.Height));
        _lines = [[first]];
        double width = first.DesiredSize.Width;
        double height = first.DesiredSize.Height;
        if (rest.Length == 0) { return new Size(Math.Min(width, availableSize.Width), height); }   // a lone line of words still wraps
        List<UIElement> line = [];
        double used = 0;
        foreach (UIElement child in rest)
        {
            child.Measure(new Size(availableSize.Width, availableSize.Height));
            double need = child.DesiredSize.Width + (line.Count > 0 ? gap : 0);
            if (line.Count > 0 && used + need > availableSize.Width + 0.01)
            {
                _lines.Add(line);
                height += gap + line.Max(c => c.DesiredSize.Height);
                width = Math.Max(width, used);
                line = [];
                used = 0;
                need = child.DesiredSize.Width;
            }
            line.Add(child);
            used += need;
        }
        _lines.Add(line);
        height += gap + line.Max(c => c.DesiredSize.Height);
        width = Math.Max(width, used);
        return new Size(Math.Min(width, availableSize.Width), height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (UIElement child in InternalChildren.Cast<UIElement>().Where(c => c.Visibility == Visibility.Collapsed)) { child.Arrange(new Rect(0, 0, 0, 0)); }
        if (_lines.Count == 0) { return finalSize; }
        double gap = Gap;
        if (!_stacked)
        {
            List<UIElement> all = _lines[0];
            double rowHeight = all.Max(c => c.DesiredSize.Height);
            all[0].Arrange(new Rect(0, (rowHeight - all[0].DesiredSize.Height) / 2, all[0].DesiredSize.Width, all[0].DesiredSize.Height));   // every child centred on the line (sgc-labs/sgc-shared#48)
            double right = finalSize.Width;
            for (int i = all.Count - 1; i >= 1; i--)   // the last child is flush with the end
            {
                UIElement child = all[i];
                right -= child.DesiredSize.Width;
                child.Arrange(new Rect(right, (rowHeight - child.DesiredSize.Height) / 2, child.DesiredSize.Width, child.DesiredSize.Height));
                right -= gap;
            }
            return finalSize;
        }

        double y = 0;
        UIElement first = _lines[0][0];
        first.Arrange(new Rect(0, y, finalSize.Width, first.DesiredSize.Height));
        y += first.DesiredSize.Height;
        foreach (List<UIElement> line in _lines.Skip(1))
        {
            double lineHeight = line.Max(c => c.DesiredSize.Height);
            double right = finalSize.Width;
            y += gap;
            for (int i = line.Count - 1; i >= 0; i--)
            {
                UIElement child = line[i];
                double width = Math.Min(child.DesiredSize.Width, finalSize.Width);
                right -= width;
                child.Arrange(new Rect(right, y + ((lineHeight - child.DesiredSize.Height) / 2), width, child.DesiredSize.Height));
                right -= gap;
            }
            y += lineHeight;
        }
        return finalSize;
    }
}
