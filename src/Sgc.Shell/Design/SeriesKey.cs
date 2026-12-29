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
/// The short line beside "Down" or "Up": download in <c>ChartUse</c>, upload in <c>ChartSecond</c>. In high contrast upload's is dashed, so
/// the two differ by more than colour.
/// </summary>
public sealed class SeriesKey : FrameworkElement
{
    /// <summary>Whether it stands for upload.</summary>
    public static readonly DependencyProperty UpProperty =
        DependencyProperty.Register(nameof(Up), typeof(bool), typeof(SeriesKey),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, static (d, _) => ((SeriesKey)d).Paint()));

    private static readonly DependencyProperty FillProperty =
        DependencyProperty.Register("Fill", typeof(Brush), typeof(SeriesKey),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Wide = 14, High = 3, Dash = 5;

    /// <summary>Creates the key. It grows with the words, up to half as big again.</summary>
    public SeriesKey()
    {
        TextScale.SetZoomLimit(this, 1.5);
        TextScale.SetZoom(this, true);
        Paint();
    }

    /// <summary>Whether it stands for upload.</summary>
    public bool Up { get => (bool)GetValue(UpProperty); set => SetValue(UpProperty, value); }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(Wide, High);

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        Brush? fill = (Brush?)GetValue(FillProperty);
        if (Up && Contrast.IsHigh)
        {
            drawingContext.DrawRectangle(fill, null, new Rect(0, 0, Dash, High));
            drawingContext.DrawRectangle(fill, null, new Rect(Wide - Dash, 0, Dash, High));
        }
        else { drawingContext.DrawRoundedRectangle(fill, null, new Rect(0, 0, Wide, High), High / 2, High / 2); }
    }

    private void Paint() => SetResourceReference(FillProperty, Up ? "Brand.ChartSecond" : "Brand.ChartUse");
}
