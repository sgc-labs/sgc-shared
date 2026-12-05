// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.ExceptionServices;

namespace Sgc.Core;

/// <summary>
/// Runs a call that may block and cannot be cancelled (a Windows lookup or a service manager that does not answer) with a time limit, so it
/// cannot hold the caller for good. A call that runs out of time is left running on its own thread; it is watched, so an error it throws
/// later is never an unobserved one.
/// </summary>
public static class TimeLimit
{
    /// <summary>Runs <paramref name="work"/> and waits up to <paramref name="within"/> for it.</summary>
    /// <param name="work">The call.</param>
    /// <param name="within">How long it has.</param>
    /// <param name="cancel">Stops the wait (not the call, which cannot be stopped).</param>
    /// <param name="result">What the call returned, when it finished in time.</param>
    /// <returns>True when the call finished in time; false when it did not.</returns>
    /// <exception cref="OperationCanceledException">The wait was cancelled; the call is left running, watched.</exception>
    /// <remarks>An exception the call throws in time is thrown again as itself, not wrapped.</remarks>
    public static bool TryRun<T>(Func<T> work, TimeSpan within, CancellationToken cancel, out T result)
    {
        ArgumentNullException.ThrowIfNull(work);
        Task<T> run = Task.Run(work, CancellationToken.None);
        bool done;
        try { done = run.Wait(within, cancel); }
        catch (AggregateException e) when (e.InnerException is not null) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); throw; }
        catch (OperationCanceledException) { Watch(run); throw; }
        if (!done)
        {
            Watch(run);
            result = default!;
            return false;
        }
        result = run.Result;
        return true;
    }

    private static void Watch(Task run) =>
        _ = run.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
}
