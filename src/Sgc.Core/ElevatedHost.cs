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
using System.IO.Pipes;

namespace Sgc.Core;

/// <summary>
/// The elevated helper's whole job, apart from starting up (docs/elevated-helper.md): connect to the pipe the app made, read one
/// request, check it is the operation it was started for and is on its allowlist, run it with <see cref="ElevatedRunner"/>
/// (announcing each step), write the result, and return an exit code. It shows nothing and reads nothing else.
/// </summary>
public static class ElevatedHost
{
    /// <summary>Exit codes: the operation worked.</summary>
    public const int Worked = 0;

    /// <summary>Exit codes: it did not work (the result line says whether everything was put back).</summary>
    public const int Failed = 1;

    /// <summary>Exit codes: the request was refused before anything was done, or the pipe never carried one.</summary>
    public const int Refused = 2;

    /// <summary>Exit codes: Windows would not let the helper open the pipe, which is open to the app's account and SYSTEM only: another administrator's account approved the prompt. Not 3, which is the launcher's own (src\Sgc.Launcher, cannotStart).</summary>
    public const int AnotherAccount = 4;

    /// <summary>Exit codes: a file of the install is in use, and nothing was begun.</summary>
    public const int FilesInUse = 5;

    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(10);

    /// <summary>How long the app has to send its request once connected, and to take each message the helper sends: an app that does neither must not keep an elevated process waiting.</summary>
    public static readonly TimeSpan TalkWithin = TimeSpan.FromSeconds(30);

    /// <summary>Runs the helper's one operation over the pipe. <paramref name="cancel"/> is cancelled when the helper is told to stop.</summary>
    /// <param name="pipeName">From <see cref="ElevatedPipe.NewName"/>.</param>
    /// <param name="operations">The allowlist of operations, by name.</param>
    /// <param name="expectedOp">The operation named on the command line; a request for any other is refused.</param>
    /// <param name="rule">Who may have made the pipe, and the one account a request may name.</param>
    /// <param name="log">The support log: what the helper did or why it did nothing, in the closed vocabulary of <see cref="ISupportLog"/>; optional.</param>
    /// <param name="busy">True when another helper holds the one-at-a-time <see cref="HelperLock"/>: the request is read and answered with <see cref="ElevatedWhy.Busy"/>, and nothing is done.</param>
    public static Task<int> RunAsync(string pipeName, IReadOnlyDictionary<string, IElevatedOperation> operations, string expectedOp, IElevatedPeerRule rule, CancellationToken cancel, ISupportLog? log = null, bool busy = false) =>
        RunAsync(pipeName, operations, expectedOp, rule, TalkWithin, cancel, log, busy);

    internal static async Task<int> RunAsync(string pipeName, IReadOnlyDictionary<string, IElevatedOperation> operations, string expectedOp, IElevatedPeerRule rule, TimeSpan talkWithin, CancellationToken cancel, ISupportLog? log = null, bool busy = false)
    {
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(expectedOp);
        ArgumentNullException.ThrowIfNull(rule);
        log ??= NoSupportLog.Instance;
        await using NamedPipeClientStream pipe = ElevatedPipe.CreateClient(pipeName);
        try
        {
            using CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            connect.CancelAfter(ConnectWithin);
            await pipe.ConnectAsync(connect.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException or IOException)
        {
            log.Refused(SupportRefusal.NoOneListening);
            return Refused;   // nobody is listening: there is no one to tell
        }
        catch (UnauthorizedAccessException)
        {
            log.Refused(SupportRefusal.AnotherAccount);
            return AnotherAccount;   // the app cannot be told over the pipe, so the exit code says it
        }
        if (rule.Problem(pipe) is not null)
        {
            log.Refused(SupportRefusal.NotTheApp);
            return Refused;   // not the app: nothing is read from it and nothing is said to it
        }
        ElevatedResult? result = null;
        bool started = false, refusedAlready = false;
        Stopwatch took = Stopwatch.StartNew();
        try
        {
            string? line;
            using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                limit.CancelAfter(talkWithin);
                line = await ElevatedPipe.ReadLineAsync(pipe, limit.Token).ConfigureAwait(false);
            }
            HashSet<string> allowed = [.. operations.Keys];
            if (!ElevatedMessage.TryReadRequest(line, allowed, out ElevatedRequest? request, out _) || request!.Op != expectedOp || !NamesOnlyTheApp(request, rule))
            {
                refusedAlready = true;
                log.Refused(line is null ? SupportRefusal.NoRequest : SupportRefusal.RequestNotUnderstood);
                await Say(pipe, new ElevatedResult(false, ElevatedRunner.NotUnderstood, Undone: true), talkWithin, cancel).ConfigureAwait(false);
                return Refused;
            }
            if (busy)
            {
                refusedAlready = true;
                log.Refused(SupportRefusal.Busy);
                await Say(pipe, new ElevatedResult(false, ElevatedReasons.Say(ElevatedWhy.Busy), Undone: true, ElevatedWhy.Busy), talkWithin, cancel).ConfigureAwait(false);
                return Refused;   // nothing was begun: another helper is at work on the same proxy
            }
            started = true;
            result = await ElevatedRunner.RunAsync(operations[request.Op], request, progress => Say(pipe, ElevatedMessage.ToLine(progress), talkWithin, cancel), cancel, log).ConfigureAwait(false);
            log.RunEnded(SupportVocabulary.OutcomeOf(result), SupportVocabulary.WhyOf(result), result.Done ? Worked : Failed, took.Elapsed);   // before the app is told: a pipe that closes now must not lose it
            await Say(pipe, result, talkWithin, cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException or ObjectDisposedException)
        {
            // The pipe closed, sent too much, or was not read: stop. A run that had a result keeps it (its changes are made, and the app is gone).
            if (result is null)
            {
                if (started) { log.RunEnded(SupportOutcome.Other, Refused, took.Elapsed); }
                else if (!refusedAlready) { log.Refused(SupportRefusal.NoRequest); }
            }
            return result is null ? Refused : result.Done ? Worked : Failed;
        }
        return result.Done ? Worked : Failed;
    }

    /// <summary>A request's <c>userSid</c>, if any, must be the app's own account. The pipe is not trusted to name one, so a request
    /// cannot grant its permissions to anyone but the user who started the helper.</summary>
    private static bool NamesOnlyTheApp(ElevatedRequest request, IElevatedPeerRule rule) =>
        !request.Args.TryGetValue("userSid", out System.Text.Json.JsonElement named)
        || (named.ValueKind == System.Text.Json.JsonValueKind.String && string.Equals(named.GetString(), rule.UserSid, StringComparison.OrdinalIgnoreCase));

    /// <summary>Parses exactly <c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>, in that order; everything else goes over the pipe.
    /// The name must come from <see cref="ElevatedPipe.NewName"/>; the operation must be lowercase.</summary>
    public static bool TryParseArgs(string[] args, out string pipeName, out string operation) =>
        TryParseArgs(args, out pipeName, out operation, out bool keepSupportLog) && keepSupportLog;

    /// <summary>
    /// Parses <c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>, followed by <c>--support-log off</c> (<see cref="SupportLogOption.Name"/>) only
    /// when the app forbids the helper's support log. The option never takes a path, and no other argument is accepted.
    /// </summary>
    /// <param name="keepSupportLog">False when <c>--support-log off</c> is given.</param>
    public static bool TryParseArgs(string[] args, out string pipeName, out string operation, out bool keepSupportLog)
    {
        keepSupportLog = true;
        pipeName = operation = string.Empty;
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 6)
        {
            if (args[4] != SupportLogOption.Name || args[5] != SupportLogOption.Off) { return false; }
            keepSupportLog = false;
        }
        else if (args.Length != 4) { return false; }
        if (args[0] != "--pipe" || args[2] != "--op") { return false; }
        if (args[1].Length != 32 || !Guid.TryParseExact(args[1], "N", out _)) { return false; }
        if (args[3].Length is 0 or > 40 || !char.IsAsciiLetterLower(args[3][0]) || !args[3].All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')) { return false; }
        (pipeName, operation) = (args[1], args[3]);
        return true;
    }
    private static Task Say(Stream pipe, ElevatedResult result, TimeSpan within, CancellationToken cancel) => Say(pipe, ElevatedMessage.ToLine(result), within, cancel);

    /// <summary>Writes one line within <see cref="TalkWithin"/>: an app that stops reading is the same as one that closed the pipe.</summary>
    private static async Task Say(Stream pipe, string line, TimeSpan within, CancellationToken cancel)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(within);
        try { await ElevatedPipe.WriteLineAsync(pipe, line, limit.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new IOException("The app did not read what the helper sent."); }
    }
}
