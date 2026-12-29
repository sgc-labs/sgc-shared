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
using System.Windows.Media;

namespace Sgc.Shell.Design;

/// <summary>
/// The faint stars on the band of <c>Brand.Style.Banner</c>. Each stands at a share of the band's width and height, so they reach across it
/// at every text size.
/// </summary>
public sealed class BannerStars : FrameworkElement
{
    /// <summary>How far across and down (0 to 1), how wide, how strong. None is behind the mark or a word, where it reads as a dot.</summary>
    internal static readonly (double X, double Y, double Width, double Strength)[] s_stars =
        [(0.09, 0.13, 3, 0.75), (0.27, 0.28, 2, 0.45), (0.34, 0.08, 2, 0.55), (0.85, 0.19, 3, 0.6), (0.68, 0.3, 2, 0.4),
            (0.12, 0.4, 2, 0.35), (0.965, 0.6, 2, 0.5), (0.035, 0.86, 2, 0.4)];

    /// <summary>Identifies <see cref="Fill"/>.</summary>
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(BannerStars),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Creates the stars. The pointer goes through them.</summary>
    public BannerStars() => IsHitTestVisible = false;

    /// <summary>What they are drawn in. The style gives <c>Brand.Star</c>, which is clear in high contrast.</summary>
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        foreach ((double x, double y, double width, double strength) in s_stars)
        {
            drawingContext.PushOpacity(strength);
            drawingContext.DrawEllipse(Fill, null, new Point(x * ActualWidth, y * ActualHeight), width / 2, width / 2);
            drawingContext.Pop();
        }
    }
}
