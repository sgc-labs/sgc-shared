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
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;

namespace Sgc.Shell.Design;

/// <summary>
/// A small drawing in a title bar button, in the colour of the words beside it. Its line is whole pixels wide at every scale, so it is
/// sharp. It grows with the text up to <see cref="WindowBar.MostGrowth"/>. It says nothing to a screen reader: the button or the menu row
/// it is in has the words.
/// </summary>
internal abstract class PixelSign : FrameworkElement
{
    private static readonly DependencyProperty InkProperty =
        TextElement.ForegroundProperty.AddOwner(typeof(PixelSign),
            new FrameworkPropertyMetadata(Brushes.Black,
                FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty GrowthProperty =
        DependencyProperty.Register("Growth", typeof(double), typeof(PixelSign),
            new FrameworkPropertyMetadata(1.0,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly double _width, _height;

    protected PixelSign(double width, double height)
    {
        (_width, _height) = (width, height);
        TextScale.Follow(this, GrowthProperty);
    }

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>A length of the drawing in whole pixels, one at least.</summary>
    protected double Pixels(double length) =>
        Math.Max(1,
            Math.Round(length * Dpi * Math.Min((double)GetValue(GrowthProperty), WindowBar.MostGrowth), MidpointRounding.AwayFromZero));

    /// <inheritdoc />
    protected override AutomationPeer? OnCreateAutomationPeer() => null;

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(Pixels(_width) / Dpi, Pixels(_height) / Dpi);

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        double dpi = Dpi, width = Pixels(_width), height = Pixels(_height);
        // from here on one unit is one pixel, and the drawing starts at nought
        drawingContext.PushTransform(new MatrixTransform(1 / dpi, 0, 0, 1 / dpi, Math.Round(((ActualWidth * dpi) - width) / 2) / dpi,
            Math.Round(((ActualHeight * dpi) - height) / 2) / dpi));
        Draw(drawingContext, (Brush)GetValue(InkProperty), width, height, Math.Max(1, Math.Floor(dpi)));
        drawingContext.Pop();
    }

    /// <summary>Draws it, in pixels.</summary>
    protected abstract void Draw(DrawingContext on, Brush ink, double width, double height, double line);
}
