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
/// The bars of <see cref="TrafficChart"/>: download above one line, upload below it, on one scale. What is still counting is an outline where the bars are wide enough for it, and a time nobody counted is a gap.
/// The marked one has a plate behind it and a line at the foot, so it shows also where there is no bar.
/// </summary>
internal sealed class TrafficBars : FrameworkElement
{
    private const double Tall = 112, LowTall = 64, Between = 3, Corner = 3, OutlineWidth = 2, MarkHeight = 3, Headroom = 5;

    /// <summary>Narrower than this, the bars stand edge to edge: the space between them would take most of each.</summary>
    private const double Wide = 6;

    public static readonly DependencyProperty DownProperty = Colour(nameof(Down));
    public static readonly DependencyProperty UpProperty = Colour(nameof(Up));
    public static readonly DependencyProperty LineProperty = Colour(nameof(Line));
    public static readonly DependencyProperty FootProperty = Colour(nameof(Foot));
    public static readonly DependencyProperty MarkProperty = Colour(nameof(Mark));
    public static readonly DependencyProperty PlateProperty = Colour(nameof(Plate));

    private IReadOnlyList<TrafficTime> _times = [];
    private int _room = 1, _marked = -1;
    private bool _counting, _low;

    /// <summary>Creates the bars. The text size is set only so that they hear of a new one: they grow with the words, up to half as high again.</summary>
    public TrafficBars() => TextScale.SetFontSize(this, 14);

    /// <summary>The bars above the line.</summary>
    public Brush? Down { get => (Brush?)GetValue(DownProperty); set => SetValue(DownProperty, value); }

    /// <summary>The bars below it.</summary>
    public Brush? Up { get => (Brush?)GetValue(UpProperty); set => SetValue(UpProperty, value); }

    /// <summary>The thin lines at both ends of the scale.</summary>
    public Brush? Line { get => (Brush?)GetValue(LineProperty); set => SetValue(LineProperty, value); }

    /// <summary>The line the bars stand on.</summary>
    public Brush? Foot { get => (Brush?)GetValue(FootProperty); set => SetValue(FootProperty, value); }

    /// <summary>The line at the foot of the marked one.</summary>
    public Brush? Mark { get => (Brush?)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    /// <summary>What stands behind the marked one.</summary>
    public Brush? Plate { get => (Brush?)GetValue(PlateProperty); set => SetValue(PlateProperty, value); }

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

    /// <summary>The bytes that the height above the line stands for.</summary>
    internal double Top { get; private set; } = 1000;

    /// <summary>The share of the height that is above the line: three quarters, or half when more than a third as much goes up as comes down.</summary>
    internal double Above { get; private set; } = 0.75;

    private static DependencyProperty Colour(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(TrafficBars),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Shows these times, with room for as many as the span says.</summary>
    internal void Show(IReadOnlyList<TrafficTime> times, TrafficSpan span)
    {
        (_times, _room, _counting) = (times, span.Room, span.LastIsCounting);
        double down = times.Max(static t => t.Count?.Down ?? 0), up = times.Max(static t => t.Count?.Up ?? 0);
        Above = up > down / 3 ? 0.5 : 0.75;
        Top = DayChart.Top(Math.Max(1000, Math.Max(down, up * Above / (1 - Above))));
        if (_low != span.Low)
        {
            _low = span.Low;
            InvalidateMeasure();
        }
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, (_low ? LowTall : Tall) * Math.Min(TextScale.Factor, 1.5));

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
        double Whole(double v) => Math.Round(v / dot) * dot;   // on a whole dot of the screen, so every edge is sharp
        double thin = Math.Max(dot, Whole(1)), line = Whole(height * Above), room = line - thin - Headroom;
        if (room <= 0 || slot <= 0) { return; }
        bool wide = slot > Wide;
        double side = wide ? Math.Max(dot, Whole(Between / 2)) : 0, edge = Math.Max(dot, Whole(OutlineWidth)), mark = Whole(MarkHeight);
        drawingContext.DrawRectangle(Line, null, new Rect(0, 0, width, thin));
        drawingContext.DrawRectangle(Line, null, new Rect(0, height - thin, width, thin));
        if (_marked >= 0 && _marked < _times.Count)
        {
            drawingContext.DrawRectangle(Plate, null, Strip(_marked, thin, height - (2 * thin)));
        }
        for (int i = 0; i < _times.Count; i++)
        {
            if (_times[i].Count is not { } count) { continue; }
            double left = Whole(i * slot) + side, right = Whole((i + 1) * slot) - side;
            if (right <= left) { continue; }   // narrower than a dot
            bool open = wide && _counting && i == _times.Count - 1;
            Bar(Down, new Rect(left, line - Long(count.Down), right - left, Long(count.Down)), up: true, open);
            Bar(Up, new Rect(left, line + thin, right - left, Long(count.Up)), up: false, open);
        }
        drawingContext.DrawRectangle(Foot, null, new Rect(0, line, width, thin));
        if (_marked >= 0 && _marked < _times.Count) { drawingContext.DrawRectangle(Mark, null, Strip(_marked, height - mark, mark)); }

        // what was counted is never nothing: a thin line at least
        double Long(double bytes) => Math.Max(thin, Whole(room * Math.Min(1, bytes / Top)));

        // a stretch narrower than three dots is still seen when it is marked
        Rect Strip(int at, double top, double tall)
        {
            double left = Whole(at * slot), right = Math.Max(Whole((at + 1) * slot), left + (wide ? 0 : MarkHeight));
            return new Rect(Math.Min(left, width - (right - left)), top, right - left, tall);
        }

        void Bar(Brush? brush, Rect bar, bool up, bool open)
        {
            if (!wide)
            {
                drawingContext.DrawRectangle(brush, null, bar);
                return;
            }
            if (!open || bar.Height <= 2 * edge || bar.Width <= 2 * edge)
            {
                drawingContext.DrawGeometry(brush, null, Shape(bar, up, true));
                return;
            }
            Rect inner = new(bar.Left + (edge / 2), bar.Top + (up ? edge / 2 : 0), bar.Width - edge, bar.Height - (edge / 2));
            drawingContext.DrawGeometry(null, new Pen(brush, edge), Shape(inner, up, false));
        }
    }

    /// <summary>A bar with its two far corners round, open at the line when it is only an outline.</summary>
    private static StreamGeometry Shape(Rect r, bool up, bool filled)
    {
        double round = Math.Min(Corner, Math.Min(r.Height, r.Width) / 2), near = up ? r.Bottom : r.Top, far = up ? r.Top : r.Bottom,
            turn = up ? far + round : far - round;
        SweepDirection way = up ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
        Size corner = new(round, round);
        StreamGeometry shape = new();
        using (StreamGeometryContext c = shape.Open())
        {
            c.BeginFigure(new Point(r.Left, near), filled, false);
            c.LineTo(new Point(r.Left, turn), true, false);
            c.ArcTo(new Point(r.Left + round, far), corner, 0, false, way, true, false);
            c.LineTo(new Point(r.Right - round, far), true, false);
            c.ArcTo(new Point(r.Right, turn), corner, 0, false, way, true, false);
            c.LineTo(new Point(r.Right, near), true, false);
        }
        shape.Freeze();
        return shape;
    }
}
