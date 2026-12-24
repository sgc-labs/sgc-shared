// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace Sgc.Setup.Tests;

/// <summary>What the tests that run a build or read the source rest on:
/// neither the network nor a build at work beside them may fail a correct commit.</summary>
public sealed class SteadyChecksTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sgc-steady-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A build that warns on its error stream, with exit code 0, still gives its answer;
    /// the warning stays in the message.</summary>
    [Fact]
    public void AWarningBesideTheAnswerDoesNotSpoilIt()
    {
        DotnetResult result = new(0,
            "{\"Items\":{}}\nSetup.csproj : warning NU1900: no list of known flaws") { Answer = "{\"Items\":{}}\n" };
        using System.Text.Json.JsonDocument json = result.Json();
        Assert.Equal(System.Text.Json.JsonValueKind.Object, json.RootElement.GetProperty("Items").ValueKind);
    }

    /// <summary>The real command line's two streams are kept apart:
    /// asked for an item, MSBuild answers on standard output and warns on the error stream.</summary>
    [Fact]
    public void TheAnswerIsStandardOutputAlone()
    {
        string project = Path.Combine(_folder, "Warns.csproj");
        File.WriteAllText(project, """
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>
              <Target Name="Warns"><Warning Text="only a warning" /><ItemGroup><Told Include="it" /></ItemGroup></Target></Project>
            """);
        DotnetResult result = Dotnet.Run(["msbuild", project, "-nologo", "-t:Warns", "-getItem:Told"]);
        Assert.Contains("only a warning", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("only a warning", result.Answer, StringComparison.Ordinal);
        using System.Text.Json.JsonDocument json = result.Json();
        Assert.Equal("it",
            Assert.Single(json.RootElement.GetProperty("Items").GetProperty("Told").EnumerateArray().ToArray())
                .GetProperty("Identity")
                .GetString());
    }

    [Fact]
    public void AnAnswerThatIsNoJsonSaysEverythingTheRunSaid()
    {
        DotnetResult result = new(0, "no answer\nwarning: why") { Answer = "no answer\n" };
        Assert.Contains("warning: why", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => result.Json()).Message, StringComparison.Ordinal);
        Assert.Contains("broken",
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => new DotnetResult(1, "broken").Json()).Message, StringComparison.Ordinal);
    }

    /// <summary>The source is read without going into <c>bin</c> or <c>obj</c>, at any depth;
    /// a folder whose name only begins so is source.</summary>
    [Fact]
    public void TheSourceIsReadWithoutTheBuildFolders()
    {
        foreach (string file in new[] { "a.cs", "Deep/b.XAML", "Deep/c.txt", "objects/d.cs", "obj/e.cs", "bin/x/f.cs", "Deep/Obj/g.cs" })
        {
            string path = Path.Combine(_folder, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }
        string[] found = [.. Repo.SourceFiles(_folder, ".cs", ".xaml")
            .Select(f => Path.GetRelativePath(_folder, f).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)];
        Assert.Equal(["Deep/b.XAML", "a.cs", "objects/d.cs"], found);
    }

    /// <summary>A build making and deleting folders in <c>obj</c> meanwhile does not stop the reading.</summary>
    [Fact]
    public async Task ABuildAtWorkBesideItDoesNotStopTheReading()
    {
        File.WriteAllText(Path.Combine(_folder, "a.cs"), "x");
        string obj = Directory.CreateDirectory(Path.Combine(_folder, "obj")).FullName;
        using CancellationTokenSource done = new();
        Task build = Task.Run(() =>
        {
            while (!done.IsCancellationRequested)
            {
                for (int i = 0; i < 20; i++) { Directory.CreateDirectory(Path.Combine(obj, "d" + i, "e")); }
                for (int i = 0; i < 20; i++)
                {
                    try
                    {
                        Directory.Delete(Path.Combine(obj, "d" + i), recursive: true);
                    }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        });
        try { for (int i = 0; i < 3000; i++) { Assert.Single(Repo.SourceFiles(_folder, ".cs")); } }
        finally
        {
            await done.CancelAsync();
            await build;
        }
    }
}
