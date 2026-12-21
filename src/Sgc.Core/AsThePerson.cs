// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;

namespace Sgc.Core;

/// <summary>
/// Opens a web page, a Settings page or a file for an app's buttons as the signed-in person, through <see cref="UnelevatedShell.Open"/>, so this
/// copy's own administrator rights are never passed on. An app normally runs without them, but a copy that could not start again without them
/// carries on with them, and a browser or an editor it started itself would have them too. A program that itself asks Windows for administrator
/// rights still gets Windows' own prompt, as it would from Explorer. "The signed-in person" is whoever the desktop belongs to when this copy has
/// administrator rights; without them the start is this copy's own, as whoever runs it.
/// <para><see cref="Start(ProcessStartInfo)"/> has the shape of <see cref="Process.Start(ProcessStartInfo)"/>, so a window takes it where a test
/// gives a stand-in. It reads the file name and the arguments and nothing else, and it is always the shell's ordinary open: the verb "open" through
/// the desktop's shell when this copy has administrator rights, the file type's default verb otherwise. A start that asks for one of the things
/// <see cref="NotAsAsked"/> names is refused, never done differently from how it was asked. Environment variables set on the start are not read
/// and not carried: what is opened has the signed-in person's own. A program opens in its own folder, not this app's current one, so a file given
/// to it as an argument is given by its full path.</para>
/// <para>What is opened is the caller's to choose, and named in full: an address with its scheme or a full path the app itself holds, never text
/// from a file, the network or a person. A document opens in whatever program the person has set for it, as it would from Explorer. Each app
/// lists every place it starts a program in a test (<c>Sgc.TestSupport.ProgramStarts</c>).</para>
/// </summary>
public static class AsThePerson
{
    /// <summary>
    /// Opens <see cref="ProcessStartInfo.FileName"/> with its arguments and returns null, because a shell start gives no process. A start that was
    /// handed over and not answered in time (<see cref="ShellStartOutcome.TimedOut"/>) counts as opened, since it may still open.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The shell could not open it, and nothing was started; or the start has an argument no command line can carry, or is one
    /// <see cref="NotAsAsked"/> refuses.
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

    /// <summary>
    /// Why <paramref name="info"/> cannot be opened as it asks, or null when it can. For a log, never shown to a person; and for an app's tests,
    /// which give it the starts the app's windows build, since it opens nothing. Refused: nothing to open;
    /// both <see cref="ProcessStartInfo.Arguments"/> and <see cref="ProcessStartInfo.ArgumentList"/> (as <see cref="Process.Start(ProcessStartInfo)"/>
    /// refuses them); a null character in the name or the arguments; with <see cref="ProcessStartInfo.UseShellExecute"/> off, anything but a
    /// program by its full path ending in ".exe"; with it on, a name that is neither a full path nor an address with its scheme; arguments for
    /// anything but a program by its full path ending in ".exe"; and a verb, another account or its password, a working folder, redirected streams
    /// or their encodings, no window, a window style, a process group of its own, or Windows' own error box.
    /// </summary>
    public static string? NotAsAsked(ProcessStartInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        string name = info.FileName;
        if (string.IsNullOrWhiteSpace(name)) { return "Nothing was opened: the start names nothing to open."; }
        if (info.ArgumentList.Count > 0 && !string.IsNullOrEmpty(info.Arguments)) { return "Nothing was opened: the start gives both Arguments and ArgumentList."; }
        // Windows ends a name and a command line at a null character, so what was opened would not be what was asked for
        if (name.Contains('\0', StringComparison.Ordinal) || info.Arguments.Contains('\0', StringComparison.Ordinal)) { return "Nothing was opened: the start has a null character in it."; }
        bool full = Path.IsPathFullyQualified(name);
        bool program = full && EndsWith(name, ".exe");
        // Without the shell a name is a program, found where Windows looks for programs. The shell looks elsewhere and opens anything by its file type,
        // so only a full path to a program means the same to both.
        if (!info.UseShellExecute && !program) { return "Nothing was opened: a program started without the shell is named by its full path, ending in .exe."; }
        // By less than its full path a file is looked for from the folder the starting program is in, and that is this app's without administrator
        // rights and the desktop shell's with them.
        if (info.UseShellExecute && !full && !HasScheme(name)) { return "Nothing was opened: what the shell opens is named in full, by its full path or as an address with its scheme."; }
        // Arguments are quoted for a program that reads its line as C programs do. A batch file does not: cmd.exe reads its line by its own rules, where
        // & | ^ % < > mean something. And the shell may run one for a name that does not end in .bat or .cmd (a name with no ending, a shortcut).
        bool arguments = info.ArgumentList.Count > 0 || !string.IsNullOrEmpty(info.Arguments);
        if (arguments && !program) { return "Nothing was opened: only a program named by its full path, ending in .exe, is given arguments."; }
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
            : null;
        return more is null ? null : "Nothing was opened: a start as the signed-in person cannot take " + more + ".";
    }

    /// <summary>Whether the file <paramref name="name"/> is of the type <paramref name="extension"/>: Windows drops the spaces and full stops a name ends with.</summary>
    private static bool EndsWith(string name, string extension) => name.TrimEnd(' ', '.').EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether <paramref name="name"/> begins as an address does (RFC 3986, section 3.1): a letter, then letters, digits, "+" or "-", then a colon.
    /// One letter before the colon is a drive, never a scheme; and a full stop, which the RFC allows, is left out, since "notes.txt:stream" and
    /// "www.example.org:8080" are a file and a host, not addresses.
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
