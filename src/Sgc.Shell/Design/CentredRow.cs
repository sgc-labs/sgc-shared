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

namespace Sgc.Shell.Design;

/// <summary>
/// A sentence and its links, centred together: side by side while they fit, else on more rows. Beside a sentence of several lines a link
/// stands on the last of them. Under a row with a link there are 4, so the outlines of two links keep 8 between them.
/// </summary>
public sealed class CentredRow : Panel
{
    /// <summary>The space between two children on a row.</summary>
    public static readonly DependencyProperty GapProperty =
        DependencyProperty.Register(nameof(Gap), typeof(double), typeof(CentredRow),
            new FrameworkPropertyMetadata(16.0,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange),
                    v => v is double d && d >= 0);

    /// <summary>The space between two children on a row.</summary>
    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <summary>
    /// A child this many times lower than its row stands at the row's foot, on the last line; otherwise it fills the row.
    /// </summary>
    private const double SeveralLines = 1.5;

    private readonly record struct Row(List<UIElement> Children, double Width, double Height)
    {
        /// <summary>The space under the row where another follows.</summary>
        public double Under => Children.Any(c => c is ButtonBase) ? ButtonRow.UnderLinks : 0;
    }

    private List<Row> Rows(double room)
    {
        List<Row> rows = [];
        List<UIElement> now = [];
        double width = 0, height = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { continue; }
            Size size = child.DesiredSize;
            if (now.Count > 0 && width + Gap + size.Width > room + 0.1)
            {
                rows.Add(new Row(now, width, height));
                now = [];
                width = height = 0;
            }
            width += (now.Count > 0 ? Gap : 0) + size.Width;
            height = Math.Max(height, size.Height);
            now.Add(child);
        }
        if (now.Count > 0) { rows.Add(new Row(now, width, height)); }
        return rows;
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren) { child.Measure(new Size(availableSize.Width, double.PositiveInfinity)); }
        List<Row> rows = Rows(availableSize.Width);
        return rows.Count == 0
            ? new Size(0, 0)
            : new Size(Math.Min(rows.Max(r => r.Width), availableSize.Width),
                rows.Sum(r => r.Height + r.Under) - rows[rows.Count - 1].Under);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        foreach (Row row in Rows(finalSize.Width))
        {
            double x = Math.Max(0, (finalSize.Width - row.Width) / 2);
            foreach (UIElement child in row.Children)
            {
                Size size = child.DesiredSize;
                double height = row.Height > size.Height * SeveralLines ? size.Height : row.Height;
                child.Arrange(new Rect(x, y + row.Height - height, Math.Min(size.Width, finalSize.Width), height));
                x += size.Width + Gap;
            }
            y += row.Height + row.Under;
        }
        return finalSize;
    }
}
