// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Xml.Linq;

namespace Sgc.Setup.Tests;

/// <summary>
/// Every setup program takes its .NET Framework configuration from the library (src/Sgc.SetupProgram.props): .NET Framework 4 with
/// no sku, so where 4.8 is missing the setup's own check speaks, never .NET's message, which waits for an answer even in a quiet run. The
/// props give it the shared file and fail the build that would ship one with a sku; these tests prove that on the library's own setup
/// program, the 4.8 runner, and prove the checks every app's tests run (SetupProgramConfig,
/// SetupProgramProject in Sgc.TestSupport) catch what they are for.
/// </summary>
[Trait("Tier", "Slow")]
public sealed class SetupProgramTests
{
    private const string Runner = "tests/Sgc.Setup.Net48Run/Sgc.Setup.Net48Run.csproj";

    [Fact]
    public void TheLibrarysSetupProgramTakesTheSharedConfig()
    {
        SetupProgramProject.AssertEverySetupProgramTakesTheSharedConfig();
        Assert.Contains(SetupProgramProject.SetupPrograms(), p => Path.GetFileName(p) == "Sgc.Setup.Net48Run.csproj");
        // the .NET 11 tests are not a setup program
        Assert.DoesNotContain(SetupProgramProject.SetupPrograms(), p => Path.GetFileName(p) == "Sgc.Setup.Tests.csproj");
    }

    /// <summary>
    /// The props set the shared file for .NET Framework builds only, before PrepareForBuild reads it, and check what ships after it is
    /// copied beside the built program and beside the published one.
    /// </summary>
    [Fact]
    public void TheSharedPropsGiveTheSharedConfigAndCheckWhatShips()
    {
        XDocument props = XDocument.Load(Repo.File("src/Sgc.SetupProgram.props"));
        XElement[] targets = [.. props.Root!.Elements("Target")];
        Assert.Equal(["SgcSetupProgramConfig", "SgcCheckSetupProgramConfig", "SgcCheckPublishedSetupProgramConfig"],
            targets.Select(t => (string?)t.Attribute("Name")));
        Assert.All(targets, t => Assert.Equal("'$(TargetFrameworkIdentifier)' == '.NETFramework'", (string?)t.Attribute("Condition")));
        Assert.Equal("PrepareForBuild", (string?)targets[0].Attribute("BeforeTargets"));
        Assert.Equal(@"$(MSBuildThisFileDirectory)Sgc.Setup\Setup.App.config", targets[0].Descendants("AppConfig").Single().Value);
        Assert.True(File.Exists(Repo.File("src/Sgc.Setup/Setup.App.config")));
        Assert.Equal("CopyFilesToOutputDirectory", (string?)targets[1].Attribute("AfterTargets"));
        Assert.Equal("CopyFilesToPublishDirectory", (string?)targets[2].Attribute("AfterTargets"));
        Assert.StartsWith("$(OutDir)", targets[1].Descendants("_SgcSetupProgramConfig").Single().Value, StringComparison.Ordinal);
        Assert.StartsWith("$(PublishDir)", targets[2].Descendants("_SgcSetupProgramConfig").Single().Value, StringComparison.Ordinal);
        foreach (XElement check in targets[1..])
        {
            Assert.Equal(3, check.Elements("Error").Count());   // missing, not one v4.0, a sku
            Assert.Contains(check.Elements("XmlPeek"),
                p => ((string?)p.Attribute("Query"))!.EndsWith("supportedRuntime/@sku", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("""<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" """
        + """/></startup></configuration>""", "names the sku '.NETFramework,Version=v4.8'")]
    [InlineData("""<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.7.2" """
        + """/></startup></configuration>""", "names the sku")]
    [InlineData("""<configuration></configuration>""", "names 0 supportedRuntime")]
    [InlineData("""<configuration><startup><supportedRuntime version="v4.0" />"""
        + """<supportedRuntime version="v2.0.50727" /></startup></configuration>""", "names 2 supportedRuntime")]
    [InlineData("""<configuration><startup><supportedRuntime version="v2.0.50727" /></startup></configuration>""", "not v4.0")]
    [InlineData("""<settings><startup><supportedRuntime version="v4.0" /></startup></settings>""", "is not a configuration")]
    [InlineData("""<configuration><startup>""", "is not XML")]
    [InlineData(null, "is missing")]
    public void TheConfigCheckCatchesWhatWouldStopTheProgram(string? config, string problem)
    {
        string folder = Directory.CreateTempSubdirectory("sgc-setup-config-").FullName;
        try
        {
            string path = Path.Combine(folder, "Setup.exe.config");
            if (config is not null) { File.WriteAllText(path, config); }
            Assert.Contains(SetupProgramConfig.Problems(path), p => p.Contains(problem, StringComparison.Ordinal));
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => SetupProgramConfig.AssertNamesDotNetFramework4AndNoSku(path));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>
    /// Build and publish each refuse a config with a sku or without v4.0. MSBuild runs the runner's check targets on stand-in output
    /// and publish folders; they fail on each bad config and pass on the shared file.
    /// </summary>
    [Theory]
    [InlineData("SgcCheckSetupProgramConfig", "OutDir",
        """<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup></configuration>""",
        "names the sku")]
    [InlineData("SgcCheckSetupProgramConfig", "OutDir", """<configuration></configuration>""", "must name one supportedRuntime")]
    [InlineData("SgcCheckSetupProgramConfig", "OutDir", null, "has no configuration file")]
    [InlineData("SgcCheckSetupProgramConfig", "OutDir", "shared", null)]
    [InlineData("SgcCheckPublishedSetupProgramConfig", "PublishDir",
        """<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup></configuration>""",
        "names the sku")]
    [InlineData("SgcCheckPublishedSetupProgramConfig", "PublishDir", """<configuration></configuration>""",
        "must name one supportedRuntime")]
    [InlineData("SgcCheckPublishedSetupProgramConfig", "PublishDir", null, "has no configuration file")]
    [InlineData("SgcCheckPublishedSetupProgramConfig", "PublishDir", "shared", null)]
    public void TheBuildAndThePublishRefuseAConfigWithASku(string target, string folderProperty, string? config, string? error)
    {
        string folder = Directory.CreateTempSubdirectory("sgc-setup-build-").FullName;
        try
        {
            string path = Path.Combine(folder, "Sgc.Setup.Net48Run.exe.config");
            if (config == "shared") { File.Copy(Repo.File("src/Sgc.Setup/Setup.App.config"), path); }
            else if (config is not null) { File.WriteAllText(path, config); }
            DotnetResult result = Dotnet.Run(["msbuild", Repo.File(Runner), "-nologo", "-v:m", "-p:TargetFramework=net48", "-t:" + target,
                $"-p:{folderProperty}={folder}{Path.DirectorySeparatorChar}"]);
            if (error is null) { Assert.True(result.ExitCode == 0, result.Output); }
            else
            {
                Assert.NotEqual(0, result.ExitCode);
                Assert.Contains(error, result.Output, StringComparison.Ordinal);
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>
    /// A stand-in setup project (own folder, .NET Framework 4.8, importing the props) that sets AppConfig, has an App.config beside it,
    /// or gets one on the command line still copies the shared file (AppConfigWithTargetPath, made by PrepareForBuild).
    /// Without the props it keeps its own, and the check sees the difference.
    /// </summary>
    [Theory]
    [InlineData("property", true)]
    [InlineData("file", true)]
    [InlineData("command line", true)]
    [InlineData("file", false)]
    public void WhateverTheProjectSaysItsBuildTakesTheSharedConfig(string own, bool imports)
    {
        string folder = Directory.CreateTempSubdirectory("sgc-setup-own-config-").FullName;
        try
        {
            string config =
                """<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" """
                + """/></startup></configuration>""";
            string name = own == "file" ? "App.config" : "own.config";
            File.WriteAllText(Path.Combine(folder, name), config);
            string property = own == "property" ? "<PropertyGroup><AppConfig>own.config</AppConfig></PropertyGroup>" : string.Empty;
            string import = imports ? $"""<Import Project="{Repo.File("src/Sgc.SetupProgram.props")}" />""" : string.Empty;
            File.WriteAllText(Path.Combine(folder, "Setup.csproj"),
                """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net48</TargetFramework><OutputType>Exe</OutputType>"""
                    + $"""</PropertyGroup>{property}{import}</Project>""");
            // no NuGetAudit: it asks nuget.org for known flaws at every restore,
            // and a made-up project with no packages of its own needs no network
            List<string> args = ["msbuild", Path.Combine(folder, "Setup.csproj"), "-nologo", "-restore", "-t:PrepareForBuild",
                "-getItem:AppConfigWithTargetPath", "-p:NuGetAudit=false"];
            if (own == "command line") { args.Add("-p:AppConfig=own.config"); }
            using System.Text.Json.JsonDocument json = Dotnet.Run(args).Json();
            System.Text.Json.JsonElement[] items = [.. json.RootElement.GetProperty("Items")
                .GetProperty("AppConfigWithTargetPath")
                .EnumerateArray()];
            string taken = Assert.Single(items).GetProperty("FullPath").GetString()!;
            string shared = Path.GetFullPath(Repo.File("src/Sgc.Setup/Setup.App.config"));
            if (imports) { Assert.Equal(shared, taken, ignoreCase: true); }
            else { Assert.Equal(Path.Combine(folder, name), taken, ignoreCase: true); }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
