// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Xml.Linq;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// Every setup program, and every program built as one, takes its .NET Framework configuration from the library (src\Sgc.SetupProgram.props): a project
/// that builds the setup window (references Sgc.Setup.csproj) for .NET Framework 4.8 imports those props, unconditionally, names no AppConfig of its own and has
/// no App.config beside it, which the props would replace without a word. The props give it the shared configuration and fail its build on a sku. Each app's
/// tests run this on their own repository; the library's tests run it on the library's.
/// </summary>
public static class SetupProgramProject
{
    /// <summary>The projects of this repository (not the library's, where it is a submodule) that build the setup window for .NET Framework 4.8.</summary>
    public static IReadOnlyList<string> SetupPrograms()
    {
        string library = Repo.LibraryIsASubmodule ? Path.GetFullPath(Repo.Library) + Path.DirectorySeparatorChar : "\0";
        List<string> found = [];
        foreach (string top in new[] { "src", "tests", "tools" })
        {
            string folder = Path.Combine(Repo.Root, top);
            if (!Directory.Exists(folder)) { continue; }
            foreach (string project in Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string[] parts = project.Split(Path.DirectorySeparatorChar);
                if (parts.Contains("bin") || parts.Contains("obj") || Path.GetFullPath(project).StartsWith(library, StringComparison.OrdinalIgnoreCase)) { continue; }
                XDocument xml = XDocument.Load(project);
                bool setup = xml.Descendants("ProjectReference")
                    .Any(r => ((string?)r.Attribute("Include") ?? string.Empty).Replace('/', '\\').EndsWith(@"\Sgc.Setup.csproj", StringComparison.OrdinalIgnoreCase));
                bool net48 = xml.Descendants().Where(e => e.Name.LocalName is "TargetFramework" or "TargetFrameworks")
                    .Any(e => e.Value.Split(';').Any(f => f.Trim() == "net48"));
                if (setup && net48) { found.Add(project); }
            }
        }
        return found;
    }

    /// <summary>This repository has at least one setup program, and each takes the shared configuration and its check, and nothing of its own.</summary>
    public static void AssertEverySetupProgramTakesTheSharedConfig()
    {
        IReadOnlyList<string> programs = SetupPrograms();
        Assert.NotEmpty(programs);
        foreach (string project in programs)
        {
            XDocument xml = XDocument.Load(project);
            XElement[] imports = [.. xml.Descendants("Import")
                .Where(i => ((string?)i.Attribute("Project") ?? string.Empty).Replace('/', '\\').EndsWith(@"\Sgc.SetupProgram.props", StringComparison.Ordinal))];
            Assert.True(imports.Length == 1, $"{project} does not import src\\Sgc.SetupProgram.props once");
            Assert.True(imports[0].Attribute("Condition") is null, $"{project} imports src\\Sgc.SetupProgram.props under a condition (the props choose .NET Framework builds themselves)");
            Assert.True(imports[0].Parent == xml.Root, $"{project} imports src\\Sgc.SetupProgram.props inside something that can turn it off");
            Assert.False(xml.Descendants("AppConfig").Any(), $"{project} names an AppConfig of its own");
            string folder = Path.GetDirectoryName(project)!;
            Assert.False(File.Exists(Path.Combine(folder, "App.config")), $"{project} has an App.config beside it");
        }
    }
}
