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
        bool asked = false;   // set the moment before the helper is asked to do anything: before that, nothing can have been changed
        ElevatedOutcome outcome;
        try
        {
            window = MakeWindow(appName);
            if (owner is { IsVisible: true }) { window.Owner = owner; }
            window.Show();
            asked = true;
            outcome = await run(p => window.Dispatcher.Invoke(() => window.Step(p)), cancel);
        }
        catch (OperationCanceledException)
        {
            window?.Close();
            throw;
        }
        catch (Exception)
        {
            // Never an unhandled exception from a button, and never a claim that is not known to be true. A window that could not be made or shown (a resource that failed to
            // load) means the helper was never asked, so nothing was changed. Once it was asked, a run that threw (the pipe broke, say) may have changed things: only "try again" is true.
            ElevatedResult result = asked ? new ElevatedResult(false, DidNotFinish, Undone: false) : new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true);
            ElevatedOutcome failed = new(result, Declined: false);
            if (window is { IsVisible: true }) { Finish(window, failed, onFix); }
            else { window?.Close(); }
            return failed;
        }
        // The run is over and its outcome is known: a window that then fails to show it changes nothing about what the run came to, so that outcome is what is handed back.
        if (outcome.Declined) { window.Close(); }
        else { Finish(window, outcome, onFix); }
        return outcome;
    }

    /// <summary>What a run that threw after the helper was asked says: not what was or was not changed, because that is not known.</summary>
    public const string DidNotFinish = "It did not finish. Try again; " + ElevatedRunner.TroubleshootingAdvice;

    private static void Finish(ProgressWindow window, ElevatedOutcome outcome, Action<ElevatedFix>? onFix)
    {
        try { ShowEnd(window, outcome, onFix); }
        catch (Exception)
        {
            // the window could not say how it ended: it is closed rather than left saying "working"
            try { window.Close(); }
            catch (InvalidOperationException) { /* already closing */ }
        }
    }

    /// <summary>Shows how a run ended on the progress window; a test swaps it for one that fails.</summary>
    internal static Action<ProgressWindow, ElevatedOutcome, Action<ElevatedFix>?> ShowEnd { get; set; } = (window, outcome, onFix) => window.End(outcome.Result, outcome.Fix, onFix);

    /// <summary>Makes the progress window; a test swaps it for one that fails.</summary>
    internal static Func<string?, ProgressWindow> MakeWindow { get; set; } = name => string.IsNullOrWhiteSpace(name) ? new() : new(name);
}
