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
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sgc.Shell.Design;

/// <summary>
/// The rows of a card (<c>Brand.Style.Card</c> without its padding), one under another with a line between each two that are shown: a row
/// that is hidden takes its line with it.
/// </summary>
public sealed class CardRows : Panel
{
    /// <summary>The colour of the lines.</summary>
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(nameof(Line), typeof(Brush), typeof(CardRows),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsArrange));

    private readonly DrawingVisual _lines = new();

    /// <summary>A card with no rows yet.</summary>
    public CardRows()
    {
        AddVisualChild(_lines);
        SetResourceReference(LineProperty, "Brand.Border");
    }

    /// <summary>The colour of the lines.</summary>
    public Brush? Line
    {
        get => (Brush?)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    /// <inheritdoc />
    protected override int VisualChildrenCount => base.VisualChildrenCount + 1;

    private UIElement[] Shown => [.. InternalChildren.Cast<UIElement>().Where(static row => row.Visibility != Visibility.Collapsed)];

    // One of the screen's own pixels at 100%, and never part of one.
    private double Thick
    {
        get
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
            return Math.Max(1, Math.Floor(scale)) / scale;
        }
    }

    /// <inheritdoc />
    protected override Visual GetVisualChild(int index) => index == base.VisualChildrenCount ? _lines : base.GetVisualChild(index);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement row in InternalChildren) { row.Measure(new Size(availableSize.Width, double.PositiveInfinity)); }
        UIElement[] shown = Shown;
        return shown.Length == 0 ? default
            : new(shown.Max(static row => row.DesiredSize.Width),
                shown.Sum(static row => row.DesiredSize.Height) + (Thick * (shown.Length - 1)));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        double thick = Thick, top = 0;
        using DrawingContext draw = _lines.RenderOpen();
        foreach (UIElement row in Shown)
        {
            if (top > 0)
            {
                draw.DrawRectangle(Line, null, new Rect(0, top, finalSize.Width, thick));
                top += thick;
            }
            row.Arrange(new Rect(0, top, finalSize.Width, row.DesiredSize.Height));
            top += row.DesiredSize.Height;
        }
        return finalSize;
    }
}
