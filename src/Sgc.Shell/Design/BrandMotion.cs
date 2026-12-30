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
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;

namespace Sgc.Shell.Design;

/// <summary>Whether anybody can see a motion. A window covered by another still counts as seen: WPF does not report that.</summary>
public static partial class BrandMotion
{
    private static readonly List<(WeakReference<FrameworkElement> Element, Action Changed)> s_seen = [];

    /// <summary>
    /// Whether a motion on <paramref name="element"/> can be seen now: it is shown, its window is not minimised (WPF still counts that as
    /// shown), and the PC is neither locked nor disconnected. An app's own motion runs only while this is true and
    /// <see cref="MotionPreference.PrefersStill"/> is not.
    /// </summary>
    /// <param name="element">What moves, or its window.</param>
    public static bool IsSeen(FrameworkElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        WatchSession();
        return element.IsVisible && Window.GetWindow(element)?.WindowState != WindowState.Minimized && !Away;
    }

    /// <summary>
    /// Calls <paramref name="changed"/> on the element's thread whenever <see cref="IsSeen"/> may have changed, until disposed. The element
    /// must be in its window already.
    /// </summary>
    /// <param name="element">What moves, or its window.</param>
    /// <param name="changed">Asks <see cref="IsSeen"/> and starts or stops the motion.</param>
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
    private static bool s_watching;
    private static volatile bool s_locked;
    private static volatile bool s_disconnected;

    /// <summary>Each null when Windows cannot say.</summary>
    internal readonly record struct SessionNow(bool? Locked, bool? Disconnected);

    /// <summary>The tests swap it, so they do not depend on whether this PC is locked.</summary>
    internal static Func<SessionNow> SessionReader { get; set; } = ReadSession;

    /// <summary>
    /// The session is locked or disconnected. One answer for the whole app, so a motion that starts while the PC is locked stays still.
    /// </summary>
    internal static bool Away => s_locked || s_disconnected;

    /// <summary>
    /// Follows the session from the first time anyone asks, for the life of the app. The elements it tells are held weakly. What Windows
    /// cannot say counts as there.
    /// </summary>
    private static void WatchSession()
    {
        lock (s_session)
        {
            if (s_watching) { return; }
            s_watching = true;
            // with no context SystemEvents calls the handler on a thread of its own, so a report never waits on, or is lost with, the first
            // window's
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
        // On an unlock or reconnect Windows is also asked (outside the lock) about the other flag: if the end of a lock or disconnect was
        // never reported, every motion would stay still until restart.
        SessionNow? now = e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect
            or SessionSwitchReason.RemoteConnect
            ? SessionReader()
            : null;
        (FrameworkElement Element, Action Changed)[] tell;
        lock (s_session)
        {
            bool was = Away;
            switch (e.Reason)
            {
                case SessionSwitchReason.SessionLock:
                    s_locked = true;
                    break;
                case SessionSwitchReason.SessionUnlock:
                    (s_locked, s_disconnected) = (false, now?.Disconnected ?? s_disconnected);
                    break;
                case SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect:
                    s_disconnected = true;
                    break;
                // on a screen again, and locked until Windows says it is not
                case SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect:
                    (s_disconnected, s_locked) = (false, now?.Locked ?? s_locked);
                    break;
                default: return;   // someone logging on or off, a remote control session: not this one being seen or not
            }
            if (Away == was) { return; }
            _ = s_seen.RemoveAll(w => !w.Element.TryGetTarget(out _));
            tell = [.. s_seen.Select(w => (w.Element.TryGetTarget(out FrameworkElement? e) ? e : null, w.Changed))
                .Where(w => w.Item1 is not null)
                .Select(w => (w.Item1!, w.Changed))];
        }
        foreach ((FrameworkElement element, Action changed) in tell)
        {
            // each on its own thread
            if (!element.Dispatcher.HasShutdownStarted) { _ = element.Dispatcher.InvokeAsync(changed); }
        }
    }

    private static SessionNow ReadSession() => SessionRecord() is { } record ? FromRecord(record) : default;

    /// <summary>
    /// This session's <c>WTSINFOEXW</c> (<c>WTSQuerySessionInformation</c>, <c>WTSSessionInfoEx</c>), or null if unreadable.
    /// </summary>
    internal static byte[]? SessionRecord()
    {
        try
        {
            if (!NativeMethods.WTSQuerySessionInformationW(IntPtr.Zero, CurrentSession, SessionInfoEx, out IntPtr buffer, out int bytes))
            {
                return null;
            }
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
    /// Reads a <c>WTSINFOEXW</c>: <c>Level</c> (only 1 exists), then <c>SessionId</c> at 8 (the union holds 8-byte numbers),
    /// <c>SessionState</c> at 12 (4 is disconnected) and <c>SessionFlags</c> at 16 (0 locked, 1 unlocked, -1 unknown).
    /// </summary>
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

    /// <summary>Little-endian.</summary>
    private static int Int32At(byte[] record, int at) =>
        record[at] | (record[at + 1] << 8) | (record[at + 2] << 16) | (record[at + 3] << 24);

    /// <summary>For the tests: follows the session again from the start.</summary>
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
        internal static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int infoClass,
            out IntPtr buffer, out int bytes);

        [DllImport("wtsapi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern void WTSFreeMemory(IntPtr memory);
    }
}
