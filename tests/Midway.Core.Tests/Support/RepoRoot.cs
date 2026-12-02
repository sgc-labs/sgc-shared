// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Midway.Core.Tests;

/// <summary>The checkout the tests run from: the folder with Midway.sln above the test program.</summary>
internal static class RepoRoot
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        for (string? dir = AppContext.BaseDirectory; dir is not null; dir = System.IO.Path.GetDirectoryName(dir))
        {
            if (File.Exists(System.IO.Path.Combine(dir, "Midway.sln"))) { return dir; }
        }
        throw new InvalidOperationException("Midway.sln was not found above the test program.");
    }
}
