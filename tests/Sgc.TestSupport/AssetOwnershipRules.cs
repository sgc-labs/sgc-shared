// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// Issue sgc-labs/Chappaai#175: every app keeps its logos and icon in its own folder (assets\logo-chappaai, logo-malp, logo-pj), so splitting the repository per app (sgc-labs/Chappaai#80)
/// takes each folder with its app and untangles nothing. The checks here keep it that way, and each app's tests (and the library's) run the ones
/// that are theirs: a project may only name its own app's folder, every asset path an app owns that is written anywhere in the repository exists, and
/// the shared library holds no app's mark.
/// </summary>
public static partial class AssetOwnershipRules
{
    private static readonly string[] ProjectFiles = [".csproj", ".props", ".targets"];

    private static readonly string[] TextFiles =
        [".cs", ".csproj", ".props", ".targets", ".ps1", ".vbs", ".yml", ".md", ".txt", ".xaml", ".json", ".html", ".sln"];

    // folders that are build output, tools' own state, or somebody else's code
    private static readonly string[] SkippedFolders = ["bin", "obj", ".git", ".vs", ".claude", "node_modules", "TestResults", "dist", "packages", "host"];

    // assets\logo-<app>\<path>: the path may end in a wildcard or a placeholder, which stops the match
    [GeneratedRegex(@"assets[\\/]logo-(?<app>[a-z0-9]+)(?<rest>(?:[\\/][A-Za-z0-9._\-]+)*)(?<next>.?)", RegexOptions.CultureInvariant)]
    private static partial Regex AssetPath();

    // the folder's old name, in any of the ways it was written (assets\logo\..., ../logo/... from a sibling folder)
    [GeneratedRegex(@"assets[\\/]logo(?![-A-Za-z0-9])|\.\.[\\/]logo[\\/]", RegexOptions.CultureInvariant)]
    private static partial Regex OldFolderName();

    /// <summary>
    /// No project file (.csproj, .props, .targets) of this app names another app's assets, and no project file outside the app's own folders
    /// (<paramref name="ownerFolders"/>, such as <c>src/Chappaai.App</c> and <c>tests/Chappaai.App.Tests</c>) names this app's, which is
    /// <c>assets\logo-<paramref name="app"/></c>. Run by every app, the three together say what a check of the whole repository said.
    /// </summary>
    public static void AssertProjectsOnlyNameTheirOwnAppsAssets(string app, params string[] ownerFolders)
    {
        List<string> wrong = [];
        foreach (string file in Files().Where(f => ProjectFiles.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)))
        {
            string relative = Relative(file);
            bool mine = ownerFolders.Any(o => relative.StartsWith(o + "/", StringComparison.Ordinal));
            string[] named = [.. References(file).Select(r => r.App).Distinct(StringComparer.Ordinal)];
            if (!mine && named.Contains(app, StringComparer.Ordinal))
            {
                wrong.Add($"{relative} names assets\\logo-{app}, which belongs to {string.Join(" and ", ownerFolders)}");
            }
            if (mine && named.Any(n => n != app))
            {
                wrong.Add($"{relative} names the assets of another app ({string.Join(", ", named.Where(n => n != app))}), which belong to that app only");
            }
        }
        Assert.Empty(wrong);
    }

    /// <summary>The shared library holds no app's mark: nothing in its own folders names any app's assets.</summary>
    public static void AssertTheLibraryNamesNoAppsAssets(params string[] libraryFolders)
    {
        List<string> wrong = [];
        foreach (string file in Files())
        {
            string relative = Relative(file);
            if (!libraryFolders.Any(o => relative.StartsWith(o + "/", StringComparison.Ordinal))) { continue; }
            wrong.AddRange(References(file).Select(r => $"{relative}:{r.Line} names {r.Path}: the shared library holds no app's mark"));
        }
        Assert.Empty(wrong);
    }

    /// <summary>Every path of this app's assets (<c>assets\logo-<paramref name="app"/></c>) that is written anywhere in the repository is a path that exists.</summary>
    public static void AssertEveryAssetPathOfTheAppExists(string app)
    {
        List<string> missing = [];
        int checkedPaths = 0;
        foreach (string file in Files())
        {
            foreach ((string named, string path, int line) in References(file).Where(r => r.App == app))
            {
                checkedPaths++;
                if (!File.Exists(Repo.File(path)) && !Directory.Exists(Repo.File(path)))
                {
                    missing.Add($"{Relative(file)}:{line} names {path} (assets\\logo-{named}), which does not exist");
                }
            }
        }
        Assert.Empty(missing);
        Assert.True(checkedPaths > 2, $"only {checkedPaths} asset paths of {app} were found: the scan is looking in the wrong place");
    }

    /// <summary>Nothing names the logo folder's old name, and the old folder is gone.</summary>
    public static void AssertNothingNamesTheOldLogoFolder()
    {
        List<string> stale = [];
        foreach (string file in Files().Where(f => !Path.GetFileName(f).StartsWith("AssetOwnership", StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(file);
            stale.AddRange(OldFolderName().Matches(text).Select(m => $"{Relative(file)} still names the old folder: {m.Value}"));
        }
        Assert.Empty(stale);
        Assert.False(Directory.Exists(Repo.File("assets/logo")));
    }

    /// <summary>The app's icon is in its own folder, and no icon is in the repository's root.</summary>
    public static void AssertTheIconIsInTheAppsFolderAndNotInTheRepositoryRoot(string app, string icon)
    {
        Assert.True(File.Exists(Repo.File("assets/logo-" + app + "/" + icon)));
        Assert.Empty(Directory.GetFiles(Repo.Root, "*.ico", SearchOption.TopDirectoryOnly));
    }

    // every asset path written in a file, as (app, path from the repository root with / separators, line)
    private static IEnumerable<(string App, string Path, int Line)> References(string file)
        => References(File.ReadAllText(file), file);

    /// <summary>Every asset path written in the text, as (app, path from the repository root with / separators, line). Files of these checks themselves are not read.</summary>
    public static IEnumerable<(string App, string Path, int Line)> References(string text, string file)
    {
        if (System.IO.Path.GetFileName(file).StartsWith("AssetOwnership", StringComparison.Ordinal)) { yield break; }
        int line = 1, at = 0;
        foreach (Match m in AssetPath().Matches(text))
        {
            for (; at < m.Index; at++) { if (text[at] == '\n') { line++; } }
            string rest = m.Groups["rest"].Value.TrimEnd('.', ',');
            // a wildcard or a placeholder after the last name means that name is a pattern: check its folder
            if (m.Groups["next"].Value is "*" or "<" or "{" or "$" or "%" && rest.Length > 0)
            {
                rest = rest[..rest.LastIndexOfAny(['\\', '/'])];
            }
            yield return (m.Groups["app"].Value, ("assets/logo-" + m.Groups["app"].Value + rest).Replace('\\', '/'), line);
        }
    }

    // git's own list of tracked files (the checkout's scratch folders are ignored and not the repository's), null if git cannot be run
    private static List<string>? TrackedFiles()
    {
        try
        {
            System.Diagnostics.ProcessStartInfo start = new("git", ["-C", Repo.Root, "ls-files", "-z"]) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using System.Diagnostics.Process? git = System.Diagnostics.Process.Start(start);
            if (git is null) { return null; }
            string output = git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            if (git.ExitCode != 0 || output.Length == 0) { return null; }
            return output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Where(f => TextFiles.Contains(System.IO.Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .Where(f => !f.StartsWith("templates/", StringComparison.Ordinal) && !f.Split('/').Take(f.Count(c => c == '/')).Any(d => SkippedFolders.Contains(d, StringComparer.OrdinalIgnoreCase)))
                .Select(f => System.IO.Path.Combine(Repo.Root, f.Replace('/', System.IO.Path.DirectorySeparatorChar)))
                .Where(File.Exists)
                .ToList();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    private static string Relative(string file) => System.IO.Path.GetRelativePath(Repo.Root, file).Replace('\\', '/');

    // the repository's text files: what git tracks (so scratch folders git ignores are not checked), else a walk without build output and without following any link
    private static List<string> Files()
    {
        List<string>? tracked = TrackedFiles();
        if (tracked is not null) { return tracked; }
        List<string> found = [];
        Stack<string> todo = new([Repo.Root]);
        while (todo.Count > 0)
        {
            string dir = todo.Pop();
            foreach (string sub in Directory.GetDirectories(dir))
            {
                var info = new DirectoryInfo(sub);
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { continue; }
                if (SkippedFolders.Contains(info.Name, StringComparer.OrdinalIgnoreCase)) { continue; }
                if (Relative(sub) is "templates") { continue; }   // placeholders such as assets\logo-name
                todo.Push(sub);
            }
            foreach (string f in Directory.GetFiles(dir))
            {
                if (new FileInfo(f).Attributes.HasFlag(FileAttributes.ReparsePoint)) { continue; }
                if (TextFiles.Contains(System.IO.Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)) { found.Add(f); }
            }
        }
        return found;
    }
}
