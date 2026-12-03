// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Sgc.Shell.Design;

/// <summary>
/// The family's one continuous motion: a slow breath (a halo easing between two sizes and strengths over about five seconds), used only to say
/// "working". It stands still when Windows' animation effects are off, over Remote Desktop and without hardware drawing
/// (<see cref="MotionPreference.PrefersStill"/>), follows that setting while the window is open, and stops while the element is not shown or its
/// window is minimised (a minimised window still counts as shown to WPF). It draws <see cref="FramesPerSecond"/> frames a second: the breath is slow,
/// so more would only be spent for nothing.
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
        DependencyProperty.RegisterAttached("Applied", typeof(DoubleAnimation[]), typeof(BrandMotion));

    /// <summary>For the tests: the animations the element is running now (none when it is still).</summary>
    /// <param name="element">The element.</param>
    internal static DoubleAnimation[] Applied(DependencyObject element) => element.GetValue(AppliedProperty) as DoubleAnimation[] ?? [];

    private static readonly DependencyProperty WatchedWindowProperty =
        DependencyProperty.RegisterAttached("WatchedWindow", typeof(Tuple<Window, EventHandler>), typeof(BrandMotion));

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
        Listen(element);
        Update(element);
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e) => Unlisten((FrameworkElement)sender);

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
    }

    private static void Unlisten(FrameworkElement element)
    {
        if (element.GetValue(ListenerProperty) is not PropertyChangedEventHandler handler) { return; }
        SystemParameters.StaticPropertyChanged -= handler;
        element.ClearValue(ListenerProperty);
        if (element.GetValue(WatchedWindowProperty) is Tuple<Window, EventHandler> watched)
        {
            watched.Item1.StateChanged -= watched.Item2;
            element.ClearValue(WatchedWindowProperty);
        }
    }

    /// <summary>Starts or stops the breath to match what the element and Windows ask for.</summary>
    private static void Update(FrameworkElement element)
    {
        bool minimised = Window.GetWindow(element)?.WindowState == WindowState.Minimized;
        bool breathe = GetBreathe(element) && element.IsVisible && !minimised && !MotionPreference.PrefersStill();
        if (element.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
        {
            scale = new ScaleTransform(1, 1);
            element.RenderTransform = scale;
            element.RenderTransformOrigin = new Point(0.5, 0.5);
        }
        if (!breathe)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            element.BeginAnimation(UIElement.OpacityProperty, null);   // back to the steady, full-strength drawing
            element.ClearValue(AppliedProperty);
            return;
        }
        DoubleAnimation[] animations = [Cycle(1.0, Swell), Cycle(1.0, Swell), Cycle(1.0, Faint)];
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animations[0]);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animations[1]);
        element.BeginAnimation(UIElement.OpacityProperty, animations[2]);
        element.SetValue(AppliedProperty, animations);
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
