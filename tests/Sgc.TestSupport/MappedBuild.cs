// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// Whether Directory.Build.props mapped the build folder to /_/ in this build. Sgc.TestSupport.csproj records ContinuousIntegrationBuild,
/// which is true in Release and in every build on GitHub;
/// every project of a build is mapped alike, so it tells the test project's build too.
/// </summary>
public static class MappedBuild
{
    /// <summary>The recorded value ("true", or empty in a build that keeps real paths), or null when none was recorded.</summary>
    public static string? Recorded { get; } = typeof(MappedBuild).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .SingleOrDefault(a => a.Key == "ContinuousIntegrationBuild")?.Value;

    public static bool IsMapped => string.Equals(Recorded, "true", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A test that applies only when the build was mapped to /_/.</summary>
public sealed class MappedBuildFactAttribute : FactAttribute
{
    public MappedBuildFactAttribute()
    {
        if (!MappedBuild.IsMapped) { Skip = "checks a build mapped to /_/; this build keeps real paths"; }
    }
}

/// <summary>A test that applies only when the build kept real paths.</summary>
public sealed class UnmappedBuildFactAttribute : FactAttribute
{
    public UnmappedBuildFactAttribute()
    {
        if (MappedBuild.IsMapped) { Skip = "checks a build that keeps real paths; this build is mapped to /_/"; }
    }
}
