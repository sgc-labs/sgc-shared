// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// DESIGN_SYSTEM.md section 2 copies the colour tokens for reading; the token files are the truth (sgc-labs/sgc-shared#52, section 13 #10). These tests fail the
/// moment the two say different things, so the document is fixed in the same commit as the tokens.
/// </summary>
public sealed partial class DesignDocumentTokenTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] States = ["Good", "Paused", "Warning", "Problem"];

    [Fact]
    public void EveryCoreTokenInTheDocumentHasTheValueItsFileGivesInLightDarkAndHighContrast()
    {
        List<string[]> rows = CoreRows();
        Assert.True(rows.Count >= 10, $"section 2.1 has {rows.Count} rows: the table was not found");
        Dictionary<string, string> light = Tokens("BrandLight.xaml"), dark = Tokens("BrandDark.xaml"), high = Tokens("BrandHighContrast.xaml");
        List<string> wrong = [];
        foreach (string[] row in rows)
        {
            string key = "Brand." + row[0].Trim().Trim('`');
            Check(wrong, key, "light", row[1], light);
            Check(wrong, key, "dark", row[2], dark);
            Check(wrong, key, "high contrast", row[3], high);
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    [Fact]
    public void TheFourStatesHaveTheColoursTheDocumentGivesAndAreWindowsTextInHighContrast()
    {
        string section = Section("### 2.2", "### 2.3");
        Dictionary<string, string> light = Tokens("BrandLight.xaml"), dark = Tokens("BrandDark.xaml"), high = Tokens("BrandHighContrast.xaml");
        foreach (string state in States)
        {
            Match m = Regex.Match(section, "`" + state + "` (#[0-9A-Fa-f]{6}) / (#[0-9A-Fa-f]{6})");
            Assert.True(m.Success, $"section 2.2 gives no light / dark pair for {state}");
            Assert.Equal(m.Groups[1].Value.ToUpperInvariant(), light["Brand." + state]);
            Assert.Equal(m.Groups[2].Value.ToUpperInvariant(), dark["Brand." + state]);
            Assert.Equal("WindowText", high["Brand." + state]);
        }
        Assert.Contains("In high contrast all four are `WindowText`", section, StringComparison.Ordinal);
    }

    [Fact]
    public void TheThreeTokenFilesHoldTheSameKeys()
    {
        // what the document cannot list, it can at least rely on: a key in one set is in all three (of any kind: the hairline is a gradient in light and dark, a plain line in high contrast)
        List<string> light = Keys("BrandLight.xaml");
        Assert.Equal(light, Keys("BrandDark.xaml"));
        Assert.Equal(light, Keys("BrandHighContrast.xaml"));
    }

    [Fact]
    public void NoPairThatMustBeReadIsOneColourInHighContrast()
    {
        // high contrast takes Windows' own colours, so its ratios cannot be measured here; but a pair that is the same Windows colour on both sides cannot be seen in any
        // contrast theme (a pressed button's label on a fill of the text colour was, until sgc-labs/sgc-shared#51)
        Dictionary<string, string> high = Tokens("BrandHighContrast.xaml");
        List<string> unseen = [.. BrandContrast.Pairings
            .Where(p => high.TryGetValue("Brand." + p.Foreground, out string? fore) && high.TryGetValue("Brand." + p.Background, out string? back) && fore == back)
            .Select(p => $"Brand.{p.Foreground} on Brand.{p.Background} ({p.Use}): both {high["Brand." + p.Foreground]}")];
        Assert.True(unseen.Count == 0, "the same colour on both sides in high contrast:" + Environment.NewLine + string.Join(Environment.NewLine, unseen));
    }

    private static List<string> Keys(string file) =>
        [.. XDocument.Load(Path.Combine(Repo.Src("Sgc.Shell"), "Design", file)).Root!.Elements()
            .Select(e => (string?)e.Attribute(X + "Key")).OfType<string>().Order(StringComparer.Ordinal)];

    private static void Check(List<string> wrong, string key, string set, string cell, Dictionary<string, string> tokens)
    {
        if (!tokens.TryGetValue(key, out string? actual)) { wrong.Add($"{key}: not in the {set} file"); return; }
        string said = cell.Trim() switch
        {
            "clear" => "Transparent",
            string c when c.StartsWith('#') => c.ToUpperInvariant(),
            string c => c,
        };
        if (!string.Equals(said, actual, StringComparison.Ordinal)) { wrong.Add($"{key} ({set}): the document says {cell.Trim()}, the file {actual}"); }
    }

    /// <summary>The rows of section 2.1's table, each cut into its cells (token, light, dark, high contrast, use).</summary>
    private static List<string[]> CoreRows() =>
        [.. Section("### 2.1", "### 2.2").Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("| `", StringComparison.Ordinal))
            .Select(line => line.Trim('|').Split('|'))];

    private static string Section(string from, string to)
    {
        string text = File.ReadAllText(Path.Combine(Repo.Library, "DESIGN_SYSTEM.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = text.IndexOf(from, StringComparison.Ordinal);
        int end = text.IndexOf(to, start + 1, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, $"DESIGN_SYSTEM.md has no {from} before {to}");
        return text[start..end];
    }

    /// <summary>Each brush in a token file: its key, and its colour as the document writes it (#RRGGBB, Transparent, or the Windows colour's name in high contrast).</summary>
    private static Dictionary<string, string> Tokens(string file)
    {
        XDocument doc = XDocument.Load(Path.Combine(Repo.Src("Sgc.Shell"), "Design", file));
        Dictionary<string, string> tokens = new(StringComparer.Ordinal);
        foreach (XElement brush in doc.Root!.Elements().Where(e => e.Name.LocalName == "SolidColorBrush"))
        {
            string key = (string?)brush.Attribute(X + "Key") ?? string.Empty;
            string colour = (string?)brush.Attribute("Color") ?? string.Empty;
            Match system = SystemColour().Match(colour);
            tokens[key] = system.Success ? system.Groups[1].Value : colour.StartsWith('#') ? colour.ToUpperInvariant() : colour;
        }
        return tokens;
    }

    [GeneratedRegex(@"SystemColors\.(\w+)ColorKey")]
    private static partial Regex SystemColour();
}
