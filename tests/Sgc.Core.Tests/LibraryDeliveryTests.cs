// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;

namespace Sgc.Core.Tests;

/// <summary>
/// The apps take the library as a git submodule pinned to one commit, and no package of it is published (docs/decisions.md, 22 Dec 2026).
/// These tests fail when the decision is missing or a document of the library promises a package of it again.
/// Research notes keep what was found at the time.
/// </summary>
public sealed partial class LibraryDeliveryTests
{
    [Fact]
    public void TheDecisionThatTheLibraryStaysASubmoduleIsRecorded()
    {
        string decisions = File.ReadAllText(Path.Combine(RepoRoot.Path, "docs", "decisions.md"));
        Assert.Contains("**The library stays a git submodule until someone outside the family needs it on its own** (#168)",
            decisions, StringComparison.Ordinal);
        Assert.Contains("No NuGet package of the library is published and none is planned.", decisions, StringComparison.Ordinal);
        Assert.Contains("git submodule", File.ReadAllText(Path.Combine(RepoRoot.Path, "README.md")), StringComparison.Ordinal);
    }

    [Fact]
    public void NoDocumentOfTheLibraryPromisesAPackageOfIt()
    {
        string research = Path.Combine(RepoRoot.Path, "docs", "research") + Path.DirectorySeparatorChar;
        List<string> promises = [];
        foreach (string file in Directory.EnumerateFiles(RepoRoot.Path, "*.md", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(RepoRoot.Path, file);
            if (file.StartsWith(research, StringComparison.OrdinalIgnoreCase)
                || rel.Split(Path.DirectorySeparatorChar).Any(p => p is ".git" or "bin" or "obj" or "node_modules"))
            {
                continue;
            }
            foreach (Match m in Promise().Matches(File.ReadAllText(file)))
            {
                if (!m.Value.Contains("No NuGet package of the library is published", StringComparison.Ordinal)
                    && !m.Value.Contains("This replaces Chappa'ai's entry of 2 Dec 2026", StringComparison.Ordinal))
                {
                    promises.Add($"{rel}: {m.Value}");
                }
            }
        }
        Assert.True(promises.Count == 0, string.Join(Environment.NewLine, promises));
    }

    /// <summary>A sentence naming the library (or sgc-shared) and a package feed together.</summary>
    [GeneratedRegex(@"[^.\n]*(?:the library|sgc-shared|Sgc\.(?:Core|Shell|Setup))[^.\n]*(?:NuGet|nuget\.org)[^.\n]*",
        RegexOptions.IgnoreCase)]
    private static partial Regex Promise();
}
