// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// Checks that each elevated helper has the shape in docs/elevated-helper.md: a project importing the library's
/// <c>src\Sgc.Elevated.props</c>, and a Program.cs whose Main is the shared one with the app's allowlist. A helper with its own checks or
/// window fails. Apps run this on their own helpers; the library's tests cover the shared props and manifest.
/// </summary>
public static partial class ElevatedHelperProject
{
    private static IEnumerable<string> HelperFolders() =>
        Directory.EnumerateDirectories(Path.Combine(Repo.Root, "src"), "*.Elevated").Order(StringComparer.Ordinal);

    /// <summary>
    /// This repository has at least one helper, and each is a project that imports the shared props and sets nothing of its own, has no
    /// code beside Program.cs, whose Main is the shared one with an allowlist, and which the solution and its app's tests build.
    /// </summary>
    public static void AssertEveryHelperFollowsTheSharedShape()
    {
        string[] folders = [.. HelperFolders()];
        Assert.NotEmpty(folders);
        Assert.All(folders, f => Assert.True(File.Exists(Path.Combine(f, Path.GetFileName(f) + ".csproj")), f));
        string sln = File.ReadAllText(Directory.EnumerateFiles(Repo.Root, "*.sln").Single());
        foreach (string folder in folders)
        {
            string name = Path.GetFileName(folder);
            XDocument project = XDocument.Load(Path.Combine(folder, name + ".csproj"));
            string[] imports = [.. project.Descendants("Import").Select(i => (string?)i.Attribute("Project") ?? string.Empty)];
            Assert.Single(imports);
            Assert.EndsWith(@"Sgc.Elevated.props", imports[0], StringComparison.Ordinal);
            Assert.Empty(project.Descendants("PropertyGroup").Elements());   // no output type, no manifest, no framework of its own
            AssertOnlyTheReferencesOfItsApp(folder);
            // no code of its own beside Program.cs
            Assert.All(Directory.EnumerateFiles(folder, "*.cs"), f => Assert.Equal("Program.cs", Path.GetFileName(f)));
            Assert.Empty(Directory.EnumerateFiles(folder, "*.xaml"));
            // the one manifest is the library's (src\Elevated.manifest), shared
            Assert.Empty(Directory.EnumerateFiles(folder, "*.manifest"));

            string code = File.ReadAllText(Path.Combine(folder, "Program.cs"));
            Assert.Single(MainLine().Matches(code));
            Assert.Contains("ElevatedEntry.RunAsync(args,", code, StringComparison.Ordinal);
            foreach (string forbidden in new[] { "Console.", "MessageBox", "Process.Start", "Environment.GetEnvironmentVariable", "File.",
                "Directory.", "Registry", "NamedPipe", "WindowsIdentity", "AdminOnly" })
            {
                Assert.DoesNotContain(forbidden, code, StringComparison.Ordinal);
            }
            Assert.True(code.Split('\n')
                .Count(l => l.Contains(';', StringComparison.Ordinal)
                    && !l.TrimStart().StartsWith("//", StringComparison.Ordinal)
                    && !l.TrimStart().StartsWith("///", StringComparison.Ordinal)) <= 4, $"{folder}: Program.cs holds more than the call");

            // the solution builds the helper, and its app's tests build it before checking its output
            // the helper of Chappaai.App is Chappaai.Elevated, of PuddleJumper.App is PuddleJumper.Elevated
            string app = name.Replace(".Elevated", ".App", StringComparison.Ordinal);
            string tests = File.ReadAllText(Path.Combine(Repo.Root, "tests", app + ".Tests", app + ".Tests.csproj"));
            Assert.Contains($"src\\{name}\\{name}.csproj", sln, StringComparison.Ordinal);
            Assert.Contains($"src\\{name}\\{name}.csproj", tests, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A helper references its own app's core and nothing else (the shared runner is in Sgc.Core, which the props reference). Chappa'ai has
    /// no core: <c>Chappaai.Elevated</c> may reference <c>Chappaai.Tor</c>, where its operations on the relay live, or nothing. What
    /// <c>Chappaai.Tor</c> references runs as administrator with it, so that is Sgc.Core and nothing else, and both projects are lists of
    /// items only (the helper's with its one import): anything else could change what is built or load another file. Read from the two
    /// project files. Not seen here: what a Directory.Build file adds to every project of the app,
    /// and files in an <c>obj</c> folder, which are on one PC only.
    /// </summary>
    public static void AssertOnlyTheReferencesOfItsApp(string folder)
    {
        string name = Path.GetFileName(folder);
        string family = name[..name.IndexOf('.', StringComparison.Ordinal)];
        XDocument project = XDocument.Load(Path.Combine(folder, name + ".csproj"));
        string[] references = Items(project);
        if (name != "Chappaai.Elevated")
        {
            Assert.Equal([$@"ProjectReference ..\{family}.Core\{family}.Core.csproj"], references);
            return;
        }
        if (references.Length == 0) { return; }
        Assert.Equal([@"ProjectReference ..\Chappaai.Tor\Chappaai.Tor.csproj"], references);
        XElement import = Assert.Single(project.Root!.Elements("Import"));
        Assert.Equal([@"Project=$(SgcRoot)src\Sgc.Elevated.props"], import.Attributes().Select(a => a.Name + "=" + a.Value));
        import.Remove();
        AssertListsOfItemsOnly(project, folder);
        string tor = Path.Combine(Path.GetDirectoryName(folder)!, "Chappaai.Tor");
        XDocument library = XDocument.Load(Path.Combine(tor, "Chappaai.Tor.csproj"));
        AssertListsOfItemsOnly(library, tor);
        // the names of the tests that see its internals bring in no code
        Assert.Equal([@"ProjectReference $(SgcRoot)src\Sgc.Core\Sgc.Core.csproj"],
            Items(library).Where(i => !i.StartsWith("InternalsVisibleTo ", StringComparison.Ordinal)));
    }

    private static void AssertListsOfItemsOnly(XDocument project, string folder)
    {
        Assert.Equal(["Sdk=Microsoft.NET.Sdk"], project.Root!.Attributes().Select(a => a.Name + "=" + a.Value));
        // MSBuild takes an element with its namespace, and the lines below would pass over it
        Assert.All(project.Descendants(), e => Assert.Equal("", e.Name.NamespaceName));
        // no import, property or target: each could bring in what this does not read
        Assert.All(project.Root.Elements(), e => Assert.Equal("ItemGroup", e.Name.ToString()));
        // nor a property handed to the project it names
        Assert.All(project.Descendants("ProjectReference"), r =>
        {
            Assert.Single(r.Attributes());
            Assert.Empty(r.Elements());
        });
        Assert.Empty(Directory.EnumerateFiles(folder, "Directory.*"));   // so could a Directory.Build file of its own
        Assert.Empty(Directory.EnumerateFiles(folder, "*.user"));   // and a file beside it that git leaves out
    }

    private static string[] Items(XDocument project) =>
        [.. project.Descendants("ItemGroup").Elements().Select(e => e.Name.LocalName + " " + (string?)e.Attribute("Include"))];

    [GeneratedRegex(@"static\s+(async\s+)?Task<int>\s+Main\(string\[\]\s+args\)", RegexOptions.CultureInvariant)]
    private static partial Regex MainLine();
}
