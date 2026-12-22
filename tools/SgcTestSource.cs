// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
// Reads the tests in a C# source file, for tools\Test-WeakenedTests.ps1: each test method, its number of cases, whether it is skipped and how many
// asserts it has. Comments and the insides of strings are blanked first, so a test in a comment is no test, and a bracket in a string is no bracket.
// It reads the text and builds nothing, so it does not see what a build leaves out (#if, a file taken out of a project): the check's comparison of the
// tests that really ran does. Windows PowerShell compiles it (Add-Type), so it keeps to C# 5.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Sgc.Checks
{
    /// <summary>One test method.</summary>
    public sealed class TestEntry
    {
        public string Class = "";
        public string Name = "";
        public string Attribute = "";
        /// <summary>One, or the number of InlineData rows.</summary>
        public int Cases;
        /// <summary>The attributes that take cases from a list (MemberData, ClassData, one of our own), whose length the source does not show.</summary>
        public int Lists;
        public int Asserts;
        public int Line;
        /// <summary>The words of each Skip = "..." on the method; "?" for one that is not plain text there.</summary>
        public List<string> Skips = new List<string>();
        public string Key { get { return Class + "." + Name; } }
        /// <summary>Whether its own attribute may skip it (ElevatedFact, not Fact or Theory).</summary>
        public bool MaySkip { get { return Attribute != "Fact" && Attribute != "Theory"; } }
    }

    /// <summary>What was read of one file.</summary>
    public sealed class TestFile
    {
        public List<TestEntry> Tests = new List<TestEntry>();
        /// <summary>Warnings switched off with no reason beside them: line and what is off.</summary>
        public List<string> NoReason = new List<string>();
        /// <summary>The lines whose comment holds a test attribute.</summary>
        public List<int> Commented = new List<int>();
        /// <summary>The warnings switched off, with a reason or without.</summary>
        public int Suppressions;
        /// <summary>The words of each #if and #elif.</summary>
        public List<string> Conditions = new List<string>();
        /// <summary>Tests that say while they run that they are skipped (Assert.Skip, t.Skip, -Skip).</summary>
        public int SkipCalls;
        /// <summary>PowerShell: how many It are skipped whatever happens (-Skip or -Pending with no condition).</summary>
        public int SkippedIts;
    }

    public static class TestSource
    {
        // no pattern may run for long, whatever a file holds: a time-out ends the check, it is no pass
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);
        private const string Before = @"(?<=[\[,]\s*)(?:\w+\s*:(?!:)\s*)?(?:global\s*::\s*)?(?:\w+\s*\.\s*)*";   // [method: global::Xunit.
        private static readonly Regex Method = new Regex(
            @"(?<attrs>(?:\[(?=\s*[A-Za-z_@\\])(?>[^\[\]]|(?<d>\[)|(?<-d>\]))*(?(d)(?!))\](?>\s*))+)(?:(?:public|internal|private|protected|static|async|unsafe|new|virtual|override|sealed|partial)(?>\s+))*(?=[A-Za-z_@])[\w.<>\[\],?\s]+?(?<!\s)(?>\s+)@?(?<name>\w+)\s*(?:<[^<>()]*>\s*)?\(",
            RegexOptions.CultureInvariant, Limit);
        private static readonly Regex TestAttribute = new Regex(Before + @"(?<n>\w*(?:Fact|Theory))(?:Attribute)?(?=\s*[\](,])", RegexOptions.CultureInvariant, Limit);
        private static readonly Regex Data = new Regex(Before + @"(?<n>\w*Data)(?:Attribute)?(?:\s*<[^<>()]*>)?(?=\s*[\](,])", RegexOptions.CultureInvariant, Limit);
        private static readonly Regex SkipSet = new Regex(@"\bSkip\s*=\s*", RegexOptions.CultureInvariant);
        private static readonly Regex ClassName = new Regex(@"\b(?:class|struct|record)\s+(?<n>\w+)", RegexOptions.CultureInvariant);
        private static readonly Regex Assertion = new Regex(@"\bAssert\w*\s*[.(]|\.\s*Should\s*\(", RegexOptions.CultureInvariant);
        private static readonly Regex Suppress = new Regex(@"(?<=[\[,]\s*(?:\w+\s*:\s*)?)(?:\w+\s*\.\s*)*(?:Unconditional)?SuppressMessage(?:Attribute)?\s*\(", RegexOptions.CultureInvariant);
        private static readonly Regex InComment = new Regex(@"\[\s*(?:InlineData\s*\(|(?:\w*Fact|\w*Theory|MemberData|ClassData)\s*[\](])", RegexOptions.CultureInvariant);

        public static TestFile Read(string text)
        {
            TestFile file = new TestFile();
            char[] masked = text.ToCharArray();
            List<int> pragmas = new List<int>();
            List<int[]> comments = new List<int[]>();
            Mask(text, masked, 0, false, pragmas, comments);
            string code = new string(masked);
            file.SkipCalls = Regex.Matches(code, @"\bAssert\s*\.\s*Skip\w*\s*\(").Count;
            foreach (int[] c in comments) { if (InComment.IsMatch(text.Substring(c[0], c[1] - c[0]))) { file.Commented.Add(LineOf(text, c[0])); } }

            List<Match> classes = new List<Match>();
            foreach (Match m in ClassName.Matches(code)) { classes.Add(m); }
            List<int> starts = new List<int>();
            for (Match m = Method.Match(code); m.Success; m = Method.Match(code, m.Index + m.Length))
            {
                Group attrs = m.Groups["attrs"];
                Match kind = TestAttribute.Match(attrs.Value);
                if (!kind.Success) { continue; }
                TestEntry t = new TestEntry();
                t.Name = m.Groups["name"].Value;
                t.Attribute = kind.Groups["n"].Value;
                for (int i = classes.Count - 1; i >= 0; i--) { if (classes[i].Index < m.Index && Holds(code, classes[i].Index, m.Index)) { t.Class = classes[i].Groups["n"].Value; break; } }
                int rows = 0;
                foreach (Match d in Data.Matches(attrs.Value)) { if (d.Groups["n"].Value == "InlineData") { rows++; } else { t.Lists++; } }
                t.Cases = Math.Max(1, rows);
                t.Line = LineOf(text, m.Groups["name"].Index);
                foreach (Match s in SkipSet.Matches(attrs.Value))
                {
                    int at = attrs.Index + s.Index + s.Length;
                    int end = at < code.Length && code[at] == '"' ? code.IndexOf('"', at + 1) : -1;
                    string rest = end > 0 ? code.Substring(end + 1).TrimStart() : "";
                    t.Skips.Add(end > 0 && (rest.StartsWith(")", StringComparison.Ordinal) || rest.StartsWith(",", StringComparison.Ordinal)) ? text.Substring(at + 1, end - at - 1) : "?");
                }
                if (attrs.Value.IndexOf('\\') >= 0) { t.Skips.Add("?"); }   // a letter written as \u0053: nobody does, and it could hide a Skip
                starts.Add(m.Index);
                file.Tests.Add(t);
            }
            for (int i = 0; i < file.Tests.Count; i++)
            {
                int from = starts[i], to = i + 1 < starts.Count ? starts[i + 1] : code.Length;
                file.Tests[i].Asserts = Assertion.Matches(code.Substring(from, to - from)).Count;
            }

            // a warning switched off: a comment on the line, or on the line before, says why
            string[] lines = text.Split('\n');
            foreach (int p in pragmas)
            {
                int n = LineOf(text, p);
                string line = lines[n - 1].Trim();
                Match off = Regex.Match(line, @"^#\s*(?<what>pragma\s+warning\s+disable\b[^/]*|(?:el)?if\b.*)");
                if (!off.Success) { continue; }
                if (!off.Groups["what"].Value.StartsWith("pragma", StringComparison.Ordinal)) { file.Conditions.Add(off.Groups["what"].Value.Trim()); continue; }
                file.Suppressions++;
                int up = n - 2; while (up >= 0 && Regex.IsMatch(lines[up], @"^\s*#\s*pragma\s+warning\s+disable\b")) { up--; }   // one reason above a few of them
                string before = up >= 0 ? lines[up].Trim() : "";
                if (!Regex.IsMatch(line, @"/[/*]\s*\w+") && !Regex.IsMatch(before, @"^(//\s*\w+|.*\*/$)")) { file.NoReason.Add(n + ": " + off.Groups["what"].Value.Trim()); }
            }
            foreach (Match s in Suppress.Matches(code))
            {
                file.Suppressions++;
                int n = LineOf(text, s.Index), depth = 0, i = s.Index + s.Length - 1;
                for (; i < code.Length; i++) { if (code[i] == '(') { depth++; } else if (code[i] == ')' && --depth == 0) { break; } }
                string own = text.Substring(s.Index, Math.Min(i + 1, text.Length) - s.Index);
                string before = n > 1 ? lines[n - 2].Trim() : "";
                if (!Regex.IsMatch(own, @"Justification\s*=\s*(?:@?""(?!<Pending>)[^""]*\w|[A-Za-z_])") && !Regex.IsMatch(lines[n - 1], @"\]\s*//\s*\w+") && !Regex.IsMatch(before, @"^//\s*\w+")) { file.NoReason.Add(n + ": SuppressMessage"); }
            }
            return file;
        }

        // whether the class that starts at one place is still open at another
        private static bool Holds(string code, int from, int to)
        {
            int depth = 0; bool opened = false;
            for (int i = from; i < to; i++)
            {
                if (code[i] == '{') { depth++; opened = true; }
                else if (code[i] == '}' && --depth == 0 && opened) { return false; }
                else if (code[i] == ';' && !opened) { return false; }
            }
            return opened;
        }

        private static int LineOf(string text, int at)
        {
            int n = 1;
            for (int i = 0; i < at; i++) { if (text[i] == '\n') { n++; } }
            return n;
        }

        private static void Blank(char[] m, int from, int to, char with) { for (int i = from; i < to && i < m.Length; i++) { if (m[i] != '\n' && m[i] != '\r') { m[i] = with; } } }

        // blanks comments (to spaces) and what strings hold (to _), and returns where it stopped: the end, or the } that closes an interpolation
        private static int Mask(string s, char[] m, int i, bool hole, List<int> hashes, List<int[]> comments)
        {
            int depth = 0; bool lineStart = !hole;
            while (i < s.Length)
            {
                char c = s[i], n = i + 1 < s.Length ? s[i + 1] : '\0';
                if (c == '\n') { lineStart = !hole; i++; continue; }
                if (char.IsWhiteSpace(c) || c == '\uFEFF') { i++; continue; }
                if (c == '#' && lineStart)
                {
                    int end = s.IndexOf('\n', i); if (end < 0) { end = s.Length; }
                    hashes.Add(i); Blank(m, i, end, ' '); i = end; continue;
                }
                lineStart = false;
                if (c == '/' && (n == '/' || n == '*'))
                {
                    int end = n == '/' ? s.IndexOf('\n', i) : s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    end = end < 0 ? s.Length : n == '/' ? end : end + 2;
                    comments.Add(new int[] { i, end }); Blank(m, i, end, ' '); i = end; continue;
                }
                if (c == '\'')
                {
                    int end = n == '\\' ? s.IndexOf('\'', i + 3) : (i + 2 < s.Length && s[i + 2] == '\'' ? i + 2 : -1);
                    if (end < 0) { i++; continue; }
                    Blank(m, i, end + 1, '_'); i = end + 1; continue;
                }
                if (c == '"' || ((c == '$' || c == '@') && StringStart(s, i) > 0)) { i = String(s, m, i, hashes, comments); continue; }
                if (hole)
                {
                    if (c == '{' || c == '(' || c == '[') { depth++; }
                    else if (c == '}' && depth == 0) { return i; }
                    else if (c == ':' && n == ':') { i++; }
                    else if (c == ':' && depth == 0) { while (i < s.Length && s[i] != '}') { i++; } continue; }   // how it is written ({d:dd//MM}): plain text up to the }
                    else if (c == '}' || c == ')' || c == ']') { depth--; }
                }
                i++;
            }
            return i;
        }

        // where the quote of a string that starts with $ or @ is, or 0
        private static int StringStart(string s, int i)
        {
            int q = i;
            while (q < s.Length && (s[q] == '$' || s[q] == '@')) { q++; }
            return q < s.Length && s[q] == '"' ? q : 0;
        }

        private static int String(string s, char[] m, int i, List<int> hashes, List<int[]> comments)
        {
            int q = s[i] == '"' ? i : StringStart(s, i);
            string lead = s.Substring(i, q - i);
            int quotes = 0; while (q + quotes < s.Length && s[q + quotes] == '"') { quotes++; }
            if (quotes >= 3 && lead.IndexOf('@') < 0)   // @"""a"" is a quote doubled, not a raw string
            {
                int end = q + quotes;
                while (end < s.Length)
                {
                    int run = 0; while (end + run < s.Length && s[end + run] == '"') { run++; }
                    if (run >= quotes) { end += run; break; }
                    end += Math.Max(run, 1);
                }
                Blank(m, q + 1, end - 1, '_'); return end;
            }
            bool verbatim = lead.IndexOf('@') >= 0, holes = lead.IndexOf('$') >= 0;
            int p = q + 1;
            while (p < s.Length)
            {
                char c = s[p], n = p + 1 < s.Length ? s[p + 1] : '\0';
                if (!verbatim && c == '\\') { p += 2; continue; }
                if (c == '"') { if (verbatim && n == '"') { p += 2; continue; } break; }
                if (!verbatim && !holes && c == '\n') { break; }   // not a string after all: never past its line
                if (holes && c == '{') { if (n == '{') { p += 2; continue; } p = Mask(s, m, p + 1, true, hashes, comments) + 1; continue; }
                p++;
            }
            Blank(m, q + 1, p, '_');
            return Math.Min(p + 1, s.Length);
        }
    }

    /// <summary>Files out of git's history, all through one git (cat-file --batch).</summary>
    public sealed class GitFiles : IDisposable
    {
        private readonly Process _git;
        private readonly Stream _out;
        public GitFiles(string git, string repo)
        {
            ProcessStartInfo psi = new ProcessStartInfo(git, "cat-file --batch");
            psi.WorkingDirectory = repo; psi.UseShellExecute = false; psi.RedirectStandardInput = true; psi.RedirectStandardOutput = true; psi.CreateNoWindow = true;
            _git = Process.Start(psi);
            _out = new BufferedStream(_git.StandardOutput.BaseStream, 65536);
            // a console set to UTF-8 makes Windows PowerShell's first line start with a byte-order mark: a first line of nothing takes it
            _git.StandardInput.BaseStream.WriteByte(10); _git.StandardInput.BaseStream.Flush(); ReadLine();
        }
        private string ReadLine()
        {
            List<byte> b = new List<byte>(); int c;
            while ((c = _out.ReadByte()) >= 0 && c != 10) { b.Add((byte)c); }
            if (c < 0) { throw new IOException("git ended before it answered"); }
            return Encoding.UTF8.GetString(b.ToArray());
        }
        /// <summary>The text git keeps under a file's id.</summary>
        public string Text(string id)
        {
            byte[] ask = Encoding.ASCII.GetBytes(id + "\n");
            _git.StandardInput.BaseStream.Write(ask, 0, ask.Length); _git.StandardInput.BaseStream.Flush();
            string head = ReadLine();
            Match m = Regex.Match(head, "^[0-9a-f]+ blob ([0-9]+)$");
            if (!m.Success) { throw new IOException("git answered '" + head + "'"); }
            byte[] bytes = new byte[int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)];
            for (int at = 0; at < bytes.Length;) { int n = _out.Read(bytes, at, bytes.Length - at); if (n <= 0) { throw new IOException("git ended in the middle of a file"); } at += n; }
            _out.ReadByte();
            return new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false), true).ReadToEnd();
        }
        public void Dispose()
        {
            try { _git.StandardInput.Close(); } catch (IOException) { }
            if (!_git.WaitForExit(5000)) { try { _git.Kill(); } catch (InvalidOperationException) { } }
            _git.Dispose();
        }
    }
}
