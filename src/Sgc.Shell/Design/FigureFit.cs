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
using System.Windows.Media;

namespace Sgc.Shell.Design;

/// <summary>
/// Holds one line of text (a figure) and shrinks it to fit, down to <see cref="MinScale"/> of its size. Past that it is cut with an
/// ellipsis, not wrapped (two lines read as two numbers), so the parent must give a screen reader the whole figure (<see cref="StatTile"/>
/// does).
/// </summary>
public sealed class FigureFit : Decorator
{
    /// <summary>The smallest share of its size the child is drawn at, from 0.1 to 1.</summary>
    public static readonly DependencyProperty MinScaleProperty =
        DependencyProperty.Register(nameof(MinScale), typeof(double), typeof(FigureFit),
            new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.AffectsMeasure),
            value => value is double d && d is >= 0.1 and <= 1.0);

    private readonly ScaleTransform _scale = new(1, 1);

    /// <summary>Creates the control.</summary>
    public FigureFit() => RenderTransform = _scale;

    /// <summary>The smallest share of its size the child is drawn at (0.5 by default: half).</summary>
    public double MinScale
    {
        get => (double)GetValue(MinScaleProperty);
        set => SetValue(MinScaleProperty, value);
    }

    /// <summary>How much of its size the child is drawn at now: 1 while it fits.</summary>
    internal double Scale => _scale.ScaleX;

    /// <summary>Whether the child is wider than the room even at its smallest size, and so is cut short, as of the last layout.</summary>
    internal bool IsCut { get; private set; }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not { } child)
        {
            IsCut = false;
            return default;
        }
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double natural = child.DesiredSize.Width;
        bool bounded = !double.IsInfinity(constraint.Width);
        double scale = 1;
        if (bounded && natural > constraint.Width + 0.01 && natural > 0) { scale = Math.Max(MinScale, constraint.Width / natural); }
        _scale.ScaleX = _scale.ScaleY = scale;   // drawn at this size; the layout below is in the child's own
        IsCut = bounded && natural * scale > constraint.Width + 0.01;
        // A child that fits at this size keeps the measure it was just given. Measured again at the room divided by the scale, its own
        // width give or take a rounding, a text block that trims cut the last digits of a figure that fitted: "12,3…" for 12,345.
        if (IsCut) { child.Measure(new Size(constraint.Width / scale, double.PositiveInfinity)); }
        return new Size(Math.Min(child.DesiredSize.Width * scale, bounded ? constraint.Width : double.PositiveInfinity),
            child.DesiredSize.Height * scale);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child is { } child)
        {
            double scale = _scale.ScaleX;
            child.Arrange(new Rect(0, 0, arrangeSize.Width / scale, arrangeSize.Height / scale));
        }
        return arrangeSize;
    }
}
