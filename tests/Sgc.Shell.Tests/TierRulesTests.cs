// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace Sgc.Shell.Tests;

/// <summary>Issue sgc-labs/sgc-shared#192: every test file here that opens windows has the window mark (<see cref="TierRules"/>), so
/// tests\fast.ps1 leaves it to the full check.</summary>
public sealed class TierRulesTests
{
    // the words that make a file one that opens windows, put together here so that this file does not read as one
    private static readonly string Opens = "Sta" + ".Run(() => { });";

    [Fact]
    public void EveryTestFileThatOpensWindowsIsMarkedSo() => TierRules.AssertWindowTestsAreMarked("tests/Sgc.Shell.Tests");

    [Fact]
    public void AFileThatOpensWindowsWithNoMarkIsNamed() => Expect(
        new() { ["Shown.cs"] = TestClass(mark: null) },
        ["Shown.cs"], 1);

    [Fact]
    public void AMarkedFileIsNotNamed() => Expect(
        new() { ["Shown.cs"] = TestClass(mark: TierRules.WindowMark) },
        [], 1);

    [Theory]
    [InlineData("[Trait(\"Tier\", \"Window\"), Collection(\"Screens\")]")]
    [InlineData("[Collection(\"Screens\"), Trait(\"Tier\", \"Window\")]")]
    public void TheMarkBesideOtherAttributesCounts(string mark) => Expect(
        new() { ["Shown.cs"] = TestClass(mark) },
        [], 1);

    [Theory]
    [InlineData("[Trait(\"Tier\", \"Slow\"), Fact]")]
    [InlineData("[Trait(\"Tier\", \"Slow\")] [Fact]")]
    public void ATestAttributeAfterAnotherOneCounts(string attributes) => Expect(
        new() { ["Shown.cs"] = TestClass(mark: null).Replace("[Fact]", attributes, StringComparison.Ordinal) },
        ["Shown.cs"], 1);

    [Theory]
    [InlineData("// ")]
    [InlineData("[Collection(\"Screens\")] // ")]
    public void AMarkInACommentDoesNotCount(string before) => Expect(
        new() { ["Shown.cs"] = TestClass(mark: before + TierRules.WindowMark) },
        ["Shown.cs"], 1);

    [Fact]
    public void ABuildFolderAndAFileWithNoTestAreLeftOut() => Expect(
        new()
        {
            [Path.Combine("bin", "Release", "Shown.cs")] = TestClass(mark: null),
            [Path.Combine("obj", "Shown.cs")] = TestClass(mark: null),
            ["Helper.cs"] = "public static class Helper { public static void Open() { " + Opens + " } }\n",
            ["Plain.cs"] = "public sealed class Plain\n{\n    [Fact]\n    public void Adds() => Assert.Equal(2, 1 + 1);\n}\n",
        },
        [], 1);

    private static string TestClass(string? mark) =>
        (mark is null ? "" : mark + "\n") + "public sealed class Shown\n{\n    [Fact]\n    public void Opens() => " + Opens + "\n}\n";

    private static void Expect(Dictionary<string, string> files, string[] unmarked, int testFiles)
    {
        string root = Path.Combine(Path.GetTempPath(), "sgc-tier-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach ((string name, string text) in files)
            {
                string path = Path.Combine(root, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
            }
            List<string> found = TierRules.FindUnmarked(root, out int seen);
            Assert.Equal(unmarked, found);
            Assert.Equal(testFiles, seen);
        }
        finally
        {
            if (Directory.Exists(root)) { Directory.Delete(root, recursive: true); }
        }
    }
}
