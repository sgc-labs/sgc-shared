// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Sgc.Core.Tests;

/// <summary>
/// Every app's elevated helper is built the same way (docs/elevated-helper.md): a project that imports the shared props, and a Program.cs whose
/// Main is the shared one with the app's allowlist and nothing else. A helper that grows its own checks, or its own window, fails here.
/// </summary>
public sealed partial class ElevatedHelperProjectsTests
{
    private static IEnumerable<string> HelperFolders() =>
        Directory.EnumerateDirectories(Path.Combine(RepoRoot.Path, "src"), "*.Elevated").Order(StringComparer.Ordinal);

    [Fact]
    public void TheFamilyHasHelpersForMidwayAndPuddleJumperAndEachIsAProject()
    {
        string[] names = [.. HelperFolders().Select(Path.GetFileName)!];
        Assert.Contains("Midway.Elevated", names);
        Assert.Contains("PuddleJumper.Elevated", names);
        Assert.All(names, n => Assert.True(File.Exists(Path.Combine(RepoRoot.Path, "src", n, n + ".csproj")), n));
    }

    [Fact]
    public void EveryHelperImportsTheSharedPropsAndSetsNothingOfItsOwn()
    {
        foreach (string folder in HelperFolders())
        {
            XDocument project = XDocument.Load(Path.Combine(folder, Path.GetFileName(folder) + ".csproj"));
            string[] imports = [.. project.Descendants("Import").Select(i => (string?)i.Attribute("Project") ?? string.Empty)];
            Assert.Single(imports);
            Assert.EndsWith(@"Midway.Elevated.props", imports[0], StringComparison.Ordinal);
            Assert.Empty(project.Descendants("PropertyGroup").Elements());   // no output type, no manifest, no framework of its own
            // and no references of its own beyond its own app's core (the proxy's operations live in PuddleJumper.Core, the shared runner in Sgc.Core, which the props reference)
            string name = Path.GetFileName(folder);
            string[] references = [.. project.Descendants("ItemGroup").Elements().Select(e => e.Name.LocalName + " " + (string?)e.Attribute("Include"))];
            string family = name[..name.IndexOf('.', StringComparison.Ordinal)];
            Assert.Equal(family == "Midway" ? [] : [$@"ProjectReference ..\{family}.Core\{family}.Core.csproj"], references);
            Assert.All(Directory.EnumerateFiles(folder, "*.cs"), f => Assert.Equal("Program.cs", Path.GetFileName(f)));   // no code of its own beside Program.cs
            Assert.Empty(Directory.EnumerateFiles(folder, "*.xaml"));
            if (Path.GetFileName(folder) != "Midway.Elevated") { Assert.Empty(Directory.EnumerateFiles(folder, "*.manifest")); }   // the one manifest is Midway.Elevated's, shared
        }
    }

    [Fact]
    public void TheSharedPropsMakeAConsoleLessProgramWithTheSharedManifestAndMidwayCoreOnly()
    {
        XDocument props = XDocument.Load(Path.Combine(RepoRoot.Path, "src", "Midway.Elevated", "Midway.Elevated.props"));
        Assert.Equal("WinExe", props.Descendants("OutputType").Single().Value);
        Assert.EndsWith("app.manifest", props.Descendants("ApplicationManifest").Single().Value, StringComparison.Ordinal);
        Assert.Equal("false", props.Descendants("UseWPF").Single().Value);
        Assert.Equal("false", props.Descendants("UseWindowsForms").Single().Value);
        string reference = props.Descendants("ProjectReference").Single().Attribute("Include")!.Value;
        Assert.EndsWith(@"Sgc.Core\Sgc.Core.csproj", reference, StringComparison.Ordinal);
        Assert.Empty(props.Descendants("PackageReference"));   // nothing downloaded
    }

    [Fact]
    public void TheManifestAsksForNoMoreThanTheUserHasAndNoUserInterfaceAccess()
    {
        XDocument manifest = XDocument.Load(Path.Combine(RepoRoot.Path, "src", "Midway.Elevated", "app.manifest"));
        XElement level = manifest.Descendants().Single(e => e.Name.LocalName == "requestedExecutionLevel");
        Assert.Equal("asInvoker", (string?)level.Attribute("level"));   // the app starts it with "runas" and it refuses to run without administrator rights
        Assert.Equal("false", (string?)level.Attribute("uiAccess"));
    }

    [Fact]
    public void EveryHelpersMainIsTheSharedOneWithAnAllowlistAndNothingElse()
    {
        foreach (string folder in HelperFolders())
        {
            string code = File.ReadAllText(Path.Combine(folder, "Program.cs"));
            Assert.Single(MainLine().Matches(code));
            Assert.Contains("ElevatedEntry.RunAsync(args,", code, StringComparison.Ordinal);
            foreach (string forbidden in new[] { "Console.", "MessageBox", "Process.Start", "Environment.GetEnvironmentVariable", "File.", "Directory.", "Registry", "NamedPipe", "WindowsIdentity", "AdminOnly" })
            {
                Assert.DoesNotContain(forbidden, code, StringComparison.Ordinal);
            }
            Assert.True(code.Split('\n').Count(l => l.Contains(';', StringComparison.Ordinal) && !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && !l.TrimStart().StartsWith("///", StringComparison.Ordinal)) <= 4, $"{folder}: Program.cs holds more than the call");
        }
    }

    [Fact]
    public void TheSolutionBuildsEveryHelperAndItsAppsTestsBuildItBeforeCheckingItsOutput()
    {
        string sln = File.ReadAllText(Path.Combine(RepoRoot.Path, "Midway.sln"));
        foreach (string folder in HelperFolders())
        {
            string name = Path.GetFileName(folder);
            string app = name.Replace(".Elevated", ".App", StringComparison.Ordinal);   // the helper of Midway.App is Midway.Elevated, of PuddleJumper.App is PuddleJumper.Elevated
            string tests = File.ReadAllText(Path.Combine(RepoRoot.Path, "tests", app + ".Tests", app + ".Tests.csproj"));
            Assert.Contains($"src\\{name}\\{name}.csproj", sln, StringComparison.Ordinal);
            Assert.Contains($"src\\{name}\\{name}.csproj", tests, StringComparison.Ordinal);
        }
    }

    [GeneratedRegex(@"static\s+(async\s+)?Task<int>\s+Main\(string\[\]\s+args\)", RegexOptions.CultureInvariant)]
    private static partial Regex MainLine();
}
