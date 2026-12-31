// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;

namespace Sgc.Core.Tests;

/// <summary>tools\Find-UnusedParts.ps1 on a small library and two small apps.</summary>
public sealed class UnusedPartsTests : IDisposable
{
    private readonly TestFolder _folder = new();

    public UnusedPartsTests()
    {
        _folder.MakeFile(@"library\src\Named.cs", "public sealed class Named { private Behind? _behind; }");
        _folder.MakeFile(@"library\src\Behind.cs", "internal sealed class Behind;");
        _folder.MakeFile(@"library\src\Texts.cs",
            "public static class Texts\n{\n    public static string Short(this string text) => text;\n}");
        _folder.MakeFile(@"library\src\Tested.cs", "public readonly record struct Tested(int Value);");
        _folder.MakeFile(@"library\src\Box.xaml", "<Window x:Class=\"Box\" />");
        _folder.MakeFile(@"library\src\Box.xaml.cs", "public partial class Box { private Inside? _inside; }");
        _folder.MakeFile(@"library\src\Inside.cs", "public enum Inside { One }");
        _folder.MakeFile(@"library\tests\TestedTests.cs", "Tested tested = new(1);");
        _folder.MakeFile(@"one\src\App.cs", "// Box was here once\nNamed named = new();");
        _folder.MakeFile(@"two\src\App.cs", "string text = name.Short();");
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void OnlyWhatNoAppReachesIsNamed()
    {
        (int code, string said) = Run("one", "two");
        Assert.Equal(0, code);
        Assert.Equal(
            [
                @"src\Box.xaml: Box (nobody names it)",
                @"src\Inside.cs: Inside (nobody names it)",
                @"src\Tested.cs: Tested (only tests name it)",
                "3 of 6 source files are used by none of the 2 apps."
            ],
            said.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    // Without that app its parts would be named as unused.
    [Fact]
    public void AnAppThatIsNotThereStopsIt()
    {
        (int code, string said) = Run("one", "three");
        Assert.NotEqual(0, code);
        Assert.DoesNotContain("source files", said, StringComparison.Ordinal);
    }

    private (int Code, string Said) Run(params string[] apps)
    {
        ProcessStartInfo start = new(Path.Join(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Join(RepoRoot.Library, "tools", "Find-UnusedParts.ps1"),
                "-Library", _folder.Combine("library"), .. apps.Select(a => _folder.Combine(a))])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using Process script = Process.Start(start)!;
        string said = script.StandardOutput.ReadToEnd();
        script.WaitForExit();
        return (script.ExitCode, said);
    }
}
