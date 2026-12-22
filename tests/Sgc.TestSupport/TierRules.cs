// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// Issue sgc-labs/sgc-shared#192: <c>tests\fast.ps1</c> runs every plain test, the ones not marked <c>[Trait("Tier", "Window")]</c> or
/// <c>[Trait("Tier", "Slow")]</c>. A test class that opens windows and has no window mark makes that quick run slow, so each test project runs this check
/// on its own folder: a test file that opens windows the usual way carries the window mark. It finds the usual ways only; a class it misses makes the quick
/// run slower, never the full check (tests\check.ps1) or GitHub's Build weaker, which use no tier filter.
/// </summary>
public static partial class TierRules
{
    /// <summary>The mark, as a test file writes it.</summary>
    public const string WindowMark = "[Trait(\"Tier\", \"Window\")]";

    // the usual ways a test opens a window or needs a window's thread: the shared runner, a shown window or dialog, the hidden-desktop test attribute. The
    // check is per file: a file with a marked class and an unmarked one that opens windows passes it (one class per file is the rule in these projects)
    [GeneratedRegex(@"\bSta\.Run(OnNewThread)?\(|\bHiddenDesktop\.RunThread\(|\bShowOutOfSight\(|\bShowingOutOfSight\(|\.Show\(\)|\bShowDialog\(|\[HiddenDesktopFact\b", RegexOptions.CultureInvariant)]
    private static partial Regex OpensWindows();

    // a file that holds tests: xUnit's attributes and the family's own (HiddenDesktopFact, RealScreenFact, EmulatedScreenFact and the like), first in its
    // attribute list anywhere on a line, or after other attributes in a list that starts a line
    [GeneratedRegex(@"\[\w*(Fact|Theory)\b|^\s*\[[^\]\r\n]*\b\w*(Fact|Theory)\b", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex HoldsTests();

    // the mark in an attribute list that starts a line, alone or beside other attributes ([Trait("Tier", "Window"), Collection("x")]), so a mark in a comment
    // or a string does not count
    [GeneratedRegex(@"^\s*\[[^\]\r\n]*\bTrait\(""Tier"", ""Window""\)", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex Marked();

    /// <summary>
    /// Every test file in the test project at <paramref name="projectFolder"/> (its path in the repository, such as <c>tests/Sgc.Shell.Tests</c>) that opens
    /// windows carries <see cref="WindowMark"/>.
    /// </summary>
    public static void AssertWindowTestsAreMarked(string projectFolder)
    {
        string root = Repo.File(projectFolder);
        Assert.True(Directory.Exists(root), $"no folder {projectFolder} in {Repo.Root}");
        List<string> unmarked = FindUnmarked(root, out int testFiles);
        Assert.True(testFiles > 0, $"no test file was found in {projectFolder}: the check is looking in the wrong place");
        Assert.True(unmarked.Count == 0, "these test files open windows and have no " + WindowMark + " on their class (tests\\fast.ps1 would run them): " + string.Join(", ", unmarked));
    }

    /// <summary>
    /// The test files under <paramref name="root"/> that open windows and carry no <see cref="WindowMark"/>, by their path in it; the files under bin and obj,
    /// and the files that hold no test (helpers), are left out. <paramref name="testFiles"/> is how many test files it looked at.
    /// </summary>
    public static List<string> FindUnmarked(string root, out int testFiles)
    {
        List<string> unmarked = [];
        testFiles = 0;
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string inProject = Path.GetRelativePath(root, file);
            if (inProject.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")) { continue; }
            string text = File.ReadAllText(file);
            if (!HoldsTests().IsMatch(text)) { continue; }
            testFiles++;
            if (OpensWindows().IsMatch(text) && !Marked().IsMatch(text)) { unmarked.Add(inProject); }
        }
        unmarked.Sort(StringComparer.Ordinal);
        return unmarked;
    }
}
