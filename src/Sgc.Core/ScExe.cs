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
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Sgc.Core;

/// <summary>
/// What sc.exe said: its exit code (a Windows error number, 0 for success) and what it printed. Both must agree (sgc-labs/Chappaai#291): a program that ends
/// sc.exe early chooses its exit code, but sc.exe has then printed nothing, or not the number.
/// </summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Output">Standard output.</param>
public sealed record ScResult(int ExitCode, string Output)
{
    /// <summary>
    /// True when sc.exe succeeded: it ended with 0, printed something (it always prints what it did), and printed no failure number on any of its
    /// own <c>[SC]</c> lines.
    /// </summary>
    public bool Ok => ExitCode == 0 && !string.IsNullOrWhiteSpace(Output) && !FailureNumbers(Output).Any(n => n.OnScLine);

    /// <summary>
    /// True when sc.exe failed with this Windows error and printed it, as it does: <c>[SC] OpenService FAILED 1060:</c>. The words may be in the
    /// PC's language; the number is not. It must stand alone: at the start of a line, or after anything but an ASCII letter, a digit of any script
    /// or a character that could not be read (so not <c>x1060:</c> nor <c>11060:</c>; a word written in ideographs may come straight before
    /// it), and followed by a colon (ordinary or full-width), with or without a space (ordinary or no-break) before it,
    /// as some languages write it.
    /// </summary>
    public bool Said(int code)
    {
        if (ExitCode != code || code <= 0) { return false; }
        string number = code.ToString(CultureInfo.InvariantCulture);
        return FailureNumbers(Output).Any(n => n.Number == number);
    }

    /// <summary>Each number in the text written as sc.exe writes a failure, and whether its line is one of sc.exe's own (it starts with <c>[SC]</c>).</summary>
    private static IEnumerable<(string Number, bool OnScLine)> FailureNumbers(string text)
    {
        int line = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is '\r' or '\n') { line = i + 1; continue; }
            if (!char.IsAsciiDigit(text[i])) { continue; }
            int start = i;
            while (i + 1 < text.Length && char.IsAsciiDigit(text[i + 1])) { i++; }
            int end = i + 1;
            if (start > line && text[start - 1] is var before && (char.IsAsciiLetter(before) || char.IsDigit(before) || before == '\uFFFD')) { continue; }
            if (end < text.Length && text[end] is ' ' or '\u00A0' or '\u202F') { end++; }
            if (end < text.Length && text[end] is ':' or '\uFF1A')
            {
                yield return (text[start..(i + 1)], text.AsSpan(line).TrimStart().StartsWith("[SC]", StringComparison.Ordinal));
            }
        }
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
            StandardOutputEncoding = OutputEncoding(OemCodePage),
            StandardErrorEncoding = OutputEncoding(OemCodePage),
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
    /// The PC's OEM code page. sc.exe writes in it when its output goes to a pipe, whatever the console's code page (measured: a name with
    /// an A-umlaut and a no-break space comes out as 8E and FF on a code page 850 PC, also after <c>chcp 65001</c>), not in UTF-8 (sgc-labs/Chappaai#291).
    /// </summary>
    internal static int OemCodePage => (int)NativeMethods.GetOEMCP();

    /// <summary>The encoding for a code page, from the code pages .NET carries; plain ASCII if there is none, which keeps the digits and the colon.</summary>
    internal static Encoding OutputEncoding(int codePage)
    {
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return Encoding.ASCII;
        }
    }

    /// <summary>What sc.exe's bytes say, read in this code page.</summary>
    internal static string Decode(ReadOnlySpan<byte> bytes, int codePage) => OutputEncoding(codePage).GetString(bytes);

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

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetOEMCP();
    }
}