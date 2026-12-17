// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace Sgc.Core.Tests;

/// <summary>What the repository's own build and update settings promise, read from the files themselves.</summary>
public sealed class RepositoryChecksTests
{
    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot.Library, relative.Replace('/', Path.DirectorySeparatorChar))).ReplaceLineEndings("\n");

    /// <summary>The part of dependabot.yml for one kind of package, without its comments.</summary>
    private static string Dependabot(string ecosystem)
    {
        string text = Regex.Replace(Read(".github/dependabot.yml"), @"(?m)^\s*#.*\n", "");
        return text.Split("  - package-ecosystem: ").Single(p => p.StartsWith($"\"{ecosystem}\"", StringComparison.Ordinal));
    }

    // Build merges a test tool's minor or patch update by itself, so a version must have been public for a week first (issue sgc-labs/sgc-shared#135).
    [Fact]
    public void ANewVersionOfATestToolWaitsAWeek() => Assert.Matches(@"(?m)^    cooldown:\n      default-days: 7$", Dependabot("nuget"));

    [Fact]
    public void DependabotNamesOnlyPackagesTheRepositoryUses()
    {
        string root = RepoRoot.Library;
        char sep = Path.DirectorySeparatorChar;
        string[] used = [.. Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}obj{sep}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "<PackageReference Include=\"([^\"]+)\"").Select(m => m.Groups[1].Value)).Distinct()];
        string nuget = Dependabot("nuget");
        string[] named = [.. Regex.Matches(nuget, @"patterns: \[([^\]]*)\]").SelectMany(m => Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"")).Select(m => m.Groups[1].Value),
            .. Regex.Matches(nuget, "dependency-name: \"([^\"]+)\"").Select(m => m.Groups[1].Value)];
        Assert.NotEmpty(used);
        Assert.NotEmpty(named);
        Assert.All(named, n => Assert.Contains(used, u => Regex.IsMatch(u, "^" + Regex.Escape(n).Replace(@"\*", ".*", StringComparison.Ordinal) + "$", RegexOptions.IgnoreCase)));
    }
}
