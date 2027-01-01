// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Media;
using System.Windows.Threading;

namespace Sgc.TestSupport;

/// <summary>
/// Keeps WPF's drawing engine running until the test process ends. WPF takes it down when the last thread that draws ends, which here
/// can come after any window test, and a test run crashed inside that step (MilCompositionEngine_DeinitializePartitionManager).
/// </summary>
public static class DrawingEngine
{
    private static readonly Lazy<Dispatcher> Keeper = new(Start);

    /// <summary>The thread that keeps the engine; it is started on the first call and never draws.</summary>
    public static Dispatcher Hold() => Keeper.Value;

    private static Dispatcher Start()
    {
        TaskCompletionSource<Dispatcher> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        // a background thread of .NET's waits for the one Windows makes, so the process can end
        new Thread(() =>
        {
            try { HiddenDesktop.RunThread(() => Keep(ready)); }
            catch (Exception e) { _ = ready.TrySetException(e); }
        })
        { IsBackground = true, Name = "drawing engine keeper" }.Start();
        return ready.Task.GetAwaiter().GetResult();
    }

    private static void Keep(TaskCompletionSource<Dispatcher> ready)
    {
        Thread.CurrentThread.SetApartmentState(ApartmentState.STA);
        _ = RenderCapability.Tier;   // asking for it makes this thread one of those WPF counts
        ready.SetResult(Dispatcher.CurrentDispatcher);
        Dispatcher.Run();   // WPF gave the thread a window, and Windows waits for an answer from every window
    }
}
