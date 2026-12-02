// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Pipes;

namespace Midway.Core;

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

    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(10);

    /// <summary>Runs the helper's one operation over the pipe.</summary>
    /// <param name="pipeName">The pipe the app made (from <see cref="ElevatedPipe.NewName"/>).</param>
    /// <param name="operations">The operations this helper does, by name: its allowlist.</param>
    /// <param name="expectedOp">The operation it was started for (on its command line); a request for any other is refused.</param>
    /// <param name="cancel">Cancelled when the helper is told to stop.</param>
    public static async Task<int> RunAsync(string pipeName, IReadOnlyDictionary<string, IElevatedOperation> operations, string expectedOp, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(expectedOp);
        await using NamedPipeClientStream pipe = ElevatedPipe.CreateClient(pipeName);
        try
        {
            using CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            connect.CancelAfter(ConnectWithin);
            await pipe.ConnectAsync(connect.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException or IOException)
        {
            return Refused;   // nobody is listening: there is no one to tell
        }
        try
        {
            string? line = await ElevatedPipe.ReadLineAsync(pipe, cancel).ConfigureAwait(false);
            HashSet<string> allowed = [.. operations.Keys];
            if (!ElevatedMessage.TryReadRequest(line, allowed, out ElevatedRequest? request, out _) || request!.Op != expectedOp)
            {
                await Say(pipe, new ElevatedResult(false, ElevatedRunner.NotUnderstood, Undone: true), cancel).ConfigureAwait(false);
                return Refused;
            }
            ElevatedResult result = await ElevatedRunner.RunAsync(operations[request.Op], request,
                progress => ElevatedPipe.WriteLineAsync(pipe, ElevatedMessage.ToLine(progress), cancel), cancel).ConfigureAwait(false);
            await Say(pipe, result, cancel).ConfigureAwait(false);
            return result.Done ? Worked : Failed;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException)
        {
            return Refused;   // the pipe closed or sent too much: stop
        }
    }

    /// <summary>
    /// The helper's command line: exactly <c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>, in that order, nothing else (everything else
    /// goes over the pipe). The name must be a pipe name <see cref="ElevatedPipe.NewName"/> makes; the operation a lowercase name.
    /// </summary>
    public static bool TryParseArgs(string[] args, out string pipeName, out string operation)
    {
        pipeName = operation = string.Empty;
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length != 4 || args[0] != "--pipe" || args[2] != "--op") { return false; }
        if (args[1].Length != 32 || !Guid.TryParseExact(args[1], "N", out _)) { return false; }
        if (args[3].Length is 0 or > 40 || !char.IsAsciiLetterLower(args[3][0]) || !args[3].All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')) { return false; }
        (pipeName, operation) = (args[1], args[3]);
        return true;
    }
    private static Task Say(Stream pipe, ElevatedResult result, CancellationToken cancel) =>
        ElevatedPipe.WriteLineAsync(pipe, ElevatedMessage.ToLine(result), cancel);
}