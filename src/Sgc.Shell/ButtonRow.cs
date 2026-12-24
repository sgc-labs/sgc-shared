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
using System.Windows.Controls.Primitives;

namespace Sgc.Shell;

/// <summary>
/// Lays out a footer's buttons (DESIGN_SYSTEM section 5) in order at the row's end, the last (primary) one rightmost. If they do not fit on
/// one line, they wrap onto more end-aligned lines; nothing is cut off. The row supplies the gap, so buttons need no margins.
/// </summary>
public sealed class ButtonRow : Panel
{
    /// <summary>The space between the buttons, across and down.</summary>
    public static readonly DependencyProperty GapProperty =
        DependencyProperty.Register(nameof(Gap), typeof(double), typeof(ButtonRow),
            new FrameworkPropertyMetadata(8.0,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange),
                    v => v is double d && d >= 0);

    /// <summary>The space between the buttons, across and down.</summary>
    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <summary>Each line in the middle instead of at the end, as in a notice.</summary>
    public static readonly DependencyProperty CentredProperty =
        DependencyProperty.Register(nameof(Centred), typeof(bool), typeof(ButtonRow),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>Each line in the middle instead of at the end, as in a notice.</summary>
    public bool Centred
    {
        get => (bool)GetValue(CentredProperty);
        set => SetValue(CentredProperty, value);
    }

    /// <summary>
    /// Lines right under each other, for words and links; under a line of links there are 4, so their outlines keep 8 between them.
    /// </summary>
    public static readonly DependencyProperty ClosedUpProperty =
        DependencyProperty.Register(nameof(ClosedUp), typeof(bool), typeof(ButtonRow),
            new FrameworkPropertyMetadata(false,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>
    /// Lines right under each other, for words and links; under a line of links there are 4, so their outlines keep 8 between them.
    /// </summary>
    public bool ClosedUp
    {
        get => (bool)GetValue(ClosedUpProperty);
        set => SetValue(ClosedUpProperty, value);
    }

    /// <summary>
    /// The space under a line of links: an outline stands 2 inside a link's height, so with 4 more two of them keep 8
    /// (<c>DESIGN_SYSTEM.md</c> section 5).
    /// </summary>
    internal const double UnderLinks = 4;

    private double Under(List<UIElement> line) => !ClosedUp ? Gap : line.Any(c => c is ButtonBase) ? UnderLinks : 0;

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
                height += (_lines.Count > 1 ? Under(_lines[_lines.Count - 2]) : 0) + line.Max(c => c.DesiredSize.Height);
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
            height += (_lines.Count > 1 ? Under(_lines[_lines.Count - 2]) : 0) + line.Max(c => c.DesiredSize.Height);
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
            double left = Math.Max(0, finalSize.Width - across) / (Centred ? 2 : 1);   // each line at the end, or in the middle
            foreach (UIElement child in line)
            {
                double w = Math.Min(child.DesiredSize.Width, finalSize.Width), h = child.DesiredSize.Height;
                child.Arrange(new Rect(left, top + ((lineHeight - h) / 2), w, h));
                left += w + gap;
            }
            top += lineHeight + Under(line);
        }
        return finalSize;
    }
}
