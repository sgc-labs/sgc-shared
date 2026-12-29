// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Shell.Tests;

/// <summary>
/// Release gate: nothing the shared library builds names the user folder it was built in.
/// PDBs, .dlls and SourceLink maps write /_/ for the build folder (Directory.Build.props).
/// </summary>
public sealed class LibraryBuildOutputTests
{
    private static readonly string[] Projects = ["Sgc.Core", "Sgc.Shell", "Sgc.Tray"];

    [Theory]
    [InlineData("Sgc.Core")]
    [InlineData("Sgc.Shell")]
    [InlineData("Sgc.Tray")]
    // only an app that has an installer may, and the shared code is shared with apps that have none
    public void NothingInTheSharedLibraryReferencesVelopack(string project) => BuiltOutput.AssertReferencesNoVelopack(project);

    /// <summary>
    /// Each shared library's file says it is SGC Labs' in every app that ships it: the product and the company are set once, in this
    /// repository's own Directory.Build.props, which is the one the library's projects
    /// read wherever they are built, so no app has to set them.
    /// </summary>
    [Fact]
    public void EachSharedLibraryNamesSgcLabsAsItsProductAndCompany()
    {
        foreach (System.Reflection.Assembly library in new[] { typeof(Sgc.Core.WindowPlacesFile).Assembly,
            typeof(Sgc.Shell.UacShield).Assembly, typeof(Sgc.Tray.ITrayIcon).Assembly })
        {
            System.Diagnostics.FileVersionInfo info = System.Diagnostics.FileVersionInfo.GetVersionInfo(library.Location);
            Assert.Equal("SGC Labs", info.ProductName);
            Assert.Equal("SGC Labs", info.CompanyName);
            Assert.Equal(library.GetName().Name, info.FileDescription);   // the file description still says which library it is
        }
    }

    // Release, and Debug when GITHUB_ACTIONS is true
    [MappedBuildFact]
    public void ReleaseBuildNamesNoUserFolder() => OwnBuildOutput.AssertNamesNoUserFolder(Projects);

    // Debug, except on GitHub
    [UnmappedBuildFact]
    public void DebugBuildStillNamesItsFolder() => OwnBuildOutput.AssertADebugBuildStillNamesItsFolder("Sgc.Shell", Projects);
}
