// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Midway.Core;

/// <summary>One step of an elevated operation: what to say, how to do it, and how to put it back.</summary>
/// <param name="Say">One plain sentence for the progress window (no path, name or error code).</param>
/// <param name="Do">Does the step.</param>
/// <param name="Undo">Puts the step back; null when it changes nothing that needs undoing. Also run for a step that failed part-way.</param>
public sealed record ElevatedStep(string Say, Func<CancellationToken, Task> Do, Func<CancellationToken, Task>? Undo = null);

/// <summary>An operation the elevated helper does (an entry on its allowlist): its name and, for a request, its steps.</summary>
public interface IElevatedOperation
{
    /// <summary>The name on the allowlist (lowercase letters, digits, hyphens).</summary>
    string Name { get; }

    /// <summary>The steps for these arguments, in order. Throws <see cref="ArgumentException"/> when an argument is missing or out of range; nothing has been changed then.</summary>
    IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args);
}

/// <summary>
/// Runs an operation the way the elevated helper must (docs/elevated-helper.md): each step announced before it is done; when one
/// fails, or the pipe is closed, that step and every step already done are undone, newest first, and the result says whether all
/// of it was put back. What the person is told is a plain sentence; an exception's own text never leaves the helper.
/// </summary>
public static class ElevatedRunner
{
    /// <summary>What the person is told, by outcome.</summary>
    public const string NotUnderstood = "That request was not understood, so nothing was changed.",
        PutBack = "Something went wrong, so the changes were put back.",
        NotAllPutBack = "Something went wrong, and not every change could be put back.",
        Stopped = "It was stopped, so the changes were put back.",
        StoppedNotAllPutBack = "It was stopped, and not every change could be put back.";

    /// <summary>Does the operation for a request.</summary>
    /// <param name="operation">The operation (already looked up on the allowlist by the request's name).</param>
    /// <param name="request">The request.</param>
    /// <param name="report">Sends a progress message to the app; an exception from it (the pipe closed) stops the run.</param>
    /// <param name="cancel">Cancelled when the helper is told to stop.</param>
    public static async Task<ElevatedResult> RunAsync(IElevatedOperation operation, ElevatedRequest request, Func<ElevatedProgress, Task> report, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(report);
        IReadOnlyList<ElevatedStep> steps;
        try { steps = operation.Plan(request.Args); }
        catch (ArgumentException) { return new ElevatedResult(false, NotUnderstood, Undone: true); }   // nothing was done
        if (steps.Count is < 1 or > 100) { throw new InvalidOperationException("An operation has 1 to 100 steps."); }
        foreach (ElevatedStep s in steps) { _ = ElevatedMessage.ToLine(new ElevatedProgress(1, steps.Count, s.Say)); }   // a sentence the app would refuse is a bug here, found before anything is done

        int doneCount = 0;
        bool stopped = false;
        try
        {
            for (int i = 0; i < steps.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                await report(new ElevatedProgress(i + 1, steps.Count, steps[i].Say)).ConfigureAwait(false);
                doneCount = i + 1;   // counted from here: a step that fails part-way is undone too
                await steps[i].Do(cancel).ConfigureAwait(false);
            }
            return new ElevatedResult(true, null, false);
        }
        catch (Exception e)
        {
            stopped = e is OperationCanceledException or IOException;   // told to stop, or the pipe closed under a report
        }
        bool allBack = true;
        for (int i = doneCount - 1; i >= 0; i--)
        {
            if (steps[i].Undo is not { } undo) { continue; }
            try { await undo(CancellationToken.None).ConfigureAwait(false); }
            catch (Exception) { allBack = false; }   // keep undoing the rest; say that not everything went back
        }
        string reason = stopped ? (allBack ? Stopped : StoppedNotAllPutBack) : (allBack ? PutBack : NotAllPutBack);
        return new ElevatedResult(false, reason, allBack);
    }
}