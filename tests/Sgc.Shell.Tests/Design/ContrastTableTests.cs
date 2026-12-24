// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;
using Xunit.Abstractions;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The contrast of every text and shape pair of the shared tokens (sgc-shared#177), in light, in dark and in each of Windows' four contrast
/// themes: 4.5 to 1 for text and 3 to 1 for shapes and focus (WCAG 2.2, 1.4.3 and 1.4.11). The whole table is printed to the test output
/// and written to <c>contrast-table.md</c> in the test output folder, so a reviewer sees every ratio, not only the failures.
/// </summary>
[Trait("Tier", "Window")]
public sealed partial class ContrastTableTests(ITestOutputHelper output)
{
    /// <summary>
    /// Windows' four contrast themes, as the colours its theme files give (<c>C:\Windows\Resources\Ease of Access Themes\*.theme</c>,
    /// section <c>[Control Panel\Colors]</c>; read on Windows 11 on 20 December 2026). High contrast in this design is Windows' own colours
    /// (every token maps to one <c>SystemColors</c> entry), so a pair is tested on these values. Windows guarantees only some pairs (Learn,
    /// "Contrast themes": Window with WindowText, Hotlight and GrayText; Highlight with HighlightText;
    /// ButtonFace with ButtonText); the others are tested here.
    /// </summary>
    private sealed record Theme(string Name, Dictionary<string, Color> Colours);

    private static Color Rgb(int r, int g, int b) => Color.FromRgb((byte)r, (byte)g, (byte)b);

    private static Dictionary<string, Color> Colours(Color window, Color text, Color gray, Color highlight,
        Color highlightText, Color hotTrack) =>
        new(StringComparer.Ordinal)
        {
            ["Window"] =
                window, ["WindowText"] =
                    text, ["GrayText"] = gray, ["Highlight"] = highlight, ["HighlightText"] = highlightText, ["HotTrack"] = hotTrack,
        };

    private static readonly Theme[] Themes =
    [
        new("hc1",
            Colours(Rgb(45, 50, 54), Rgb(255, 255, 255), Rgb(166, 166, 166), Rgb(161, 191, 222), Rgb(33, 45, 59), Rgb(112, 235, 222))),
        new("hc2", Colours(Rgb(0, 0, 0), Rgb(255, 255, 255), Rgb(166, 166, 166), Rgb(214, 180, 253), Rgb(43, 43, 43), Rgb(128, 128, 255))),
        new("hcblack",
            Colours(Rgb(32, 32, 32), Rgb(255, 255, 255), Rgb(166, 166, 166), Rgb(142, 227, 240), Rgb(38, 59, 80), Rgb(117, 233, 252))),
        new("hcwhite",
            Colours(Rgb(255, 250, 239), Rgb(61, 61, 61), Rgb(103, 103, 103), Rgb(144, 57, 9), Rgb(255, 245, 227), Rgb(28, 94, 117))),
    ];

    [GeneratedRegex("""x:Key="Brand\.(?<token>[A-Za-z]+)"\s+Color="\{DynamicResource \{x:Static """
        + """SystemColors\.(?<system>[A-Za-z]+)ColorKey\}\}""")]
    private static partial Regex SystemColourToken();

    [GeneratedRegex("""(?:Foreground|TextElement\.Foreground)="\{DynamicResource """
        + """Brand\.(?<token>[A-Za-z]+)\}"|Property="(?:TextElement\.)?Foreground"\s+Value="\{DynamicResource """
        + """Brand\.(?<token>[A-Za-z]+)\}""")]
    private static partial Regex ForegroundToken();

    /// <summary>Each token's Windows colour name in high contrast,
    /// read from <c>BrandHighContrast.xaml</c> (a token that is clear has none).</summary>
    private static Dictionary<string, string> HighContrastMap() =>
        SystemColourToken().Matches(File.ReadAllText(Path.Combine(Repo.Src("Sgc.Shell"), "Design", "BrandHighContrast.xaml")))
            .ToDictionary(m => m.Groups["token"].Value, m => m.Groups["system"].Value, StringComparer.Ordinal);

    private static Color Of(BrandMode mode, string token) =>
        ((SolidColorBrush)BrandTheme.Tokens(mode)["Brand." + token]).Color;

    private sealed record Row(BrandPairing Pair, double Light, double Dark, double[] Themes)
    {
        public double Worst => Math.Min(Math.Min(Light, Dark), Themes.Min());

        public bool Passes => Worst >= Pair.Minimum;
    }

    private static List<Row> Table()
    {
        List<Row> rows = [];
        Sta.Run(() =>
        {
            Dictionary<string, string> map = HighContrastMap();
            rows.AddRange(BrandContrast.Pairings.Select(p => new Row(
                p,
                BrandContrast.Ratio(Of(BrandMode.Light, p.Foreground), Back(BrandMode.Light, p)),
                BrandContrast.Ratio(Of(BrandMode.Dark, p.Foreground), Back(BrandMode.Dark, p)),
                [.. Themes.Select(t => BrandContrast.Ratio(t.Colours[map[p.Foreground]], t.Colours[map[p.Background]]))])));
        });
        return rows;
    }

    private static Color Back(BrandMode mode, BrandPairing p) =>
        p.Under is { } under ? BrandContrast.Over(Of(mode, p.Background), Of(mode, under)) : Of(mode, p.Background);

    private string Print(List<Row> rows)
    {
        StringBuilder md = new();
        _ = md.AppendLine("# Contrast of every colour pair").AppendLine();
        _ = md.AppendLine("Text needs 4.5:1, a shape or focus ring 3:1 (WCAG 2.2). High contrast is Windows' own colours, tested on its "
            + "four contrast themes (hc1, hc2, hcblack, hcwhite).")
            .AppendLine();
        _ = md.AppendLine("| Pair | Use | Needs | Light | Dark | hc1 | hc2 | hcblack | hcwhite | Result |")
            .AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (Row r in rows)
        {
            string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture) + (v < r.Pair.Minimum ? " ✗" : "");
            _ = md.AppendLine(CultureInfo.InvariantCulture,
                $"| {r.Pair.Foreground} on {r.Pair.Background} | {r.Pair.Use} | {r.Pair.Minimum:0.0} | {F(r.Light)} | {F(r.Dark)} | "
                    + $"{string.Join(" | ", r.Themes.Select(F))} | {(r.Passes ? "pass" : "FAIL")} |");
        }
        string table = md.ToString();
        output.WriteLine(table);
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "contrast-table.md"), table);
        return table;
    }

    [Fact]
    public void EveryTextAndShapePairMeetsItsLeastRatioInLightDarkAndEveryWindowsContrastTheme()
    {
        List<Row> rows = Table();
        _ = Print(rows);
        Assert.NotEmpty(rows);
        List<string> weak = [.. rows.Where(r => !r.Passes).Select(r =>
            $"{r.Pair.Foreground} on {r.Pair.Background} ({r.Pair.Use}) needs {r.Pair.Minimum}: light {r.Light:0.00}, dark {r.Dark:0.00}, "
                + $"themes {string.Join(", ", r.Themes.Select(t => t.ToString("0.00", CultureInfo.InvariantCulture)))}")];
        Assert.True(weak.Count == 0, "below the least ratio:" + Environment.NewLine + string.Join(Environment.NewLine, weak));
    }

    [Fact]
    public void EveryPairingTokenHasAWindowsColourInHighContrast()
    {
        Dictionary<string, string> map = HighContrastMap();
        Assert.All(BrandContrast.Pairings.SelectMany(p => new[] { p.Foreground, p.Background }).Distinct(), token =>
        {
            Assert.True(map.ContainsKey(token),
                $"Brand.{token} has no Windows colour in BrandHighContrast.xaml, so its high-contrast pairs cannot be tested");
            Assert.All(Themes, t => Assert.True(t.Colours.ContainsKey(map[token]), $"{map[token]} is not a colour of the contrast themes"));
        });
    }

    [Fact]
    public void TheThemeColoursHereAreTheOnesWindowsShipsWhereItsThemeFilesAreOnThisPc()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Resources", "Ease of Access Themes");
        if (!Directory.Exists(folder))
        {
            output.WriteLine("No Ease of Access Themes folder on this PC: nothing to compare with.");
            return;
        }
        foreach (Theme theme in Themes)
        {
            string file = Path.Combine(folder, theme.Name + ".theme");
            if (!File.Exists(file)) { continue; }
            string text = File.ReadAllText(file);
            foreach ((string key, Color colour) in theme.Colours)
            {
                string name =
                    key switch { "Highlight" => "Hilight", "HighlightText" => "HilightText", "HotTrack" => "HotTrackingColor", _ => key };
                Match m = Regex.Match(text, "^" + name + @"=(\d+) (\d+) (\d+)", RegexOptions.Multiline);
                Assert.True(m.Success, $"{theme.Name}: no {name} line in {file}");
                Assert.Equal(colour,
                    Rgb(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                        int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                        int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)));
            }
        }
    }

    /// <summary>The text tokens a style draws as a colour of words that no text pairing needs, and why.</summary>
    private static readonly Dictionary<string, string> TextNotPaired = new(StringComparer.Ordinal)
    {
        ["TextDisabled"] = "words of a control that is off, which WCAG 1.4.3 exempts (Windows' disabled colour in high contrast)",
    };

    [Fact]
    public void EveryColourOfWordsAStyleDrawsIsInATextPairingOrSaysWhyNot()
    {
        // A token used as a Foreground with no 4.5 to 1 pairing would pass however faint. A style can set one in a setter or in an element.
        string styles = File.ReadAllText(Path.Combine(Repo.Src("Sgc.Shell"), "Design", "BrandStyles.xaml"));
        SortedSet<string> drawn = new(ForegroundToken().Matches(styles).Select(m => m.Groups["token"].Value), StringComparer.Ordinal);
        Assert.Contains("Text", drawn);
        Assert.Contains("HeaderText", drawn);
        SortedSet<string> paired = new(BrandContrast.Pairings.Where(p => p.Minimum >= BrandContrast.Text).Select(p => p.Foreground),
            StringComparer.Ordinal);
        List<string> missing = [.. drawn.Where(t => !paired.Contains(t) && !TextNotPaired.ContainsKey(t))];
        Assert.True(missing.Count == 0, "drawn as the colour of words and in no text pairing: " + string.Join(", ", missing));
        Assert.All(TextNotPaired.Keys, token => Assert.DoesNotContain(token, paired));
    }

    [Fact]
    public void TheWordScanFindsAColourHoweverItIsWritten()
    {
        static string[] Scan(string xaml) => [.. ForegroundToken().Matches(xaml).Select(m => m.Groups["token"].Value)];
        Assert.Equal(["A"], Scan("""<Setter Property="Foreground" Value="{DynamicResource Brand.A}"/>"""));
        Assert.Equal(["B"], Scan("""<TextBlock Foreground="{DynamicResource Brand.B}" />"""));
        Assert.Equal(["C"], Scan("""<ContentPresenter TextElement.Foreground="{DynamicResource Brand.C}" />"""));
        Assert.Equal(["D"], Scan("""<Setter Property="TextElement.Foreground" Value="{DynamicResource Brand.D}"/>"""));
        Assert.Empty(Scan("""<Setter Property="Background" Value="{DynamicResource Brand.E}"/>"""));
    }
}
