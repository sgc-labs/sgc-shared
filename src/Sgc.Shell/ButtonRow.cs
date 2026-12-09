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
/// A footer's buttons (DESIGN_SYSTEM section 5, issue #64): in their order, at the end of the row, the last (the primary one) rightmost, all on one line while they
/// fit. When they do not (bigger text, a narrow window) they wrap onto more lines, each line still at the end, with the same gap between lines as between
/// buttons, so wrapped buttons never touch. Nothing is cut off. A collapsed button takes no room. Buttons of different heights are centred on their line.
/// The buttons carry no margins of their own: the gap is the row's.
/// </summary>
public sealed class ButtonRow : Panel
{
    /// <summary>The space between the buttons, across and down.</summary>
    public static readonly DependencyProperty GapProperty =
        DependencyProperty.Register(nameof(Gap), typeof(double), typeof(ButtonRow),
            new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange), v => v is double d && d >= 0);

    /// <summary>The space between the buttons, across and down.</summary>
    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    private List<List<UIElement>> _lines = [];

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double gap = Gap, width = 0, height = 0, used = 0;
        _lines = [];
        List<UIElement> line = [];
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(availableSize.Width, availableSize.Height));
            if (child.Visibility == Visibility.Collapsed) { continue; }
            double need = child.DesiredSize.Width + (line.Count > 0 ? gap : 0);
            if (line.Count > 0 && !double.IsInfinity(availableSize.Width) && used + need > availableSize.Width + 0.01)
            {
                _lines.Add(line);
                width = Math.Max(width, used);
                height += (_lines.Count > 1 ? gap : 0) + line.Max(c => c.DesiredSize.Height);
                line = [];
                used = 0;
                need = child.DesiredSize.Width;
            }
            line.Add(child);
            used += need;
        }
        if (line.Count > 0)
        {
            _lines.Add(line);
            width = Math.Max(width, used);
            height += (_lines.Count > 1 ? gap : 0) + line.Max(c => c.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Arrange(new Rect(0, 0, 0, 0)); }
        }
        double gap = Gap, top = 0;
        foreach (List<UIElement> line in _lines)
        {
            double lineHeight = line.Max(c => c.DesiredSize.Height);
            double across = line.Sum(c => c.DesiredSize.Width) + (gap * (line.Count - 1));
            double left = Math.Max(0, finalSize.Width - across);   // each line at the end
            foreach (UIElement child in line)
            {
                double w = Math.Min(child.DesiredSize.Width, finalSize.Width), h = child.DesiredSize.Height;
                child.Arrange(new Rect(left, top + ((lineHeight - h) / 2), w, h));
                left += w + gap;
            }
            top += lineHeight + gap;
        }
        return finalSize;
    }
}
