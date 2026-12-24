// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Xml.Linq;

namespace Sgc.Core.Tests;

/// <summary>
/// Checks the library's part of the elevated helper pattern (docs/elevated-helper.md): the shared props and the manifest.
/// Each app's helper project only imports the props, and its Program.cs only calls the shared Main with the app's allowlist.
/// Those per-app checks, and that the solution and tests build the helper, are <c>ElevatedHelperProject</c>
/// in Sgc.TestSupport, which each app's tests run on its own helper.
/// </summary>
public sealed class ElevatedHelperProjectsTests
{
    [Fact]
    public void TheSharedPropsMakeAConsoleLessProgramWithTheSharedManifestAndSharedCoreOnly()
    {
        XDocument props = XDocument.Load(Path.Combine(RepoRoot.Path, "src", "Sgc.Elevated.props"));
        Assert.Equal("WinExe", props.Descendants("OutputType").Single().Value);
        Assert.EndsWith("Elevated.manifest", props.Descendants("ApplicationManifest").Single().Value, StringComparison.Ordinal);
        Assert.Equal("false", props.Descendants("UseWPF").Single().Value);
        Assert.Equal("false", props.Descendants("UseWindowsForms").Single().Value);
        string reference = props.Descendants("ProjectReference").Single().Attribute("Include")!.Value;
        Assert.EndsWith(@"Sgc.Core\Sgc.Core.csproj", reference, StringComparison.Ordinal);
        Assert.Empty(props.Descendants("PackageReference"));   // nothing downloaded
    }

    [Fact]
    public void AReleasePublishLeavesTheCommitIdOutOfTheProductVersion()
    {
        // the launcher takes its helper's version block, so a commit id there changes the launcher's
        // bytes with every commit (docs/decisions.md, 21 Dec 2026)
        XDocument props = XDocument.Load(Path.Combine(RepoRoot.Path, "src", "Release.Publish.props"));
        XElement setting = props.Descendants("IncludeSourceRevisionInInformationalVersion").Single();
        Assert.Equal("false", setting.Value);
        // a plain build and a test run keep it
        Assert.Equal("'$(ReleasePublish)' == 'true'", (string?)setting.Parent!.Attribute("Condition"));
    }

    [Fact]
    public void TheManifestAsksForNoMoreThanTheUserHasAndNoUserInterfaceAccess()
    {
        XDocument manifest = XDocument.Load(Path.Combine(RepoRoot.Path, "src", "Elevated.manifest"));
        XElement level = manifest.Descendants().Single(e => e.Name.LocalName == "requestedExecutionLevel");
        // the app starts it with "runas" and it refuses to run without administrator rights
        Assert.Equal("asInvoker", (string?)level.Attribute("level"));
        Assert.Equal("false", (string?)level.Attribute("uiAccess"));
    }
}
