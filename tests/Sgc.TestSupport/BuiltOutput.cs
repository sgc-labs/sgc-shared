// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// What a project under <c>src</c> (the repository's own, or the shared library's) built, in the configuration and framework the running test project was built in (the projects it references were
/// built in the same ones). A test that looks at a built program or helper finds it here.
/// </summary>
public static class BuiltOutput
{
    /// <summary>The folder the project's own build wrote, such as <c>src\PuddleJumper.App\bin\Debug\net10.0-windows</c>.</summary>
    public static string Folder(string project)
    {
        // tests\<project>\bin\<configuration>\<framework>\ names the configuration the project was built in too
        DirectoryInfo framework = new(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        return Path.Combine(Repo.Src(project), "bin", framework.Parent!.Name, framework.Name);
    }

    /// <summary>The project's built program (<c>.exe</c>); the test fails when it was not built.</summary>
    public static string Exe(string project)
    {
        string path = Path.Combine(Folder(project), project + ".exe");
        Assert.True(File.Exists(path), $"{path} was not built");
        return path;
    }

    /// <summary>The project's built assembly (<c>.dll</c>); the test fails when it was not built.</summary>
    public static string Dll(string project)
    {
        string path = Path.Combine(Folder(project), project + ".dll");
        Assert.True(File.Exists(path), $"{path} was not built");
        return path;
    }

    /// <summary>The project's code names no assembly of Velopack, the installer library: only an app that has an installer may, and no helper (which runs as administrator).</summary>
    public static void AssertReferencesNoVelopack(string project)
    {
        using FileStream file = File.OpenRead(Dll(project));
        using PEReader pe = new(file);
        MetadataReader reader = pe.GetMetadataReader();
        Assert.DoesNotContain(reader.AssemblyReferences, h => reader.GetString(reader.GetAssemblyReference(h).Name).Contains("Velopack", StringComparison.OrdinalIgnoreCase));
    }
}
