// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.IO.Enumeration;

namespace Sgc.TestSupport;

/// <summary>
/// Files in the repository the tests were built from, so a test can check the code against them. The same tests run in the one repository
/// that holds everything and, after the split (docs/repo-split-plan.md), in each app's repository, where the shared library is the git
/// submodule <c>lib\sgc-shared</c>, and in the library's own.
/// </summary>
public static class Repo
{
    /// <summary>The folder holding the solution (<c>*.sln</c>: Chappaai.sln, PuddleJumper.sln, MALP.sln or Sgc.sln),
    /// found by walking up from the test's own folder.</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>The shared library's folder: <c>lib\sgc-shared</c> in a repository that has it as a submodule,
    /// else the repository itself.</summary>
    public static string Library { get; } = FindLibrary(Root);

    /// <summary>A file's full path from its path in the repository, such as 'docs/decisions.md'.</summary>
    public static string File(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>A file's full path from its path in the shared library, such as 'src/app.manifest'.</summary>
    public static string LibraryFile(string relative) => Path.Combine(Library, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The folder of a project under <c>src</c>: the repository's own, else the shared library's.</summary>
    public static string Src(string project)
    {
        string own = Path.Combine(Root, "src", project);
        return Directory.Exists(own) ? own : Path.Combine(Library, "src", project);
    }

    /// <summary>Whether the library is a submodule here, not the repository itself.</summary>
    public static bool LibraryIsASubmodule => !string.Equals(Root, Library, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The files under a folder whose name ends in one of <paramref name="endings"/>, its <c>bin</c> and <c>obj</c> folders never entered:
    /// a build at work makes and deletes folders there, and Windows refuses a folder that is being deleted,
    /// which would stop a walk that only leaves their files out afterwards.
    /// </summary>
    public static IEnumerable<string> SourceFiles(string folder, params string[] endings) =>
        new FileSystemEnumerable<string>(folder, (ref FileSystemEntry e) => e.ToFullPath(),
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false })
        {
            ShouldRecursePredicate = (ref FileSystemEntry e) => !e.FileName.Equals("bin", StringComparison.OrdinalIgnoreCase)
                && !e.FileName.Equals("obj", StringComparison.OrdinalIgnoreCase),
            ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory && EndsInOne(e.FileName, endings),
        };

    private static bool EndsInOne(ReadOnlySpan<char> name, string[] endings)
    {
        foreach (string ending in endings) { if (name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) { return true; } }
        return false;
    }

    internal static string FindLibrary(string root)
    {
        string submodule = Path.Combine(root, "lib", "sgc-shared");
        return System.IO.File.Exists(Path.Combine(submodule, "src", "Sgc.Core", "Sgc.Core.csproj")) ? submodule : root;
    }

    private static string FindRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (d.EnumerateFiles("*.sln").Any()) { return d.FullName; }
        }
        throw new DirectoryNotFoundException("no solution (*.sln) is above " + AppContext.BaseDirectory);
    }
}
