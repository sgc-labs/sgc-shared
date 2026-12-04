// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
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

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) { return; }
        WatchSession();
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
        Unlisten(element);   // an element that was put into another window listens to the one it is in now (WPF tells it Unloaded first, so this is only a guard)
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
        lock (s_session) { s_listening.Add(weak); }   // told when the session is locked or unlocked
    }

    private static void Unlisten(FrameworkElement element)
    {
        if (element.GetValue(ListenerProperty) is not PropertyChangedEventHandler handler) { return; }
        SystemParameters.StaticPropertyChanged -= handler;
        element.ClearValue(ListenerProperty);
        lock (s_session) { _ = s_listening.RemoveAll(w => !w.TryGetTarget(out FrameworkElement? e) || ReferenceEquals(e, element)); }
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
        bool breathe = GetBreathe(element) && element.IsVisible && !minimised && !Away && !MotionPreference.PrefersStill();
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

    // ---- whether anyone can see it: the session locked or disconnected (#272) ----

    private static readonly Lock s_session = new();
    private static readonly List<WeakReference<FrameworkElement>> s_listening = [];
    private static bool s_watching;
    private static volatile bool s_locked;
    private static volatile bool s_disconnected;

    /// <summary>What reads whether this session is locked now: true, false, or null when Windows cannot say (the tests swap it, so they never depend on whether this PC is locked).</summary>
    internal static Func<bool?> LockedReader { get; set; } = ReadLocked;

    /// <summary>
    /// True while the session is locked or disconnected, so nobody can see the breath. It is one answer for the whole app, not one per element: an element that
    /// starts to breathe while the PC is locked (its window's status turned good, it was put back in a window) asks it and stays still.
    /// </summary>
    internal static bool Away => s_locked || s_disconnected;

    /// <summary>How many elements are told when the session is locked or unlocked (for the tests, which check that an element that leaves is not kept).</summary>
    internal static int SessionListeners
    {
        get { lock (s_session) { return Live().Length; } }
    }

    /// <summary>
    /// Starts following the session, once for the life of the app, the first time any element is asked to breathe or not: from then on every lock, unlock, disconnect and
    /// reconnect is known, whether or not something breathes at the time, so the answer is right when something starts. What it holds is two flags; the elements
    /// it tells are held weakly. Before it starts, Windows is asked whether the session is locked now.
    /// </summary>
    private static void WatchSession()
    {
        lock (s_session)
        {
            if (s_watching) { return; }
            s_watching = true;
            SynchronizationContext? context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);   // run where Windows reports it, not sent to whichever window's thread came first (that thread may end before the app does)
            try { SystemEvents.SessionSwitch += OnSessionSwitch; }
            finally { SynchronizationContext.SetSynchronizationContext(context); }
            s_locked = LockedReader() ?? false;   // read after listening, so a lock that comes between the two is not lost
        }
    }

    private static void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        FrameworkElement[] tell;
        lock (s_session)
        {
            bool was = Away;
            switch (e.Reason)
            {
                case SessionSwitchReason.SessionLock: s_locked = true; break;
                case SessionSwitchReason.SessionUnlock: s_locked = false; break;
                case SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect: s_disconnected = true; break;
                case SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect: s_disconnected = false; break;   // back on a screen, but locked until it is unlocked
                default: return;   // someone logging on or off, a remote control session: not this one being seen or not
            }
            if (Away == was) { return; }
            tell = Live();
        }
        foreach (FrameworkElement element in tell)
        {
            if (!element.Dispatcher.HasShutdownStarted) { _ = element.Dispatcher.InvokeAsync(() => Update(element)); }   // each on its own thread
        }
    }

    /// <summary>The elements that are told now (call with <see cref="s_session"/> held); those that have gone are dropped.</summary>
    private static FrameworkElement[] Live()
    {
        List<FrameworkElement> live = [];
        _ = s_listening.RemoveAll(w => !w.TryGetTarget(out FrameworkElement? e));
        foreach (WeakReference<FrameworkElement> w in s_listening)
        {
            if (w.TryGetTarget(out FrameworkElement? e)) { live.Add(e); }
        }
        return [.. live];
    }

    /// <summary>Asks Windows whether this session is locked now (<c>WTSQuerySessionInformation</c>, <c>WTSSessionInfoEx</c>); null when it cannot say.</summary>
    private static bool? ReadLocked()
    {
        try
        {
            if (!NativeMethods.WTSQuerySessionInformationW(IntPtr.Zero, CurrentSession, SessionInfoEx, out IntPtr buffer, out int bytes)) { return null; }
            try
            {
                // WTSINFOEXW: Level (1), then at offset 8 (the union holds 8-byte numbers) SessionId, SessionState and SessionFlags
                if (buffer == IntPtr.Zero || bytes < 20 || Marshal.ReadInt32(buffer) != 1) { return null; }
                return Marshal.ReadInt32(buffer, 16) switch
                {
                    SessionStateLock => true,
                    SessionStateUnlock => false,
                    _ => null,
                };
            }
            finally { NativeMethods.WTSFreeMemory(buffer); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>For the tests: what Windows says of this session now, as <see cref="LockedReader"/> reads it on a real PC.</summary>
    internal static bool? ReadLockedFromWindows() => ReadLocked();

    /// <summary>For the tests: lets go of the session and follows it again from the start, as when the app starts, so what is read first can be tested.</summary>
    internal static void WatchSessionAgain()
    {
        lock (s_session)
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            (s_watching, s_locked, s_disconnected) = (false, false, false);
        }
        WatchSession();
    }

    private const int CurrentSession = -1;
    private const int SessionInfoEx = 25;
    private const int SessionStateLock = 0;
    private const int SessionStateUnlock = 1;

    private static class NativeMethods
    {
        [DllImport("wtsapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

        [DllImport("wtsapi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern void WTSFreeMemory(IntPtr memory);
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
