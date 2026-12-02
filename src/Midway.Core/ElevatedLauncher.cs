// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;

namespace Midway.Core;

/// <summary>Starts the elevated helper. The real one asks Windows for administrator approval; a test starts the helper in-process.</summary>
public interface IHelperStarter
{
    /// <summary>Starts the helper at <paramref name="exePath"/> for an operation on a pipe. Returns once it is started (not finished).</summary>
    /// <returns>False when the person said no to Windows' approval prompt.</returns>
    Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel);
}

/// <summary>Starts the helper with Windows' administrator prompt (runas), by full path, with only a pipe name and an operation name on its command line.</summary>
public sealed class RunAsHelperStarter : IHelperStarter
{
    /// <inheritdoc />
    public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
    {
        ProcessStartInfo start = StartInfo(exePath, pipeName, operation);
        try
        {
            using Process? process = Process.Start(start);
            return Task.FromResult(process is not null);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)   // ERROR_CANCELLED: the person said no
        {
            return Task.FromResult(false);
        }
    }

    /// <summary>
    /// How the helper is started: the "runas" verb (Windows' approval prompt), the helper's file by full path, no window, and its own folder
    /// (administrator-only) as the current folder, never whatever folder the app happens to be in. Its command line is exactly the pipe's
    /// name and the operation's name.
    /// </summary>
    internal static ProcessStartInfo StartInfo(string exePath, string pipeName, string operation)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        if (!Path.IsPathFullyQualified(exePath)) { throw new ArgumentException("The helper is started by its full path.", nameof(exePath)); }
        ProcessStartInfo start = new(exePath) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty };
        start.ArgumentList.Add("--pipe");
        start.ArgumentList.Add(pipeName);
        start.ArgumentList.Add("--op");
        start.ArgumentList.Add(operation);
        return start;
    }
}

/// <summary>How a run of the elevated helper ended, from the app's side.</summary>
/// <param name="Result">The result to show: what happened in one plain sentence when it did not work.</param>
/// <param name="Declined">True when the person said no to Windows' approval prompt (not an error: nothing was changed).</param>
public sealed record ElevatedOutcome(ElevatedResult Result, bool Declined);

/// <summary>
/// The app's side of the elevated helper (docs/elevated-helper.md): check the helper's folder is protected, make the pipe, start
/// the helper, send one request, pass its progress on, and read its result. Every way this can fail is a plain sentence.
/// </summary>
public static class ElevatedLauncher
{
    /// <summary>Said when the person declines the approval prompt.</summary>
    public const string NothingChanged = "Nothing was changed.";

    /// <summary>Said when the helper is not in a folder only administrators can change.</summary>
    public const string NotProtected = "The helper is not in a protected folder, so it was not started.";

    /// <summary>Said when the helper did not connect or answer.</summary>
    public const string NoAnswer = "The helper did not answer, so nothing was changed.";

    /// <summary>Said when something other than the helper connected to the pipe.</summary>
    public const string NotTheHelper = "Something other than the helper answered, so nothing was changed.";

    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(30);

    /// <summary>The longest the helper may be silent between two messages. A step can take minutes (stopping a service waits for it), but not ten.</summary>
    public static readonly TimeSpan SilentWithin = TimeSpan.FromMinutes(10);

    /// <summary>Runs one operation in the helper.</summary>
    /// <param name="helperExe">The helper's full path (in the admin-only install folder).</param>
    /// <param name="operation">The operation's name.</param>
    /// <param name="args">Its arguments.</param>
    /// <param name="starter">How to start the helper (<see cref="RunAsHelperStarter"/> in the app).</param>
    /// <param name="progress">Called for each progress message, on a pool thread.</param>
    /// <param name="cancel">Cancelled when the app is closing.</param>
    /// <param name="checkFolder">Returns a reason when the helper's folder is not protected, or null; defaults to <see cref="AdminOnly.CheckChain"/>.</param>
    /// <param name="silentWithin">The longest the helper may say nothing; defaults to <see cref="SilentWithin"/>.</param>
    /// <param name="peers">Who connected to the pipe; defaults to Windows' own answer. Only the program at <paramref name="helperExe"/> is sent a request.</param>
    public static async Task<ElevatedOutcome> RunAsync(string helperExe, string operation, IReadOnlyDictionary<string, JsonElement> args,
        IHelperStarter starter, Action<ElevatedProgress> progress, CancellationToken cancel, Func<string, string?>? checkFolder = null, IPipePeers? peers = null, TimeSpan? silentWithin = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(helperExe);
        ArgumentNullException.ThrowIfNull(starter);
        ArgumentNullException.ThrowIfNull(progress);
        if ((checkFolder ?? AdminOnly.CheckChain)(helperExe) is not null) { return Failed(NotProtected); }
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream pipe = ElevatedPipe.CreateServer(name);
        if (!await starter.StartAsync(helperExe, name, operation, cancel).ConfigureAwait(false)) { return new ElevatedOutcome(new ElevatedResult(false, NothingChanged, Undone: true), Declined: true); }
        try
        {
            using CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            connect.CancelAfter(ConnectWithin);
            await pipe.WaitForConnectionAsync(connect.Token).ConfigureAwait(false);
            // Another program of this person's could have opened the pipe before the helper did: a request goes only to the helper's own program.
            // A program Windows will not describe to this one can only be one with more rights than the app (the elevated helper is one), which no
            // program of the person's can pass itself off as, so it is let through; one that can be described and is not the helper is refused.
            string? who = (peers ?? new WindowsPipePeers()).ClientOf(pipe)?.ImagePath;
            if (who is not null && !string.Equals(Path.GetFullPath(who), Path.GetFullPath(helperExe), StringComparison.OrdinalIgnoreCase)) { return Failed(NotTheHelper); }
            string request = ElevatedMessage.ToLine(new ElevatedRequest(operation, args, Guid.NewGuid().ToString("D")));
            await ElevatedPipe.WriteLineAsync(pipe, request, cancel).ConfigureAwait(false);
            while (true)
            {
                string? line;
                using (CancellationTokenSource silent = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    silent.CancelAfter(silentWithin ?? SilentWithin);
                    line = await ElevatedPipe.ReadLineAsync(pipe, silent.Token).ConfigureAwait(false);
                }
                if (line is null) { return Failed(NoAnswer); }
                if (ElevatedMessage.TryReadProgress(line, out ElevatedProgress? p)) { progress(p!); continue; }
                if (ElevatedMessage.TryReadResult(line, out ElevatedResult? result)) { return new ElevatedOutcome(result!, Declined: false); }
                return Failed(NoAnswer);   // a line that is neither: the other end is not the helper
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or InvalidDataException)
        {
            cancel.ThrowIfCancellationRequested();   // the app closing is the caller's to see
            return Failed(NoAnswer);
        }
    }

    private static ElevatedOutcome Failed(string sentence) => new(new ElevatedResult(false, sentence, Undone: true), Declined: false);
}