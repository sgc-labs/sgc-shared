// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Xml.Linq;

namespace Sgc.Core.Tests;

/// <summary>
/// Every app's elevated helper is built the same way (docs/elevated-helper.md): a project that imports the shared props, and a Program.cs whose
/// Main is the shared one with the app's allowlist and nothing else. What is the library's is checked here: the shared props and the manifest. What is
/// each app's (that its helper imports the props and has nothing of its own, that its Program.cs is the call and an allowlist, that the solution and its
/// tests build it) is <c>ElevatedHelperProject</c> in Sgc.TestSupport, which each app's tests run on its own helper.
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
    public void TheManifestAsksForNoMoreThanTheUserHasAndNoUserInterfaceAccess()
    {
        XDocument manifest = XDocument.Load(Path.Combine(RepoRoot.Path, "src", "Elevated.manifest"));
        XElement level = manifest.Descendants().Single(e => e.Name.LocalName == "requestedExecutionLevel");
        Assert.Equal("asInvoker", (string?)level.Attribute("level"));   // the app starts it with "runas" and it refuses to run without administrator rights
        Assert.Equal("false", (string?)level.Attribute("uiAccess"));
    }
}
