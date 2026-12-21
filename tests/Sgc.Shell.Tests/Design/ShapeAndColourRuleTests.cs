// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The rules of DESIGN_SYSTEM sections 2, 4 and 7 that a reader of the library's files can check: every corner is one of the radius tokens, every glyph is
/// drawn (no icon font, no character from the Private Use Area that only an icon font draws), and the history charts take their colours from the tokens.
/// </summary>
public sealed partial class ShapeAndColourRuleTests
{
    /// <summary>The radius tokens' values (BrandMetrics.xaml): Small, Control and Card; Pill is 999 in its own definition.</summary>
    /// <remarks>A glyph's own geometry (an <c>EllipseGeometry</c> or <c>RectangleGeometry</c> in a path) is a drawing, not a corner, and is not counted.</remarks>
    private static readonly double[] TokenRadii = [6, 8, 12];

    private static IEnumerable<string> Files(string pattern) => Directory.EnumerateFiles(Path.Combine(Repo.Library, "src"), pattern, SearchOption.AllDirectories)
        .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static string Name(string file) => Path.GetRelativePath(Repo.Library, file).Replace('\\', '/');

    [Fact]
    public void EveryCornerIsOneOfTheRadiusTokens()
    {
        List<string> off = [];
        foreach (string file in Files("*.xaml"))
        {
            foreach (XElement e in XDocument.Load(file).Descendants())
            {
                IEnumerable<(string Property, string Value)> corners = e.Name.LocalName switch
                {
                    "Border" or "Rectangle" => e.Attributes().Where(a => a.Name.LocalName is "CornerRadius" or "RadiusX" or "RadiusY").Select(a => (a.Name.LocalName, a.Value)),
                    "Setter" when (string?)e.Attribute("Property") is "CornerRadius" or "RadiusX" or "RadiusY" => [((string)e.Attribute("Property")!, (string?)e.Attribute("Value") ?? "")],
                    "CornerRadius" => [("CornerRadius", e.Value)],
                    _ => [],
                };
                foreach ((string property, string value) in corners.Where(c => !c.Value.StartsWith('{')))
                {
                    bool token = (e.Name.LocalName == "CornerRadius" && value.Trim() == "999")
                        || value.Split(',', StringSplitOptions.TrimEntries).All(part => TokenRadii.Contains(double.Parse(part, CultureInfo.InvariantCulture)));
                    if (!token) { off.Add($"{Name(file)}: {e.Name.LocalName}.{property}={value}"); }
                }
            }
        }
        Assert.True(off.Count == 0, "A corner that is not a radius token (6, 8, 12, or Brand.Radius.Pill):" + Environment.NewLine + string.Join(Environment.NewLine, off));
    }

    [Fact]
    public void EveryGlyphIsDrawnWithNoIconFont()
    {
        List<string> off = [];
        foreach (string file in Files("*.xaml").Concat(Files("*.cs")))
        {
            string text = File.ReadAllText(file);
            if (text.Contains("Font.Icon", StringComparison.Ordinal) || text.Contains("Segoe Fluent Icons", StringComparison.Ordinal) || text.Contains("Segoe MDL2", StringComparison.Ordinal))
            {
                off.Add($"{Name(file)}: names an icon font");
            }
            foreach (Match m in PrivateUseEscape().Matches(text)) { off.Add($"{Name(file)}: {m.Value}"); }
            if (text.Any(c => c is >= '\uE000' and <= '\uF8FF')) { off.Add($"{Name(file)}: a Private Use Area character"); }
        }
        Assert.True(off.Count == 0, "An icon font glyph where the family draws its own:" + Environment.NewLine + string.Join(Environment.NewLine, off));
    }

    [Fact]
    public void TheHistoryChartsHoldNoColourOfTheirOwn()
    {
        string text = File.ReadAllText(Path.Combine(Repo.Library, "src", "Sgc.Shell", "HistoryPalette.cs"));
        Assert.DoesNotMatch(ColourLiteral(), text);
    }

    /// <summary>A Private Use Area character (U+E000 to U+F8FF) written as an escape, in XAML or in C#.</summary>
    [GeneratedRegex(@"&#x(?:E[0-9A-F]{3}|F[0-8][0-9A-F]{2});|\\u(?:E[0-9A-F]{3}|F[0-8][0-9A-F]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex PrivateUseEscape();

    /// <summary>A colour written out: <c>Color.FromRgb</c> or <c>FromArgb</c> with a number first, <c>Colors.</c>, or a hex colour.</summary>
    [GeneratedRegex(@"From(?:A?Rgb)\(\s*(?:0x|[0-9])|\bColors\.|#[0-9A-Fa-f]{6}\b")]
    private static partial Regex ColourLiteral();
}
