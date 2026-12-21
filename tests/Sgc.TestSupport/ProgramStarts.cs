// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>One place in the code that starts a program, or builds what one is started from.</summary>
/// <param name="File">The file, from the repository's root, with forward slashes.</param>
/// <param name="Line">The line it is on.</param>
/// <param name="Kind">Which way of starting it is (<see cref="ProgramStarts.Kinds"/>).</param>
public sealed record ProgramStart(string File, int Line, string Kind);

/// <summary>
/// The check each app's tests, and the library's own, run over their code: every place that starts a program, or builds what one is started
/// from, is on a list with what it is for, so a new one fails until someone has looked at it and listed it. A copy of an app that carries on
/// with administrator rights opens pages and files through <c>Sgc.Core.AsThePerson</c>, so what it opens runs as the signed-in person; a start
/// made directly would pass the rights on, and this is where that is caught.
/// <para>It reads the code as text, with comments and the insides of strings blanked, and looks for each form a start is written in: a call split
/// over lines, a method group, <c>new Process</c>, <c>new()</c> for a declared <c>Process</c> or <c>ProcessStartInfo</c>, another name given to
/// either type. It is a check for mistakes, not a wall: code written to hide a start (through reflection, say) is not found.</para>
/// </summary>
public static class ProgramStarts
{
    private const string Diagnostics = @"(?:(?:global\s*::\s*)?System\s*\.\s*Diagnostics\s*\.\s*)";

    /// <summary>Each way of starting a program, or of building what one is started from, that the check looks for.</summary>
    public static IReadOnlyList<(string Kind, Regex Pattern)> Kinds { get; } =
    [
        ("Process.Start", new Regex(@"\bProcess\s*\.\s*Start\b", RegexOptions.CultureInvariant)),
        ("new Process", new Regex(@"\bnew\s+" + Diagnostics + @"?Process\s*[({]|\bProcess\s*\??\s+\w+\s*=\s*new\s*[({]", RegexOptions.CultureInvariant)),
        ("new ProcessStartInfo", new Regex(@"\bnew\s+" + Diagnostics + @"?ProcessStartInfo\b|\bProcessStartInfo\s*\??\s+\w+\s*=\s*new\s*[({]", RegexOptions.CultureInvariant)),
        ("another name for Process", new Regex(@"\busing\s+(?:static\s+|\w+\s*=\s*)" + Diagnostics + @"Process(?:StartInfo)?\s*;", RegexOptions.CultureInvariant)),
        ("AsThePerson", new Regex(@"\bAsThePerson\s*\.\s*\w+", RegexOptions.CultureInvariant)),
        ("UnelevatedShell", new Regex(@"\bUnelevatedShell\s*\.\s*\w+", RegexOptions.CultureInvariant)),
        ("ScExe.StartWithoutPrivileges", new Regex(@"\bScExe\s*\.\s*StartWithoutPrivileges\b", RegexOptions.CultureInvariant)),
        ("native start", new Regex(@"\b(CreateProcess\w*|ShellExecute\w*|WinExec)\b", RegexOptions.CultureInvariant)),
    ];

    /// <summary>
    /// Fails unless the starts in the C# files under <paramref name="folders"/> are exactly <paramref name="intended"/>: for each file and kind,
    /// written "src/App/Window.xaml.cs: Process.Start", how many there are. The message names what differs and where every start found is.
    /// </summary>
    /// <param name="root">The repository's root (<see cref="Repo.Root"/>).</param>
    /// <param name="folders">The folders to read, from the root, such as "src/SampleApp.App". Build output (<c>bin</c>, <c>obj</c>) is skipped.</param>
    /// <param name="intended">The intended places, by file and kind, with how many of each.</param>
    public static void AssertOnlyTheIntended(string root, IEnumerable<string> folders, IReadOnlyDictionary<string, int> intended)
    {
        ArgumentNullException.ThrowIfNull(intended);
        IReadOnlyList<ProgramStart> found = Find(root, folders);
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        foreach (ProgramStart start in found)
        {
            string key = start.File + ": " + start.Kind;
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        List<string> wrong = [];
        foreach (string key in counts.Keys.Union(intended.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            int has = counts.GetValueOrDefault(key), meant = intended.GetValueOrDefault(key);
            if (has != meant) { wrong.Add(key + ": " + has + " in the code, " + meant + " on the list"); }
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong) + Environment.NewLine + "Found:" + Environment.NewLine
            + string.Join(Environment.NewLine, found.Select(s => s.File + ":" + s.Line + " " + s.Kind)));
    }

    /// <summary>Every start in the C# files under <paramref name="folders"/> (from <paramref name="root"/>), in the order of the files' names.</summary>
    public static IReadOnlyList<ProgramStart> Find(string root, IEnumerable<string> folders)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(folders);
        List<ProgramStart> found = [];
        foreach (string folder in folders)
        {
            string source = Path.Combine(root, folder.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(Directory.Exists(source), "no such folder to read: " + source);   // a folder that was renamed must not pass by holding nothing
            foreach (string file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string name = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (name.Contains("/obj/", StringComparison.Ordinal) || name.Contains("/bin/", StringComparison.Ordinal)) { continue; }
                found.AddRange(FindIn(name, File.ReadAllText(file)));
            }
        }
        return found;
    }

    /// <summary>Every start in one file's <paramref name="text"/>, named <paramref name="file"/>.</summary>
    public static IReadOnlyList<ProgramStart> FindIn(string file, string text)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(text);
        string code = CodeOnly(text);
        List<ProgramStart> found = [];
        foreach ((string kind, Regex pattern) in Kinds)
        {
            foreach (Match m in pattern.Matches(code))
            {
                found.Add(new ProgramStart(file, code.AsSpan(0, m.Index).Count('\n') + 1, kind));
            }
        }
        return found;
    }

    /// <summary>The code with its comments and the insides of its strings and characters blanked, line breaks kept.</summary>
    public static string CodeOnly(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        StringBuilder s = new(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            char next = i + 1 < text.Length ? text[i + 1] : '\0';
            // @"..." (and $@"...", @$"..."), where a quotation mark is written twice: never a raw string, even when it begins with one
            bool verbatim = c == '"' && i > 0 && (text[i - 1] == '@' || (text[i - 1] == '$' && i > 1 && text[i - 2] == '@'));
            if (c == '/' && next == '/')
            {
                while (i < text.Length && text[i] != '\n') { s.Append(' '); i++; }
            }
            else if (c == '/' && next == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                Blank(s, text, i, end);
                i = end;
            }
            else if (c == '"' && !verbatim && next == '"' && i + 2 < text.Length && text[i + 2] == '"')
            {
                int quotes = 0;
                while (i + quotes < text.Length && text[i + quotes] == '"') { quotes++; }
                string fence = new('"', quotes);
                int end = text.IndexOf(fence, i + quotes, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + quotes;
                s.Append('"');
                Blank(s, text, i + 1, end - 1);
                s.Append('"');
                i = end;
            }
            else if (c == '"' || c == '\'')
            {
                int j = i + 1;
                while (j < text.Length)
                {
                    if (verbatim && text[j] == '"' && j + 1 < text.Length && text[j + 1] == '"') { j += 2; continue; }
                    if (!verbatim && text[j] == '\\') { j += 2; continue; }
                    if (text[j] == c || (!verbatim && text[j] == '\n')) { break; }
                    j++;
                }
                int end = Math.Min(j + 1, text.Length);
                s.Append(c);
                Blank(s, text, i + 1, end - 1);
                if (end - 1 > i) { s.Append(text[end - 1]); }
                i = end;
            }
            else
            {
                s.Append(c);
                i++;
            }
        }
        return s.ToString();
    }

    private static void Blank(StringBuilder s, string text, int from, int to)
    {
        for (int k = from; k < to; k++) { s.Append(text[k] == '\n' ? '\n' : ' '); }
    }
}
