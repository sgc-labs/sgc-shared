// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Xml.Linq;

namespace Sgc.Core.Tests;

/// <summary>
/// Checks the rule that lets each app and the shared library move to its own repository (docs/repo-split-plan.md):
/// every app depends on the shared library, the library depends on no app, and no app depends on another app.
/// It reads the project files, so a hasty reference fails here before anything is moved.
/// Test projects follow the same rule: their own app, the shared library and the test support, never more than one app.
/// Runs in the combined repository and in the library's own repository, where only the library's side is checked.
/// The apps' repositories have no copy; these are the library's tests.
/// </summary>
public sealed class DependencyRuleTests
{
    /// <summary>The programs a person runs. Nothing but another program's own folder may refer to one.</summary>
    private static readonly string[] Apps = ["Chappaai.App", "MALP.App", "PuddleJumper.App"];

    /// <summary>What every app may use and which may use no app: the library and the WPF pieces the apps share.</summary>
    private static readonly string[] Shared = ["Sgc.Core", "Sgc.Shell"];

    /// <summary>The test support every test project may use (the shared library's,
    /// and the made-up OpenPGP keys the signature tests share).</summary>
    private static readonly string[] TestSupport = ["Sgc.TestSupport", "Sgc.PgpTestSigner"];

    /// <summary>The tools that belong to one app (or to the library),
    /// so only that app's (or the library's) tests may build on them.</summary>
    private static readonly Dictionary<string, string> ToolOwners = new(StringComparer.Ordinal)
    {
        ["PjPack"] = "puddlejumper",
        ["GeoIpExtract"] = "puddlejumper",
        ["SgcPgpCheck"] = "sgc"
    };

    /// <summary>The projects under <c>src</c> (by name) and the projects each refers to,
    /// read from its .csproj and from the .props and .targets files it imports.</summary>
    internal static Dictionary<string, string[]> ReadSrc(string root) => ReadProjects(root, "src");

    /// <summary>The projects under a folder of the checkout (by name) and the projects each refers to.</summary>
    internal static Dictionary<string, string[]> ReadProjects(string root, string folder)
    {
        Dictionary<string, string[]> found = new(StringComparer.Ordinal);
        foreach (string project in Directory.EnumerateFiles(Path.Combine(root, folder), "*.csproj", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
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
        Dictionary<string, string> properties = document.Descendants("PropertyGroup")
            .Elements()
            .GroupBy(e => e.Name.LocalName)
            .ToDictionary(g => g.Key, g => g.Last().Value.Trim());
        foreach (XElement reference in document.Descendants("ProjectReference"))
        {
            string include = (string?)reference.Attribute("Include") ?? string.Empty;
            // a project named by a property of the same file
            foreach ((string name, string value) in properties)
            {
                include = include.Replace($"$({name})", value, StringComparison.Ordinal);
            }
            yield return Path.GetFileNameWithoutExtension(include.Replace('\\', '/'));
        }
        string folder = Path.GetDirectoryName(full)!;
        foreach (XElement import in document.Descendants("Import"))
        {
            string project = ((string?)import.Attribute("Project")
                ?? string.Empty).Replace("$(MSBuildThisFileDirectory)", string.Empty, StringComparison.Ordinal)
                .Replace("$(SgcRoot)", RepoRoot.Library + Path.DirectorySeparatorChar, StringComparison.Ordinal).Replace('\\', '/');
            // an SDK or a property's value: not one of ours
            if (project.Length == 0 || project.Contains("$(", StringComparison.Ordinal)) { continue; }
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
        if (IsApp(project) && IsApp(used))
        {
            return $"{project} is an app and references another app, {used}: apps depend on the shared library only";
        }
        if (IsShared(project) && !IsShared(used))
        {
            return $"{project} is the shared library and references {used}: the shared library depends on no app and on no app's code";
        }
        if (project == "PuddleJumper.Core" && used != "Sgc.Core")
        {
            return $"PuddleJumper.Core references {used}: it may reference the shared library (Sgc.Core) and nothing app-specific";
        }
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

    private static readonly string[] KnownSrc = ["Sgc.Core", "Sgc.Shell", "Chappaai.App", "Chappaai.Tor", "Chappaai.Elevated", "MALP.App",
        "PuddleJumper.Core", "PuddleJumper.App", "PuddleJumper.Elevated"];

    private static readonly string[] KnownTests = ["Sgc.Core.Tests", "Sgc.Shell.Tests", "Chappaai.App.Tests", "Chappaai.Tor.Tests",
        "MALP.App.Tests", "PuddleJumper.App.Tests", "PuddleJumper.Core.Tests", "Sgc.TestSupport"];

    /// <summary>Whether this checkout has the project's folder:
    /// all of them in the repository that holds everything, only the library's in the library's own.</summary>
    private static bool Has(string kind, string project) => Directory.Exists(Path.Combine(RepoRoot.Path, kind, project));

    [Fact]
    public void EveryRestoreUsesTheOnePackageSource()
    {
        XElement config = XDocument.Load(Path.Combine(RepoRoot.Library, "nuget.config")).Root!;
        XElement sources = config.Element("packageSources")!;
        // cleared first: a clear after it would take it away again
        Assert.Equal(["clear", "add"], sources.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(("nuget.org", "https://api.nuget.org/v3/index.json"),
            ((string?)sources.Element("add")!.Attribute("key"), (string?)sources.Element("add")!.Attribute("value")));
        foreach (string section in new[] { "disabledPackageSources", "packageSourceMapping", "fallbackPackageFolders", "auditSources" })
        {
            Assert.Equal("clear", Assert.Single(config.Element(section)!.Elements()).Name.LocalName);
        }
    }

    [Fact]
    public void TheRuleReadsTheRealProjectsIncludingWhatTheHelpersImport()
    {
        Dictionary<string, string[]> references = ReadSrc(RepoRoot.Path);
        foreach (string expected in KnownSrc.Where(p => Shared.Contains(p) || Has("src", p)))
        {
            Assert.True(references.ContainsKey(expected), $"{expected} was not found under src: the rule would not look at it");
        }
        Assert.Empty(references["Sgc.Core"]);   // the shared library stands alone
        Assert.Equal(Shared.Length, Shared.Count(references.ContainsKey));
        if (Has("src", "PuddleJumper.App"))
        {
            Assert.Contains("Sgc.Core", references["PuddleJumper.Core"]);
            Assert.Contains("PuddleJumper.Core", references["PuddleJumper.App"]);
            Assert.Contains("Sgc.Core", references["PuddleJumper.Elevated"]);   // from Sgc.Elevated.props, which the helper imports
            Assert.Contains("PuddleJumper.Core", references["PuddleJumper.Elevated"]);
        }
        if (Has("src", "Chappaai.App"))
        {
            Assert.DoesNotContain("PuddleJumper.Core", references["Chappaai.App"]);
            Assert.Contains("Sgc.Core", references["Chappaai.Elevated"]);
        }
        Assert.All(Apps.Where(a => Has("src", a)), app => Assert.True(references.ContainsKey(app), app));
    }

    /// <summary>Problems in test project references (keyed by project), empty if none. Allowed: own app's projects and tools, the shared
    /// library, the test support; at most one app.</summary>
    internal static List<string> TestViolations(IReadOnlyDictionary<string, string[]> references)
    {
        List<string> problems = [];
        foreach ((string project, string[] uses) in references.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (TestSupport.Contains(project, StringComparer.Ordinal)) { continue; }
            string family = Family(project);   // Chappaai.App.Tests is Chappa'ai's, Sgc.Shell.Tests the library's
            string[] others = [.. uses.Where(u => u != project)];
            string[] apps = [.. others.Where(IsApp)];
            if (apps.Length > 1)
            {
                problems.Add($"{project} references {apps.Length} apps ({string.Join(", ", apps)}): a test "
                    + "project references one app at most");
            }
            foreach (string used in others)
            {
                if (IsShared(used) || TestSupport.Contains(used, StringComparer.Ordinal)) { continue; }
                string usedFamily = ToolOwners.TryGetValue(used, out string? owner) ? owner : Family(used);
                if (usedFamily != family)
                {
                    problems.Add($"{project} references {used}, which belongs to "
                        + $"{(usedFamily == "sgc" ? "the shared library" : "another app")}: a test project references its own app, the "
                        + "shared library and the test support only");
                }
            }
        }
        return [.. problems.Distinct()];
    }

    [Fact]
    public void TheTestProjectsReferenceTheirOwnAppTheLibraryAndTheTestSupportOnly()
    {
        Dictionary<string, string[]> references = ReadProjects(RepoRoot.Path, "tests");
        foreach (string expected in KnownTests.Where(p => p.StartsWith("Sgc.", StringComparison.Ordinal) || Has("tests", p)))
        {
            Assert.True(references.ContainsKey(expected), $"{expected} was not found under tests: the rule would not look at it");
        }
        Assert.Empty(TestViolations(references));
        // each app's tests build on that app, and the library's on none
        foreach (string app in Apps.Where(a => Has("tests", a + ".Tests"))) { Assert.Contains(app, references[app + ".Tests"]); }
        foreach (string library in new[] { "Sgc.Core.Tests", "Sgc.Shell.Tests", "Sgc.TestSupport" })
        {
            Assert.DoesNotContain(references[library], IsApp);
        }
    }

    [Fact]
    public void ATestProjectBrokenInAnyOfTheWaysTheRuleNamesIsReported()
    {
        // two apps in one test project
        Assert.Contains(TestViolations(new Dictionary<string, string[]> { ["Chappaai.App.Tests"] = ["Chappaai.App", "PuddleJumper.App"] }),
            p => p.Contains("2 apps", StringComparison.Ordinal));
        // another app, or another app's helper, core or tool
        foreach (string used in new[] { "PuddleJumper.App", "MALP.App", "PuddleJumper.Core",
            "PuddleJumper.Elevated", "PjPack", "GeoIpExtract" })
        {
            Assert.Single(TestViolations(new Dictionary<string, string[]> { ["Chappaai.App.Tests"] = [used] }),
                p => p.Contains("belongs to another app", StringComparison.Ordinal));
        }
        // the library's tests use no app and no app's tool
        foreach (string used in new[] { "Chappaai.App", "Chappaai.Tor", "PuddleJumper.Core", "PjPack" })
        {
            Assert.Single(TestViolations(new Dictionary<string, string[]> { ["Sgc.Shell.Tests"] = [used] }));
        }
        // an app's tests on the library, the support, their own app's helper and tools are all fine
        Assert.Empty(TestViolations(new Dictionary<string, string[]>
        {
            ["PuddleJumper.App.Tests"] = ["Sgc.TestSupport", "PuddleJumper.App", "Sgc.Shell", "PuddleJumper.Elevated", "PjPack"],
            ["PuddleJumper.Core.Tests"] = ["PuddleJumper.Core", "GeoIpExtract", "Sgc.PgpTestSigner"],
            ["Sgc.Core.Tests"] = ["Sgc.Core"],
        }));
    }

    [Fact]
    public void ARuleBrokenInAnyOfTheWaysTheRuleNamesIsReported()
    {
        // an app on another app
        Assert.Single(Violations(new Dictionary<string, string[]> { ["Chappaai.App"] = ["PuddleJumper.App"] }));
        Assert.Single(Violations(new Dictionary<string, string[]> { ["MALP.App"] = ["Chappaai.App"] }),
            p => p.Contains("another app", StringComparison.Ordinal));
        // a project that is not an app on an app
        Assert.Contains(Violations(new Dictionary<string, string[]> { ["Chappaai.Tor"] = ["Chappaai.App"] }),
            p => p.Contains("not an app but references the app Chappaai.App", StringComparison.Ordinal));
        Assert.Contains(Violations(new Dictionary<string, string[]> { ["Chappaai.Elevated"] = ["Chappaai.App"] }),
            p => p.Contains("not an app but references the app Chappaai.App", StringComparison.Ordinal));
        // the shared library on an app's code, whatever it is called
        foreach (string project in Shared)
        {
            foreach (string used in new[] { "PuddleJumper.Core", "PuddleJumper.App", "Malp.Core", "MALP.App", "Chappaai.Tor" })
            {
                Assert.Contains(Violations(new Dictionary<string, string[]> { [project] = [used] }),
                    p => p.Contains("the shared library", StringComparison.Ordinal));
            }
        }
        // the proxy's core on anything but the shared library
        foreach (string used in new[] { "Sgc.Shell", "Chappaai.Tor", "Malp.Core", "MALP.App", "Chappaai.Elevated" })
        {
            Assert.Contains(Violations(new Dictionary<string, string[]> { ["PuddleJumper.Core"] = [used] }),
                p => p.StartsWith("PuddleJumper.Core references", StringComparison.Ordinal));
        }
        // one app's helper or tool on another app's project
        Assert.Contains(Violations(new Dictionary<string, string[]> { ["PuddleJumper.Elevated"] = ["Chappaai.Tor"] }),
            p => p.Contains("belongs to another app", StringComparison.Ordinal));
    }

    [Fact]
    public void TheShapeTheSplitIsAimedAtIsAccepted()
    {
        Dictionary<string, string[]> clean = new()
        {
            ["Sgc.Core"] = [],
            ["Sgc.Shell"] = ["Sgc.Core"],
            ["Chappaai.Tor"] = ["Sgc.Core"],
            ["Chappaai.App"] = ["Sgc.Core", "Sgc.Shell", "Chappaai.Tor"],
            ["Chappaai.Elevated"] = ["Sgc.Core"],
            ["MALP.App"] = ["Sgc.Core", "Sgc.Shell", "Malp.Core"],
            ["Malp.Core"] = ["Sgc.Core"],
            ["PuddleJumper.Core"] = ["Sgc.Core"],
            ["PuddleJumper.App"] = ["Sgc.Core", "Sgc.Shell", "PuddleJumper.Core"],
            ["PuddleJumper.Elevated"] = ["Sgc.Core", "PuddleJumper.Core"],
        };
        Assert.Empty(Violations(clean));
    }
}
