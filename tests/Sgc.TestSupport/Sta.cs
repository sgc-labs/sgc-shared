// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace Sgc.TestSupport;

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

    /// <summary>
    /// Work to do once, before the first body runs, wherever the first test happens to be: a test project sets it from its module
    /// initializer (which cannot run the work itself, because another thread cannot enter the project's code until the initializer returns).
    /// Later tests wait for it. If it fails, every test fails with its reason.
    /// </summary>
    public static Action? Prepare { get; set; }

    private static readonly object PrepareGate = new();
    private static bool _prepared;
    private static ExceptionDispatchInfo? _prepareFailure;

    private static void EnsurePrepared()
    {
        lock (PrepareGate)
        {
            if (!_prepared)
            {
                _prepared = true;
                try { Prepare?.Invoke(); }
                catch (Exception e) { _prepareFailure = ExceptionDispatchInfo.Capture(e); }
            }
            _prepareFailure?.Throw();
        }
    }

    /// <summary>
    /// Runs <paramref name="body"/> on a new single-threaded apartment, after the one-time <see cref="Prepare"/> work. The thread is one of a few made ahead
    /// (<see cref="StaSpares"/>), so that a test does not wait out the two seconds a new thread's first text box takes on the hidden desktop.
    /// </summary>
    public static void Run(Action body)
    {
        EnsurePrepared();
        StaSpares.Run(body, ExecutionContext.Capture());
    }

    /// <summary>What <see cref="Run"/> does without the one-time work, for that work's own use.</summary>
    public static void RunOnNewThread(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        var context = ExecutionContext.Capture();
        HiddenDesktop.RunThread(() =>
        {
            try
            {
                // only now: an apartment makes a window of its own, and a thread that has one cannot change desktops
                Thread.CurrentThread.SetApartmentState(ApartmentState.STA);
                if (context is null) { body(); } else { ExecutionContext.Run(context, _ => body(), null); }
            }
            catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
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
