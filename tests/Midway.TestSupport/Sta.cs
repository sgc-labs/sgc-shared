// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace Midway.TestSupport;

/// <summary>WPF objects need a single-threaded apartment; xUnit's threads are not. Runs a test body on one.</summary>
public static class Sta
{
    /// <summary>
    /// Makes continuations of <c>await</c> come back to this thread's dispatcher, as they do in the running app. Without it a
    /// test that awaits resumes on a pool thread and touches a window from the wrong thread (the test host then crashes).
    /// Call it at the start of a test body run by <see cref="Run"/>.
    /// </summary>
    public static void UseDispatcherContext() =>
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

    public static void Run(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        var t = new Thread(() =>
        {
            try { body(); }
            catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        failure?.Throw();
    }

    /// <summary>
    /// Lets the dispatcher run (and WPF's animation clock tick) until <paramref name="done"/> holds,
    /// for at most <paramref name="timeout"/> (15 seconds by default: a loaded CI runner can take several to finish work on the thread pool,
    /// and a wait that succeeds returns at once). A test that expects the condition NOT to hold passes a short timeout.
    /// </summary>
    public static bool Until(Func<bool> done, TimeSpan? timeout = null)
    {
        DateTime end = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (!done())
        {
            if (DateTime.UtcNow > end) { return false; }
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
        return true;
    }
}
