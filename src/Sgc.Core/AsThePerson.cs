// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;

namespace Sgc.Core;

/// <summary>
/// Opens a web page, a Settings page or a file for an app's buttons as the signed-in person, never with administrator rights, through
/// <see cref="UnelevatedShell.Open"/>. An app normally runs without administrator rights, but a copy that could not start again without them
/// carries on with them, and a browser or an editor it started itself would have them too.
/// <para><see cref="Start(ProcessStartInfo)"/> has the shape of <see cref="Process.Start(ProcessStartInfo)"/>, so a window takes it where a test
/// gives a stand-in. It reads the file name and the arguments and nothing else, and it is always a shell start with the verb "open": a start that
/// asks for anything more is refused, never done differently from how it was asked.</para>
/// <para>What is opened is the caller's to choose: an address or a path the app itself holds, never text from a file, the network or a person. A
/// document opens in whatever program the person has set for it, as it would from Explorer. Each app lists every place it starts a program in a
/// test (<c>Sgc.TestSupport.ProgramStarts</c>).</para>
/// </summary>
public static class AsThePerson
{
    /// <summary>
    /// Opens <see cref="ProcessStartInfo.FileName"/> with its arguments and returns null, because a shell start gives no process. A start that was
    /// handed over and not answered in time (<see cref="ShellStartOutcome.TimedOut"/>) counts as opened, since it may still open.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The shell could not open it, and nothing was started; or the start names nothing to open, gives both <see cref="ProcessStartInfo.Arguments"/>
    /// and <see cref="ProcessStartInfo.ArgumentList"/>, has an argument no command line can carry, names a program by less than its full path with
    /// <see cref="ProcessStartInfo.UseShellExecute"/> off, or asks for a verb, another account, a working folder, redirected streams or no window.
    /// </exception>
    public static Process? Start(ProcessStartInfo info) => Start(info, UnelevatedShell.Open);

    /// <summary>The start with the shell given, for the tests: <paramref name="open"/> is <see cref="UnelevatedShell.Open"/> in the app.</summary>
    internal static Process? Start(ProcessStartInfo info, Func<string, string, ShellStartResult> open)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(open);
        if (NotAsAsked(info) is { } why) { throw new InvalidOperationException(why); }
        string arguments;
        try { arguments = info.ArgumentList.Count > 0 ? UnelevatedShell.CommandLine(info.ArgumentList) : info.Arguments; }
        catch (ArgumentException e) { throw new InvalidOperationException("Nothing was opened: " + e.Message, e); }
        ShellStartResult result = open(info.FileName, arguments);
        return result.Outcome is ShellStartOutcome.Started or ShellStartOutcome.TimedOut ? null : throw new InvalidOperationException(result.Detail);
    }

    /// <summary>Why <paramref name="info"/> cannot be opened as it asks, or null when it can. For a log, never shown to a person.</summary>
    internal static string? NotAsAsked(ProcessStartInfo info)
    {
        if (string.IsNullOrWhiteSpace(info.FileName)) { return "Nothing was opened: the start names nothing to open."; }
        if (info.ArgumentList.Count > 0 && !string.IsNullOrEmpty(info.Arguments)) { return "Nothing was opened: the start gives both Arguments and ArgumentList."; }
        // without the shell a name is a program, found where Windows looks for programs; the shell looks elsewhere, so only a full path means the same to both
        if (!info.UseShellExecute && !Path.IsPathFullyQualified(info.FileName)) { return "Nothing was opened: a program started without the shell is named by its full path."; }
        string? more =
            !string.IsNullOrEmpty(info.Verb) ? nameof(info.Verb)
            : !string.IsNullOrEmpty(info.UserName) ? nameof(info.UserName)
            : !string.IsNullOrEmpty(info.WorkingDirectory) ? nameof(info.WorkingDirectory)
            : info.RedirectStandardInput ? nameof(info.RedirectStandardInput)
            : info.RedirectStandardOutput ? nameof(info.RedirectStandardOutput)
            : info.RedirectStandardError ? nameof(info.RedirectStandardError)
            : info.CreateNoWindow ? nameof(info.CreateNoWindow)
            : info.WindowStyle != ProcessWindowStyle.Normal ? nameof(info.WindowStyle)
            : null;
        return more is null ? null : "Nothing was opened: a start as the signed-in person cannot take " + more + ".";
    }
}
