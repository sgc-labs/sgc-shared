// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Sgc.Core;

/// <summary>
/// What sc.exe said: its exit code (a Windows error number, 0 for success) and what it printed. Both must agree (#291): a program that ends
/// sc.exe early chooses its exit code, but sc.exe has then printed nothing, or not the number.
/// </summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Output">Standard output.</param>
public sealed record ScResult(int ExitCode, string Output)
{
    /// <summary>True when sc.exe succeeded: it ended with 0 and printed something (it always prints what it did).</summary>
    public bool Ok => ExitCode == 0 && !string.IsNullOrWhiteSpace(Output);

    /// <summary>
    /// True when sc.exe failed with this Windows error and printed it, as it does: <c>[SC] OpenService FAILED 1060:</c>. The words may be in the
    /// PC's language; the number is not, and it must stand alone (no digit either side) and be followed by a colon, with or without a space
    /// (ordinary or no-break) before it, as some languages write it.
    /// </summary>
    public bool Said(int code)
    {
        if (ExitCode != code || code <= 0) { return false; }
        string number = code.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (int at = Output.IndexOf(number, StringComparison.Ordinal); at >= 0; at = Output.IndexOf(number, at + 1, StringComparison.Ordinal))
        {
            int end = at + number.Length;
            if (at > 0 && char.IsAsciiDigit(Output[at - 1])) { continue; }
            if (end < Output.Length && Output[end] is ' ' or '\u00A0' or '\u202F') { end++; }
            if (end < Output.Length && Output[end] is ':' or '\uFF1A') { return true; }
        }
        return false;
    }
}

/// <summary>Runs sc.exe, so the setup can be tested with one that does not touch the PC.</summary>
public interface IScRunner
{
    /// <summary>Runs sc.exe with these arguments.</summary>
    Task<ScResult> RunAsync(IReadOnlyList<string> args, CancellationToken cancel);
}

/// <summary>The real sc.exe: System32's, by full path (never one found through PATH), no window, output read in full, 15 seconds at most.</summary>
public sealed class ScExe : IScRunner
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    /// <inheritdoc />
    public async Task<ScResult> RunAsync(IReadOnlyList<string> args, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(args);
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (string a in args) { start.ArgumentList.Add(a); }
        try
        {
            using Process process = await Task.Run(() => StartWithoutPrivileges(start), CancellationToken.None).ConfigureAwait(false) ?? throw new InvalidOperationException("sc.exe did not start.");
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(Wait);
            try
            {
                Task<string> output = process.StandardOutput.ReadToEndAsync(limit.Token);
                Task<string> errors = process.StandardError.ReadToEndAsync(limit.Token);
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                _ = await errors.ConfigureAwait(false);
                return new ScResult(process.ExitCode, await output.ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(); } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
                cancel.ThrowIfCancellationRequested();
                return new ScResult(-1, "sc.exe did not finish in time.");
            }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return new ScResult(-1, e.Message);
        }
    }

    /// <summary>
    /// Starts a program with the backup, restore and take-ownership privileges switched off for the moment it is made (a child gets the process's token
    /// as it is then), and back on after. Every program the elevated helper starts goes through this.
    /// </summary>
    public static Process? StartWithoutPrivileges(ProcessStartInfo start)
    {
        using (SafeFs.WithoutPrivileges())
        {
            return Process.Start(start);
        }
    }
}