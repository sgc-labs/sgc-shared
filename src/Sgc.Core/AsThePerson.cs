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

namespace Sgc.Core;

/// <summary>
/// Opens a web page, a Settings page or a file for an app's buttons as the signed-in person, through <see cref="UnelevatedShell.Open"/>. An
/// app normally runs without administrator rights, but a copy that could not start again without them carries on with them, and a browser
/// or an editor it started itself would have them too. "The signed-in person" is whoever the desktop belongs to when this copy has
/// administrator rights; without them, whoever runs it.
/// <para><see cref="Start(ProcessStartInfo)"/> has the shape of <see cref="Process.Start(ProcessStartInfo)"/>, so a window takes it where a
/// test gives a stand-in. It is always the shell's ordinary open. A start with any other setting changed is refused
/// (<see cref="NotAsAsked"/>), a verb even when it is "open". The environment is not looked at: variables set on the start are not carried.
/// A program opens in its own folder, so a file given to it as an argument is given by its full path.</para>
/// <para>What is opened is named in full: an address with its scheme or a full path the app itself holds, never text from a file, the
/// network or a person. Arguments are quoted for a program that reads its command line as C programs do
/// (<see cref="UnelevatedShell.CommandLine"/>), so only a program by its full path is given any, and one that reads its line another way
/// (<c>cmd.exe</c>, a script host) must be given none that is not the app's own. Each app lists every place it starts a program in a test
/// (<c>Sgc.TestSupport.ProgramStarts</c>).</para>
/// </summary>
public static class AsThePerson
{
    /// <summary>
    /// Opens <see cref="ProcessStartInfo.FileName"/> with its arguments and returns null, because a shell start gives no process. One not
    /// answered in time (<see cref="ShellStartOutcome.TimedOut"/>) counts as opened, since it may still open. It blocks for up to
    /// <see cref="UnelevatedShell.Wait"/>, so a window that must not stop meanwhile calls it from another thread.
    /// </summary>
    /// <exception cref="InvalidOperationException"> The shell could not open it, and nothing was started; or the start has an argument no
    /// command line can carry, or is one <see cref="NotAsAsked"/> refuses. </exception>
    public static Process? Start(ProcessStartInfo info) => Start(info, UnelevatedShell.Open);

    /// <summary>
    /// The start with the shell given, for the tests: <paramref name="open"/> is <see cref="UnelevatedShell.Open"/> in the app.
    /// </summary>
    internal static Process? Start(ProcessStartInfo info, Func<string, string, ShellStartResult> open)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(open);
        if (NotAsAsked(info) is { } why) { throw new InvalidOperationException(why); }
        string arguments;
        try { arguments = info.ArgumentList.Count > 0 ? UnelevatedShell.CommandLine(info.ArgumentList) : info.Arguments; }
        catch (ArgumentException e) { throw new InvalidOperationException("Nothing was opened: " + e.Message, e); }
        ShellStartResult result = open(info.FileName, arguments);
        return result.Outcome is ShellStartOutcome.Started or ShellStartOutcome.TimedOut
            ? null
            : throw new InvalidOperationException(result.Detail);
    }

    /// <summary>
    /// Why <paramref name="info"/> cannot be opened as it asks, or null when it can. For a log, never shown to a person, and for an app's
    /// tests, since it opens nothing. Refused: nothing to open; both <see cref="ProcessStartInfo.Arguments"/> and
    /// <see cref="ProcessStartInfo.ArgumentList"/>; a null character, or a null argument; with
    /// <see cref="ProcessStartInfo.UseShellExecute"/> off, anything but a program by its full path ending in ".exe"; with it on, a name
    /// that is neither a full path nor an address with its scheme, and an address with a space, a quotation mark or a control character in
    /// it; arguments for anything but a program by its full path ending in ".exe"; and every other setting that is not as a new
    /// <see cref="ProcessStartInfo"/> has it, but for the environment, which is not looked at.
    /// </summary>
    public static string? NotAsAsked(ProcessStartInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        string name = info.FileName;
        if (string.IsNullOrWhiteSpace(name)) { return "Nothing was opened: the start names nothing to open."; }
        if (info.ArgumentList.Count > 0 && !string.IsNullOrEmpty(info.Arguments))
        {
            return "Nothing was opened: the start gives both Arguments and ArgumentList.";
        }
        // Windows ends a name and a command line at a null character, so what was opened would not be what was asked for
        if (name.Contains('\0', StringComparison.Ordinal)
            || info.Arguments.Contains('\0', StringComparison.Ordinal)
            || info.ArgumentList.Any(a => a is not null && a.Contains('\0', StringComparison.Ordinal)))
        {
            return "Nothing was opened: the start has a null character in it.";
        }
        if (info.ArgumentList.Any(a => a is null)) { return "Nothing was opened: an argument is null."; }
        bool full = Path.IsPathFullyQualified(name);
        bool program = full && IsProgram(name);
        // Without the shell a program is found where Windows looks for programs; the shell looks elsewhere and opens anything by its file
        // type. Only a full path to a program means the same to both.
        if (!info.UseShellExecute && !program)
        {
            return "Nothing was opened: a program started without the shell is named by its full path, ending in .exe.";
        }
        // A shorter path is looked for from the starting program's folder: this app's without administrator rights, the desktop shell's
        // with them.
        if (info.UseShellExecute && !full && !HasScheme(name))
        {
            return "Nothing was opened: what the shell opens is named in full, by its full path or as an address with its scheme.";
        }
        // An address has none of these (RFC 3986, section 2), and one that did could end early on the command line of the program that
        // opens it.
        if (!full && name.Any(c => c == '"' || char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return "Nothing was opened: the address has a space, a quotation mark or a control character in it.";
        }
        // Arguments are quoted for a program that reads its line as C programs do. cmd.exe reads a batch file's by its own rules, where & |
        // ^ % < > mean something, and the shell may run one for a name that does not end in .bat or .cmd (a name with no ending, a
        // shortcut).
        bool arguments = info.ArgumentList.Count > 0 || !string.IsNullOrEmpty(info.Arguments);
        if (arguments && !program)
        {
            return "Nothing was opened: only a program named by its full path, ending in .exe, is given arguments.";
        }
        string? more =
            !string.IsNullOrEmpty(info.Verb) ? nameof(info.Verb)
            : !string.IsNullOrEmpty(info.UserName) ? nameof(info.UserName)
            : !string.IsNullOrEmpty(info.Domain) ? nameof(info.Domain)
            : info.Password is not null ? nameof(info.Password)
            : info.PasswordInClearText is not null ? nameof(info.PasswordInClearText)
            : info.LoadUserProfile ? nameof(info.LoadUserProfile)
            : !string.IsNullOrEmpty(info.WorkingDirectory) ? nameof(info.WorkingDirectory)
            : info.RedirectStandardInput ? nameof(info.RedirectStandardInput)
            : info.RedirectStandardOutput ? nameof(info.RedirectStandardOutput)
            : info.RedirectStandardError ? nameof(info.RedirectStandardError)
            : info.StandardInputEncoding is not null ? nameof(info.StandardInputEncoding)
            : info.StandardOutputEncoding is not null ? nameof(info.StandardOutputEncoding)
            : info.StandardErrorEncoding is not null ? nameof(info.StandardErrorEncoding)
            : info.CreateNoWindow ? nameof(info.CreateNoWindow)
            : info.CreateNewProcessGroup ? nameof(info.CreateNewProcessGroup)
            : info.WindowStyle != ProcessWindowStyle.Normal ? nameof(info.WindowStyle)
            : info.ErrorDialog ? nameof(info.ErrorDialog)
            : info.ErrorDialogParentHandle != IntPtr.Zero ? nameof(info.ErrorDialogParentHandle)
            : info.UseCredentialsForNetworkingOnly ? nameof(info.UseCredentialsForNetworkingOnly)
            : info.StandardInputHandle is not null ? nameof(info.StandardInputHandle)
            : info.StandardOutputHandle is not null ? nameof(info.StandardOutputHandle)
            : info.StandardErrorHandle is not null ? nameof(info.StandardErrorHandle)
            : info.InheritedHandles is not null ? nameof(info.InheritedHandles)
            : info.StartSuspended ? nameof(info.StartSuspended)
            : info.StartDetached ? nameof(info.StartDetached)
            : info.KillOnParentExit ? nameof(info.KillOnParentExit)
            : null;
        return more is null ? null : "Nothing was opened: a start as the signed-in person cannot take " + more + ".";
    }

    /// <summary>
    /// Whether the full path <paramref name="name"/> names a program: a file whose name ends in ".exe". Windows drops the spaces and full
    /// stops a name ends with, except after <c>\\?\</c>; <c>\??\</c> is held to the same here. The one colon it may have is a drive's,
    /// before a separator: a stream inside a file ("notes.txt:tool.exe") or a drive with no folder ("\\?\C:tool.exe") is not taken for a
    /// program, nor is a device prefix written with forward slashes ("//?/C:/tool.exe").
    /// </summary>
    private static bool IsProgram(string name)
    {
        bool asWritten = name.StartsWith(@"\\?\", StringComparison.Ordinal) || name.StartsWith(@"\??\", StringComparison.Ordinal);
        string path = asWritten || name.StartsWith(@"\\.\", StringComparison.Ordinal) ? name[4..] : name;
        int colon = path.IndexOf(':', StringComparison.Ordinal);
        bool drive = colon == 1 && char.IsAsciiLetter(path[0]) && path.Length > 2
            && (path[2] == '\\' || (path[2] == '/' && !asWritten)) && path.IndexOf(':', 2) < 0;
        if (colon >= 0 && !drive) { return false; }
        return (asWritten ? name : name.TrimEnd(' ', '.')).EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether <paramref name="name"/> begins as an address does (RFC 3986, section 3.1): a letter, then letters, digits, "+" or "-", then
    /// a colon. One letter before the colon is a drive; and a full stop, which the RFC allows, is left out, since "notes.txt:stream" and
    /// "www.example.org:8080" are not addresses.
    /// </summary>
    private static bool HasScheme(string name)
    {
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        if (colon < 2 || !char.IsAsciiLetter(name[0])) { return false; }
        for (int i = 1; i < colon; i++)
        {
            if (!char.IsAsciiLetterOrDigit(name[i]) && name[i] is not ('+' or '-')) { return false; }
        }
        return true;
    }
}
