// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// The release gate for issue sgc-labs/Chappaai#146, for the projects of one app (or of the shared library): no built .dll, .exe or .pdb, and no SourceLink map, names the
/// user folder it was built in, and each project's own PDB, .dll and SourceLink map write /_/ for the build folder (Directory.Build.props), so a build
/// made outside any user folder, as on GitHub, is checked too. Each app's tests name their own projects, so a repository carries only its own part.
/// </summary>
public static class OwnBuildOutput
{
    // the configuration these tests were built in, which the projects they reference were built in too
#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif

    // and the framework, from the folder the test runs in (bin\<configuration>\net11.0-windows), so an older framework's build left on disk is never checked instead (#43)
    private static readonly string Framework = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).Name;

    /// <summary>Without the record, <see cref="MappedBuildFactAttribute"/> would pick the wrong build.</summary>
    public static void AssertTheBuildRecordsWhetherItWasMapped()
    {
        Assert.NotNull(MappedBuild.Recorded);
#if !DEBUG
        Assert.True(MappedBuild.IsMapped, "Directory.Build.props maps every Release build, but this one is not recorded as mapped");
#endif
    }

    /// <summary>Nothing the projects built names a user folder, and each project's own PDB, .dll and SourceLink map write /_/, wherever the build was made.</summary>
    public static void AssertNamesNoUserFolder(params string[] projects)
    {
        List<string> found = [.. BuildOutput(projects).SelectMany(BuildOutputCheck.CheckFile)];
        foreach ((string pdb, string dll, string? map) in OwnOutput(projects))
        {
            found.AddRange(BuildOutputCheck.CheckMapped(Path.GetFileName(pdb), File.ReadAllBytes(pdb), needsSourceLink: map is not null));
            found.AddRange(BuildOutputCheck.CheckMapped(Path.GetFileName(dll), File.ReadAllBytes(dll)));
            if (map is not null) { found.AddRange(BuildOutputCheck.CheckMapped(Path.GetFileName(map), File.ReadAllBytes(map))); }
        }
        Assert.True(found.Count == 0, $"the {Configuration} build names a user folder or does not write /_/:\n" + string.Join("\n", found));
    }

    /// <summary>
    /// Debug keeps real paths so the debugger finds the files. Wherever it was built, the /_/ check must find the app's real paths, or it is not
    /// reading what a build writes; and built under a user folder, the user-folder check must find that folder in the real output too.
    /// </summary>
    public static void AssertADebugBuildStillNamesItsFolder(string app, params string[] projects)
    {
        (string appPdb, string appDll, _) = OwnOutput(projects).Single(o => Path.GetFileName(o.Dll) == app + ".dll");
        List<string> unmapped = [.. BuildOutputCheck.CheckMapped(app + ".pdb", File.ReadAllBytes(appPdb)), .. BuildOutputCheck.CheckMapped(app + ".dll", File.ReadAllBytes(appDll))];
        Assert.Contains(unmapped, f => f.StartsWith(app + ".pdb: PDB document", StringComparison.Ordinal));
        Assert.Contains(unmapped, f => f.StartsWith(app + ".dll: debug directory PDB path", StringComparison.Ordinal));
        if (!BuildOutputCheck.NamesUserFolder(Repo.Root + Path.DirectorySeparatorChar)) { return; }
        List<string> found = [.. BuildOutput(projects).SelectMany(BuildOutputCheck.CheckFile)];
        Assert.Contains(found, f => f.StartsWith(app + ".pdb: PDB document", StringComparison.Ordinal));
        Assert.Contains(found, f => f.StartsWith(app + ".dll: debug directory PDB path", StringComparison.Ordinal));
    }

    /// <summary>
    /// Every file each project built in this test's configuration, and each project's SourceLink map in obj\. Each project's own .dll and .pdb must be
    /// there, so the check is never empty. WPF's throwaway markup project leaves a map under a new random name (*_wpftmp) at every build and none
    /// is ever removed, so those are not checked: one from a build before the fix would stay forever.
    /// </summary>
    private static List<string> BuildOutput(string[] projects)
    {
        List<(string Pdb, string Dll, string? Map)> own = OwnOutput(projects); // each project's own .dll and .pdb are there
        List<string> files = [];
        foreach (string project in projects)
        {
            files.AddRange(Directory.GetFiles(Path.Combine(Repo.Src(project), "bin", Configuration, Framework), "*", SearchOption.AllDirectories));
        }
        files.AddRange(own.Where(o => o.Map is not null).Select(o => o.Map!));
        return files;
    }

    /// <summary>Each project: its own .pdb and .dll, and its SourceLink map in obj\ when there is one.</summary>
    private static List<(string Pdb, string Dll, string? Map)> OwnOutput(string[] projects)
    {
        Assert.NotEmpty(projects);
        List<(string Pdb, string Dll, string? Map)> own = [];
        foreach (string name in projects)
        {
            string project = Repo.Src(name);
            string dir = Path.Combine(project, "bin", Configuration, Framework);
            string dll = Path.Combine(dir, name + ".dll");
            string pdb = Path.Combine(dir, name + ".pdb");
            Assert.True(File.Exists(dll), $"{name} is not built in {Configuration}");
            Assert.True(File.Exists(pdb), $"{name} has no PDB in {Configuration}");
            string map = Path.Combine(project, "obj", Configuration, Framework, name + ".sourcelink.json");
            own.Add((pdb, dll, File.Exists(map) ? map : null)); // the map is written only in a git checkout with a remote
        }
        return own;
    }
}
