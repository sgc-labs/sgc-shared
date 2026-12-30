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
using System.Diagnostics;
using System.Text.Json;

namespace Sgc.Core;

/// <summary>One step of an elevated operation: what to say, how to do it, and how to put it back.</summary>
/// <param name="Say">One plain sentence for the progress window (no path, name or error code).</param>
/// <param name="Do">Does the step.</param>
/// <param name="Undo">Puts the step back; null when there is nothing to undo. Also run for a step that failed part-way.</param>
/// <param name="Irreversible">Removes something that cannot be put back: if the run fails after it started, the result says to run it
/// again.</param>
/// <param name="Checks">Only looks: if it fails, the result says so and that nothing was changed.</param>
/// <param name="Kept">Asked once a run has failed and been undone: whether this step changed something that stays, such as permissions that
/// were too open.</param>
/// <param name="GoesOn">The steps after it are done even if it fails. It and all after it must be irreversible, and no step of the plan may
/// have an undo.</param>
public sealed record ElevatedStep(string Say, Func<CancellationToken, Task> Do, Func<CancellationToken, Task>? Undo = null,
    bool Irreversible = false, bool Checks = false, Func<bool>? Kept = null, bool GoesOn = false);

/// <summary>
/// A step's service was told to stop, and its program could not be ended. When everything that can be undone was, the person is told to
/// restart Windows (<see cref="ElevatedRunner.DidNotClose"/>).
/// </summary>
public sealed class ElevatedNotClosedException() : InvalidOperationException("The service's program did not close.");

/// <summary>An operation the elevated helper does (an entry on its allowlist): its name and, for a request, its steps.</summary>
public interface IElevatedOperation
{
    /// <summary>The name on the allowlist (lowercase letters, digits, hyphens).</summary>
    string Name { get; }

    /// <summary>
    /// The steps for these arguments, in order. Throws <see cref="ArgumentException"/> when an argument is missing or out of range; nothing
    /// has been changed then.
    /// </summary>
    IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args);
}

/// <summary>
/// An operation that takes away what an app put on the PC, while Windows Installer removes the app (<see cref="ElevatedUninstallJob"/>).
/// </summary>
public interface IRemovalOperation : IElevatedOperation
{
    /// <summary>
    /// False until the service that Windows Installer must stop is gone: it may otherwise keep the app. Read from another thread than the
    /// run's.
    /// </summary>
    bool AppCanGo { get; }
}

/// <summary>
/// Runs an operation the way the elevated helper must (docs/elevated-helper.md): each step is announced before it is done; when one fails,
/// or the pipe is closed, that step and every step already done are undone, newest first, and the result says whether all of it was put
/// back. A step with <see cref="ElevatedStep.GoesOn"/> ends nothing when it fails. An exception's own text never leaves the helper.
/// </summary>
public static class ElevatedRunner
{
    /// <summary>
    /// What a failed run's sentences advise, in one place so every one names the same button: "Save a log file" in the app's About window.
    /// </summary>
    public const string TroubleshootingAdvice = "if it happens again, save a log file from About.";

    /// <summary>
    /// What the person is told, by outcome. A no-break space holds "try again." together at the end of a sentence, so the window never ends
    /// a line on one word alone (sgc-labs/sgc-shared#202).
    /// </summary>
    public const string NotUnderstood = "That request was not understood, so nothing was changed.",
        // under the heading "It did not finish"; the window offers only Close, so the line names the button to press
        // the window offers only Close, so the line names the button to press
        PutBack = "The changes were undone. Press the same button to try\u00A0again.",
        // a step kept what it repaired (ElevatedStep.Kept)
        PutBackButRepairs = "Everything but repairs was undone. Press the same button to try\u00A0again.",
        NotAllPutBack = "Something went wrong, and not every change could be put back. Press the same button to try again; "
            + TroubleshootingAdvice,
        Stopped = "It was stopped, so the changes were undone.",
        StoppedButRepairs = "It was stopped. Everything but repairs was undone.",
        StoppedInChecks = "It was stopped, so nothing was changed.",
        StoppedNotAllPutBack = "It was stopped, and not every change could be put back. Press the same button to try again; "
            + TroubleshootingAdvice,
        CouldNotGoAhead = "It could not go ahead, so nothing was changed. Press the same button to try again; " + TroubleshootingAdvice,
        CouldNotFinish = "It could not be finished. Press the same button again to finish it.",
        // only once everything that can be undone was (ElevatedNotClosedException)
        DidNotClose = "The old sharing program did not close. Choose Restart in Windows, then try\u00A0again.";

    /// <summary>Does the operation, already found on the allowlist by the request's name, for a request.</summary>
    /// <param name="report">Sends progress to the app; an exception from it (the pipe closed) stops the run.</param>
    /// <param name="cancel">Cancelled when the helper is told to stop.</param>
    /// <param name="log">Gets the operation, each step's name and outcome, and each step put back; none of it can hold free text.</param>
    public static async Task<ElevatedResult> RunAsync(IElevatedOperation operation, ElevatedRequest request,
        Func<ElevatedProgress, Task> report, CancellationToken cancel, ISupportLog? log = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(report);
        log ??= NoSupportLog.Instance;
        log.RunStarted(SupportVocabulary.OpOf(operation.Name));
        IReadOnlyList<ElevatedStep> steps;
        try { steps = operation.Plan(request.Args); }
        catch (ArgumentException) { return new ElevatedResult(false, NotUnderstood, Undone: true); }   // nothing was done
        catch (OperationCanceledException) { throw; }
        // a plan that could not be made, for whatever reason: nothing was done, and no unhandled exception ends the helper
        catch (Exception) { return new ElevatedResult(false, CouldNotGoAhead, Undone: true); }
        // a bug in the operation, found before anything is done
        if (steps.Count is < 1 or > 100) { return new ElevatedResult(false, CouldNotGoAhead, Undone: true); }
        bool goesOn = false, anyGoesOn = steps.Any(s => s.GoesOn);
        foreach (ElevatedStep s in steps)
        {
            goesOn |= s.GoesOn;
            // a bug in the operation too
            if ((goesOn && !s.Irreversible) || (anyGoesOn && s.Undo is not null))
            {
                return new ElevatedResult(false, CouldNotGoAhead, Undone: true);
            }
            // a sentence the app would refuse is a bug here, found before anything is done
            if (!ElevatedMessage.IsSentence(s.Say)) { return new ElevatedResult(false, CouldNotGoAhead, Undone: true); }
        }

        int doneCount = 0;
        bool stopped = false, committed = false, left = false, notClosed = false;   // left: a step that goes on has failed
        ElevatedWhy refusedFor = ElevatedWhy.None;   // only ever a name on the closed list, never text from an exception
        try
        {
            for (int i = 0; i < steps.Count; i++)
            {
                // Once a step that cannot be put back has begun, the run is carried through whatever the app does: a closed pipe or a stop
                // must not leave a removal half done. Before that, either one puts every change back.
                if (!committed) { cancel.ThrowIfCancellationRequested(); }
                try { await report(new ElevatedProgress(i + 1, steps.Count, steps[i].Say)).ConfigureAwait(false); }
                catch (Exception) when (committed) { /* the app is gone or slow: carry on without it */ }
                // only the pipe's own failure means "stopped": a step's own IOException is a failure
                catch (IOException) { throw new OperationCanceledException("The app closed the pipe."); }
                committed |= steps[i].Irreversible;   // from the moment the step is begun: nothing has been taken away yet
                doneCount = i + 1;   // counted from here: a step that fails part-way is undone too
                SupportStep name = SupportVocabulary.StepOf(steps[i].Say);
                log.StepBegan(i + 1, steps.Count, name);
                long began = Stopwatch.GetTimestamp();
                try { await steps[i].Do(committed ? CancellationToken.None : cancel).ConfigureAwait(false); }
                catch (Exception e)
                {
                    // the kind of exception only, never its message
                    log.StepEnded(i + 1, steps.Count, name, SupportVocabulary.ErrorOf(e), Stopwatch.GetElapsedTime(began));
                    if (!steps[i].GoesOn) { throw; }
                    left = true;
                    continue;
                }
                log.StepEnded(i + 1, steps.Count, name, SupportError.None, Stopwatch.GetElapsedTime(began));
            }
            if (!left) { return new ElevatedResult(true, null, false); }
        }
        catch (Exception e)
        {
            stopped = !committed && e is OperationCanceledException;   // told to stop, or the pipe closed under a report
            if (e is ElevatedRefusal refusal) { refusedFor = refusal.Why; }
            notClosed = e is ElevatedNotClosedException;
        }
        bool onlyChecked = steps.Take(doneCount).All(s => s.Checks);   // true as well when it ended before the first step
        bool irreversible = steps.Take(doneCount).Any(s => s.Irreversible);
        bool undone = true;
        for (int i = doneCount - 1; i >= 0; i--)
        {
            if (steps[i].Undo is not { } undo) { continue; }
            SupportStep name = SupportVocabulary.StepOf(steps[i].Say);
            long began = Stopwatch.GetTimestamp();
            try
            {
                await undo(CancellationToken.None).ConfigureAwait(false);
                log.UndoEnded(i + 1, steps.Count, name, SupportError.None, Stopwatch.GetElapsedTime(began));
            }
            catch (Exception e)
            {
                undone = false;   // keep undoing the rest; say that not everything went back
                log.UndoEnded(i + 1, steps.Count, name, SupportVocabulary.ErrorOf(e), Stopwatch.GetElapsedTime(began));
            }
        }
        bool allBack = undone && !irreversible;
        bool kept = allBack && steps.Take(doneCount).Any(HasKept);
        if (undone && notClosed) { return new ElevatedResult(false, DidNotClose, Undone: allBack && !kept); }
        if (kept)
        {
            // not all of it: no place with less room may say "nothing was changed"
            return new ElevatedResult(false, stopped ? StoppedButRepairs : PutBackButRepairs, Undone: false);
        }
        if (onlyChecked && !stopped && allBack && ElevatedReasons.Say(refusedFor).Length != 0)
        {
            // A check refused, for a reason on the list, and everything is as it was. A check whose undo failed, or one marked as not
            // undoable, says what was left instead (below), never "nothing was changed".
            return new ElevatedResult(false, ElevatedReasons.Say(refusedFor), allBack, refusedFor);
        }
        string reason = stopped ? (!allBack ? StoppedNotAllPutBack : onlyChecked ? StoppedInChecks : Stopped)
            : onlyChecked && allBack ? CouldNotGoAhead   // "nothing was changed" only when a check's undo did not fail
            : allBack ? PutBack : irreversible ? CouldNotFinish : NotAllPutBack;
        return new ElevatedResult(false, reason, allBack);
    }

    /// <summary>A step that cannot say counts as one that kept something: "undone" is never said on a guess.</summary>
    private static bool HasKept(ElevatedStep step)
    {
        try { return step.Kept?.Invoke() == true; }
        catch (Exception e) when (e is not OutOfMemoryException) { return true; }
    }
}