// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Xml.Linq;

namespace Midway.Core.Tests;

/// <summary>
/// The dependency rule that lets each app and the shared library become a repository of its own (issue #208, docs/repo-split-plan.md): every app
/// depends on the shared library; the shared library depends on no app; no app depends on another app. Read from the projects' own files, so a
/// reference added in a hurry fails here, before anything is moved.
/// </summary>
public sealed class DependencyRuleTests
{
    /// <summary>The programs a person runs. Nothing but another program's own folder may refer to one.</summary>
    private static readonly string[] Apps = ["Midway.App", "MALP.App", "PuddleJumper.App"];

    /// <summary>What every app may use and which may use no app: the library and the WPF pieces the apps share.</summary>
    private static readonly string[] Shared = ["Midway.Core", "Midway.Shell"];

    /// <summary>The projects under <c>src</c> (by name) and the projects each refers to, read from its .csproj and from the .props and .targets files it imports.</summary>
    internal static Dictionary<string, string[]> ReadSrc(string root)
    {
        Dictionary<string, string[]> found = new(StringComparer.Ordinal);
        foreach (string project in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            found[Path.GetFileNameWithoutExtension(project)] = [.. References(project, [], 0).Distinct().Order(StringComparer.Ordinal)];
        }
        return found;
    }

    private static IEnumerable<string> References(string file, HashSet<string> seen, int depth)
    {
        string full = Path.GetFullPath(file);
        if (depth > 4 || !seen.Add(full) || !File.Exists(full)) { yield break; }
        XDocument document = XDocument.Load(full);
        Dictionary<string, string> properties = document.Descendants("PropertyGroup").Elements().GroupBy(e => e.Name.LocalName).ToDictionary(g => g.Key, g => g.Last().Value.Trim());
        foreach (XElement reference in document.Descendants("ProjectReference"))
        {
            string include = (string?)reference.Attribute("Include") ?? string.Empty;
            foreach ((string name, string value) in properties) { include = include.Replace($"$({name})", value, StringComparison.Ordinal); }   // a project named by a property of the same file
            yield return Path.GetFileNameWithoutExtension(include.Replace('\\', '/'));
        }
        string folder = Path.GetDirectoryName(full)!;
        foreach (XElement import in document.Descendants("Import"))
        {
            string project = ((string?)import.Attribute("Project") ?? string.Empty).Replace("$(MSBuildThisFileDirectory)", string.Empty, StringComparison.Ordinal).Replace('\\', '/');
            if (project.Length == 0 || project.Contains("$(", StringComparison.Ordinal)) { continue; }   // an SDK or a property's value: not one of ours
            foreach (string inner in References(Path.Combine(folder, project), seen, depth + 1)) { yield return inner; }
        }
    }

    private static string Family(string project) => project.Split('.')[0].ToLowerInvariant();

    private static bool IsApp(string project) => Apps.Contains(project, StringComparer.OrdinalIgnoreCase);

    private static bool IsShared(string project) => Shared.Contains(project, StringComparer.OrdinalIgnoreCase);

    /// <summary>Everything wrong with these references (project name to the projects it refers to), or nothing.</summary>
    internal static List<string> Violations(IReadOnlyDictionary<string, string[]> references)
    {
        List<string> problems = [];
        foreach ((string project, string[] uses) in references.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            foreach (string used in uses.Where(u => u != project))
            {
                string? problem = Problem(project, used);
                if (problem is not null) { problems.Add(problem); }
            }
        }
        return [.. problems.Distinct()];
    }

    /// <summary>What is wrong with one project referencing another (the first rule it breaks), or null.</summary>
    private static string? Problem(string project, string used)
    {
        if (IsApp(project) && IsApp(used)) { return $"{project} is an app and references another app, {used}: apps depend on the shared library only"; }
        if (IsShared(project) && !IsShared(used)) { return $"{project} is the shared library and references {used}: the shared library depends on no app and on no app's code"; }
        if (project == "PuddleJumper.Core" && used != "Midway.Core") { return $"PuddleJumper.Core references {used}: it may reference the shared library (Midway.Core) and nothing app-specific"; }
        if (IsApp(used)) { return $"{project} is not an app but references the app {used}: only a program may be built on a program"; }
        if (!IsShared(used) && Family(used) != Family(project)) { return $"{project} references {used}, which belongs to another app"; }
        return null;
    }

    [Fact]
    public void TheProjectsUnderSrcFollowTheRule()
    {
        Dictionary<string, string[]> references = ReadSrc(RepoRoot.Path);
        Assert.Empty(Violations(references));
    }

    [Fact]
    public void TheRuleReadsTheRealProjectsIncludingWhatTheHelpersImport()
    {
        Dictionary<string, string[]> references = ReadSrc(RepoRoot.Path);
        foreach (string expected in new[] { "Midway.Core", "Midway.Shell", "Midway.App", "Midway.Tor", "Midway.Elevated", "MALP.App", "PuddleJumper.Core", "PuddleJumper.App", "PuddleJumper.Elevated" })
        {
            Assert.True(references.ContainsKey(expected), $"{expected} was not found under src: the rule would not look at it");
        }
        Assert.Empty(references["Midway.Core"]);   // the shared library stands alone
        Assert.Contains("Midway.Core", references["PuddleJumper.Core"]);
        Assert.Contains("PuddleJumper.Core", references["PuddleJumper.App"]);
        Assert.DoesNotContain("PuddleJumper.Core", references["Midway.App"]);
        Assert.Contains("Midway.Core", references["PuddleJumper.Elevated"]);   // from Midway.Elevated.props, which the helper imports
        Assert.Contains("PuddleJumper.Core", references["PuddleJumper.Elevated"]);
        Assert.Contains("Midway.Core", references["Midway.Elevated"]);
        Assert.Equal(Shared.Length, Shared.Count(references.ContainsKey));
        Assert.All(Apps, app => Assert.True(references.ContainsKey(app), app));
    }

    [Fact]
    public void TheTestsOfTheLibrariesReferenceNoApp()
    {
        foreach (string folder in new[] { "Midway.Core.Tests", "PuddleJumper.Core.Tests" })
        {
            string project = Path.Combine(RepoRoot.Path, "tests", folder, folder + ".csproj");
            string[] used = [.. References(project, [], 0)];
            Assert.NotEmpty(used);
            Assert.All(used, project => Assert.False(IsApp(project), $"{folder} references the app {project}"));
        }
    }

    [Fact]
    public void ARuleBrokenInAnyOfTheWaysTheRuleNamesIsReported()
    {
        // an app on another app
        Assert.Single(Violations(new Dictionary<string, string[]> { ["Midway.App"] = ["PuddleJumper.App"] }));
        Assert.Single(Violations(new Dictionary<string, string[]> { ["MALP.App"] = ["Midway.App"] }), p => p.Contains("another app", StringComparison.Ordinal));
        // a project that is not an app on an app
        Assert.Contains(Violations(new Dictionary<string, string[]> { ["Midway.Tor"] = ["Midway.App"] }), p => p.Contains("not an app but references the app Midway.App", StringComparison.Ordinal));
        Assert.Contains(Violations(new Dictionary<string, string[]> { ["Midway.Elevated"] = ["Midway.App"] }), p => p.Contains("not an app but references the app Midway.App", StringComparison.Ordinal));
        // the shared library on an app's code, whatever it is called
        foreach (string project in Shared)
        {
            foreach (string used in new[] { "PuddleJumper.Core", "PuddleJumper.App", "Malp.Core", "MALP.App", "Midway.Tor" })
            {
                Assert.Contains(Violations(new Dictionary<string, string[]> { [project] = [used] }), p => p.Contains("the shared library", StringComparison.Ordinal));
            }
        }
        // the proxy's core on anything but the shared library
        foreach (string used in new[] { "Midway.Shell", "Midway.Tor", "Malp.Core", "MALP.App", "Midway.Elevated" })
        {
            Assert.Contains(Violations(new Dictionary<string, string[]> { ["PuddleJumper.Core"] = [used] }), p => p.StartsWith("PuddleJumper.Core references", StringComparison.Ordinal));
        }
        // one app's helper or tool on another app's project
        Assert.Contains(Violations(new Dictionary<string, string[]> { ["PuddleJumper.Elevated"] = ["Midway.Tor"] }), p => p.Contains("belongs to another app", StringComparison.Ordinal));
    }

    [Fact]
    public void TheShapeTheSplitIsAimedAtIsAccepted()
    {
        Dictionary<string, string[]> clean = new()
        {
            ["Midway.Core"] = [],
            ["Midway.Shell"] = ["Midway.Core"],
            ["Midway.Tor"] = ["Midway.Core"],
            ["Midway.App"] = ["Midway.Core", "Midway.Shell", "Midway.Tor"],
            ["Midway.Elevated"] = ["Midway.Core"],
            ["MALP.App"] = ["Midway.Core", "Midway.Shell", "Malp.Core"],
            ["Malp.Core"] = ["Midway.Core"],
            ["PuddleJumper.Core"] = ["Midway.Core"],
            ["PuddleJumper.App"] = ["Midway.Core", "Midway.Shell", "PuddleJumper.Core"],
            ["PuddleJumper.Elevated"] = ["Midway.Core", "PuddleJumper.Core"],
        };
        Assert.Empty(Violations(clean));
    }
}
