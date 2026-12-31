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
    /// <summary>The ring is dark and the craft stands on the ground before it.</summary>
    Off,

    /// <summary>The ring fills as the work does (<see cref="RingPicture.Fill"/>), and the craft still stands on the ground.</summary>
    Filling,

    /// <summary>The ring is lit and the craft still stands on the ground: done, with nothing to fly for (setup's last page).</summary>
    Whole,

    /// <summary>The ring is lit and the craft has lifted off and waits before it: ready, with nobody through yet.</summary>
    Lit,

    /// <summary>The craft has gone through the ring and is on its way.</summary>
    On,
}

/// <summary>What an app needs to know to draw its craft for <see cref="RingPicture.Craft"/>.</summary>
/// <param name="Mode">The colour set the picture is drawn in.</param>
/// <param name="Flying">True once it is off the ground, false where it stands.</param>
/// <param name="Ink">The window's text colour: the craft itself in high contrast.</param>
/// <param name="Page">The window's page colour: what is cut out of the craft in high contrast.</param>
public readonly record struct CraftLook(BrandMode Mode, bool Flying, Brush Ink, Brush Page);

/// <summary>
/// The picture at the top of a window: sky, ground, the family's ring, and the app's own craft (<see cref="Craft"/>). The words under it
/// say the state, so a screen reader does not meet it. The craft stands left of the ring and goes through it from left to right. A step
/// forward plays its part of one journey (<see cref="Signature"/>); every other change fades in <see cref="BrandMotion.Normal"/>. It
/// gives way before the words do: it asks for no more than <see cref="Least"/> and fills what it is given.
/// </summary>
public sealed class RingPicture : FrameworkElement
{
    /// <summary>Identifies <see cref="State"/>.</summary>
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(nameof(State),
        typeof(RingState), typeof(RingPicture),
        new PropertyMetadata(RingState.Off, (d, e) => ((RingPicture)d).Change((RingState)e.OldValue, (RingState)e.NewValue)));

    /// <summary>Identifies <see cref="Fill"/>.</summary>
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill),
        typeof(double?), typeof(RingPicture), new PropertyMetadata(null, (d, _) => ((RingPicture)d).FillOn()));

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

    // how much of the ring is filled now, 0 to 1
    internal static readonly DependencyProperty FilledProperty = DependencyProperty.Register("Filled",
        typeof(double), typeof(RingPicture),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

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

    /// <summary>
    /// How full the ring gets by itself while nobody knows how long the work takes, and how full it stands where nothing may move.
    /// </summary>
    internal const double NeverFuller = 0.92, StandsAt = 0.6;

    /// <summary>The parts of the journey, in seconds: when each begins and ends.</summary>
    private static readonly (double From, double To) s_closes = (0, 0.45), s_lights = (0.40, 0.85), s_lifts = (0.90, 2.0),
        s_leaves = (2.0, 2.8), s_flies = (2.4, 4.2),
        s_trails = (2.0, 2.35), s_trailEnds = (3.68, 4.2);   // by then the craft has as good as stopped

    /// <summary>The stars: how far across and down (0 to 1), how big, how strong.</summary>
    private static readonly (double X, double Y, double Radius, double Strength)[] s_stars =
    [
        (.03, .30, .8, .5), (.10, .62, 1.0, .5), (.17, .16, .7, .4), (.36, .14, 1.1, .6), (.45, .50, .8, .4),
        (.53, .22, .7, .5), (.62, .60, 1.0, .4),
        (.71, .12, .8, .5), (.80, .48, .7, .35), (.88, .30, 1.1, .6), (.95, .56, .8, .4), (.49, .70, .7, .3), (.06, .80, .7, .3),
    ];

    private static readonly KeySpline s_even = Straight(0, 0, 1, 1);   // the clock runs evenly; each part of the journey has its own ease
    private static readonly KeySpline s_slows = Straight(0.16, 1, 0.3, 1);   // ever more slowly

    private readonly Dictionary<(BrandMode Mode, bool Flying), (Brush Ink, Brush Page, Drawing Drawing)> _drawn = [];
    private Move _move = new(RingState.Off, RingState.Off);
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
        WindowBar.SetUnder(this, BarOver.Picture);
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
    /// How much of the work is done, 0 to 1, while the state is <see cref="RingState.Filling"/>; null while nobody knows. Then the ring
    /// fills ever more slowly, and closes only when the state says the work is done.
    /// </summary>
    public double? Fill
    {
        get => (double?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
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
    /// Whether the next step forward plays: the ring closes and lights, the craft lifts off, the craft goes through
    /// (<c>DESIGN_SYSTEM.md</c> section 9.3). Switch it off once the craft has gone through, or people who come and go would each look
    /// like a beginning.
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

    private static KeySpline Straight(double x1, double y1, double x2, double y2)
    {
        KeySpline spline = new(x1, y1, x2, y2);
        spline.Freeze();
        return spline;
    }

    private void Change(RingState from, RingState to)
    {
        double filled = (double)GetValue(FilledProperty), at = (double)GetValue(ProgressProperty);
        Stand(FilledProperty, to == RingState.Filling ? 0 : filled);
        if (_atOnce)
        {
            Settle(to);
            FillOn();
            return;
        }
        // a change that comes during another fades from what is on screen then, not from where that one was going
        Move? cut = at < 1 ? _move with { Cut = null, CutAt = 1 } : null;
        bool rises = Signature && EndOf(to) > EndOf(from);
        _move = rises && cut is { Rises: true }
            ? _move with { From = from, To = to, Start = _move.Time(at), Cut = null }   // the same journey, only further
            : new Move(from, to, EndOf(from), from == RingState.Off ? 0 : filled, rises, cut, at);
        Stand(ProgressProperty, 0);   // the change has begun, though the clock's first tick is still to come
        BrandMotion.Go(this, this, ProgressProperty, 1, rises ? _move.Lasts : BrandMotion.Normal, s_even, 0, () =>
        {
            if (State == to) { Settle(to); }   // not when another state was put meanwhile
        });
        FillOn();
    }

    private void FillOn()
    {
        if (State != RingState.Filling) { return; }
        if (Fill is { } known)
        {
            BrandMotion.Go(this, this, FilledProperty, Math.Clamp(known, 0, 1), BrandMotion.Normal, BrandMotion.EaseMove);
        }
        else if (!BrandMotion.Moves(this)) { Stand(FilledProperty, StandsAt); }
        else { BrandMotion.Go(this, this, FilledProperty, NeverFuller, BrandMotion.Waiting, s_slows, frames: 20); }
    }

    private void Settle(RingState state)
    {
        _move = new Move(state, state);
        Stand(ProgressProperty, 1);
        InvalidateVisual();
    }

    /// <summary>Lets the property's clock go, so a finished change costs nothing, and stands at <paramref name="at"/>.</summary>
    private void Stand(DependencyProperty property, double at)
    {
        BeginAnimation(property, null);
        SetValue(property, at);
    }

    private void Draw(DrawingContext dc, Scene scene, Move move, double at)
    {
        if (at >= 1 || move.To == move.From)
        {
            Paint(dc, scene, AtRest(move.To, (double)GetValue(FilledProperty)));
            return;
        }
        double left = 1 - at;
        if (move.Rises)
        {
            Paint(dc, scene, OnTheWay(move.Time(at), move.Filled));
            left = 1 - (at * move.Lasts.TotalSeconds / BrandMotion.Normal.TotalSeconds);
            if (move.Cut is null || left <= 0) { return; }
        }
        // the new picture is whole underneath and the old one fades over it, so the two are never both faint
        else { Paint(dc, scene, AtRest(move.To, (double)GetValue(FilledProperty))); }
        dc.PushOpacity(left);
        if (move.Cut is { } cut) { Draw(dc, scene, cut, move.CutAt); } else { Paint(dc, scene, AtRest(move.From, move.Filled)); }
        dc.Pop();
    }

    /// <summary>Where the journey has come to when a state is reached, in seconds.</summary>
    private static double EndOf(RingState state) => state switch
    {
        RingState.Whole => s_lights.To,
        RingState.Lit => s_lifts.To,
        RingState.On => s_flies.To,
        _ => 0,
    };

    private static Moment AtRest(RingState state, double filled) => state switch
    {
        RingState.Off => default,
        RingState.Filling => new Moment(filled, 0, 0, 0, 0),
        _ => OnTheWay(EndOf(state), 1),
    };

    private static Moment OnTheWay(double time, double filled) => new(
        filled + ((1 - filled) * Smooth(Part(time, s_closes))),
        Smooth(Part(time, s_lights)),
        Smooth(Part(time, s_lifts)),
        (0.45 * Smooth(Part(time, s_leaves))) + (0.55 * (1 - Math.Pow(1 - Part(time, s_flies), 3))),
        Smooth(Part(time, s_trails)) * (1 - Smooth(Part(time, s_trailEnds))));

    private static double Part(double at, (double From, double To) part) => Math.Clamp((at - part.From) / (part.To - part.From), 0, 1);

    private static double Smooth(double t) => t * t * (3 - (2 * t));

    private void Paint(DrawingContext dc, Scene scene, Moment now)
    {
        scene.Ground(dc, Math.Max(now.Lit, now.Fill * 0.45));
        if (now.Through > 0)
        {
            dc.PushClip(scene.Behind);
            scene.Trail(dc, now);
            Place(dc, scene, now);
            dc.Pop();
        }
        scene.Ring(dc, now.Lit);
        if (now.Fill > 0 && now.Lit < 1) { scene.Arc(dc, now.Fill); }
        if (now.Through <= 0)
        {
            Place(dc, scene, now);
            return;
        }
        dc.PushClip(scene.Near);
        scene.Trail(dc, now);
        Place(dc, scene, now);
        dc.Pop();
    }

    private void Place(DrawingContext dc, Scene scene, Moment now)
    {
        dc.PushTransform(new MatrixTransform(scene.CraftAt(now)));
        if (now.Up < 1 && CraftFor(scene.Colours, false) is { } standing) { dc.DrawDrawing(standing); }
        if (now.Up > 0 && CraftFor(scene.Colours, true) is { } flying)
        {
            dc.PushOpacity(Math.Min(now.Up * 2, 1));
            dc.DrawDrawing(flying);
            dc.Pop();
        }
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

    /// <summary>One moment of the picture, each part 0 to 1.</summary>
    /// <param name="Fill">How much of the ring is filled.</param>
    /// <param name="Lit">How strongly the whole ring is lit.</param>
    /// <param name="Up">The craft from the ground to where it waits.</param>
    /// <param name="Through">The craft from there through the ring to where it rests on its way.</param>
    /// <param name="Trail">How much of its trail the craft has: none at rest.</param>
    private readonly record struct Moment(double Fill, double Lit, double Up, double Through, double Trail);

    /// <summary>
    /// A change from one state to another: along the journey from <paramref name="Start"/>, with the ring as full as it was, or a fade;
    /// and the change it cut short, at <paramref name="CutAt"/>, if it did.
    /// </summary>
    private sealed record Move(RingState From, RingState To, double Start = 0, double Filled = 0, bool Rises = false, Move? Cut = null,
        double CutAt = 1)
    {
        internal TimeSpan Lasts => TimeSpan.FromSeconds(EndOf(To) - Start);

        internal double Time(double at) => Start + ((EndOf(To) - Start) * at);
    }

    /// <summary>Where everything stands in a picture of one size, and how each part is drawn.</summary>
    private sealed class Scene
    {
        /// <summary>How far along its path beyond the ring the craft rests.</summary>
        internal const double Rests = 0.45;

        private readonly double _w, _h, _rx, _ry, _rim, _small, _before;
        private readonly Point _middle, _bend, _end, _waits;
        private readonly Vector _way;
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
            _way = _bend - _middle;
            _way.Normalize();
            double ahead = 1.6 * _rx;
            _waits = _middle - (_way * ahead);   // the way in is the path carried on behind the ring, so the whole way is one line
            Matrix end = Along(Rests);
            _before = ahead / (ahead + (new Point(end.OffsetX, end.OffsetY) - _middle).Length);
            (Near, Behind) = (Side(1), Side(-1));
        }

        internal PictureColours Colours { get; }

        /// <summary>
        /// The two sides of the ring. Beyond it the craft and its trail are cut to the near one, and on its way in they are drawn on the
        /// other before the ring is, so that they go through and not over.
        /// </summary>
        internal Geometry Near { get; }

        /// <summary>See <see cref="Near"/>.</summary>
        internal Geometry Behind { get; }

        private double Craft => 0.0083 * _rx;

        /// <summary>Where the craft is at one moment, turned the way it goes.</summary>
        internal Matrix CraftAt(Moment now)
        {
            if (now.Through > _before) { return Along(Beyond(now.Through)); }
            double ground = _h - (12 * _small) - (18 * Craft);
            Point at = _waits + (_way * 1.6 * _rx * (now.Through / _before));
            Matrix m = Matrix.Identity;
            m.Scale(Craft, Craft);
            m.Rotate(Math.Atan2(_way.Y, _way.X) * 180 / Math.PI * now.Up);
            m.Translate(at.X, ground + ((at.Y - ground) * now.Up));
            return m;
        }

        /// <summary>How far along its path beyond the ring the craft is: 0 until it has come to the ring.</summary>
        internal double Beyond(double through) => Rests * Math.Max(0, through - _before) / (1 - _before);

        /// <summary>The craft on its path, <paramref name="t"/> of the way (0 to 1), turned the way it goes.</summary>
        private Matrix Along(double t)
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

        /// <summary>The filled part of the ring, clockwise from its top, by the length of its edge.</summary>
        internal void Arc(DrawingContext dc, double fill)
        {
            StreamGeometry arc = Edge(Math.Min(fill, 1));
            double rim = Colours.High ? 6 : _rim;
            dc.PushTransform(_lean);
            if (!Colours.High)
            {
                for (int i = 9; i >= 1; i--) { dc.DrawGeometry(null, Rounded(Colours.Bloom, _rim + (i * _rim * 0.42)), arc); }
            }
            dc.PushClip(arc.GetWidenedPathGeometry(Rounded(Brushes.Black, rim)));   // the whole ring's own shading, as far as it is filled
            dc.DrawEllipse(null, new Pen(Colours.RingLit, rim), _middle, _rx, _ry);
            dc.Pop();
            dc.Pop();
        }

        private static Pen Rounded(Brush brush, double wide) =>
            new(brush, wide) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

        private StreamGeometry Edge(double part)
        {
            const int Steps = 240;
            double[] sum = new double[Steps + 1];
            for (int i = 1; i <= Steps; i++) { sum[i] = sum[i - 1] + (At(i) - At(i - 1)).Length; }
            double end = sum[Steps] * part;
            StreamGeometry edge = new();
            using (StreamGeometryContext draw = edge.Open())
            {
                draw.BeginFigure(At(0), false, part >= 1);
                for (int i = 1; i <= Steps && sum[i - 1] < end; i++)
                {
                    double share = Math.Min(1, (end - sum[i - 1]) / (sum[i] - sum[i - 1]));
                    draw.LineTo(At(i - 1) + ((At(i) - At(i - 1)) * share), true, true);
                }
            }
            edge.Freeze();
            return edge;

            Point At(int i)
            {
                double angle = Math.PI + (2 * Math.PI * i / Steps);   // it leans by 60 degrees, so this end is the top
                return new(_middle.X + (_rx * Math.Cos(angle)), _middle.Y + (_ry * Math.Sin(angle)));
            }
        }

        /// <summary>What the moving craft leaves behind it: strongest at its tail, and fading to nothing over its length.</summary>
        internal void Trail(DrawingContext dc, Moment now)
        {
            const int Steps = 300;
            const double Longest = 1.1;   // of the ring: 44 at 100%, as the trails of an app's own scene
            double begins = 40 * Craft, length = Longest * _rx * now.Trail, gone = 0;
            if (length < 1) { return; }
            List<Point> way = [];
            Point last = Middle(now.Through);
            for (int i = 1; i <= Steps && gone < begins + length; i++)
            {
                double through = now.Through - (i / (double)Steps);
                if (through < 0) { break; }
                Point at = Middle(through);
                gone += (at - last).Length;
                last = at;
                if (gone >= begins) { way.Add(at); }
            }
            if (way.Count < 2) { return; }
            StreamGeometry line = new();
            using (StreamGeometryContext draw = line.Open())
            {
                draw.BeginFigure(way[0], false, false);
                draw.PolyLineTo([.. way.Skip(1)], true, true);
            }
            line.Freeze();
            Vector whole = way[way.Count - 1] - way[0];
            whole *= length / whole.Length;   // as long as it would be, though it has only just begun
            LinearGradientBrush fades = new() { MappingMode = BrushMappingMode.Absolute, StartPoint = way[0], EndPoint = way[0] + whole };
            for (int i = 0; i <= 8; i++)
            {
                double left = 1 - (i / 8.0);
                fades.GradientStops.Add(new GradientStop(Color.FromScRgb((float)Smooth(left), 0, 0, 0), i / 8.0));
            }
            dc.PushOpacity(Math.Min(1, now.Trail * 1.4));
            dc.PushOpacityMask(fades);
            dc.DrawGeometry(null, new Pen(Colours.Trail, Colours.High ? 2 : 1.75), line);
            dc.Pop();
            dc.Pop();
        }

        private Point Middle(double through)
        {
            Matrix at = CraftAt(new Moment(1, 1, 1, through, 0));
            return new Point(at.OffsetX, at.OffsetY);
        }

        /// <summary>
        /// Half of everything, on one side of a line along the ring: 1 for the near side, -1 for the other. In high contrast it starts past
        /// the ring's edge, so that no line cuts the ring.
        /// </summary>
        private StreamGeometry Side(int which)
        {
            Vector along = new(0.5, 0.866), away = new Vector(0.866, -0.5) * which;
            double far = (_w + _h) * 2;
            Point c = _middle + (away * (Colours.High ? _ry + 4 : 0)), a = c - (along * far), b = c + (along * far);
            StreamGeometry side = new();
            using (StreamGeometryContext draw = side.Open())
            {
                draw.BeginFigure(a, true, true);
                draw.PolyLineTo([b, b + (away * far), a + (away * far)], false, false);
            }
            side.Freeze();
            return side;
        }
    }
}
