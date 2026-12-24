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
/// from, is on a list with what it is for, so a new one fails until someone has looked at it and listed it. A copy of an app that carries
/// on with administrator rights opens pages and files through <c>Sgc.Core.AsThePerson</c>, so what it opens runs as the signed-in person; a
/// start made directly would pass the rights on, and this is where that is caught.
/// <para>It reads the code as text, with comments, <c>#</c> lines and the words of strings blanked (the code inside an interpolated
/// string's braces is read, up to the colon that says how the value is written), and
/// looks for the forms a start is written in: a call split over lines, a method group, <c>new Process</c>, and <c>new()</c> where the type
/// is declared with it (a variable, a field, a property or a member written with <c>=&gt;</c>) or where what it sets says what it is
/// (<c>StartInfo</c>; <c>UseShellExecute</c>, <c>FileName</c>, <c>ArgumentList</c>), and a native start imported under another name
/// (<c>EntryPoint</c>). Another name given to <c>Process</c>, <c>ProcessStartInfo</c>, their namespace, one of the family's own starts,
/// <c>Launcher</c> or <c>Interaction</c> (<c>using P = …</c>, <c>using static …</c>) always fails,
/// listed or not, because a start under another name is not found.</para>
/// <para>It is a check for mistakes, not a wall. Not found, among others: a bare <c>new()</c> whose type is declared elsewhere (a field
/// filled later, a parameter given one in the body, a <c>StartInfo</c> set on its own, a <c>return</c>, an argument), is inside another
/// type (a list, an array, a tuple or a delegate of them), or is on a property's <c>get =&gt;</c>, a generic method or one with brackets in
/// its parameters; one more than 4,000 characters after its <c>=</c>; a start through a class made from <c>Process</c>, through reflection
/// or under a name written to hide it; what follows an unclosed comment or string in text an <c>#if</c> leaves out; and anything outside
/// the C# files of the folders it is given (a new project is not read until its folder is given; folders named <c>bin</c> and <c>obj</c>
/// are build output and skipped). The list counts starts by file and kind:
/// it does not say what each one opens, which is the reader's to check when the count changes.</para>
/// </summary>
public static class ProgramStarts
{
    /// <summary>
    /// The kind that is never allowed: another name for <c>Process</c>, <c>ProcessStartInfo</c>, their namespace, or one of the family's
    /// own starts (<c>AsThePerson</c>, <c>UnelevatedShell</c>, <c>ScExe</c>),
    /// or of Windows' <c>Launcher</c> or Visual Basic's <c>Interaction</c>.
    /// </summary>
    public const string AnotherName = "another name for a start";

    private const string Diagnostics = @"(?:(?:global\s*::\s*)?System\s*\.\s*Diagnostics\s*\.\s*)";

    // a declaration with a target-typed new in what it is given: "T x = new(", "T? x = new {", "T X { get; } = new(", "T X => new(",
    // "T Make(int a) => new(", "T x = ok ? new(a) : new(b)", "T X => _x ??= new()". It looks 4,000 characters ahead, blanked comments
    // counted, so text with no end of statement is still read quickly. A closing bracket that nothing after the "=" opened ends it (the
    // "open" group counts them): it closes a list of parameters, and what follows "void M(Process? p = null)" is another statement
    private const string DeclaredNew =
        @"\s*\??\s+\w+\s*(?:\([^()]*\)\s*)?(?:\{[^{}]*\}\s*)?=>?(?:[^;()]|(?<open>\()|(?<-open>\))){0,4000}?\bnew\s*[({]";

    private const string Named = @"(?:Process|ProcessStartInfo|UnelevatedShell|AsThePerson|ScExe|Launcher|Interaction)";

    /// <summary>Each way of starting a program, or of building what one is started from, that the check looks for.</summary>
    public static IReadOnlyList<(string Kind, Regex Pattern)> Kinds { get; } =
    [
        ("Process.Start", new Regex(@"\bProcess\s*\.\s*Start\b", RegexOptions.CultureInvariant)),
        ("new Process",
            new Regex(@"\bnew\s+" + Diagnostics + @"?Process\s*[({]|\bProcess" + DeclaredNew
                + @"|\bnew\s*(?:\(\s*\)\s*)?\{\s*StartInfo\s*=", RegexOptions.CultureInvariant)),
        ("new ProcessStartInfo", new Regex(@"\bnew\s+" + Diagnostics + @"?ProcessStartInfo\b|\bProcessStartInfo" + DeclaredNew
            + @"|\bnew\s*(?:\([^()]*\)\s*)?\{[^{}]*\b(?:UseShellExecute|FileName|ArgumentList)\s*=", RegexOptions.CultureInvariant)),
        (AnotherName, new Regex(@"\busing\s+(?:static\s+|\w+\s*=\s*)(?:global\s*::\s*)?(?:\w+\s*\.\s*)*" + Named + @"\s*;"
            + @"|\busing\s+\w+\s*=\s*(?:global\s*::\s*)?System\s*\.\s*Diagnostics\s*;", RegexOptions.CultureInvariant)),
        ("AsThePerson", new Regex(@"\bAsThePerson\s*\.\s*\w+", RegexOptions.CultureInvariant)),
        ("UnelevatedShell", new Regex(@"\bUnelevatedShell\s*\.\s*\w+", RegexOptions.CultureInvariant)),
        ("ScExe.StartWithoutPrivileges", new Regex(@"\bScExe\s*\.\s*StartWithoutPrivileges\b", RegexOptions.CultureInvariant)),
        ("native start", new Regex(@"\b(CreateProcess\w*|ShellExecute\w*|WinExec)\b", RegexOptions.CultureInvariant)),
        // Windows.System.Launcher and Visual Basic's Shell: starts these apps have no use for
        ("other start", new Regex(@"\bLauncher\s*\.\s*Launch\w+|\bInteraction\s*\.\s*Shell\b", RegexOptions.CultureInvariant)),
    ];

    /// <summary>
    /// Fails unless the starts in the C# files under <paramref name="folders"/> are exactly <paramref name="intended"/>: for each file and
    /// kind, written "src/App/Window.xaml.cs: Process.Start", how many there are. The message names what differs and where every start
    /// found is. Another name for <c>Process</c> (<see cref="AnotherName"/>) fails even when it is listed.
    /// </summary>
    /// <param name="root">The repository's root (<see cref="Repo.Root"/>).</param>
    /// <param name="folders">The folders to read, from the root, such as "src/SampleApp.App". Build output (<c>bin</c>, <c>obj</c>) is
    /// skipped.</param>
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
        // under another name a start is not found, so the name itself is the mistake: no list makes it right
        List<string> wrong = [.. found.Where(s => s.Kind == AnotherName).Select(s => s.File + ":" + s.Line + ": " + AnotherName
            + ": write the class by its own name, since a start under another name is not found")];
        foreach (string key in counts.Keys.Union(intended.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            int has = counts.GetValueOrDefault(key), meant = intended.GetValueOrDefault(key);
            if (has != meant) { wrong.Add(key + ": " + has + " in the code, " + meant + " on the list"); }
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong) + Environment.NewLine + "Found:" + Environment.NewLine
            + string.Join(Environment.NewLine, found.Select(s => s.File + ":" + s.Line + " " + s.Kind)));
    }

    /// <summary>Every start in the C# files under <paramref name="folders"/> (from <paramref name="root"/>), in the order of the files'
    /// names.</summary>
    public static IReadOnlyList<ProgramStart> Find(string root, IEnumerable<string> folders)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(folders);
        List<ProgramStart> found = [];
        foreach (string folder in folders)
        {
            string source = Path.Combine(root, folder.Replace('/', Path.DirectorySeparatorChar));
            // a folder that was renamed must not pass by holding nothing
            Assert.True(Directory.Exists(source), "no such folder to read: " + source);
            foreach (string file in Repo.SourceFiles(source, ".cs").Order(StringComparer.Ordinal))
            {
                string name = Path.GetRelativePath(root, file).Replace('\\', '/');
                found.AddRange(FindIn(name, File.ReadAllText(file)));
            }
        }
        return found;
    }

    // A native start imported under another name: [DllImport("shell32.dll", EntryPoint = "ShellExecuteW")] static extern nint Open(...).
    // The name is in a string, so this one is looked for in the text as written (and so is found in a comment too).
    private static readonly Regex ImportedByName = new(@"\bEntryPoint\s*=\s*@?""(?:CreateProcess|ShellExecute|WinExec)\w*""",
        RegexOptions.CultureInvariant);

    /// <summary>Every start in one file's <paramref name="text"/>, named <paramref name="file"/>.</summary>
    public static IReadOnlyList<ProgramStart> FindIn(string file, string text)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(text);
        string code = CodeOnly(text);
        List<ProgramStart> found = [];
        foreach (Match m in ImportedByName.Matches(text))
        {
            found.Add(new ProgramStart(file, text.AsSpan(0, m.Index).Count('\n') + 1, "native start"));
        }
        foreach ((string kind, Regex pattern) in Kinds)
        {
            foreach (Match m in pattern.Matches(code))
            {
                found.Add(new ProgramStart(file, code.AsSpan(0, m.Index).Count('\n') + 1, kind));
            }
        }
        return found;
    }

    /// <summary>
    /// The code with its comments, its <c>#</c> lines and the words of its strings and characters blanked, every character in its place and
    /// line breaks kept. The code between the braces of an interpolated string is kept, up to the colon that says how the value is written.
    /// </summary>
    public static string CodeOnly(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        StringBuilder s = new(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            Code(text, ref i, s, closing: 0);
            // never left by the top level; kept so the scan always ends
            if (i < text.Length)
            {
                s.Append(text[i]);
                i++;
            }
        }
        return s.ToString();
    }

    /// <summary>
    /// Reads code from <paramref name="i"/>. With <paramref name="closing"/> above zero it is the code in an interpolated string's braces,
    /// and it ends, without taking them, at the closing braces that are not the code's own.
    /// </summary>
    private static void Code(string text, ref int i, StringBuilder s, int closing)
    {
        int depth = 0;   // the brackets of every kind open in the braces' own code
        while (i < text.Length)
        {
            char c = text[i];
            char next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '#' && FirstOnItsLine(text, i))
            {
                // #region, #error, #pragma: words, not code
                while (i < text.Length && text[i] != '\n')
                {
                    s.Append(' ');
                    i++;
                }
            }
            else if (closing > 0 && depth == 0 && c == ':')
            {
                // {value:format}: from the colon to the closing brace is how the value is written, not code ("HH//mm" is not a comment). C#
                // takes the first colon outside the braces' own brackets as that one, whatever follows it:
                // global:: there needs brackets round it
                while (i < text.Length && text[i] != '}')
                {
                    s.Append(text[i] == '\n' ? '\n' : ' ');
                    i++;
                }
                return;
            }
            else if (c == '/' && next == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    s.Append(' ');
                    i++;
                }
            }
            else if (c == '/' && next == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                Blank(s, text, i, end);
                i = end;
            }
            else if (c is '$' or '@' or '"')
            {
                // the marks before a string: $ for braces that hold code (more than one before a raw string),
                // @ for one where a quotation mark is written twice
                int quote = i, dollars = 0;
                bool verbatim = false;
                while (quote < text.Length && text[quote] is '$' or '@')
                {
                    if (text[quote] == '$') { dollars++; } else { verbatim = true; }
                    quote++;
                }
                // @name, or a stray mark
                if (quote >= text.Length || text[quote] != '"')
                {
                    s.Append(c);
                    i++;
                    continue;
                }
                s.Append(text, i, quote - i);
                i = quote;
                String(text, ref i, s, dollars, verbatim);
            }
            else if (c == '\'')
            {
                int j = i + 1;
                while (j < text.Length && text[j] != '\'' && text[j] != '\n')
                {
                    j += text[j] == '\\' && j + 1 < text.Length && text[j + 1] != '\n' ? 2 : 1;
                }
                int end = Math.Min(j + 1, text.Length);
                s.Append(c);
                Blank(s, text, i + 1, end - 1);
                if (end - 1 > i) { s.Append(text[end - 1]); }
                i = end;
            }
            else if (closing > 0 && c == '}' && depth == 0)
            {
                return;
            }
            else
            {
                if (closing > 0 && c is '{' or '(' or '[') { depth++; }
                if (closing > 0 && c is '}' or ')' or ']' && depth > 0) { depth--; }
                s.Append(c);
                i++;
            }
        }
    }

    /// <summary>Whether only spaces and tabs come before <paramref name="i"/> on its line.</summary>
    private static bool FirstOnItsLine(string text, int i)
    {
        for (int k = i - 1; k >= 0 && text[k] != '\n'; k--)
        {
            if (text[k] is not (' ' or '\t')) { return false; }
        }
        return true;
    }

    /// <summary>Reads the string whose first quotation mark is at <paramref name="i"/>, blanking its words and keeping the code in its
    /// braces.</summary>
    private static void String(string text, ref int i, StringBuilder s, int dollars, bool verbatim)
    {
        int quotes = 0;
        while (i + quotes < text.Length && text[i + quotes] == '"') { quotes++; }
        bool raw = !verbatim && quotes >= 3;   // """...""": it ends at as many quotation marks as it began with
        int fence = raw ? quotes : 1;
        s.Append('"');
        Blank(s, text, i + 1, i + fence);
        i += fence;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '"')
            {
                if (verbatim && i + 1 < text.Length && text[i + 1] == '"')
                {
                    s.Append("  ");
                    i += 2;
                    continue;
                }
                int run = 0;
                while (i + run < text.Length && text[i + run] == '"') { run++; }
                if (run >= fence)
                {
                    Blank(s, text, i, i + run - 1);   // a raw string may end in quotation marks of its own: the last ones close it
                    s.Append('"');
                    i += run;
                    return;
                }
                Blank(s, text, i, i + run);
                i += run;
            }
            else if (!raw && !verbatim && c == '\\')
            {
                Blank(s, text, i, Math.Min(i + 2, text.Length));
                i = Math.Min(i + 2, text.Length);
            }
            else if (!raw && !verbatim && c == '\n')
            {
                return;   // not closed on its line: not a string C# takes, and the rest is read as code
            }
            else if (dollars > 0 && c == '{')
            {
                int run = 0;
                while (i + run < text.Length && text[i + run] == '{') { run++; }
                // a raw string's braces hold code when there are as many as its $ signs; elsewhere two together are one written brace
                bool code = raw ? run >= dollars : run % 2 == 1;
                int open = raw ? dollars : 1;
                if (!code)
                {
                    Blank(s, text, i, i + run);
                    i += run;
                    continue;
                }
                Blank(s, text, i, i + run - open);
                s.Append('{', open);
                i += run;
                Code(text, ref i, s, closing: open);
                for (int k = 0; k < open && i < text.Length && text[i] == '}'; k++)
                {
                    s.Append('}');
                    i++;
                }
            }
            else
            {
                s.Append(c == '\n' ? '\n' : ' ');
                i++;
            }
        }
    }

    private static void Blank(StringBuilder s, string text, int from, int to)
    {
        for (int k = from; k < to; k++) { s.Append(text[k] == '\n' ? '\n' : ' '); }
    }
}
