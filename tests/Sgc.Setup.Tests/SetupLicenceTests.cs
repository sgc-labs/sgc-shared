// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;

namespace Sgc.Setup.Tests;

/// <summary>
/// A setup program links WixToolset.BootstrapperApplicationApi (MS-RL), which the GPL does not allow on its own, so every source file compiled into one carries the
/// GPLv3 section 7 additional permission (sgc-labs/PuddleJumper#109): the setup window's own and those of the libraries it is built on (Sgc.Core, Sgc.Shell).
/// </summary>
public sealed partial class SetupLicenceTests
{
    internal const string Permission =
        "Additional permission under GNU GPL version 3 section 7 " +
        "If you modify this Program, or any covered work, by linking or combining it with " +
        "WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or " +
        "modified versions of those libraries), containing parts covered by the terms of the " +
        "Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional " +
        "permission to convey the resulting work. Corresponding Source for a non-source form of " +
        "such a combination shall include the source code for the parts of those libraries used " +
        "as well as that of the covered work.";

    [GeneratedRegex(@"\s+")]
    private static partial Regex Space();

    /// <summary>The words of a file's opening comment, without the comment marks, on one line.</summary>
    internal static string Heading(string text)
    {
        string start = text.TrimStart();
        string words = start.StartsWith("<!--", StringComparison.Ordinal)
            ? start[4..start.IndexOf("-->", StringComparison.Ordinal)]
            : string.Join(" ", start.Split('\n').Select(l => l.Trim()).TakeWhile(l => l.StartsWith("//", StringComparison.Ordinal)).Select(l => l[2..]));
        return Space().Replace(words, " ").Trim();
    }

    public static TheoryData<string> Projects => new() { "Sgc.Setup", "Sgc.Core", "Sgc.Shell" };

    [Theory]
    [MemberData(nameof(Projects))]
    public void EverySourceFileCompiledIntoASetupProgramCarriesThePermission(string project)
    {
        string root = Repo.Src(project);
        string sep = Path.DirectorySeparatorChar.ToString();
        string[] files = [.. Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains(sep + "obj" + sep, StringComparison.Ordinal) && !f.Contains(sep + "bin" + sep, StringComparison.Ordinal))];
        Assert.NotEmpty(files);
        string[] without = [.. files.Where(f => !Heading(File.ReadAllText(f)).Contains(Permission, StringComparison.Ordinal)).Select(f => Path.GetRelativePath(root, f))];
        Assert.True(without.Length == 0, $"{without.Length} of {files.Length} files in {project} lack the section 7 permission: " + string.Join(", ", without.Take(20)));
    }

    [Fact]
    public void TheHeadingIsReadFromCodeAndFromXamlAndNotFromTheBody()
    {
        Assert.Equal("a b c", Heading("// a\n//   b\n// c\nusing X;\n// later"));
        Assert.Equal("a b", Heading("<!-- a\n     b -->\n<Window />"));
        Assert.DoesNotContain("later", Heading("// a\nnamespace N;\n// later"), StringComparison.Ordinal);
    }
}
