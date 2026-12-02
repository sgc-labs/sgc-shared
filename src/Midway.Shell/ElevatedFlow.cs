// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Midway.Core;

namespace Midway.Shell;

/// <summary>
/// What an app does around one run of its elevated helper: shows the progress window, passes the helper's progress to it on the
/// window's thread, and ends it with what the run came to. A run the person declined at the approval prompt just closes it.
/// </summary>
public static class ElevatedFlow
{
    /// <summary>Runs <paramref name="run"/> with a progress window up. Call on the UI thread.</summary>
    /// <param name="owner">The window it belongs to, or null.</param>
    /// <param name="run">Does the run, calling the callback for each progress message (from any thread).</param>
    /// <param name="cancel">Cancelled when the app is closing.</param>
    /// <returns>What the run came to.</returns>
    public static async Task<ElevatedOutcome> RunAsync(Window? owner, Func<Action<ElevatedProgress>, CancellationToken, Task<ElevatedOutcome>> run, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(run);
        ProgressWindow window = new();
        if (owner is { IsVisible: true }) { window.Owner = owner; }
        window.Show();
        try
        {
            ElevatedOutcome outcome = await run(p => window.Dispatcher.Invoke(() => window.Step(p)), cancel);
            if (outcome.Declined) { window.Close(); }
            else { window.End(outcome.Result); }
            return outcome;
        }
        catch (OperationCanceledException)
        {
            window.Close();
            throw;
        }
        catch (Exception)
        {
            window.End(new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true));   // never an unhandled exception from a button
            return new ElevatedOutcome(new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true), Declined: false);
        }
    }
}
