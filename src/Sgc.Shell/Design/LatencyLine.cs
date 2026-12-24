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
/// How long the internet took to answer, under <see cref="TrafficChart"/>'s bars: a level for each stretch of time, joined where they meet, and a mark at the top where something
/// was lost. Where nothing answered there is no line, and where nothing was measured no mark either.
/// </summary>
internal sealed class LatencyLine : FrameworkElement
{
    private const double Tall = 44, Thick = 1.75, MarkHeight = 6, LeastMark = 3, Headroom = 12, PointerWidth = 2;

    public static readonly DependencyProperty StrokeProperty = Colour(nameof(Stroke));
    public static readonly DependencyProperty LostProperty = Colour(nameof(Lost));
    public static readonly DependencyProperty LineProperty = Colour(nameof(Line));
    public static readonly DependencyProperty FootProperty = Colour(nameof(Foot));
    public static readonly DependencyProperty MarkProperty = Colour(nameof(Mark));

    private IReadOnlyList<TrafficTime> _times = [];
    private int _room = 1, _marked = -1;

    /// <summary>Creates the line. The text size is set only so that it hears of a new one.</summary>
    public LatencyLine() => TextScale.SetFontSize(this, 14);

    /// <summary>The level.</summary>
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    /// <summary>The marks where something was lost.</summary>
    public Brush? Lost { get => (Brush?)GetValue(LostProperty); set => SetValue(LostProperty, value); }

    /// <summary>The thin line at the scale's top.</summary>
    public Brush? Line { get => (Brush?)GetValue(LineProperty); set => SetValue(LineProperty, value); }

    /// <summary>The line at the foot.</summary>
    public Brush? Foot { get => (Brush?)GetValue(FootProperty); set => SetValue(FootProperty, value); }

    /// <summary>The upright line at the marked one.</summary>
    public Brush? Mark { get => (Brush?)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    /// <summary>The marked one, -1 for none.</summary>
    internal int Marked
    {
        get => _marked;
        set
        {
            if (_marked == value) { return; }
            _marked = value;
            InvalidateVisual();
        }
    }

    /// <summary>The milliseconds that the height stands for.</summary>
    internal double Top { get; private set; } = 10;

    private static DependencyProperty Colour(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(LatencyLine),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    internal void Show(IReadOnlyList<TrafficTime> times, int room)
    {
        (_times, _room) = (times, room);
        Top = DayChart.Top(Math.Max(10, times.Max(static t => t.Latency?.Milliseconds ?? 0)));
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, Tall * Math.Min(TextScale.Factor, 1.5));

    /// <summary>The whole area hears the pointer, not only what is drawn.</summary>
    protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters) =>
        new PointHitTestResult(this, hitTestParameters.HitPoint);

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        double dot = 1 / VisualTreeHelper.GetDpi(this).DpiScaleX, width = ActualWidth, height = ActualHeight, slot = width / _room;
        double Whole(double v) => Math.Round(v / dot) * dot;
        double thin = Math.Max(dot, Whole(1)), foot = height - thin, room = foot - Headroom;
        if (room <= 0 || slot <= 0) { return; }
        drawingContext.DrawRectangle(Line, null, new Rect(0, 0, width, thin));
        if (_marked >= 0 && _marked < _times.Count)
        {
            drawingContext.DrawRectangle(Mark, null,
                new Rect(Math.Min(Whole((_marked + 0.5) * slot), width - PointerWidth), 0, Whole(PointerWidth), height));
        }
        StreamGeometry level = new();
        using (StreamGeometryContext c = level.Open())
        {
            bool on = false;
            for (int i = 0; i < _times.Count; i++)
            {
                if (_times[i].Latency?.Milliseconds is not { } ms)
                {
                    on = false;
                    continue;
                }
                double y = foot - (room * Math.Min(1, ms / Top));
                if (on) { c.LineTo(new Point(i * slot, y), true, false); } else { c.BeginFigure(new Point(i * slot, y), false, false); }
                on = true;
                c.LineTo(new Point((i + 1) * slot, y), true, false);
            }
        }
        level.Freeze();
        drawingContext.DrawGeometry(null, new Pen(Stroke, Thick) { LineJoin = PenLineJoin.Round }, level);
        for (int i = 0; i < _times.Count; i++)
        {
            if (_times[i].Latency is not { Lost: > 0 }) { continue; }
            double left = Whole(i * slot), wide = Math.Max(Whole(LeastMark), Whole((i + 1) * slot) - left);
            drawingContext.DrawRectangle(Lost, null, new Rect(Math.Min(left, width - wide), thin, wide, Whole(MarkHeight)));
        }
        drawingContext.DrawRectangle(Foot, null, new Rect(0, foot, width, thin));
    }
}
