// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Sgc.Core;

namespace Sgc.Shell;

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
    /// <param name="appName">The app's name, which is the window's title (so the person knows whose window it is); the plain "Working" when omitted.</param>
    /// <param name="onFix">What the button for a refusal's fix does (the window closes first); without it a refusal shows no button.</param>
    /// <returns>What the run came to.</returns>
    public static async Task<ElevatedOutcome> RunAsync(Window? owner, Func<Action<ElevatedProgress>, CancellationToken, Task<ElevatedOutcome>> run, CancellationToken cancel, string? appName = null, Action<ElevatedFix>? onFix = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ProgressWindow? window = null;
        try
        {
            window = MakeWindow(appName);
            if (owner is { IsVisible: true }) { window.Owner = owner; }
            window.Show();
            ElevatedOutcome outcome = await run(p => window.Dispatcher.Invoke(() => window.Step(p)), cancel);
            if (outcome.Declined) { window.Close(); }
            else { window.End(outcome.Result, outcome.Fix, onFix); }
            return outcome;
        }
        catch (OperationCanceledException)
        {
            window?.Close();
            throw;
        }
        catch (Exception)
        {
            // never an unhandled exception from a button. A window that could not be made or shown (a resource that failed to load) means the run never started, so nothing was changed
            if (window is { IsVisible: true }) { window.End(new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true)); }
            else { window?.Close(); }
            return new ElevatedOutcome(new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true), Declined: false);
        }
    }

    /// <summary>Makes the progress window; a test swaps it for one that fails.</summary>
    internal static Func<string?, ProgressWindow> MakeWindow { get; set; } = name => string.IsNullOrWhiteSpace(name) ? new() : new(name);
}
