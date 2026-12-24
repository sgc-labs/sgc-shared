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
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Sgc.Shell.Design;

/// <summary>What the picture in a window shows.</summary>
public enum RingState
{
    /// <summary>The ring is dark and the craft stands beside it.</summary>
    Off,

    /// <summary>The ring is lit and the craft still stands beside it: ready, with nobody through yet.</summary>
    Lit,

    /// <summary>The ring is lit and the craft is on its way out of it.</summary>
    On,
}

/// <summary>What an app needs to know to draw its craft for <see cref="RingPicture.Craft"/>.</summary>
/// <param name="Mode">The colour set the picture is drawn in.</param>
/// <param name="Flying">True on its way out of the ring, false where it stands.</param>
/// <param name="Ink">The window's text colour: the craft itself in high contrast.</param>
/// <param name="Page">The window's page colour: what is cut out of the craft in high contrast.</param>
public readonly record struct CraftLook(BrandMode Mode, bool Flying, Brush Ink, Brush Page);

/// <summary>
/// The picture at the top of a window: sky, ground, the family's ring, and the app's own craft (<see cref="Craft"/>). The words under it
/// say the state, so a screen reader does not meet it. When the state becomes <see cref="RingState.On"/> a light runs round the ring and
/// the craft comes out, once, in <see cref="BrandMotion.Signature"/>; every other change fades in <see cref="BrandMotion.Normal"/>. It
/// gives way before the words do: it asks for no more than <see cref="Least"/> and fills what it is given.
/// </summary>
public sealed class RingPicture : FrameworkElement
{
    /// <summary>Identifies <see cref="State"/>.</summary>
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(nameof(State),
        typeof(RingState), typeof(RingPicture),
        new PropertyMetadata(RingState.Off, (d, e) => ((RingPicture)d).Change((RingState)e.OldValue, (RingState)e.NewValue)));

    /// <summary>Identifies <see cref="Craft"/>.</summary>
    public static readonly DependencyProperty CraftProperty = DependencyProperty.Register(nameof(Craft),
        typeof(Func<CraftLook, Drawing>), typeof(RingPicture),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((RingPicture)d)._drawn.Clear()));

    /// <summary>Identifies <see cref="RingX"/>.</summary>
    public static readonly DependencyProperty RingXProperty = DependencyProperty.Register(nameof(RingX),
        typeof(double), typeof(RingPicture),
        new FrameworkPropertyMetadata(104.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Identifies <see cref="RingSize"/>.</summary>
    public static readonly DependencyProperty RingSizeProperty = DependencyProperty.Register(nameof(RingSize),
        typeof(double), typeof(RingPicture),
        new FrameworkPropertyMetadata(40.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Identifies <see cref="Least"/>.</summary>
    public static readonly DependencyProperty LeastProperty = DependencyProperty.Register(nameof(Least),
        typeof(double), typeof(RingPicture),
        new FrameworkPropertyMetadata(52.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    // How far a change has come, 0 to 1. At 1, where it rests, the still picture is drawn and no clock runs.
    internal static readonly DependencyProperty ProgressProperty = DependencyProperty.Register("Progress",
        typeof(double), typeof(RingPicture),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    // The window's own page and text colours: a change of either (a new theme) draws the picture again.
    private static readonly DependencyProperty PageProperty = DependencyProperty.Register("Page", typeof(Brush), typeof(RingPicture),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(RingPicture),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// From this text size on, as the window is wider, the ring stands half as far again into the window and may be half as big again.
    /// </summary>
    private const double BigText = 1.5;

    /// <summary>How far along its path the craft rests.</summary>
    private const double Rest = 0.45;

    /// <summary>The parts of the one second: when each begins and ends, 0 to 1.</summary>
    private static readonly (double From, double To) s_leaves = (0, 0.24), s_runs = (0, 0.42), s_fades = (0.37, 0.46),
        s_lights = (0.33, 0.51), s_flies = (0.40, 1);

    /// <summary>The stars: how far across and down (0 to 1), how big, how strong.</summary>
    private static readonly (double X, double Y, double Radius, double Strength)[] s_stars =
    [
        (.03, .30, .8, .5), (.10, .62, 1.0, .5), (.17, .16, .7, .4), (.36, .14, 1.1, .6), (.45, .50, .8, .4),
        (.53, .22, .7, .5), (.62, .60, 1.0, .4),
        (.71, .12, .8, .5), (.80, .48, .7, .35), (.88, .30, 1.1, .6), (.95, .56, .8, .4), (.49, .70, .7, .3), (.06, .80, .7, .3),
    ];

    private static readonly KeySpline s_even = Even();

    private readonly Dictionary<(BrandMode Mode, bool Flying), (Brush Ink, Brush Page, Drawing Drawing)> _drawn = [];
    private Move _move = new(RingState.Off, RingState.Off, null);
    private bool _atOnce;

    static RingPicture()
    {
        IsHitTestVisibleProperty.OverrideMetadata(typeof(RingPicture), new UIPropertyMetadata(false));
        FocusableProperty.OverrideMetadata(typeof(RingPicture), new FrameworkPropertyMetadata(false));
        ClipToBoundsProperty.OverrideMetadata(typeof(RingPicture), new PropertyMetadata(true));
    }

    /// <summary>Creates the picture, dark until told.</summary>
    public RingPicture()
    {
        SetResourceReference(PageProperty, "Brand.Window");
        SetResourceReference(InkProperty, "Brand.Text");
        TextScale.SetFontSize(this, 14);   // nothing is written here: it is how the picture hears that the text size changed
    }

    /// <summary>
    /// What the picture shows. A change while the window is in view moves; before that, and with Windows' animations off, it is there at
    /// once.
    /// </summary>
    public RingState State
    {
        get => (RingState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>
    /// The app's craft, drawn about 100 long with its nose to the right and its middle at 0,0. Asked for once for each look.
    /// </summary>
    public Func<CraftLook, Drawing>? Craft
    {
        get => (Func<CraftLook, Drawing>?)GetValue(CraftProperty);
        set => SetValue(CraftProperty, value);
    }

    /// <summary>How far in from the left the ring's middle is.</summary>
    public double RingX
    {
        get => (double)GetValue(RingXProperty);
        set => SetValue(RingXProperty, value);
    }

    /// <summary>The most the ring measures from its middle to its far end; it is smaller where the picture is low.</summary>
    public double RingSize
    {
        get => (double)GetValue(RingSizeProperty);
        set => SetValue(RingSizeProperty, value);
    }

    /// <summary>The height the picture asks for. It fills more when it is given more.</summary>
    public double Least
    {
        get => (double)GetValue(LeastProperty);
        set => SetValue(LeastProperty, value);
    }

    /// <summary>
    /// Whether the next change to <see cref="RingState.On"/> is the app's one signature moment (<c>DESIGN_SYSTEM.md</c> section 9.3).
    /// Switch it off once that was shown, or people who come and go would each look like a beginning.
    /// </summary>
    public bool Signature { get; set; } = true;

    /// <summary>Shows <paramref name="state"/> at once, with no movement: what was already so when the window learnt of it.</summary>
    /// <param name="state">The state.</param>
    public void Put(RingState state)
    {
        _atOnce = true;
        try { State = state; }
        finally { _atOnce = false; }
        if (_move.To != state || Moving) { Settle(state); }
    }

    /// <summary>True while a change is being shown.</summary>
    internal bool Moving => (double)GetValue(ProgressProperty) < 1;

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize) => new(0, Math.Min(Math.Max(Least, 0), availableSize.Height));

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize) => finalSize;

    /// <inheritdoc/>
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == TextElement.FontSizeProperty) { InvalidateVisual(); }
    }

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth < 1 || ActualHeight < 1) { return; }
        PictureColours colours = PictureColours.For(this, (Brush?)GetValue(PageProperty), (Brush?)GetValue(InkProperty));
        double grown = TextScale.Factor >= BigText ? BigText : 1;
        Scene scene = new(ActualWidth, ActualHeight, RingX * grown, RingSize * grown, colours);
        Draw(drawingContext, scene, _move, (double)GetValue(ProgressProperty));
    }

    private static KeySpline Even()
    {
        KeySpline even = new(0, 0, 1, 1);   // the clock itself runs evenly; each part of the movement has its own ease
        even.Freeze();
        return even;
    }

    private void Change(RingState from, RingState to)
    {
        if (_atOnce)
        {
            Settle(to);
            return;
        }
        double at = (double)GetValue(ProgressProperty);
        // a change that comes during another fades from what is on screen then, not from where that one was going
        Move? cut = at < 1 ? _move with { Cut = null, CutAt = 1 } : null;
        bool rises = to == RingState.On && Signature;
        _move = new Move(from, to, cut, at, rises);
        Progress(0);   // the change has begun, though the clock's first tick is still to come
        BrandMotion.Go(this, this, ProgressProperty, 1, rises ? BrandMotion.Signature : BrandMotion.Normal, s_even, 0, () =>
        {
            if (State == to) { Settle(to); }   // not when another state was put meanwhile
        });
    }

    private void Settle(RingState state)
    {
        _move = new Move(state, state, null);
        Progress(1);
        InvalidateVisual();
    }

    /// <summary>Lets the clock go, so a finished change costs nothing, and stands at <paramref name="at"/>.</summary>
    private void Progress(double at)
    {
        BeginAnimation(ProgressProperty, null);
        SetValue(ProgressProperty, at);
    }

    private void Draw(DrawingContext dc, Scene scene, Move move, double at)
    {
        if (at >= 1 || move.To == move.From)
        {
            Still(dc, scene, move.To);
            return;
        }
        if (!move.Rises)
        {
            // the new picture is whole underneath and the old one fades over it, so the two are never both faint
            Still(dc, scene, move.To);
            dc.PushOpacity(1 - at);
            if (move.Cut is { } cut) { Draw(dc, scene, cut, move.CutAt); } else { Still(dc, scene, move.From); }
            dc.Pop();
            return;
        }
        Rise(dc, scene, move, at);
        double left = 1 - Part(at, s_leaves);
        if (move.Cut is { } old && left > 0)
        {
            dc.PushOpacity(left);
            Draw(dc, scene, old, move.CutAt);
            dc.Pop();
        }
    }

    /// <summary>The picture of a state at rest.</summary>
    private void Still(DrawingContext dc, Scene scene, RingState state)
    {
        double lit = state == RingState.Off ? 0 : 1;
        scene.Ground(dc, lit);
        scene.Ring(dc, lit);
        if (state == RingState.On)
        {
            scene.Path(dc, 1);
            Place(dc, scene, scene.Along(Rest), true, 1);
        }
        else { Place(dc, scene, scene.Parked, false, 1); }
    }

    /// <summary>One moment of the craft setting out: the light round the ring, the ring lighting, and the craft coming out.</summary>
    private void Rise(DrawingContext dc, Scene scene, Move move, double at)
    {
        bool dark = move.From == RingState.Off;
        double lit = dark ? Part(at, s_lights) : 1;
        scene.Ground(dc, lit);
        scene.Ring(dc, lit);
        if (dark && at < s_fades.To) { scene.Runner(dc, InOut(Part(at, s_runs)), 1 - Part(at, s_fades)); }
        Place(dc, scene, scene.Parked, false, 1 - Part(at, s_leaves));   // the parked craft goes first: it is the one that comes out
        double out_ = 1 - Math.Pow(1 - Part(at, s_flies), 3);
        if (out_ <= 0) { return; }
        scene.Path(dc, out_);
        dc.PushClip(scene.Near);
        Place(dc, scene, scene.Along(-0.10 + ((Rest + 0.10) * out_)), true, 1);
        dc.Pop();
    }

    private static double Part(double at, (double From, double To) part) => Math.Clamp((at - part.From) / (part.To - part.From), 0, 1);

    private static double InOut(double t) => t < 0.5 ? 4 * t * t * t : 1 - (Math.Pow((-2 * t) + 2, 3) / 2);

    private void Place(DrawingContext dc, Scene scene, Matrix place, bool flying, double strength)
    {
        if (strength <= 0 || CraftFor(scene.Colours, flying) is not { } craft) { return; }
        dc.PushOpacity(strength);
        dc.PushTransform(new MatrixTransform(place));
        dc.DrawDrawing(craft);
        dc.Pop();
        dc.Pop();
    }

    private Drawing? CraftFor(PictureColours colours, bool flying)
    {
        if (Craft is not { } draw) { return null; }
        if (_drawn.TryGetValue((colours.Mode, flying), out (Brush Ink, Brush Page, Drawing Drawing) known)
            && known.Ink == colours.Ink
            && known.Page == colours.Page)
        {
            return known.Drawing;
        }
        Drawing made = draw(new CraftLook(colours.Mode, flying, colours.Ink, colours.Page));
        _drawn[(colours.Mode, flying)] = (colours.Ink, colours.Page, made);
        return made;
    }

    /// <summary>A change from one state to another, and the change it cut short, at <paramref name="CutAt"/>, if it did.</summary>
    private sealed record Move(RingState From, RingState To, Move? Cut, double CutAt = 1, bool Rises = false);

    /// <summary>Where everything stands in a picture of one size, and how each part is drawn.</summary>
    private sealed class Scene
    {
        private readonly double _w, _h, _rx, _ry, _rim, _small;
        private readonly Point _middle, _bend, _end;
        private readonly RotateTransform _lean;

        internal Scene(double w, double h, double ringX, double ringSize, PictureColours colours)
        {
            _w = w;
            _h = h;
            Colours = colours;
            _rx = Math.Max(1, Math.Min(ringSize, h * 0.30));
            _ry = _rx * 0.4;
            _rim = _rx * 0.172;
            _middle = new Point(ringX, h * 0.55);
            _end = new Point(w + 14, h * 0.10);
            _bend = new Point(ringX + (0.42 * (w - ringX)), _middle.Y - (0.30 * h));
            _small = Math.Clamp(h / 208, 0.5, 1);
            _lean = new RotateTransform(60, _middle.X, _middle.Y);
            _lean.Freeze();
            Near = NearSide();
        }

        internal PictureColours Colours { get; }

        /// <summary>
        /// The side of the ring that faces the person. The craft and its path are cut to it, so nothing of them shows behind the ring.
        /// </summary>
        internal Geometry Near { get; }

        private double Craft => 0.0083 * _rx;

        /// <summary>Where the craft stands beside the ring.</summary>
        internal Matrix Parked
        {
            get
            {
                Matrix m = Matrix.Identity;
                m.Scale(Craft, Craft);
                m.Translate(_middle.X + (1.7 * _rx), _h - (12 * _small) - (18 * Craft));
                return m;
            }
        }

        /// <summary>The craft on its path, <paramref name="t"/> of the way (0 to 1), turned the way it goes.</summary>
        internal Matrix Along(double t)
        {
            double u = 1 - t;
            Vector way = (u * (_bend - _middle)) + (t * (_end - _bend));
            Matrix m = Matrix.Identity;
            m.Scale(Craft, Craft);
            m.Rotate(Math.Atan2(way.Y, way.X) * 180 / Math.PI);
            m.Translate((u * u * _middle.X) + (2 * u * t * _bend.X) + (t * t * _end.X),
                (u * u * _middle.Y) + (2 * u * t * _bend.Y) + (t * t * _end.Y));
            return m;
        }

        /// <summary>
        /// The sky, its stars, the lit ring's glow on it, and the ground. The near ground is the page the words stand on, so the picture
        /// has no lower edge.
        /// </summary>
        internal void Ground(DrawingContext dc, double lit)
        {
            dc.DrawRectangle(Colours.Sky, null, new Rect(0, 0, _w, _h));
            if (Colours.High) { return; }
            foreach ((double x, double y, double radius, double strength) in s_stars)
            {
                dc.PushOpacity(strength);
                dc.DrawEllipse(Colours.Star, null, new Point(x * _w, y * _h * 0.92), radius, radius);
                dc.Pop();
            }
            double glow = 130 * _rx / 34;
            dc.PushOpacity(lit);
            dc.DrawEllipse(Colours.Glow, null, _middle, glow, glow);
            dc.Pop();
            const double Far = 420;
            double near = Math.Pow(0.57 * _w, 2) / (2 * ((12 * _small) - 1.5));   // round enough to reach both sides at every width
            dc.DrawEllipse(Colours.FarGround, null, new Point(_w * 0.75, _h - (40 * _small) + Far), Far, Far);
            dc.DrawEllipse(Colours.Page, null, new Point(_w * 0.43, _h - (12 * _small) + near), near, near);
        }

        /// <summary>The ring, dark, with the lit one over it as strong as <paramref name="lit"/>.</summary>
        internal void Ring(DrawingContext dc, double lit)
        {
            dc.PushTransform(_lean);
            if (lit < 1) { Ring(dc, Colours.InsideDark, Colours.RingDark, Colours.High ? 1.5 : _rim, Colours.EdgeDark, _rim / 2); }
            if (lit > 0)
            {
                dc.PushOpacity(lit);
                if (!Colours.High)
                {
                    // the soft light round it, with no blur to work out
                    for (int i = 9; i >= 1; i--)
                    {
                        dc.DrawEllipse(null, new Pen(Colours.Bloom, _rim + (i * _rim * 0.42)), _middle, _rx, _ry);
                    }
                }
                Ring(dc, Colours.InsideLit, Colours.RingLit, Colours.High ? 6 : _rim, Colours.EdgeLit, -_rim / 2);
                dc.Pop();
            }
            dc.Pop();
        }

        private void Ring(DrawingContext dc, Brush inside, Brush rim, double wide, Brush edge, double edgeAt)
        {
            if (!Colours.High) { dc.DrawEllipse(inside, null, _middle, _rx, _ry); }
            dc.DrawEllipse(null, new Pen(rim, wide), _middle, _rx, _ry);
            if (!Colours.High) { dc.DrawEllipse(null, new Pen(edge, 1), _middle, _rx + edgeAt, _ry + edgeAt); }
        }

        /// <summary>The light that runs round the ring, <paramref name="round"/> of the way (0 to 1).</summary>
        internal void Runner(DrawingContext dc, double round, double strength)
        {
            double wide = Colours.Mode == BrandMode.Light ? _rim : 3, about = Around(_rx, _ry) / wide;
            Pen pen = new(Colours.Runner,
                wide) { DashStyle = new DashStyle([about * 0.14, about * 2], -about * round), DashCap = PenLineCap.Round };
            dc.PushOpacity(strength);
            dc.PushTransform(_lean);
            dc.DrawGeometry(null, pen, new EllipseGeometry(_middle, _rx, _ry));
            dc.Pop();
            dc.Pop();
        }

        /// <summary>The craft's path, drawn as far as <paramref name="reach"/> (0 to 1).</summary>
        internal void Path(DrawingContext dc, double reach)
        {
            // the first part of the same curve
            Point bend = _middle + (reach * (_bend - _middle)), on = _bend + (reach * (_end - _bend)), end = bend + (reach * (on - bend));
            StreamGeometry course = new();
            using (StreamGeometryContext draw = course.Open())
            {
                draw.BeginFigure(_middle, false, false);
                draw.QuadraticBezierTo(bend, end, true, false);
            }
            course.Freeze();
            dc.PushClip(Near);
            dc.DrawGeometry(null, new Pen(Colours.Path, Colours.High ? 2 : 1.75), course);
            dc.Pop();
        }

        /// <summary>
        /// Half of everything, on the far side of a line along the ring. In high contrast it starts past the ring's edge, so that no line
        /// cuts the ring.
        /// </summary>
        private StreamGeometry NearSide()
        {
            Vector along = new(0.5, 0.866), away = new(0.866, -0.5);
            double far = (_w + _h) * 2;
            Point c = _middle + (away * (Colours.High ? _ry + 4 : 0)), a = c - (along * far), b = c + (along * far);
            StreamGeometry near = new();
            using (StreamGeometryContext draw = near.Open())
            {
                draw.BeginFigure(a, true, true);
                draw.PolyLineTo([b, b + (away * far), a + (away * far)], false, false);
            }
            near.Freeze();
            return near;
        }

        /// <summary>The length of an ellipse's edge (Ramanujan's first approximation).</summary>
        private static double Around(double a, double b) => Math.PI * ((3 * (a + b)) - Math.Sqrt(((3 * a) + b) * (a + (3 * b))));
    }
}
