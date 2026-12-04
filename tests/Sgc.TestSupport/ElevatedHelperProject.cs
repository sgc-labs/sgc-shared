// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// Every app's elevated helper is built the same way (docs/elevated-helper.md): a project that imports the shared props (<c>src\Sgc.Elevated.props</c>, the
/// library's), and a Program.cs whose Main is the shared one with the app's allowlist and nothing else. A helper that grows its own checks, or its own
/// window, fails here. Each app's tests run this on the helpers of their own repository; the shared props and manifest are the library's own tests.
/// </summary>
public static partial class ElevatedHelperProject
{
    private static IEnumerable<string> HelperFolders() =>
        Directory.EnumerateDirectories(Path.Combine(Repo.Root, "src"), "*.Elevated").Order(StringComparer.Ordinal);

    /// <summary>
    /// This repository has at least one helper, and each is a project that imports the shared props and sets nothing of its own, has no code beside Program.cs,
    /// whose Main is the shared one with an allowlist, and which the solution and its app's tests build.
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
            // and no references of its own beyond its own app's core (the proxy's operations live in PuddleJumper.Core, the shared runner in Sgc.Core, which the props reference)
            string[] references = [.. project.Descendants("ItemGroup").Elements().Select(e => e.Name.LocalName + " " + (string?)e.Attribute("Include"))];
            string family = name[..name.IndexOf('.', StringComparison.Ordinal)];
            Assert.Equal(family == "Chappaai" ? [] : [$@"ProjectReference ..\{family}.Core\{family}.Core.csproj"], references);
            Assert.All(Directory.EnumerateFiles(folder, "*.cs"), f => Assert.Equal("Program.cs", Path.GetFileName(f)));   // no code of its own beside Program.cs
            Assert.Empty(Directory.EnumerateFiles(folder, "*.xaml"));
            Assert.Empty(Directory.EnumerateFiles(folder, "*.manifest"));   // the one manifest is the library's (src\Elevated.manifest), shared

            string code = File.ReadAllText(Path.Combine(folder, "Program.cs"));
            Assert.Single(MainLine().Matches(code));
            Assert.Contains("ElevatedEntry.RunAsync(args,", code, StringComparison.Ordinal);
            foreach (string forbidden in new[] { "Console.", "MessageBox", "Process.Start", "Environment.GetEnvironmentVariable", "File.", "Directory.", "Registry", "NamedPipe", "WindowsIdentity", "AdminOnly" })
            {
                Assert.DoesNotContain(forbidden, code, StringComparison.Ordinal);
            }
            Assert.True(code.Split('\n').Count(l => l.Contains(';', StringComparison.Ordinal) && !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && !l.TrimStart().StartsWith("///", StringComparison.Ordinal)) <= 4, $"{folder}: Program.cs holds more than the call");

            // the solution builds the helper, and its app's tests build it before checking its output
            string app = name.Replace(".Elevated", ".App", StringComparison.Ordinal);   // the helper of Chappaai.App is Chappaai.Elevated, of PuddleJumper.App is PuddleJumper.Elevated
            string tests = File.ReadAllText(Path.Combine(Repo.Root, "tests", app + ".Tests", app + ".Tests.csproj"));
            Assert.Contains($"src\\{name}\\{name}.csproj", sln, StringComparison.Ordinal);
            Assert.Contains($"src\\{name}\\{name}.csproj", tests, StringComparison.Ordinal);
        }
    }

    [GeneratedRegex(@"static\s+(async\s+)?Task<int>\s+Main\(string\[\]\s+args\)", RegexOptions.CultureInvariant)]
    private static partial Regex MainLine();
}
