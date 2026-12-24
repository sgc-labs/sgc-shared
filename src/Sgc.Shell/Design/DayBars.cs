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
/// One row of <see cref="DayChart"/>'s bars. Today is an outline while it is still counting, a day with a count of nothing is a thin line
/// and a day nobody counted is a gap. The marked day has a plate behind it and a line under it, so it shows also where there is no bar.
/// </summary>
internal sealed class DayBars : FrameworkElement
{
    private const double RowHeight = 56, Between = 2, Corner = 3, Lowest = 3, OutlineWidth = 1.5, MarkHeight = 3, Headroom = 4;

    public static readonly DependencyProperty BarProperty = Colour(nameof(Bar));
    public static readonly DependencyProperty LineProperty = Colour(nameof(Line));
    public static readonly DependencyProperty FootProperty = Colour(nameof(Foot));
    public static readonly DependencyProperty MarkProperty = Colour(nameof(Mark));
    public static readonly DependencyProperty PlateProperty = Colour(nameof(Plate));

    private IReadOnlyList<double?> _values = [];
    private double _top = 1;
    private int _marked = -1;

    /// <summary>
    /// Creates the row. Its text size is set only so that it hears of a new one: the row grows with the words, up to half as high again.
    /// </summary>
    public DayBars() => TextScale.SetFontSize(this, 14);

    /// <summary>The bars.</summary>
    public Brush? Bar { get => (Brush?)GetValue(BarProperty); set => SetValue(BarProperty, value); }

    /// <summary>The thin line at the scale's top.</summary>
    public Brush? Line { get => (Brush?)GetValue(LineProperty); set => SetValue(LineProperty, value); }

    /// <summary>The line the bars stand on.</summary>
    public Brush? Foot { get => (Brush?)GetValue(FootProperty); set => SetValue(FootProperty, value); }

    /// <summary>The line under the marked day.</summary>
    public Brush? Mark { get => (Brush?)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    /// <summary>What stands behind the marked day.</summary>
    public Brush? Plate { get => (Brush?)GetValue(PlateProperty); set => SetValue(PlateProperty, value); }

    /// <summary>The marked day, -1 for none.</summary>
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

    private static DependencyProperty Colour(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(DayBars),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// Shows these days, the last one today; null is a day nobody counted. <paramref name="top"/> is what the row's full height stands for.
    /// </summary>
    internal void Show(IReadOnlyList<double?> values, double top)
    {
        _values = values;
        _top = top;
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, RowHeight * Math.Min(TextScale.Factor, 1.5));

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        double dot = 1 / VisualTreeHelper.GetDpi(this).DpiScaleX, width = ActualWidth, height = ActualHeight, slot = width / DayChart.Slots;
        double Whole(double v) => Math.Round(v / dot) * dot;   // on a whole dot of the screen, so every edge is sharp
        double line = Math.Max(dot, Whole(1)), foot = height - line, room = foot - line - Headroom;
        if (room <= 0 || slot <= Between) { return; }
        double side = Math.Max(dot, Whole(Between / 2)), least = Whole(Lowest), none = Whole(Between),
            edge = Math.Max(dot, Whole(OutlineWidth)), mark = Whole(MarkHeight);
        drawingContext.DrawRectangle(Line, null, new Rect(0, 0, width, line));
        for (int i = 0; i < _values.Count; i++)
        {
            double left = Whole(i * slot), right = Whole((i + 1) * slot);
            if (i == _marked) { drawingContext.DrawRectangle(Plate, null, new Rect(left, line, right - left, foot - line)); }
            if (_values[i] is not { } value) { continue; }
            left += side;
            right -= side;
            if (right <= left) { continue; }   // too narrow to draw a bar in
            if (value <= 0)
            {
                drawingContext.DrawRectangle(Bar, null, new Rect(left, foot - none, right - left, none));
                continue;
            }
            double tall = Math.Max(least, Whole(room * Math.Min(1, value / _top)));
            if (i < _values.Count - 1 || right - left <= 2 * edge)
            {
                drawingContext.DrawGeometry(Bar, null, Shape(new Rect(left, foot - tall, right - left, tall), true));
                continue;
            }
            Rect inner = new(left + (edge / 2), foot - tall + (edge / 2), right - left - edge, tall - (edge / 2));
            drawingContext.DrawGeometry(null, new Pen(Bar, edge), Shape(inner, false));
        }
        drawingContext.DrawRectangle(Foot, null, new Rect(0, foot, width, line));
        if (_marked >= 0 && _marked < _values.Count)
        {
            drawingContext.DrawRectangle(Mark, null,
                new Rect(Whole(_marked * slot), height - mark, Whole((_marked + 1) * slot) - Whole(_marked * slot), mark));
        }
    }

    /// <summary>A bar with its two upper corners round, open at the foot when it is only an outline.</summary>
    private static StreamGeometry Shape(Rect r, bool filled)
    {
        double round = Math.Min(Corner, Math.Min(r.Height, r.Width) / 2);
        Size corner = new(round, round);
        StreamGeometry shape = new();
        using (StreamGeometryContext c = shape.Open())
        {
            c.BeginFigure(r.BottomLeft, filled, false);
            c.LineTo(new Point(r.Left, r.Top + round), true, false);
            c.ArcTo(new Point(r.Left + round, r.Top), corner, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(new Point(r.Right - round, r.Top), true, false);
            c.ArcTo(new Point(r.Right, r.Top + round), corner, 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(r.BottomRight, true, false);
        }
        shape.Freeze();
        return shape;
    }
}
