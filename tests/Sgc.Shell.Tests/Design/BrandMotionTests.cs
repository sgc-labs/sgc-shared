// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>When a motion can be seen, and that an app is told when that changes.</summary>
[Trait("Tier", "Window")]
public sealed class BrandMotionTests
{
    private static (Window Window, Border Mark) Shown()
    {
        Border mark = new() { Width = 40, Height = 40 };
        Window window = new()
        {
            Content = mark,
            Width = 200,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -5000,
            Top = -5000,
            ShowActivated = false
        };
        window.Show();
        window.UpdateLayout();
        return (window, mark);
    }

    // ---- the session locked or disconnected, through Windows' real subscription ----
    // These reach into Microsoft.Win32.SystemEvents' private members (s_handlers, s_onSessionSwitchEvent, RaiseEvent(object, object[]) and
    // SystemEventInvokeInfo._delegate) as they are in the Microsoft.WindowsDesktop.App 10.0 shared framework.
    // A later version that renames them makes these throw, not pass.

    /// <summary>Has Windows say <paramref name="now"/> of the session while <paramref name="body"/> runs, then puts back what it said
    /// before.</summary>
    private static void Saying(BrandMotion.SessionNow now, Action body)
    {
        Func<BrandMotion.SessionNow> was = BrandMotion.SessionReader;
        BrandMotion.SessionReader = () => now;
        try { body(); }
        finally { BrandMotion.SessionReader = was; }
    }

    private static object SessionSwitchKey() =>
        typeof(SystemEvents).GetField("s_onSessionSwitchEvent", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    /// <summary>The family's own handlers among those <see cref="SystemEvents.SessionSwitch"/> calls.</summary>
    private static int SessionSubscriptions()
    {
        object handlers = typeof(SystemEvents).GetField("s_handlers", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        if (((System.Collections.IDictionary)handlers)[SessionSwitchKey()] is not System.Collections.IList list) { return 0; }
        return list.Cast<object>()
            .Count(info => info.GetType()
                .GetField("_delegate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(info) is Delegate d
                && d.Method.DeclaringType == typeof(BrandMotion));
    }

    /// <summary>What SystemEvents does when Windows sends WM_WTSSESSION_CHANGE.</summary>
    private static void Switch(SessionSwitchReason reason)
    {
        MethodInfo raise = typeof(SystemEvents).GetMethod("RaiseEvent", BindingFlags.NonPublic | BindingFlags.Static,
            [typeof(object), typeof(object[])])!;
        _ = raise.Invoke(null, [SessionSwitchKey(), new object?[] { null, new SessionSwitchEventArgs(reason) }]);
    }

    /// <summary>Unlocked and connected again, whatever a test left.</summary>
    private static void Back()
    {
        Switch(SessionSwitchReason.SessionUnlock);
        Switch(SessionSwitchReason.ConsoleConnect);
    }

    [Fact]
    public void AnAppsOwnMotionIsToldWhenItCanBeSeenAndWhenItCannot() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 9: the About window's moving mark stops when the PC is locked, disconnected or the window minimised
        (Window window, Border mark) = Shown();
        int told = 0;
        IDisposable watch = BrandMotion.WatchSeen(window, () => told++);
        void Now(bool seen, string when)
        {
            Assert.True(Sta.Until(() => told > 0), "not told " + when);
            Assert.True(BrandMotion.IsSeen(mark) == seen, when);
            told = 0;
        }
        try
        {
            Assert.True(BrandMotion.IsSeen(mark));
            Assert.Equal(1, SessionSubscriptions());   // one for the whole app, however many watch
            Switch(SessionSwitchReason.SessionLock);
            Now(seen: false, "the PC was locked");
            Switch(SessionSwitchReason.SessionLogon);   // another person logging on is not the unlock
            Assert.False(Sta.Until(() => told > 0, TimeSpan.FromMilliseconds(300)), "told of someone else logging on");
            Assert.False(BrandMotion.IsSeen(mark));
            Switch(SessionSwitchReason.SessionUnlock);
            Now(seen: true, "the PC was unlocked");
            Switch(SessionSwitchReason.RemoteDisconnect);
            Now(seen: false, "Remote Desktop has gone");
            Switch(SessionSwitchReason.RemoteConnect);
            Now(seen: true, "Remote Desktop is back");
            window.WindowState = WindowState.Minimized;
            Assert.True(window.IsVisible, "WPF still calls a minimised window visible: this is the case that needs its own check");
            Now(seen: false, "the window was minimised");
            window.WindowState = WindowState.Normal;
            Now(seen: true, "the window was restored");
            window.Hide();
            Now(seen: false, "the window was hidden");
            window.Show();
            Now(seen: true, "the window was shown");
            watch.Dispose();
            told = 0;
            Switch(SessionSwitchReason.SessionLock);
            window.Hide();
            Assert.False(Sta.Until(() => told > 0, TimeSpan.FromMilliseconds(300)), "told after it stopped watching");
        }
        finally
        {
            watch.Dispose();
            Back();
            window.Close();
        }
    });

    [Fact]
    public void AReconnectIsNoUnlockAndAnUnlockIsNoReconnect() => Sta.Run(() =>
    {
        (Window window, Border mark) = Shown();
        try
        {
            Assert.True(BrandMotion.IsSeen(mark));
            Switch(SessionSwitchReason.SessionLock);
            // the screen is switched away and back (fast user switching, or a console reconnect):
            // connected again, and Windows says it is still locked
            Saying(new(true, false), () =>
            {
                Switch(SessionSwitchReason.ConsoleDisconnect);
                Switch(SessionSwitchReason.ConsoleConnect);
                Switch(SessionSwitchReason.RemoteConnect);
                Assert.False(BrandMotion.IsSeen(mark), "a reconnect without an unlock counts as seen");
            });
            Switch(SessionSwitchReason.SessionUnlock);
            Assert.True(BrandMotion.IsSeen(mark));
            // and the other way round: unlocked is not enough while nobody is connected
            Saying(new(false, true), () =>
            {
                Switch(SessionSwitchReason.ConsoleDisconnect);
                Switch(SessionSwitchReason.SessionUnlock);
                Assert.False(BrandMotion.IsSeen(mark), "seen with nobody connected");
            });
            Switch(SessionSwitchReason.ConsoleConnect);
            Assert.True(BrandMotion.IsSeen(mark));
        }
        finally
        {
            Back();
            window.Close();
        }
    });

    [Fact]
    public void AWayBackThatWindowsNeverReportedIsFoundTheNextTimeTheSessionComesBackAnotherWay() => Sta.Run(() =>
    {
        (Window window, Border mark) = Shown();
        try
        {
            Assert.True(BrandMotion.IsSeen(mark));
            // locked, and the unlock is never reported: a screen connected again asks Windows, which says it is unlocked
            Switch(SessionSwitchReason.SessionLock);
            Assert.False(BrandMotion.IsSeen(mark));
            Switch(SessionSwitchReason.RemoteConnect);   // Windows now says unlocked and connected (the tests' reader)
            Assert.True(BrandMotion.IsSeen(mark), "a lock whose unlock was missed lasts for good");
            // disconnected, and the reconnect is never reported: the unlock asks Windows, which says it is connected
            Switch(SessionSwitchReason.ConsoleDisconnect);
            Assert.False(BrandMotion.IsSeen(mark));
            Switch(SessionSwitchReason.SessionUnlock);
            Assert.True(BrandMotion.IsSeen(mark), "a disconnect whose reconnect was missed lasts for good");
            // and Windows that cannot say leaves things as the reports had them
            Switch(SessionSwitchReason.ConsoleDisconnect);
            Saying(default, () => Switch(SessionSwitchReason.SessionUnlock));
            Assert.False(BrandMotion.IsSeen(mark), "Windows not answering was taken as connected");
        }
        finally
        {
            Back();
            window.Close();
        }
    });

    [Fact]
    public void APcThatWasAwayBeforeTheAppStartedCountsAsAway() => Sta.Run(() =>
    {
        Func<BrandMotion.SessionNow> was = BrandMotion.SessionReader;
        (Window window, Border mark) = Shown();
        try
        {
            // the app starts following the session while it is locked (started, or updated and started again,
            // with nobody at the PC): Windows is asked
            BrandMotion.SessionReader = () => new(true, false);
            BrandMotion.WatchSessionAgain();
            Assert.Equal(1, SessionSubscriptions());
            Assert.False(BrandMotion.IsSeen(mark), "seen on a PC that was locked before the start");
            BrandMotion.SessionReader = () => new(false, false);
            Switch(SessionSwitchReason.SessionUnlock);
            Assert.True(BrandMotion.IsSeen(mark));
            // or unlocked but disconnected (a Remote Desktop that was closed without signing out,
            // and the app updated and started again in it)
            BrandMotion.SessionReader = () => new(false, true);
            BrandMotion.WatchSessionAgain();
            Assert.False(BrandMotion.IsSeen(mark), "seen in a session that was disconnected before the start");
            Switch(SessionSwitchReason.RemoteConnect);
            Assert.True(BrandMotion.IsSeen(mark));
            // Windows cannot say: taken as unlocked and connected, so the motion is not lost for good
            BrandMotion.SessionReader = () => default;
            BrandMotion.WatchSessionAgain();
            Assert.True(BrandMotion.IsSeen(mark));
        }
        finally
        {
            window.Close();
            BrandMotion.SessionReader = was;
            BrandMotion.WatchSessionAgain();
            Back();
        }
    });

    /// <summary>A <c>WTSINFOEXW</c> record as Windows lays it out:
    /// Level, 4 bytes of padding, then SessionId, SessionState and SessionFlags.</summary>
    private static byte[] Record(int level, int session, int state, int flags, int length = 232)
    {
        byte[] record = new byte[232];
        Span<byte> r = record;
        BinaryPrimitives.WriteInt32LittleEndian(r, level);
        BinaryPrimitives.WriteInt32LittleEndian(r[8..], session);
        BinaryPrimitives.WriteInt32LittleEndian(r[12..], state);
        BinaryPrimitives.WriteInt32LittleEndian(r[16..], flags);
        return record[..length];   // a shorter one is cut off, as a record that ends early would be
    }

    [Theory]
    // active (0) and unlocked (1): the two numbers differ from what the other field would give, so a field read at the wrong place shows
    [InlineData(0, 1, false, false)]
    [InlineData(0, 0, true, false)]     // active and locked (the lock screen on the console)
    [InlineData(4, 1, false, true)]     // disconnected and unlocked
    [InlineData(4, 0, true, true)]      // disconnected and locked
    [InlineData(1, -1, null, false)]    // connected, lock state unknown (Windows' own "cannot say")
    [InlineData(-3, 7, null, null)]     // numbers Windows does not use
    public void TheSessionRecordIsReadAtWindowsOwnPlaces(int state, int flags, bool? locked, bool? disconnected)
    {
        BrandMotion.SessionNow now = BrandMotion.FromRecord(Record(1, 5, state, flags));
        Assert.Equal(locked, now.Locked);
        Assert.Equal(disconnected, now.Disconnected);
        Assert.Equal(default, BrandMotion.FromRecord(Record(2, 5, state, flags)));      // a level this does not know
        Assert.Equal(default, BrandMotion.FromRecord(Record(1, 5, state, flags, 19)));  // too short to hold the flags
    }

    [Fact]
    public void TheSessionIsReportedOnSystemEventsOwnThreadNotSentToTheThreadOfTheFirstWindowThatAsked() => Sta.Run(() =>
    {
        // following starts as it does in the app: the first question comes on a window's thread while its dispatcher runs,
        // so that thread's context is the current one
        SynchronizationContext? was = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
        try
        {
            BrandMotion.WatchSessionAgain();
            // and is left as it was
            Assert.IsType<System.Windows.Threading.DispatcherSynchronizationContext>(SynchronizationContext.Current);
            // SystemEvents' hidden window gets the session messages on its own thread, not a window's thread.
            // WindowsDesktop.App 10.0 makes that thread even for an STA subscriber.
            Thread events = Assert.IsType<Thread>(typeof(SystemEvents).GetField("s_windowThread",
                BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null));
            Assert.True(events.IsAlive);
            Assert.NotSame(Thread.CurrentThread, events);
            // The handler was subscribed with no window's context, so SystemEvents keeps a plain one
            // and runs the handler on its own thread, not the subscriber's thread, which may have ended.
            object handlers = typeof(SystemEvents).GetField("s_handlers", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            object info = Assert.Single(
                ((System.Collections.IList)((System.Collections.IDictionary)handlers)[SessionSwitchKey()]!).Cast<object>(),
                i => i.GetType().GetField("_delegate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(i) is Delegate d
                    && d.Method.DeclaringType == typeof(BrandMotion));
            object? context = info.GetType().GetField("_syncContext", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(info);
            Assert.True(context is null || context.GetType() == typeof(SynchronizationContext),
                $"the session reports are sent through {context?.GetType().Name}");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(was);
            BrandMotion.WatchSessionAgain();
        }
    });

    [Fact]
    public void WindowsCanBeAskedAboutThisSessionAndItsRecordIsThisSessions() => Sta.Run(() =>
    {
        // the real question, as the app asks it when it starts: it does not throw, and on a PC someone is signed in to it has an answer
        byte[]? record = BrandMotion.SessionRecord();
        if (Environment.GetEnvironmentVariable("CI") is not null && record is null) { return; }
        Assert.NotNull(record);
        ReadOnlySpan<byte> r = record;
        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(r));                                                  // level 1
        // the fields are where they are read: this one is this session's number
        Assert.Equal(System.Diagnostics.Process.GetCurrentProcess().SessionId, BinaryPrimitives.ReadInt32LittleEndian(r[8..]));
        // a WTS_CONNECTSTATE_CLASS
        Assert.InRange(BinaryPrimitives.ReadInt32LittleEndian(r[12..]), 0, 9);
        BrandMotion.SessionNow now = BrandMotion.FromRecord(record);
        Assert.NotNull(now.Locked);
        Assert.NotNull(now.Disconnected);
        // a session whose input desktop this process can open is one someone is at:
        // not locked, not disconnected (a locked PC's input desktop is Windows' own, closed to it)
        IntPtr desktop = NativeMethods.OpenInputDesktop(0, false, 0x0001 /* DESKTOP_READOBJECTS */);
        if (desktop != IntPtr.Zero)
        {
            _ = NativeMethods.CloseDesktop(desktop);
            Assert.Equal(new BrandMotion.SessionNow(false, false), now);
        }
    });

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr OpenInputDesktop(int flags, [MarshalAs(UnmanagedType.Bool)] bool inherit, int access);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseDesktop(IntPtr desktop);
    }

}
