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

/// <summary>The dot beside "Down" or "Up" that says which bars or line are meant: download in <c>ChartUse</c>, upload in <c>ChartSecond</c>. In high contrast upload's is a ring, so the two differ by more than colour.</summary>
public sealed class SeriesKey : FrameworkElement
{
    /// <summary>Whether it stands for upload.</summary>
    public static readonly DependencyProperty UpProperty =
        DependencyProperty.Register(nameof(Up), typeof(bool), typeof(SeriesKey),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, static (d, _) => ((SeriesKey)d).Paint()));

    private static readonly DependencyProperty FillProperty =
        DependencyProperty.Register("Fill", typeof(Brush), typeof(SeriesKey),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Size = 9, Ring = 2;

    private static double Across => Size * Math.Min(TextScale.Factor, 1.5);

    /// <summary>Creates the key. The text size is set only so that it hears of a new one: it grows with the words, up to half as big again.</summary>
    public SeriesKey()
    {
        TextScale.SetFontSize(this, 14);
        Paint();
    }

    /// <summary>Whether it stands for upload.</summary>
    public bool Up { get => (bool)GetValue(UpProperty); set => SetValue(UpProperty, value); }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(Across, Across);

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        Brush? fill = (Brush?)GetValue(FillProperty);
        double half = Across / 2;
        Point middle = new(ActualWidth / 2, ActualHeight / 2);
        if (Up && Contrast.IsHigh) { drawingContext.DrawEllipse(null, new Pen(fill, Ring), middle, half - (Ring / 2), half - (Ring / 2)); }
        else { drawingContext.DrawEllipse(fill, null, middle, half, half); }
    }

    private void Paint() => SetResourceReference(FillProperty, Up ? "Brand.ChartSecond" : "Brand.ChartUse");
}
