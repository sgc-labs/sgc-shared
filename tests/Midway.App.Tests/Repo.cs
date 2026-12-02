// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace Midway.App.Tests;

/// <summary>Files in the repository the tests were built from, so a test can check the code against them.</summary>
internal static class Repo
{
    /// <summary>The folder holding Midway.sln, found by walking up from the test's own folder.</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>A file's full path from its path in the repository, such as 'assets/logo-midway/mark.svg'.</summary>
    public static string File(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string FindRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (System.IO.File.Exists(Path.Combine(d.FullName, "Midway.sln"))) { return d.FullName; }
        }
        throw new DirectoryNotFoundException("Midway.sln is not above " + AppContext.BaseDirectory);
    }
}
