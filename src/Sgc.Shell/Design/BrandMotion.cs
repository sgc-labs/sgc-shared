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
/// (<see cref="MotionPreference.PrefersStill"/>), follows that setting while the window is open, and stops while the element is not shown.
/// </summary>
public static class BrandMotion
{
    /// <summary>The time from the smallest to the largest of the halo, in seconds.</summary>
    public const double HalfBreath = 2.6;

    /// <summary>How much larger the halo gets: 6%.</summary>
    public const double Swell = 1.06;

    /// <summary>The halo's strength at its faintest (1 is full).</summary>
    public const double Faint = 0.55;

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
    }

    /// <summary>Starts or stops the breath to match what the element and Windows ask for.</summary>
    private static void Update(FrameworkElement element)
    {
        bool breathe = GetBreathe(element) && element.IsVisible && !MotionPreference.PrefersStill();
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
            return;
        }
        Duration half = new(TimeSpan.FromSeconds(HalfBreath));
        SineEase ease = new() { EasingMode = EasingMode.EaseInOut };
        DoubleAnimation Cycle(double from, double to) => new(from, to, half) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Cycle(1.0, Swell));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Cycle(1.0, Swell));
        element.BeginAnimation(UIElement.OpacityProperty, Cycle(1.0, Faint));
    }
}
