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
/// The bars of <see cref="TrafficChart"/> on the ground, against the sky: download above it, upload below it, on one scale. What is still
/// counting is paler with a clear edge, in high contrast striped, and what nobody counted is a gap. With no times there is only the sky
/// with its stars and the ground.
/// </summary>
internal sealed class TrafficBars : FrameworkElement
{
    private const double Tall = 104, Ground = 84, LowTall = 74, LowGround = 60, NoneTall = 80, NoneLowTall = 44;
    private const double Share = 0.62, Corner = 2, OutlineWidth = 1.5, LeastMark = 3, HighMark = 2;

    /// <summary>How strong the inside of what is still counting is.</summary>
    private const double Pale = 0.5;

    /// <summary>In high contrast its inside is stripes, this many dots of the screen each and as many between two.</summary>
    private const double Stripe = 2;

    /// <summary>Narrower than this, the bars stand edge to edge: the space between them would take most of each.</summary>
    private const double Wide = 6;

    public static readonly DependencyProperty DownProperty = Colour(nameof(Down));
    public static readonly DependencyProperty UpProperty = Colour(nameof(Up));
    public static readonly DependencyProperty FootProperty = Colour(nameof(Foot));
    public static readonly DependencyProperty MarkProperty = Colour(nameof(Mark));
    public static readonly DependencyProperty StarProperty = Colour(nameof(Star));
    public static readonly DependencyProperty BesideProperty = DependencyProperty.Register(
        nameof(Beside), typeof(Thickness), typeof(TrafficBars),
        new FrameworkPropertyMetadata(default(Thickness), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The faint stars of a dark sky: the share of the width, the way down, how wide, how strong.</summary>
    private static readonly (double Across, double Down, double Radius, double Strength)[] s_stars =
        [(0.11, 14, 0.8, 0.5), (0.33, 30, 0.6, 0.35), (0.588, 10, 0.9, 0.5), (0.788, 26, 0.7, 0.4), (0.94, 12, 0.8, 0.45)];

    private IReadOnlyList<TrafficTime> _times = [];
    private int _room = 1, _marked = -1;
    private bool _counting, _low;

    /// <summary>The text size is set only so that the bars hear of a new one: they grow with the words, up to half as high again.</summary>
    public TrafficBars() => TextScale.SetFontSize(this, 14);

    /// <summary>The bars above the line.</summary>
    public Brush? Down { get => (Brush?)GetValue(DownProperty); set => SetValue(DownProperty, value); }

    /// <summary>The bars below it.</summary>
    public Brush? Up { get => (Brush?)GetValue(UpProperty); set => SetValue(UpProperty, value); }

    /// <summary>The line the bars stand on.</summary>
    public Brush? Foot { get => (Brush?)GetValue(FootProperty); set => SetValue(FootProperty, value); }

    /// <summary>What stands behind the marked one: faint, and only its outline in high contrast.</summary>
    public Brush? Mark { get => (Brush?)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    /// <summary>The stars.</summary>
    public Brush? Star { get => (Brush?)GetValue(StarProperty); set => SetValue(StarProperty, value); }

    /// <summary>How far the ground runs on at the left and at the right.</summary>
    public Thickness Beside { get => (Thickness)GetValue(BesideProperty); set => SetValue(BesideProperty, value); }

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

    /// <summary>The share of the height above the ground: half when more goes up than there is room for below.</summary>
    internal double Above { get; private set; } = 1;

    private static DependencyProperty Colour(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(TrafficBars),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Shows these times, with room for as many as the span says.</summary>
    internal void Show(IReadOnlyList<TrafficTime> times, TrafficSpan span)
    {
        (_times, _room, _counting, _low) = (times, span.Room, span.LastIsCounting, span.Low);
        double tall = _low ? LowTall : Tall, ground = _low ? LowGround : Ground;
        double down = times.Max(static t => t.Count?.Down ?? 0), up = times.Max(static t => t.Count?.Up ?? 0);
        Above = up > down * (tall - ground) / ground ? 0.5 : ground / tall;
        double over = tall * Above;
        Top = DayChart.Top(Math.Max(1000, Math.Max(down, up * over / (tall * (1 - Above)))));
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>Shows that there are none.</summary>
    /// <param name="low">Whether something stands above in the same sky.</param>
    internal void ShowNone(bool low)
    {
        (_times, _low, Above) = ([], low, 1);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
            (_times.Count == 0 ? (_low ? NoneLowTall : NoneTall) : _low ? LowTall : Tall) * Math.Min(TextScale.Factor, 1.5));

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
        double thin = Math.Max(dot, Whole(1)), line = Math.Min(Whole(height * Above), height - thin);
        bool none = _times.Count == 0;
        bool high = Contrast.IsHigh;
        if (none) { Stars(); }   // above bars they would look like something counted
        else
        {
            drawingContext.PushOpacity(high ? 1 : Pale);
            drawingContext.DrawRectangle(Foot, null, new Rect(0, 0, width, thin));
            drawingContext.Pop();
        }
        if (line > 0 && slot > 0) { Bars(); }
        drawingContext.DrawRectangle(Foot, null, new Rect(-Beside.Left, line, width + Beside.Left + Beside.Right, thin));

        void Stars()
        {
            if (high) { return; }
            foreach ((double across, double down, double radius, double strength) in s_stars)
            {
                drawingContext.PushOpacity(strength);
                drawingContext.DrawEllipse(Star, null, new Point(across * width, down + 8), radius, radius);
                drawingContext.Pop();
            }
        }

        void Bars()
        {
            bool wide = slot > Wide;
            double side = wide ? Math.Max(dot, Whole(slot * (1 - Share) / 2)) : 0, edge = Math.Max(dot, Whole(OutlineWidth));
            int before = _room - _times.Count;
            if (_marked >= 0 && _marked < _times.Count) { Marker(before + _marked); }
            for (int i = 0; i < _times.Count; i++)
            {
                if (_times[i].Count is not { } count) { continue; }
                double left = Whole((before + i) * slot) + side, right = Whole((before + i + 1) * slot) - side;
                if (right <= left) { continue; }   // narrower than a dot
                bool open = wide && _counting && i == _times.Count - 1;
                Bar(Down, new Rect(left, line - Long(count.Down), right - left, Long(count.Down)), true, open, edge);
                double below = Math.Min(Long(count.Up), height - line - thin);
                Bar(Up, new Rect(left, line + thin, right - left, below), false, open, edge, hollow: wide && high);
            }
        }

        // what was counted is never nothing: a thin line at least
        double Long(double bytes) => Math.Max(thin, Whole(line * Math.Min(1, bytes / Top)));

        // a stretch narrower than three dots is still seen when it is marked
        void Marker(int at)
        {
            double left = Whole(at * slot), across = Math.Max(Whole((at + 1) * slot) - left, Math.Min(slot, 1) * LeastMark);
            Rect strip = new(Math.Min(left, width - across), 0, across, height);
            if (high && across > 4 * HighMark)
            {
                strip.Inflate(-HighMark / 2, -HighMark / 2);
                drawingContext.DrawRectangle(null, new Pen(Mark, HighMark), strip);
                return;
            }
            drawingContext.DrawRectangle(Mark, null, strip);
        }

        void Bar(Brush? brush, Rect bar, bool up, bool open, double edge, bool hollow = false)
        {
            if (slot <= Wide || bar.Height <= 0) { drawingContext.DrawRectangle(brush, null, bar); }
            else if (!(open || hollow) || bar.Height <= 2 * edge || bar.Width <= 2 * edge)
            {
                drawingContext.DrawGeometry(brush, null, Shape(bar, up, true));
            }
            else
            {
                Rect inner = new(bar.Left + (edge / 2), bar.Top + (up ? edge / 2 : 0), bar.Width - edge, bar.Height - (edge / 2));
                if (open) { drawingContext.DrawGeometry(Inside(brush), null, Shape(bar, up, true)); }
                drawingContext.DrawGeometry(null, new Pen(brush, edge), Shape(inner, up, false));
            }
        }

        Brush? Inside(Brush? brush)
        {
            if (brush is null) { return null; }
            if (!high)
            {
                Brush pale = brush.Clone();
                pale.Opacity = Pale;
                return pale;
            }
            double across = Stripe * dot;
            GeometryDrawing stripe = new(brush, null, new RectangleGeometry(new Rect(0, 0, 1, across)));
            Rect both = new(0, 0, 1, 2 * across);
            return new DrawingBrush(stripe)
            {
                TileMode = TileMode.Tile,
                Viewport = both,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = both,
                ViewboxUnits = BrushMappingMode.Absolute,
            };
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
