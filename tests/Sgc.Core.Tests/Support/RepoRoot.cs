// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>
/// The checkout root: the folder above the test program that holds a *.sln.
/// Also compiled into app repos' tests (PuddleJumper.Core.Tests), so it must not depend on anything else.
/// </summary>
internal static class RepoRoot
{
    public static string Path { get; } = Find();

    /// <summary>The shared library's folder: lib\sgc-shared when the checkout has it as a submodule, else the checkout itself.</summary>
    public static string Library { get; } = File.Exists(System.IO.Path.Combine(Path, "lib", "sgc-shared", "src",
        "Sgc.Core", "Sgc.Core.csproj"))
        ? System.IO.Path.Combine(Path, "lib", "sgc-shared") : Path;

    private static string Find()
    {
        for (string? dir = AppContext.BaseDirectory; dir is not null; dir = System.IO.Path.GetDirectoryName(dir))
        {
            if (Directory.EnumerateFiles(dir, "*.sln").Any()) { return dir; }
        }
        throw new InvalidOperationException("no solution (*.sln) was found above the test program.");
    }
}
