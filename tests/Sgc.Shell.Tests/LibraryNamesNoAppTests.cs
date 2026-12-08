// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;

namespace Sgc.Shell.Tests;

/// <summary>The shared library names no app (issue sgc-labs/sgc-shared#50): an app's name comes from the app, never from the library.</summary>
public sealed partial class LibraryNamesNoAppTests
{
    // An issue reference (sgc-labs/PuddleJumper#24) and a repository name in a URL (github.com/sgc-labs/Chappaai) are not the app's name in a sentence.
    [GeneratedRegex(@"sgc-labs/[A-Za-z\-]+#\d+|github\.com/sgc-labs/[A-Za-z\-]+", RegexOptions.IgnoreCase)]
    private static partial Regex Allowed();

    [GeneratedRegex(@"Puddle Jumper|Chappa'ai|MALP")]
    private static partial Regex AppName();

    private static string RepoRoot
    {
        get
        {
            string? dir = AppContext.BaseDirectory;
            while (dir is not null && !File.Exists(Path.Combine(dir, "AGENTS.md"))) { dir = Path.GetDirectoryName(dir); }
            return dir ?? throw new InvalidOperationException("The repository root was not found.");
        }
    }

    [Fact]
    public void NoSourceFileOfTheLibraryNamesAnApp()
    {
        string src = Path.Combine(RepoRoot, "src");
        char sep = Path.DirectorySeparatorChar;
        List<string> found = [];
        foreach (string file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
                     .Where(f => !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}obj{sep}")))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string cleaned = Allowed().Replace(lines[i], string.Empty);
                if (AppName().IsMatch(cleaned)) { found.Add($"{Path.GetRelativePath(RepoRoot, file)}:{i + 1}: {lines[i].Trim()}"); }
            }
        }
        Assert.True(found.Count == 0, "The library names an app:" + Environment.NewLine + string.Join(Environment.NewLine, found));
    }
}
