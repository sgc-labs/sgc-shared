// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace Sgc.Shell.Design;

/// <summary>
/// The family's one continuous motion: a slow breath (a halo easing between two sizes and strengths over about five seconds), used only to say
/// "working". It stands still when Windows' animation effects are off, over Remote Desktop and without hardware drawing
/// (<see cref="MotionPreference.PrefersStill"/>), follows that setting while the window is open, and stops while the element is not shown or its
/// window is minimised (a minimised window still counts as shown to WPF) or the PC is locked or disconnected (nobody sees it). It draws <see cref="FramesPerSecond"/>
/// frames a second: the breath is slow, so more would only be spent for nothing. A window that is merely covered by another is still drawn: WPF does not say when
/// that happens, and finding out would cost more than the breath does.
/// </summary>
public static class BrandMotion
{
    /// <summary>The time from the smallest to the largest of the halo, in seconds.</summary>
    public const double HalfBreath = 2.6;

    /// <summary>How much larger the halo gets: 6%.</summary>
    public const double Swell = 1.06;

    /// <summary>The halo's strength at its faintest (1 is full).</summary>
    public const double Faint = 0.55;

    /// <summary>How many frames a second the breath is drawn at (WPF's default is 60).</summary>
    public const int FramesPerSecond = 20;

    /// <summary>Set to true on an element to make it breathe.</summary>
    public static readonly DependencyProperty BreatheProperty =
        DependencyProperty.RegisterAttached("Breathe", typeof(bool), typeof(BrandMotion), new PropertyMetadata(false, OnChanged));

    /// <summary>Whether the element breathes.</summary>
    /// <param name="element">The element.</param>
    public static bool GetBreathe(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(BreatheProperty);
    }

    /// <summary>Makes the element breathe, or not.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True to breathe.</param>
    public static void SetBreathe(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(BreatheProperty, value);
    }

    private static readonly DependencyProperty ListenerProperty =
        DependencyProperty.RegisterAttached("Listener", typeof(PropertyChangedEventHandler), typeof(BrandMotion));

    private static readonly DependencyProperty AppliedProperty =
        DependencyProperty.RegisterAttached("Applied", typeof(AnimationClock[]), typeof(BrandMotion));

    /// <summary>
    /// The clocks that drive the element now, scale across, scale down and opacity (none when it is still). They are the real running clocks, not a record of what was asked: a
    /// clock that is no longer wanted is taken out of WPF's timing tree, so it does not go on ticking (at the frame rate of its timeline) for nobody.
    /// </summary>
    /// <param name="element">The element.</param>
    internal static AnimationClock[] Clocks(DependencyObject element) => element.GetValue(AppliedProperty) as AnimationClock[] ?? [];

    private static readonly DependencyProperty WatchedWindowProperty =
        DependencyProperty.RegisterAttached("WatchedWindow", typeof(Tuple<Window, EventHandler>), typeof(BrandMotion));

    private static readonly DependencyProperty SessionHandlerProperty =
        DependencyProperty.RegisterAttached("SessionHandler", typeof(SessionSwitchEventHandler), typeof(BrandMotion));

    private static readonly DependencyProperty AwayProperty =
        DependencyProperty.RegisterAttached("Away", typeof(bool), typeof(BrandMotion));

    /// <summary>For the tests: Windows says the session was locked, unlocked, disconnected or reconnected, as it does through <see cref="SystemEvents.SessionSwitch"/>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="reason">What happened.</param>
    internal static void SessionChanged(FrameworkElement element, SessionSwitchReason reason)
    {
        if (reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect) { element.SetValue(AwayProperty, true); }
        else if (reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect) { element.SetValue(AwayProperty, false); }
        else { return; }
        Update(element);
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) { return; }
        element.IsVisibleChanged -= OnVisible;
        element.Loaded -= OnLoaded;
        element.Unloaded -= OnUnloaded;
        if ((bool)e.NewValue)
        {
            element.IsVisibleChanged += OnVisible;
            element.Loaded += OnLoaded;
            element.Unloaded += OnUnloaded;
            if (element.IsLoaded) { Listen(element); }
        }
        else
        {
            Unlisten(element);
        }
        Update(element);
    }

    private static void OnVisible(object sender, DependencyPropertyChangedEventArgs e) => Update((FrameworkElement)sender);

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        FrameworkElement element = (FrameworkElement)sender;
        Unlisten(element);   // an element that was put into another window listens to the one it is in now
        Listen(element);
        Update(element);
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        FrameworkElement element = (FrameworkElement)sender;
        Unlisten(element);
        if (element.RenderTransform is ScaleTransform { IsFrozen: false } scale) { Stop(element, scale); }   // its window closed, or it left the window: its clocks are not left ticking
    }

    /// <summary>Follows Windows' animation settings while the element is on screen.</summary>
    private static void Listen(FrameworkElement element)
    {
        if (element.GetValue(ListenerProperty) is not null) { return; }
        if (Window.GetWindow(element) is { } window)
        {
            EventHandler minimised = (_, _) => Update(element);
            window.StateChanged += minimised;
            element.SetValue(WatchedWindowProperty, Tuple.Create(window, minimised));
        }
        WeakReference<FrameworkElement> weak = new(element);
        PropertyChangedEventHandler handler = (_, args) =>
        {
            if (MotionPreference.IsMotionSetting(args) && weak.TryGetTarget(out FrameworkElement? target))
            {
                _ = target.Dispatcher.InvokeAsync(() => Update(target));
            }
        };
        element.SetValue(ListenerProperty, handler);
        SystemParameters.StaticPropertyChanged += handler;
        // the session locked or disconnected: nobody can see it (raised on Windows' own thread, so it is passed to the element's)
        SessionSwitchEventHandler session = (_, args) =>
        {
            if (weak.TryGetTarget(out FrameworkElement? target)) { _ = target.Dispatcher.InvokeAsync(() => SessionChanged(target, args.Reason)); }
        };
        element.SetValue(SessionHandlerProperty, session);
        SystemEvents.SessionSwitch += session;
    }

    private static void Unlisten(FrameworkElement element)
    {
        if (element.GetValue(ListenerProperty) is not PropertyChangedEventHandler handler) { return; }
        SystemParameters.StaticPropertyChanged -= handler;
        element.ClearValue(ListenerProperty);
        if (element.GetValue(SessionHandlerProperty) is SessionSwitchEventHandler session)
        {
            SystemEvents.SessionSwitch -= session;
            element.ClearValue(SessionHandlerProperty);
        }
        element.ClearValue(AwayProperty);
        if (element.GetValue(WatchedWindowProperty) is Tuple<Window, EventHandler> watched)
        {
            watched.Item1.StateChanged -= watched.Item2;
            element.ClearValue(WatchedWindowProperty);
        }
    }

    /// <summary>
    /// Starts or stops the breath to match what the element and Windows ask for. It changes nothing while the answer is the same as it was (a window going from normal to
    /// maximised asks again): the breath carries on from where it is, and does not begin again with a jump.
    /// </summary>
    private static void Update(FrameworkElement element)
    {
        bool minimised = Window.GetWindow(element)?.WindowState == WindowState.Minimized;
        bool breathe = GetBreathe(element) && element.IsVisible && !minimised && !(bool)element.GetValue(AwayProperty) && !MotionPreference.PrefersStill();
        if (element.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
        {
            scale = new ScaleTransform(1, 1);
            element.RenderTransform = scale;
            element.RenderTransformOrigin = new Point(0.5, 0.5);
        }
        bool breathing = element.GetValue(AppliedProperty) is AnimationClock[];
        if (breathe == breathing && (!breathing || scale.HasAnimatedProperties)) { return; }
        Stop(element, scale);
        if (!breathe) { return; }
        AnimationClock[] clocks = [Cycle(1.0, Swell).CreateClock(), Cycle(1.0, Swell).CreateClock(), Cycle(1.0, Faint).CreateClock()];
        scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, clocks[0]);
        scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty, clocks[1]);
        element.ApplyAnimationClock(UIElement.OpacityProperty, clocks[2]);
        element.SetValue(AppliedProperty, clocks);
    }

    /// <summary>Back to the steady, full-strength drawing, and the clocks out of the timing tree.</summary>
    private static void Stop(FrameworkElement element, ScaleTransform scale)
    {
        scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, null);
        scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty, null);
        element.ApplyAnimationClock(UIElement.OpacityProperty, null);
        if (element.GetValue(AppliedProperty) is AnimationClock[] clocks)
        {
            foreach (AnimationClock clock in clocks) { clock.Controller?.Remove(); }
        }
        element.ClearValue(AppliedProperty);
    }

    /// <summary>One slow cycle from <paramref name="from"/> to <paramref name="to"/> and back, forever, drawn at <see cref="FramesPerSecond"/>.</summary>
    internal static DoubleAnimation Cycle(double from, double to)
    {
        DoubleAnimation animation = new(from, to, new Duration(TimeSpan.FromSeconds(HalfBreath)))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Timeline.SetDesiredFrameRate(animation, FramesPerSecond);
        return animation;
    }
}
