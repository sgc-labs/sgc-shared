// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Shell.Tests;

/// <summary>
/// The release gate for issue sgc-labs/Chappaai#146, for the shared library (Sgc.Core and Sgc.Shell): nothing it built names the user folder it was built in, and its
/// PDBs, .dlls and SourceLink maps write /_/ for the build folder (Directory.Build.props).
/// </summary>
public sealed class LibraryBuildOutputTests
{
    private static readonly string[] Projects = ["Sgc.Core", "Sgc.Shell"];

    [Theory]
    [InlineData("Sgc.Core")]
    [InlineData("Sgc.Shell")]
    public void NothingInTheSharedLibraryReferencesVelopack(string project) => BuiltOutput.AssertReferencesNoVelopack(project);   // only an app that has an installer may, and the shared code is shared with apps that have none

    // Release, and Debug when GITHUB_ACTIONS is true
    [MappedBuildFact]
    public void ReleaseBuildNamesNoUserFolder() => OwnBuildOutput.AssertNamesNoUserFolder(Projects);

    // Debug, except on GitHub
    [UnmappedBuildFact]
    public void DebugBuildStillNamesItsFolder() => OwnBuildOutput.AssertADebugBuildStillNamesItsFolder("Sgc.Shell", Projects);
}
