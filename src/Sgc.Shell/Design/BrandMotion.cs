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
public static partial class BrandMotion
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

    // ---- whether anyone can see it: the session locked or disconnected (sgc-labs/Chappaai#272) ----

    private static readonly List<(WeakReference<FrameworkElement> Element, Action Changed)> s_seen = [];

    /// <summary>
    /// Whether a motion on <paramref name="element"/> can be seen now: it is shown, its window is not minimised, and the PC is neither locked nor disconnected. A motion an
    /// app draws of its own (the About window's mark, DESIGN_SYSTEM section 9) moves only while this is true and Windows' animation settings allow it
    /// (<see cref="MotionPreference.PrefersStill"/>), the same as the breath (sgc-labs/sgc-shared#49).
    /// </summary>
    /// <param name="element">The element that moves, or its window.</param>
    public static bool IsSeen(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        WatchSession();
        return element.IsVisible && Window.GetWindow(element)?.WindowState != WindowState.Minimized && !Away;
    }

    /// <summary>
    /// Calls <paramref name="changed"/> on the element's thread whenever <see cref="IsSeen"/> may have changed (the element shown or hidden, its window minimised or
    /// restored, the PC locked, unlocked, disconnected or connected again), until the returned object is disposed. The element must be in its window already.
    /// </summary>
    /// <param name="element">The element that moves, or its window.</param>
    /// <param name="changed">What to do then: ask <see cref="IsSeen"/> and start or stop.</param>
    public static IDisposable WatchSeen(FrameworkElement element, Action changed)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(changed);
        WatchSession();
        DependencyPropertyChangedEventHandler shown = (_, _) => changed();
        EventHandler state = (_, _) => changed();
        Window? window = Window.GetWindow(element);
        element.IsVisibleChanged += shown;
        if (window is not null) { window.StateChanged += state; }
        (WeakReference<FrameworkElement>, Action) entry = (new WeakReference<FrameworkElement>(element), changed);
        lock (s_session) { s_seen.Add(entry); }
        return new Undo(() =>
        {
            element.IsVisibleChanged -= shown;
            if (window is not null) { window.StateChanged -= state; }
            lock (s_session) { _ = s_seen.Remove(entry); }
        });
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        private Action? _undo = undo;

        public void Dispose() => Interlocked.Exchange(ref _undo, null)?.Invoke();
    }

    private static readonly Lock s_session = new();
    private static readonly List<WeakReference<FrameworkElement>> s_listening = [];
    private static bool s_watching;
    private static volatile bool s_locked;
    private static volatile bool s_disconnected;

    /// <summary>What Windows says of this session now: whether it is locked, and whether it is disconnected (no screen shows it); each null when Windows cannot say.</summary>
    /// <param name="Locked">True while locked.</param>
    /// <param name="Disconnected">True while disconnected.</param>
    internal readonly record struct SessionNow(bool? Locked, bool? Disconnected);

    /// <summary>What reads the session's state from Windows (the tests swap it, so they never depend on whether this PC is locked or someone is connected to it).</summary>
    internal static Func<SessionNow> SessionReader { get; set; } = ReadSession;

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
    /// it tells are held weakly. Before it starts, Windows is asked whether the session is locked or disconnected now; what it cannot say counts as there.
    /// </summary>
    private static void WatchSession()
    {
        lock (s_session)
        {
            if (s_watching) { return; }
            s_watching = true;
            // SystemEvents receives Windows' session messages on a hidden window on a thread of its own (the WindowsDesktop.App 10.0 one makes that thread even for an STA
            // subscriber; a test checks it) and remembers each subscriber's context: a window thread's sends each report to that thread. Subscribed with none, SystemEvents
            // keeps a plain one, which calls the handler on SystemEvents' thread, so a report never waits on, or is lost with, the thread of whichever window breathed first
            // (in the tests, a thread that ends with its test). The handler only sets two flags and asks each element's own dispatcher to look again.
            SynchronizationContext? context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try { SystemEvents.SessionSwitch += OnSessionSwitch; }
            finally { SynchronizationContext.SetSynchronizationContext(context); }
            SessionNow now = SessionReader();   // read after listening, so a lock that comes between the two is not lost
            (s_locked, s_disconnected) = (now.Locked ?? false, now.Disconnected ?? false);
        }
    }

    private static void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        // Coming back (an unlock, or a screen connected again): Windows is asked about the other half too, outside the lock, so a lock or disconnect whose way back was never
        // reported (seen nowhere, but nothing promises it) does not leave every breath in the app still until it restarts. What Windows cannot say leaves the flag as it is.
        SessionNow? now = e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect ? SessionReader() : null;
        FrameworkElement[] tell;
        (FrameworkElement Element, Action Changed)[] others;
        lock (s_session)
        {
            bool was = Away;
            switch (e.Reason)
            {
                case SessionSwitchReason.SessionLock: s_locked = true; break;
                case SessionSwitchReason.SessionUnlock: (s_locked, s_disconnected) = (false, now?.Disconnected ?? s_disconnected); break;
                case SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect: s_disconnected = true; break;
                case SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect: (s_disconnected, s_locked) = (false, now?.Locked ?? s_locked); break;   // on a screen again, and locked until Windows says it is not
                default: return;   // someone logging on or off, a remote control session: not this one being seen or not
            }
            if (Away == was) { return; }
            tell = Live();
            _ = s_seen.RemoveAll(w => !w.Element.TryGetTarget(out _));
            others = [.. s_seen.Select(w => (w.Element.TryGetTarget(out FrameworkElement? e) ? e : null, w.Changed)).Where(w => w.Item1 is not null).Select(w => (w.Item1!, w.Changed))];
        }
        foreach (FrameworkElement element in tell)
        {
            if (!element.Dispatcher.HasShutdownStarted) { _ = element.Dispatcher.InvokeAsync(() => Update(element)); }   // each on its own thread
        }
        foreach ((FrameworkElement element, Action changed) in others)
        {
            if (!element.Dispatcher.HasShutdownStarted) { _ = element.Dispatcher.InvokeAsync(changed); }   // an app's own motion (IsSeen, WatchSeen)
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

    /// <summary>Asks Windows about this session now; both halves null when it cannot say.</summary>
    private static SessionNow ReadSession() => SessionRecord() is { } record ? FromRecord(record) : default;

    /// <summary>
    /// This session's <c>WTSINFOEXW</c> record as Windows gives it (<c>WTSQuerySessionInformation</c>, <c>WTSSessionInfoEx</c>), or null when it cannot be read. Internal so the
    /// tests can check the record against what else is known of this session (its number).
    /// </summary>
    internal static byte[]? SessionRecord()
    {
        try
        {
            if (!NativeMethods.WTSQuerySessionInformationW(IntPtr.Zero, CurrentSession, SessionInfoEx, out IntPtr buffer, out int bytes)) { return null; }
            try
            {
                if (buffer == IntPtr.Zero || bytes is < RecordLength or > 4096) { return null; }
                byte[] record = new byte[bytes];
                Marshal.Copy(buffer, record, 0, bytes);
                return record;
            }
            finally { NativeMethods.WTSFreeMemory(buffer); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a <c>WTSINFOEXW</c> record: <c>Level</c> (1 is the only one), then the level 1 fields at offset 8 (the union holds 8-byte numbers, so it starts on an 8-byte
    /// boundary): <c>SessionId</c> at 8, <c>SessionState</c> at 12 (a <c>WTS_CONNECTSTATE_CLASS</c>, 4 is disconnected) and <c>SessionFlags</c> at 16 (0 locked, 1 unlocked,
    /// -1 unknown). Anything else is "cannot say".
    /// </summary>
    /// <param name="record">The record's bytes.</param>
    internal static SessionNow FromRecord(byte[] record)
    {
        if (record.Length < RecordLength || Int32At(record, 0) != 1) { return default; }
        int state = Int32At(record, StateOffset);
        int flags = Int32At(record, FlagsOffset);
        bool? locked = flags switch
        {
            SessionFlagLocked => true,
            SessionFlagUnlocked => false,
            _ => null,
        };
        bool? disconnected = state is >= StateActive and <= StateInit ? state == StateDisconnected : null;
        return new SessionNow(locked, disconnected);
    }

    /// <summary>The 32-bit number at <paramref name="at"/>, least significant byte first, as Windows writes it (the same on .NET 11 and .NET Framework 4.8, issue #60).</summary>
    private static int Int32At(byte[] record, int at) => record[at] | (record[at + 1] << 8) | (record[at + 2] << 16) | (record[at + 3] << 24);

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
    private const int StateOffset = 12;
    private const int FlagsOffset = 16;
    private const int RecordLength = FlagsOffset + sizeof(int);
    private const int SessionFlagLocked = 0;
    private const int SessionFlagUnlocked = 1;
    private const int StateActive = 0;
    private const int StateDisconnected = 4;
    private const int StateInit = 9;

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
