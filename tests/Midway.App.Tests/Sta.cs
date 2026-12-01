// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace Midway.App.Tests;

/// <summary>WPF objects need a single-threaded apartment; xUnit's threads are not. Runs a test body on one.</summary>
internal static class Sta
{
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
    /// for at most two seconds: a storyboard's pause and resume take effect on the next tick.
    /// </summary>
    public static bool Until(Func<bool> done)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(2);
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
