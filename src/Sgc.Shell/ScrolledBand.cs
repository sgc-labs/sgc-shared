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
using System.Windows.Media;

namespace Sgc.Shell;

/// <summary>
/// The band at the top of a page that scrolls (About), carried on behind the scroll bar to the window's edge, or the page would show beside
/// the band there. Placed under the scroll area, in the same cell; it takes no room of its own. Beside the band the bar has its thumb and
/// no track.
/// </summary>
public sealed class ScrolledBand : FrameworkElement
{
    /// <summary>The band's colour.</summary>
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(ScrolledBand),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Longer than any screen: the track is whole from the band's foot down.</summary>
    private const double Far = 100_000;

    private ScrollViewer? _viewer;
    private FrameworkElement? _band;
    private double _foot;

    /// <summary>Makes one that a click, the keyboard and a screen reader pass by.</summary>
    public ScrolledBand()
    {
        IsHitTestVisible = false;
        Focusable = false;
    }

    /// <inheritdoc cref="FillProperty"/>
    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>
    /// Follows <paramref name="band"/>, the first thing in <paramref name="viewer"/>, as it scrolls away and as it grows.
    /// </summary>
    public void Follow(ScrollViewer viewer, FrameworkElement band)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        ArgumentNullException.ThrowIfNull(band);
        if (_viewer is not null) { throw new InvalidOperationException("It follows a band already."); }
        (_viewer, _band) = (viewer, band);
        viewer.ScrollChanged += (_, _) => Look();   // raised when the page or the area changes size too
        band.SizeChanged += (_, _) => Look();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (_foot > 0 && Fill is { } fill) { drawingContext.DrawRectangle(fill, null, new Rect(0, 0, ActualWidth, _foot)); }
    }

    private void Look()
    {
        if (_viewer is not { } viewer || _band is not { } band || !viewer.IsAncestorOf(band)) { return; }
        double foot = Math.Max(0, band.TransformToAncestor(viewer).Transform(new Point(0, band.ActualHeight)).Y);
        if (foot != _foot)
        {
            _foot = foot;
            InvalidateVisual();
        }
        if (viewer.Template?.FindName("PART_VerticalScrollBar", viewer) is not ScrollBar bar) { return; }
        _ = bar.ApplyTemplate();   // it has none before it is first needed
        if (bar.Template?.FindName("ATrack", bar) is UIElement track)
        {
            track.Clip = foot > 0 ? new RectangleGeometry(new Rect(-Far, foot, 2 * Far, Far)) : null;
        }
    }
}
