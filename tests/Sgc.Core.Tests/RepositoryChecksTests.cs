// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Sgc.Core.Tests;

/// <summary>What the repository's own build and update settings promise, read from the files themselves.</summary>
public sealed class RepositoryChecksTests
{
    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot.Library, relative.Replace('/', Path.DirectorySeparatorChar))).ReplaceLineEndings("\n");

    /// <summary>The part of dependabot.yml for one kind of package, without its comments.</summary>
    private static string Dependabot(string ecosystem)
    {
        string text = Regex.Replace(Read(".github/dependabot.yml"), @"(?m)^\s*#.*\n", "");
        return text.Split("  - package-ecosystem: ").Single(p => p.StartsWith($"\"{ecosystem}\"", StringComparison.Ordinal));
    }

    // Build merges a test tool's minor or patch update by itself, so a version must have been public for a week first.
    [Fact]
    public void ANewVersionOfATestToolWaitsAWeek() => Assert.Matches(@"(?m)^    cooldown:\n      default-days: 7$", Dependabot("nuget"));

    [Fact]
    public void DependabotNamesOnlyPackagesTheRepositoryUses()
    {
        string root = RepoRoot.Library;
        char sep = Path.DirectorySeparatorChar;
        string[] used = [.. Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}obj{sep}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "<PackageReference Include=\"([^\"]+)\"").Select(m => m.Groups[1].Value))
            .Distinct()];
        string nuget = Dependabot("nuget");
        string[] named = [.. Regex.Matches(nuget, @"patterns: \[([^\]]*)\]")
            .SelectMany(m => Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\""))
            .Select(m => m.Groups[1].Value),
            .. Regex.Matches(nuget, "dependency-name: \"([^\"]+)\"").Select(m => m.Groups[1].Value)];
        Assert.NotEmpty(used);
        Assert.NotEmpty(named);
        Assert.All(named,
            n => Assert.Contains(used,
                u => Regex.IsMatch(u,
                    "^" + Regex.Escape(n).Replace(@"\*", ".*", StringComparison.Ordinal) + "$", RegexOptions.IgnoreCase)));
    }

    // The launcher's build fetches one thing, Go's scanner: no setting of the PC may turn off the check of what was fetched.
    [Fact]
    public void TheLaunchersBuildAlwaysChecksWhatItFetches()
    {
        string build = Read("src/Sgc.Launcher/build.ps1");
        string vars = Regex.Match(build, @"(?s)\$vars = \[ordered\]@\{(.*?)\n    \}").Groups[1].Value;
        Assert.Contains("GOSUMDB = 'sum.golang.org'", vars, StringComparison.Ordinal);
        string[] empty = ["GONOSUMDB", "GOPRIVATE", "GOINSECURE"];
        Assert.All(empty, n => Assert.Matches($@"(?m)(^|[\s;]){n} = ''", vars));
        Assert.DoesNotMatch(@"\$env:(GOSUMDB|GONOSUMDB|GOPRIVATE|GOINSECURE)\b", build);   // nothing later sets them again
        Assert.Matches(@"(?m)^# .*govulncheck.* is fetched$", build);
    }

    // AGENTS.md section 6: which files carry the licence lines.
    [Fact]
    public void EveryCodeFileHookWorkflowAndIssueTemplateStartsWithTheLicenceLines()
    {
        string[] code = [".cs", ".ps1", ".psm1", ".go", ".py"];
        string[] files = [.. Tracked()
            .Where(f => code.Contains(Path.GetExtension(f)) || f.StartsWith(".githooks/", StringComparison.Ordinal)
            || f.StartsWith(".github/workflows/", StringComparison.Ordinal)
            || f.StartsWith(".github/ISSUE_TEMPLATE/", StringComparison.Ordinal) || f == ".github/dependabot.yml")];
        Assert.Contains(".githooks/pre-push", files);
        Assert.Contains(".github/workflows/audit.yml", files);
        string[] without = [.. files.Where(f => !Regex.IsMatch(Read(f),
            @"\A\uFEFF?(#!/bin/sh\n|---\n)?(#|//) SPDX-License-Identifier: GPL-3\.0-or-later\n(#|//) Copyright "
                + @"\(C\) 2026 SGC Labs contributors\n"))];
        Assert.Empty(without);
    }

    // The rules say what the checks do and no more: the hooks run only where they are switched on,
    // and the boundary is GitHub's audit check.
    [Fact]
    public void TheRulesCallTheGateOnThePcAGuardAgainstMistakes()
    {
        Assert.Matches(@"(?m)^\*\*Checked in code\*\* by .*a guard against mistakes, not a security boundary.*`core\.hooksPath`.*The "
            + @"boundary is on GitHub: the `audit` check on the tagged commit", Read("AGENTS.md"));
        Assert.Matches("a guard against mistakes and run only where they are switched on", Read("CLAUDE.md"));
        Assert.Contains("A guard against mistakes, not a security boundary", Read("tools/Test-ReleaseHook.ps1"), StringComparison.Ordinal);
        Assert.DoesNotContain("enforced by hooks", Read("AGENTS.md") + Read("CLAUDE.md"), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The files git tracks in the library, as paths with forward slashes.</summary>
    private static string[] Tracked()
    {
        ProcessStartInfo start = new("git",
            ["-C", RepoRoot.Library, "ls-files", "-z"]) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using Process git = Process.Start(start)!;
        string names = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        Assert.Equal(0, git.ExitCode);
        return names.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}
