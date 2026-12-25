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
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Sgc.Shell.Design;

/// <summary>
/// The family's everyday motion (DESIGN_SYSTEM.md section 9), with Windows' own timing and easing (Microsoft Learn, "Timing and easing" and
/// "Motion in Windows"). A style asks for a transition by setting one of the attached properties below in a trigger, and never holds a
/// storyboard of its own. Each lands at once when Windows asks for stillness (<see cref="MotionPreference.PrefersStill"/>) or nobody can
/// see it (<see cref="IsSeen"/>), and a new change starts from wherever the drawing is.
/// </summary>
public static partial class BrandMotion
{
    // ---- the tokens (section 9.1) ----

    /// <summary>
    /// A control's own change (hover, press, the switch's knob) and anything leaving: Fluent's ControlFastAnimationDuration.
    /// </summary>
    public static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(167);

    /// <summary>
    /// Something arriving or moving (the hero's new state, Learn more opening, the progress bar, a dialog's entrance): Fluent's
    /// ControlNormalAnimationDuration.
    /// </summary>
    public static readonly TimeSpan Normal = TimeSpan.FromMilliseconds(250);

    /// <summary>The longest the app's one signature moment may take (section 9.3).</summary>
    public static readonly TimeSpan Signature = TimeSpan.FromMilliseconds(1000);

    /// <summary>A light's walk through an app's picture, when somebody comes (section 9.3).</summary>
    public static readonly TimeSpan Walk = TimeSpan.FromMilliseconds(3640);

    /// <summary>The longest a light may take to leave the picture (section 9.3).</summary>
    public static readonly TimeSpan Leaving = TimeSpan.FromMilliseconds(2480);

    /// <summary>The least that passes between two such movements (section 9.3).</summary>
    public static readonly TimeSpan BetweenWalks = TimeSpan.FromSeconds(10);

    /// <summary>One way of the desk widget's alert flash; the edge goes there and back twice, then stays still (section 9.4).</summary>
    public static readonly TimeSpan AlertFlash = TimeSpan.FromMilliseconds(600);

    /// <summary>
    /// The desk widget's fade the first time it is shown; later shows take <see cref="Normal"/> and hides <see cref="Fast"/> (section 9.2).
    /// </summary>
    public static readonly TimeSpan WidgetAppear = TimeSpan.FromMilliseconds(380);

    /// <summary>Arriving, and coming back to rest: Fluent's "Fast Out, Slow In", cubic-bezier(0, 0, 0, 1).</summary>
    public static readonly KeySpline EaseEnter = Frozen(new KeySpline(0, 0, 0, 1));

    /// <summary>Leaving, always with a fade: Fluent's "Slow Out, Fast In", cubic-bezier(1, 0, 1, 1).</summary>
    public static readonly KeySpline EaseExit = Frozen(new KeySpline(1, 0, 1, 1));

    /// <summary>Moving between two places or two values: Fluent's "point to point", cubic-bezier(0.55, 0.55, 0, 1).</summary>
    public static readonly KeySpline EaseMove = Frozen(new KeySpline(0.55, 0.55, 0, 1));

    /// <summary>How far a dialog's page rises as it opens, in pixels at 100%.</summary>
    public const double Rise = 8;

    private static KeySpline Frozen(KeySpline spline)
    {
        spline.Freeze();
        return spline;
    }

    /// <summary>
    /// True when Windows allows motion, the control has loaded, and someone can see it. A template part is judged by its control, since a
    /// part may still be collapsed. A change before load is the window opening, so it lands at once: a switch already on is drawn on, not
    /// switched on.
    /// </summary>
    internal static bool Moves(FrameworkElement element)
    {
        FrameworkElement control = element.TemplatedParent as FrameworkElement ?? element;
        return !MotionPreference.PrefersStill() && control.IsLoaded && IsSeen(control);
    }

    /// <summary>
    /// One transition: eases to <paramref name="to"/> (from <paramref name="from"/>, or from wherever it is now) once, holding its end.
    /// </summary>
    internal static DoubleAnimationUsingKeyFrames Tween(double to, TimeSpan duration, KeySpline ease, double? from = null)
    {
        DoubleAnimationUsingKeyFrames tween = new() { Duration = duration, FillBehavior = FillBehavior.HoldEnd };
        if (from is { } start) { _ = tween.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero))); }
        _ = tween.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(duration), ease));
        return tween;
    }

    /// <summary>For the tests: told each transition that starts on this thread, with what it moves.</summary>
    [ThreadStatic]
    internal static Action<DependencyObject, DependencyProperty, DoubleAnimationUsingKeyFrames>? Started;

    /// <summary>
    /// Moves <paramref name="property"/> of <paramref name="target"/> to <paramref name="to"/>, or puts it there at once when
    /// <paramref name="owner"/> should not move (<see cref="Moves"/>). <paramref name="done"/> runs when it is there, unless a newer change
    /// of the same property came first.
    /// </summary>
    internal static void Go(FrameworkElement owner, DependencyObject target, DependencyProperty property, double to, TimeSpan duration,
        KeySpline ease, double? from = null, Action? done = null)
    {
        int turn = NextTurn(target, property);
        if (!Moves(owner))
        {
            ((IAnimatable)target).BeginAnimation(property, null);
            target.SetCurrentValue(property, to);
            done?.Invoke();
            // The template's own value (the switch's track is Opacity="0") is set after a change made while the template is built, and
            // undoes it. Reapply once the control loads, unless a newer change came first.
            FrameworkElement control = owner.TemplatedParent as FrameworkElement ?? owner;
            if (!control.IsLoaded)
            {
                void Again(object sender, RoutedEventArgs e)
                {
                    control.Loaded -= Again;
                    if (Turn(target, property) == turn) { target.SetCurrentValue(property, to); }
                }
                control.Loaded += Again;
            }
            return;
        }
        DoubleAnimationUsingKeyFrames tween = Tween(to, duration, ease, from);
        if (done is not null) { tween.Completed += (_, _) => { if (Turn(target, property) == turn) { done(); } }; }
        Started?.Invoke(target, property, tween);
        ((IAnimatable)target).BeginAnimation(property, tween, HandoffBehavior.SnapshotAndReplace);
    }

    // counts the changes of each property of each object, so that the end of a transition that a newer one replaced does nothing
    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, int>> s_turns = new();

    private static int NextTurn(DependencyObject target, DependencyProperty property)
    {
        Dictionary<DependencyProperty, int> turns = s_turns.GetOrCreateValue(target);
        turns[property] = turns.GetValueOrDefault(property) + 1;
        return turns[property];
    }

    private static int Turn(DependencyObject target, DependencyProperty property) =>
        s_turns.TryGetValue(target, out Dictionary<DependencyProperty, int>? turns) ? turns.GetValueOrDefault(property) : 0;

    /// <summary>
    /// The element's own transform of type <typeparamref name="T"/>, made for it if it has none (or a shared, frozen one).
    /// </summary>
    private static T Own<T>(UIElement element) where T : Transform, new()
    {
        if (element.RenderTransform is T mine && !mine.IsFrozen) { return mine; }
        T made = new();
        element.RenderTransform = made;
        return made;
    }

    // ---- hover and press (section 9.2): a plate of its own over the resting one, faded in and out ----

    /// <summary>
    /// Set to true on a hover or press plate to fade it in over <see cref="Fast"/> with <see cref="EaseEnter"/>; false fades it out the
    /// same way.
    /// </summary>
    public static readonly DependencyProperty LitProperty =
        DependencyProperty.RegisterAttached("Lit", typeof(bool), typeof(BrandMotion), new PropertyMetadata(false, OnLit));

    /// <summary>Whether the plate is lit.</summary>
    public static bool GetLit(DependencyObject element) =>
        (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(LitProperty);

    /// <summary>Lights or dims the plate.</summary>
    public static void SetLit(DependencyObject element, bool value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(LitProperty, value);

    private static void OnLit(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement plate) { Go(plate, plate, UIElement.OpacityProperty, (bool)e.NewValue ? 1 : 0, Fast, EaseEnter); }
    }

    /// <summary>A button's fill while the pointer is over it (the hover plate's fill in <c>Brand.Style.ButtonTemplate</c>).</summary>
    public static readonly DependencyProperty HoverFillProperty = RegisterBrush("HoverFill");

    /// <summary>A button's edge while the pointer is over it; none for the resting edge.</summary>
    public static readonly DependencyProperty HoverEdgeProperty = RegisterBrush("HoverEdge");

    /// <summary>A button's fill while it is pressed.</summary>
    public static readonly DependencyProperty PressFillProperty = RegisterBrush("PressFill");

    /// <summary>A button's edge while it is pressed; none for the resting edge.</summary>
    public static readonly DependencyProperty PressEdgeProperty = RegisterBrush("PressEdge");

    private static DependencyProperty RegisterBrush(string name) =>
        DependencyProperty.RegisterAttached(name, typeof(Brush), typeof(BrandMotion), new PropertyMetadata(null));

    /// <summary>The hover fill.</summary>
    public static Brush? GetHoverFill(DependencyObject element) =>
        (Brush?)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(HoverFillProperty);

    /// <summary>Sets the hover fill.</summary>
    public static void SetHoverFill(DependencyObject element, Brush? value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(HoverFillProperty, value);

    /// <summary>The hover edge.</summary>
    public static Brush? GetHoverEdge(DependencyObject element) =>
        (Brush?)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(HoverEdgeProperty);

    /// <summary>Sets the hover edge.</summary>
    public static void SetHoverEdge(DependencyObject element, Brush? value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(HoverEdgeProperty, value);

    /// <summary>The press fill.</summary>
    public static Brush? GetPressFill(DependencyObject element) =>
        (Brush?)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(PressFillProperty);

    /// <summary>Sets the press fill.</summary>
    public static void SetPressFill(DependencyObject element, Brush? value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(PressFillProperty, value);

    /// <summary>The press edge.</summary>
    public static Brush? GetPressEdge(DependencyObject element) =>
        (Brush?)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(PressEdgeProperty);

    /// <summary>Sets the press edge.</summary>
    public static void SetPressEdge(DependencyObject element, Brush? value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(PressEdgeProperty, value);

    // ---- the switch (section 9.2): the knob slides, and the track's colour changes with it ----

    /// <summary>
    /// Where the switch's knob stands, across from its resting place: it slides there over <see cref="Fast"/> with <see cref="EaseMove"/>.
    /// </summary>
    public static readonly DependencyProperty SlideXProperty =
        DependencyProperty.RegisterAttached("SlideX", typeof(double), typeof(BrandMotion), new PropertyMetadata(0.0, OnSlideX));

    /// <summary>The knob's place.</summary>
    public static double GetSlideX(DependencyObject element) =>
        (double)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(SlideXProperty);

    /// <summary>Moves the knob.</summary>
    public static void SetSlideX(DependencyObject element, double value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(SlideXProperty, value);

    private static void OnSlideX(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement knob)
        {
            Go(knob, Own<TranslateTransform>(knob), TranslateTransform.XProperty, (double)e.NewValue, Fast, EaseMove);
        }
    }

    /// <summary>
    /// Set to true on the switch's "on" track to fade it in with the knob (<see cref="Fast"/>, <see cref="EaseMove"/>); false fades it out.
    /// </summary>
    public static readonly DependencyProperty SwitchedProperty =
        DependencyProperty.RegisterAttached("Switched", typeof(bool), typeof(BrandMotion), new PropertyMetadata(false, OnSwitched));

    /// <summary>Whether the track is on.</summary>
    public static bool GetSwitched(DependencyObject element) =>
        (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(SwitchedProperty);

    /// <summary>Turns the track on or off.</summary>
    public static void SetSwitched(DependencyObject element, bool value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(SwitchedProperty, value);

    private static void OnSwitched(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement track) { Go(track, track, UIElement.OpacityProperty, (bool)e.NewValue ? 1 : 0, Fast, EaseMove); }
    }

    // ---- Learn more (section 9.2): its text unfolds and fades in, its chevron turns ----

    /// <summary>How much of the text the soft edge of the unfolding covers, as a part of its height.</summary>
    private const double Soft = 0.2;

    /// <summary>
    /// Set to true on what a Learn more opens: it is laid out and can be read at once, and its text unfolds from the top over
    /// <see cref="Normal"/>. False folds it away over <see cref="Fast"/>, then collapses it.
    /// </summary>
    public static readonly DependencyProperty UnfoldedProperty =
        DependencyProperty.RegisterAttached("Unfolded", typeof(bool), typeof(BrandMotion), new PropertyMetadata(false, OnUnfolded));

    /// <summary>Whether it is open.</summary>
    public static bool GetUnfolded(DependencyObject element) =>
        (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(UnfoldedProperty);

    /// <summary>Opens or closes it.</summary>
    public static void SetUnfolded(DependencyObject element, bool value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(UnfoldedProperty, value);

    private static void OnUnfolded(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement text) { return; }
        bool open = (bool)e.NewValue;
        bool wasHidden = text.Visibility != Visibility.Visible;
        // shown and collapsed by a value of its own, which outranks the template's however early or late the template is made
        if (open) { text.Visibility = Visibility.Visible; }
        bool moves = Moves(text);
        // the soft edge: opaque above it, clear below it, moved down the text as it opens (and up as it closes)
        GradientStop solid = new(Colors.Black, open ? -Soft : 1), clear = new(Colors.Transparent, open ? 0 : 1 + Soft);
        text.OpacityMask = moves ? new LinearGradientBrush([solid, clear], new Point(0, 0), new Point(0, 1)) : null;
        TimeSpan duration = open ? Normal : Fast;
        KeySpline ease = open ? EaseEnter : EaseExit;
        Go(text, solid, GradientStop.OffsetProperty, open ? 1 : -Soft, duration, ease);
        Go(text, clear, GradientStop.OffsetProperty, open ? 1 + Soft : 0, duration, ease);
        Go(text, text, UIElement.OpacityProperty, open ? 1 : 0, duration, ease, from: open && wasHidden ? 0 : null, done: () =>
        {
            text.OpacityMask = null;   // nothing left to mask: the text is drawn as it always is
            if (!open) { text.Visibility = Visibility.Collapsed; }
        });
    }

    /// <summary>Set to true on Learn more's chevron to turn it over as the text opens; false turns it back as the text closes.</summary>
    public static readonly DependencyProperty TurnedProperty =
        DependencyProperty.RegisterAttached("Turned", typeof(bool), typeof(BrandMotion), new PropertyMetadata(false, OnTurned));

    /// <summary>Whether the chevron is turned over.</summary>
    public static bool GetTurned(DependencyObject element) =>
        (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(TurnedProperty);

    /// <summary>Turns the chevron.</summary>
    public static void SetTurned(DependencyObject element, bool value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(TurnedProperty, value);

    private static void OnTurned(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement chevron) { return; }
        bool open = (bool)e.NewValue;
        Go(chevron, Own<RotateTransform>(chevron), RotateTransform.AngleProperty, open ? 180 : 0,
            open ? Normal : Fast, open ? EaseEnter : EaseExit);
    }

    // ---- the progress bar (section 9.2): the fill eases to each new value ----

    /// <summary>
    /// Bind to a progress bar's value on its fill part: the part's width eases to that share of its container's width. A container resize
    /// is followed at once.
    /// </summary>
    public static readonly DependencyProperty ReachProperty =
        DependencyProperty.RegisterAttached("Reach", typeof(double), typeof(BrandMotion), new PropertyMetadata(0.0, OnReach));

    /// <summary>The value it reaches for.</summary>
    public static double GetReach(DependencyObject element) =>
        (double)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(ReachProperty);

    /// <summary>Sets the value it reaches for.</summary>
    public static void SetReach(DependencyObject element, double value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(ReachProperty, value);

    /// <summary>How far the fill has gone now, as a part of the whole (0 to 1): what the transition moves.</summary>
    internal static readonly DependencyProperty ReachedProperty =
        DependencyProperty.RegisterAttached("Reached", typeof(double), typeof(BrandMotion),
            new PropertyMetadata(0.0, (d, _) => Size((FrameworkElement)d)));

    private static readonly DependencyProperty FollowsProperty = DependencyProperty.RegisterAttached("Follows", typeof(bool),
        typeof(BrandMotion), new PropertyMetadata(false));

    private static void OnReach(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fill) { return; }
        if (!(bool)fill.GetValue(FollowsProperty))
        {
            if (VisualTreeHelper.GetParent(fill) is FrameworkElement track) { Follow(fill, track); }
            else { fill.Loaded += Follow; }   // not yet in its track
        }
        double part = fill.TemplatedParent is RangeBase range && range.Maximum > range.Minimum
            ? Math.Clamp((range.Value - range.Minimum) / (range.Maximum - range.Minimum), 0, 1)
            : Math.Clamp((double)e.NewValue, 0, 1);
        Go(fill, fill, ReachedProperty, part, Normal, EaseMove);
    }

    // once the fill is in its track: it takes the track's width now and whenever that changes
    private static void Follow(object sender, RoutedEventArgs e)
    {
        FrameworkElement fill = (FrameworkElement)sender;
        fill.Loaded -= Follow;
        if (!(bool)fill.GetValue(FollowsProperty) && VisualTreeHelper.GetParent(fill) is FrameworkElement track) { Follow(fill, track); }
        Size(fill);
    }

    private static void Follow(FrameworkElement fill, FrameworkElement track)
    {
        fill.SetValue(FollowsProperty, true);
        track.SizeChanged += (_, _) => Size(fill);
    }

    private static void Size(FrameworkElement fill)
    {
        if (VisualTreeHelper.GetParent(fill) is FrameworkElement track)
        {
            fill.Width = (double)fill.GetValue(ReachedProperty) * track.ActualWidth;
        }
    }

    // ---- dialogs (section 9.2): the page fades in and rises as the window opens ----

    /// <summary>
    /// Set to true on a question or progress window's page: as the window opens, the page fades in and rises <see cref="Rise"/> pixels over
    /// <see cref="Normal"/>.
    /// </summary>
    public static readonly DependencyProperty EntersProperty =
        DependencyProperty.RegisterAttached("Enters", typeof(bool), typeof(BrandMotion), new PropertyMetadata(false, OnEnters));

    /// <summary>Whether the page enters.</summary>
    public static bool GetEnters(DependencyObject element) =>
        (bool)(element ?? throw new ArgumentNullException(nameof(element))).GetValue(EntersProperty);

    /// <summary>Makes the page enter as its window opens.</summary>
    public static void SetEnters(DependencyObject element, bool value) =>
        (element ?? throw new ArgumentNullException(nameof(element))).SetValue(EntersProperty, value);

    private static void OnEnters(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement page || !(bool)e.NewValue) { return; }
        page.Loaded += Enter;
    }

    private static void Enter(object sender, RoutedEventArgs e)
    {
        FrameworkElement page = (FrameworkElement)sender;
        page.Loaded -= Enter;   // once, as the window opens: never again when it is shown again
        if (!GetEnters(page) || !Moves(page)) { return; }
        Go(page, page, UIElement.OpacityProperty, 1, Normal, EaseEnter, from: 0);
        Go(page, Own<TranslateTransform>(page), TranslateTransform.YProperty, 0, Normal, EaseEnter, from: Rise);
    }

    // ---- the status hero (section 9.2): the old state fades out while the new one fades in ----

    private static readonly ConditionalWeakTable<Image, Image> s_unshown = new();   // ghosts whose picture has not been drawn on screen yet

    /// <summary>
    /// Call as the hero's state changes, before its template redraws: a picture of the old <paramref name="face"/> is laid over it in
    /// <paramref name="ghost"/> and fades out, while <paramref name="marks"/> fades in. The state, words and screen reader text change at
    /// once.
    /// </summary>
    internal static void Crossfade(FrameworkElement face, Image ghost, FrameworkElement marks)
    {
        if (!Moves(face) || face.ActualWidth <= 0 || face.ActualHeight <= 0 || PresentationSource.FromVisual(face) is null) { return; }
        // two changes at once (the level and the checking ring): nothing has been drawn since the picture was taken, so it is still what
        // the person saw last, and a second one would catch the new marks at nothing
        if (s_unshown.TryGetValue(ghost, out _) && ghost.Visibility == Visibility.Visible) { return; }
        s_unshown.Remove(ghost);
        s_unshown.Add(ghost, ghost);
        _ = ghost.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() => s_unshown.Remove(ghost)));
        ghost.Source = PictureOf(face);
        ghost.Visibility = Visibility.Visible;
        Go(face, ghost, UIElement.OpacityProperty, 0, Fast, EaseExit, from: 1, done: () =>
        {
            ghost.Visibility = Visibility.Collapsed;
            ghost.Source = null;
        });
        Go(face, marks, UIElement.OpacityProperty, 1, Normal, EaseEnter, from: 0);
    }

    /// <summary>
    /// What an element looks like now, for a transition that needs it after it has gone; null when it is not on a screen.
    /// </summary>
    internal static RenderTargetBitmap? PictureOf(FrameworkElement face)
    {
        if (face.ActualWidth <= 0
            || face.ActualHeight <= 0
            || PresentationSource.FromVisual(face) is not { CompositionTarget: { } target, RootVisual: { } root })
        {
            return null;
        }
        // drawn at the screen's own pixels, through every zoom on the way, so the picture is as sharp as what it covers
        Rect onScreen = face.TransformToAncestor(root).TransformBounds(new Rect(0, 0, face.ActualWidth, face.ActualHeight));
        double scale = onScreen.Width / face.ActualWidth * target.TransformToDevice.M11;
        int width = (int)Math.Ceiling(face.ActualWidth * scale), height = (int)Math.Ceiling(face.ActualHeight * scale);
        DrawingVisual drawing = new();
        using (DrawingContext context = drawing.RenderOpen())
        {
            context.DrawRectangle(new VisualBrush(face) { Stretch = System.Windows.Media.Stretch.Fill }, null,
                new Rect(0, 0, width, height));
        }
        RenderTargetBitmap picture = new(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawing);
        picture.Freeze();
        return picture;
    }

    // ---- the signature moment (section 9.3): the ring locking in ----

    /// <summary>How far round the ring turns as it locks in, in degrees.</summary>
    internal const double LockTurn = 30;

    /// <summary>
    /// Draws the ring round from the top as it turns the last <see cref="LockTurn"/> degrees into place, over <see cref="Signature"/>. Runs
    /// once, only if seen and Windows allows motion.
    /// </summary>
    internal static bool LockIn(Shape ring)
    {
        ArgumentNullException.ThrowIfNull(ring);
        // a ring that was collapsed until now has no size until the next layout
        if (ring.ActualWidth <= ring.StrokeThickness && ring.IsVisible) { ring.UpdateLayout(); }
        if (!Moves(ring) || ring.ActualWidth <= ring.StrokeThickness || ring.StrokeThickness <= 0) { return false; }
        // in stroke widths, which a dash is measured in: one dash as long as the ring, then a gap as long, so the dash is the whole ring in
        // the end
        double length = Math.PI * (ring.ActualWidth - ring.StrokeThickness) / ring.StrokeThickness;
        ring.StrokeDashArray = [length, length];
        ring.StrokeDashCap = PenLineCap.Flat;
        ring.RenderTransformOrigin = new Point(0.5, 0.5);
        RotateTransform turn = Own<RotateTransform>(ring);
        Go(ring, turn, RotateTransform.AngleProperty, -90, Signature, EaseEnter, from: -90 - LockTurn);   // the dash starts at the top
        Go(ring, ring, Shape.StrokeDashOffsetProperty, 0, Signature, EaseEnter, from: length, done: () =>
        {
            ring.StrokeDashArray = null;   // the still ring: whole, with no dash to draw
            ring.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
            ring.StrokeDashOffset = 0;
        });
        return true;
    }
}
