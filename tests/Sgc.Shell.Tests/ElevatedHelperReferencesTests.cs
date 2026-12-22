// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.TestSupport;
using Xunit.Sdk;

namespace Sgc.Shell.Tests;

/// <summary>
/// What an app's elevated helper may reference (<see cref="ElevatedHelperProject"/>, which each app's tests run on its own helper), on made-up projects:
/// everything a helper references runs as administrator.
/// </summary>
public sealed class ElevatedHelperReferencesTests
{
    private const string Tor = @"<ProjectReference Include=""..\Chappaai.Tor\Chappaai.Tor.csproj"" />";
    private const string Core = @"<ProjectReference Include=""$(SgcRoot)src\Sgc.Core\Sgc.Core.csproj"" />";
    private const string TorTests = @"<InternalsVisibleTo Include=""Chappaai.Tor.Tests"" />";

    [Fact]
    public void AHelperReferencesItsAppsCoreAndChappaaisItsRelayLibraryOnly()
    {
        AssertReferences("PuddleJumper", @"<ProjectReference Include=""..\PuddleJumper.Core\PuddleJumper.Core.csproj"" />");
        AssertReferences("MALP", @"<ProjectReference Include=""..\MALP.Core\MALP.Core.csproj"" />");
        AssertReferences("Chappaai", "");
        AssertReferences("Chappaai", Tor);
    }

    [Theory]
    // a second reference beside the one it may have, whichever kind and whichever comes first
    [InlineData("Chappaai", Tor + Core)]
    [InlineData("Chappaai", @"<ProjectReference Include=""..\Chappaai.App\Chappaai.App.csproj"" />" + Tor)]
    [InlineData("Chappaai", Tor + @"<PackageReference Include=""Some.Package"" Version=""1.0.0"" />")]
    [InlineData("Chappaai", Tor + @"<Reference Include=""Other.dll"" />")]
    // the name from another folder, another name from its folder, and two in one line
    [InlineData("Chappaai", @"<ProjectReference Include=""..\..\Chappaai.Tor\Chappaai.Tor.csproj"" />")]
    [InlineData("Chappaai", @"<ProjectReference Include=""..\Chappaai.Tor\Chappaai.Other.csproj"" />")]
    [InlineData("Chappaai", @"<ProjectReference Include=""..\Chappaai.Core\Chappaai.Core.csproj"" />")]
    [InlineData("Chappaai", @"<ProjectReference Include=""..\Chappaai.Tor\Chappaai.Tor.csproj;..\Other\Other.csproj"" />")]
    // the same file by its name alone
    [InlineData("Chappaai", @"<Reference Include=""Chappaai.Tor"" />")]
    // the other apps' helpers get nothing new, and still need their own core
    [InlineData("PuddleJumper", Tor)]
    [InlineData("PuddleJumper", @"<ProjectReference Include=""..\PuddleJumper.Core\PuddleJumper.Core.csproj"" />" + Tor)]
    [InlineData("PuddleJumper", "")]
    [InlineData("MALP", Tor)]
    [InlineData("MALP", "")]
    public void AHelperWithAnyOtherReferenceIsRefused(string family, string items) =>
        Assert.ThrowsAny<XunitException>(() => AssertReferences(family, items));

    [Theory]
    // what the relay library brings in runs as administrator with it
    [InlineData(Core + @"<PackageReference Include=""Some.Package"" Version=""1.0.0"" />", "", null)]
    [InlineData(Core + @"<ProjectReference Include=""..\Chappaai.App\Chappaai.App.csproj"" />", "", null)]
    [InlineData(@"<ProjectReference Include=""..\Sgc.Core\Sgc.Core.csproj"" />", "", null)]
    [InlineData("", "", null)]
    [InlineData(Core, @"<Import Project=""..\Other.props"" />", null)]
    [InlineData(Core, "<PropertyGroup><UseWPF>true</UseWPF></PropertyGroup>", null)]
    [InlineData(Core, @"<PropertyGroup><SgcRoot>..\..\Other\</SgcRoot></PropertyGroup>", null)]
    [InlineData(Core, "<PropertyGroup><CustomBeforeMicrosoftCommonTargets>Other.targets</CustomBeforeMicrosoftCommonTargets></PropertyGroup>", null)]
    [InlineData(Core, @"<Target Name=""More"" />", null)]
    [InlineData(Core, @"<Sdk Name=""Other.Sdk"" />", null)]
    [InlineData(@"<ProjectReference Include=""$(SgcRoot)src\Sgc.Core\Sgc.Core.csproj"" AdditionalProperties=""UseWPF=true"" />", "", null)]
    [InlineData(Core, "", "Chappaai.Tor.csproj.user")]
    [InlineData(Core, "", "Directory.Build.props")]
    [InlineData(Core, "", "Directory.Build.targets")]
    public void ChappaaisHelperIsRefusedWhenItsRelayLibraryBringsInMore(string torItems, string torExtra, string? torFile) =>
        Assert.ThrowsAny<XunitException>(() => AssertReferences("Chappaai", Tor, torItems, torExtra, torFile));

    [Fact]
    public void TheRelayLibraryIsForOneHelperAndHasTheUsualSdk()
    {
        Assert.ThrowsAny<XunitException>(() => AssertReferences("Chappaai", Tor, helper: "Chappaai.Other.Elevated"));
        Assert.ThrowsAny<XunitException>(() => AssertReferences("Chappaai", Tor, sdk: "Microsoft.NET.Sdk.WindowsDesktop"));
    }

    private static void AssertReferences(string family, string items, string torItems = Core + TorTests, string torExtra = "", string? torFile = null, string? helper = null, string sdk = "Microsoft.NET.Sdk")
    {
        helper ??= family + ".Elevated";
        DirectoryInfo root = Directory.CreateTempSubdirectory("sgc-helper-");
        try
        {
            string folder = root.CreateSubdirectory(helper).FullName;
            File.WriteAllText(Path.Combine(folder, helper + ".csproj"), $"<Project><ItemGroup>{items}</ItemGroup></Project>");
            string tor = root.CreateSubdirectory("Chappaai.Tor").FullName;
            File.WriteAllText(Path.Combine(tor, "Chappaai.Tor.csproj"), $"<Project Sdk=\"{sdk}\">{torExtra}<ItemGroup>{torItems}</ItemGroup></Project>");
            if (torFile is not null) { File.WriteAllText(Path.Combine(tor, torFile), "<Project />"); }
            ElevatedHelperProject.AssertOnlyTheReferencesOfItsApp(folder);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
