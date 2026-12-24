// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.ExceptionServices;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sgc.TestSupport;

/// <summary>
/// Threads for window tests that are made, and have waited out their first text box, before a test asks for one.
/// </summary>
/// <remarks>
/// Observed on the hidden desktop the tests run on (the desktop), cause not found: once a shown window has put the keyboard on a control
/// (seen with a text box, and with the confirmation window's button), the first <c>new TextBox()</c> on every new thread waits about two
/// seconds (nothing runs meanwhile, and eight threads started together all end after the same two seconds). On the desktop a person is
/// using it never waits. Every window test runs on a thread of its own, and the Settings window has five text boxes, so each test that
/// builds it paid that wait. With the threads made ahead, the whole Puddle Jumper test project went from 13 min 58 s to 4 min 18 s on the
/// machine it was measured on (859 tests). The wait is the thread's, not the test's, so a few threads are made ahead and wait out their
/// text box while the test before runs; a test then gets one that is ready. Everything else is as for a thread made on demand: a new
/// thread, never used before, on the hidden desktop and a single-threaded apartment, with a dispatcher of its own that is shut down when
/// the test ends. The only difference is that its dispatcher exists a little earlier. The spares are only made once the project's one-time
/// work (<see cref="Sta.Prepare"/>) is done, because that work is what reads the window types' XAML for the first time and must be the only
/// thing doing so. The text box is the one type the spares build, and a project's warm-up does not always build one, so the very first
/// spare is made and waited for alone before the others start: the first read of the text box's type is never concurrent.
/// </remarks>
internal static class StaSpares
{
    /// <summary>How many threads are being made or ready. Each takes two seconds to be ready, so with tests that last a tenth of a second
    /// this many tests start every two seconds.</summary>
    private const int Wanted = 16;

    private static readonly object Gate = new();
    private static readonly Queue<Spare> Waiting = new();
    private static bool _primed;

    /// <summary>Runs <paramref name="body"/> on a spare thread, as <see cref="Sta.RunOnNewThread"/> does on a new one.</summary>
    internal static void Run(Action body, ExecutionContext? context) => Take().Run(body, context);

    private static Spare Take()
    {
        lock (Gate)
        {
            if (!_primed)
            {
                // the first text box ever made in this process is read from one thread alone; the others start when it is done
                _primed = true;
                // as BrandTheme does: WPF reads it once, no later than the first text box
                AppContext.SetSwitch("Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering", false);
                var first = new Spare();
                first.WaitUntilReady();
                Waiting.Enqueue(first);
            }
            if (Waiting.Count == 0) { Waiting.Enqueue(new Spare()); }   // a test never waits for a thread that nobody asked for
            Spare oldest = Waiting.Dequeue();   // the oldest is the likeliest to be ready
            while (Waiting.Count < Wanted) { Waiting.Enqueue(new Spare()); }
            return oldest;
        }
    }

    /// <summary>One thread: started at once, ready when its text box is made, used once, ended.</summary>
    private sealed class Spare : IDisposable
    {
        private readonly ManualResetEventSlim _ready = new(false);
        private readonly ManualResetEventSlim _go = new(false);
        private readonly Thread _thread;
        private Action? _body;
        private ExecutionContext? _context;
        private ExceptionDispatchInfo? _failure;

        internal Spare()
        {
            // HiddenDesktop makes the thread itself and waits for it to end, so something has to wait:
            // a background thread of .NET's, which never keeps the test run alive
            _thread = new Thread(Start) { IsBackground = true, Name = "window test spare" };
            _thread.Start();
        }

        private void Start()
        {
            try { HiddenDesktop.RunThread(Work); }
            catch (Exception e)
            {
                _failure = ExceptionDispatchInfo.Capture(e);
                _ready.Set();
            }
        }

        private void Work()
        {
            try
            {
                // only now: an apartment makes a window of its own,
                // and a thread that has one cannot change desktops (as in Sta.RunOnNewThread)
                Thread.CurrentThread.SetApartmentState(ApartmentState.STA);
            }
            catch (Exception e)
            {
                _failure = ExceptionDispatchInfo.Capture(e);
                _ready.Set();
                return;
            }
            try { GC.KeepAlive(new TextBox()); }
            catch (Exception)
            {
                // only the waiting is wanted: a text box that cannot be made here is not reported here,
                // and the test that needs one fails with its own reason
            }
            _ready.Set();
            _go.Wait();
            try
            {
                if (_context is null) { _body!(); } else { ExecutionContext.Run(_context, _ => _body!(), null); }
            }
            catch (Exception e) { _failure = ExceptionDispatchInfo.Capture(e); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }

        internal void WaitUntilReady() => _ready.Wait();

        internal void Run(Action body, ExecutionContext? context)
        {
            _ready.Wait();
            if (_failure is null)
            {
                _body = body;
                _context = context;
                _go.Set();
            }
            _thread.Join();   // the thread has ended: nothing touches the events any more
            Dispose();
            _failure?.Throw();
        }

        public void Dispose()
        {
            _ready.Dispose();
            _go.Dispose();
        }
    }
}
