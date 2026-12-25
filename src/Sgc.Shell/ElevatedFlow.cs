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
/// What an app does around one run of its elevated helper: shows the progress window, passes the helper's progress to it on the window's
/// thread, and ends it with what the run came to. A run the person declined at the approval prompt just closes it. Every window of the app
/// is held (<see cref="ModalOwner.Hold"/>) while it is open, so nothing under it can start a second run, and it cannot be closed itself
/// until the run has ended.
/// </summary>
public static class ElevatedFlow
{
    /// <summary>Runs <paramref name="run"/> with a progress window up. Call on the UI thread.</summary>
    /// <param name="owner">The window it belongs to, or null.</param>
    /// <param name="run">Does the run, calling the callback for each progress message (from any thread).</param>
    /// <param name="cancel">Cancelled when the app is closing.</param>
    /// <param name="appName">The app's name, which is the window's title; the plain "Working" when omitted.</param>
    /// <param name="onFix">What the button for a refusal's fix does (the window closes first); without it a refusal shows no
    /// button.</param>
    /// <param name="headlines">What the window ends with, naming the job ("Sharing has started", "Sharing did not start"); the plain "Done"
    /// and "It did not finish" when omitted.</param>
    /// <param name="picture">Makes the app's own picture for the window (<see cref="ProgressWindow.Picture"/>); none when omitted.</param>
    /// <returns>What the run came to, as soon as it has ended. The app's windows stay held until the person closes the progress
    /// window.</returns>
    public static async Task<ElevatedOutcome> RunAsync(Window? owner,
        Func<Action<ElevatedProgress>, CancellationToken, Task<ElevatedOutcome>> run, CancellationToken cancel, string? appName = null,
        Action<ElevatedFix>? onFix = null, ProgressHeadlines? headlines = null, Func<FrameworkElement>? picture = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ProgressWindow? window = null;
        IDisposable? held = null;
        bool asked = false;   // set the moment before the helper is asked to do anything: before that, nothing can have been changed
        ElevatedOutcome outcome;
        try
        {
            window = MakeWindow(appName);
            if (headlines is not null) { window.Headlines = headlines; }
            if (picture is not null) { window.Picture = picture(); }
            held = ModalOwner.Hold(owner);   // the window about to show is not visible yet, so it is not held with them
            IDisposable release = held;
            window.Closed += (_, _) => release.Dispose();   // however it closes, the app's windows come back
            if (owner is { IsVisible: true }) { window.Owner = owner; }
            window.HeldOpen = true;
            window.Show();
            asked = true;
            outcome = await run(p => window.Dispatcher.Invoke(() => window.Step(p)), cancel);
        }
        catch (OperationCanceledException)
        {
            CloseNow(window, held);
            throw;
        }
        catch (Exception)
        {
            // A window that could not be made or shown means the helper was never asked, so nothing was changed. Once it was asked, a run
            // that threw (the pipe broke, say) may have changed things: only "try again" is true.
            ElevatedResult result = asked
                ? new ElevatedResult(false, DidNotFinish, Undone: false)
                : new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true);
            ElevatedOutcome failed = new(result, Declined: false);
            if (window is { IsVisible: true }) { Finish(window, failed, onFix, held); }
            else { CloseNow(window, held); }
            return failed;
        }
        // a window that fails to show the outcome changes nothing about it, so it is still what is handed back
        if (outcome.Declined) { CloseNow(window, held); }
        else { Finish(window, outcome, onFix, held); }
        return outcome;
    }

    /// <summary>
    /// Closes the window from here (a run cancelled, declined or never started, or a window that could not show how it ended), and gives
    /// the app's windows back.
    /// </summary>
    private static void CloseNow(ProgressWindow? window, IDisposable? held)
    {
        try
        {
            if (window is not null)
            {
                window.HeldOpen = false;
                window.Close();
            }
        }
        catch (InvalidOperationException) { /* already closing */ }
        finally { held?.Dispose(); }   // a window never shown raises no Closed; giving back twice is harmless
    }

    /// <summary>
    /// What a run that threw after the helper was asked says: not what was or was not changed, because that is not known.
    /// </summary>
    public const string DidNotFinish = "It did not finish. Press the same button to try again; " + ElevatedRunner.TroubleshootingAdvice;

    private static void Finish(ProgressWindow window, ElevatedOutcome outcome, Action<ElevatedFix>? onFix, IDisposable? held)
    {
        try
        {
            ShowEnd(window, outcome, onFix);
            window.HeldOpen = false;   // it has ended: Close, Esc and the title bar close it now
        }
        catch (Exception)
        {
            CloseNow(window, held);   // the window could not say how it ended: it is closed rather than left saying "working"
        }
    }

    /// <summary>Shows how a run ended on the progress window; a test swaps it for one that fails.</summary>
    internal static Action<ProgressWindow, ElevatedOutcome, Action<ElevatedFix>?> ShowEnd { get; set; } = (window, outcome, onFix) =>
    {
        if (outcome.Headline is { } own) { window.Headlines = new(own, own); }
        window.End(outcome.Result, outcome.Fix, onFix, outcome.Note);
    };

    /// <summary>Makes the progress window; a test swaps it for one that fails.</summary>
    internal static Func<string?, ProgressWindow> MakeWindow { get; set; } = name => string.IsNullOrWhiteSpace(name) ? new() : new(name);
}
