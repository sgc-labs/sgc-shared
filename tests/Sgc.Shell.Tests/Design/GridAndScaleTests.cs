// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Spacing in the shared look is on the 4 px grid, and every text size comes from a type token (DESIGN_SYSTEM sections 3 and 4).
/// A control's inner geometry (knob in its track, ring inset in its disc, focus ring outside its control, 2 px optical nudge to a glyph)
/// is not spacing; each case is listed with its reason.
/// </summary>
public sealed partial class GridAndScaleTests
{
    /// <summary>Inner geometry, by "element#name.Property=value" (the name left out where the element has none),
    /// and why it is not on the grid.</summary>
    private static readonly Dictionary<string, string> Geometry = new(StringComparer.Ordinal)
    {
        ["Ellipse#ADisc.Margin=14"] = "the status emblem's disc, inset in its 92 px halo so the halo's breath shows round it",
        ["Ellipse#AEmblemRing.Margin=14"] = "the status emblem's ring, drawn on the disc's edge",
        ["Ellipse#AKnob.Margin=6,0,0,0"] = "the switch's knob, centred in the 24 px track's left end ((24 - 12) / 2)",
        ["ContentPresenter#AWords.Margin=0,2,0,0"] = "the switch's words, lined up with the middle of its 24 px track ((24 - 20) / 2)",
        ["Path#AChevron.Margin=8,2,0,0"] =
            "the disclosure's chevron: 8 px from its words, 2 px down so it sits on their middle, not their top",
        ["Ellipse#APlate.Margin=6"] = "the info glyph's round plate, inset in its 44 px target",
        ["Ellipse#ARing.Margin=6"] = "the info glyph's focus ring, on the plate's edge",
        ["Rectangle#ARing.Margin=2"] =
            "the title bar button's keyboard ring, just inside its edge: the buttons beside it leave no room round it",
        ["Border#APlate.Margin=3"] = "the scroll thumb: 6 px drawn in the middle of its 12 px bar ((12 - 6) / 2)",
        ["Border#ATrack.Margin=3,0"] = "the scroll bar's track: 6 px drawn in the middle of its 12 px bar ((12 - 6) / 2), under the thumb",
        ["Border#ATrack.Margin=0,3"] = "the horizontal scroll bar's track: the same 6 px in the middle of its 12 px bar",
        ["Border#AHover.Margin=-4,2"] = "a link's fill, its outline's own place",
        ["Border#APress.Margin=-4,2"] = "a link's fill while it is pressed, its outline's own place",
        ["Border#ARing.Margin=-4,2"] =
            "a link's outline: 4 px outside the words, and 2 px inside the height, so links under one another do not touch",
        ["ContentPresenter.Margin=0,2"] = "a link's words: 2 px to the ends of its height, where the outline stands",
        ["TextBlock#AKeep.Margin=0,2"] = "the words that hold the bottom bar's figure's room: as high as the link they stand for",
        ["Rectangle.Margin=-8,-2"] = "a link's keyboard ring: 2 px wide and 2 px outside its outline",
        ["Setter#APlate.Margin=2"] = "the scroll thumb under the pointer or dragged: 8 px of its 12 px bar",
        ["Button#AAction.Padding=8,2"] = "the bottom bar's quiet button: 2 above and below the words, as the links beside it have",
        ["TextBlock#ALine.Padding=0,6"] = "the state line's sentence: as high as the 32 px link beside it ((32 - 20) / 2)",
        ["new Thickness(8, 2, 0, 0)"] =
            "the choice button's chevron, the disclosure's own drawn in code: 8 px from its words, 2 px down so it sits on their middle",
        ["new Thickness(0, 0, 0, 1)"] =
            "the one pixel of Windows' frame a window with the family's title bar keeps, for its shadow and round corners; nobody sees it",
        ["new Thickness(1)"] ="the 2 px seam between two days of the calendar, part of the calendar's picture",
    };

    /// <summary>Text drawn at a size of its own, and why (none: the glyphs are drawn paths, DESIGN_SYSTEM section 7).</summary>
    private static readonly Dictionary<string, string> GlyphSizes = new(StringComparer.Ordinal);

    private static IEnumerable<string> Xaml() => Repo.SourceFiles(Repo.Src("Sgc.Shell"), ".xaml");

    private static IEnumerable<string> Code() => Repo.SourceFiles(Repo.Src("Sgc.Shell"), ".cs");

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>Each literal spacing value in a XAML file, as "element#name.Property=value" (a setter is named by its target).</summary>
    internal static IEnumerable<string> Spacings(XDocument document)
    {
        string[] properties = ["Margin", "Padding", "Gap"];
        foreach (XElement e in document.Descendants())
        {
            if (e.Name.LocalName == "Setter")
            {
                string property = (string?)e.Attribute("Property") ?? "";
                string value = (string?)e.Attribute("Value") ?? "";
                if (properties.Contains(property) && !value.StartsWith('{'))
                {
                    string target = (string?)e.Attribute("TargetName") is { } t ? "#" + t : "";
                    yield return $"Setter{target}.{property}={value}";
                }

                continue;
            }

            foreach (XAttribute a in e.Attributes().Where(a => properties.Contains(a.Name.LocalName) && !a.Value.StartsWith('{')))
            {
                string name = (string?)e.Attribute(X + "Name") is { } n ? "#" + n : "";
                yield return $"{e.Name.LocalName}{name}.{a.Name.LocalName}={a.Value}";
            }
        }
    }

    private static bool OnGrid(string value) =>
        value.Split(',')
            .All(part => double.TryParse(part.Trim(), System.Globalization.CultureInfo.InvariantCulture, out double v) && v % 4 is 0);

    [Fact]
    public void EverySpaceInTheSharedLookIsOnTheFourPixelGridOrIsAControlsOwnGeometryWithAReason()
    {
        List<string> off = [];
        HashSet<string> seen = [];
        foreach (string file in Xaml())
        {
            foreach (string spacing in Spacings(XDocument.Load(file)))
            {
                string value = spacing[(spacing.IndexOf('=', StringComparison.Ordinal) + 1)..];
                if (Geometry.ContainsKey(spacing))
                {
                    _ = seen.Add(spacing);
                    continue;
                }
                if (!OnGrid(value)) { off.Add($"{Path.GetFileName(file)}: {spacing}"); }
            }
        }

        foreach (string file in Code())
        {
            foreach (Match m in ThicknessInCode().Matches(File.ReadAllText(file)))
            {
                if (Geometry.ContainsKey(m.Value))
                {
                    _ = seen.Add(m.Value);
                    continue;
                }
                if (!OnGrid(m.Groups["v"].Value)) { off.Add($"{Path.GetFileName(file)}: {m.Value}"); }
            }
        }

        Assert.True(off.Count == 0, "off the 4 px grid: " + string.Join("; ", off));
        // every reason still has its place: none is left over
        Assert.Equal(Geometry.Keys.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryTextSizeInTheSharedLookComesFromATypeToken()
    {
        List<string> own = [];
        HashSet<string> seen = [];
        foreach (string file in Xaml())
        {
            foreach (XElement e in XDocument.Load(file).Descendants())
            {
                foreach (XAttribute a in e.Attributes()
                    .Where(a => a.Name.LocalName is "FontSize" or "TextScale.FontSize" or "TextScale.LineHeight"
                        && !a.Value.StartsWith('{')))
                {
                    string name = (string?)e.Attribute(X + "Name") is { } n ? "#" + n : "";
                    string key = $"{e.Name.LocalName}{name}.{a.Name.LocalName}={a.Value}";
                    if (GlyphSizes.ContainsKey(key))
                    {
                        _ = seen.Add(key);
                        continue;
                    }
                    own.Add($"{Path.GetFileName(file)}: {key}");
                }

                if (e.Name.LocalName == "Setter"
                    && ((string?)e.Attribute("Property"))?.EndsWith("FontSize", StringComparison.Ordinal) == true
                    && ((string?)e.Attribute("Value"))?.StartsWith('{') == false)
                {
                    own.Add($"{Path.GetFileName(file)}: Setter.{e.Attribute("Property")!.Value}={e.Attribute("Value")!.Value}");
                }
            }
        }

        Assert.True(own.Count == 0, "a size of its own, not a type token: " + string.Join("; ", own));
        Assert.Equal(GlyphSizes.Keys.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheScanFindsSpacingHoweverItIsWritten()
    {
        XDocument d = XDocument.Parse("""
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Border x:Name="A" Margin="6" Padding="{TemplateBinding Padding}" />
              <Style TargetType="Button">
                <Setter Property="Padding" Value="10,6" />
                <Setter TargetName="K" Property="Margin" Value="0,0,5,0" />
              </Style>
              <EdgeRow Gap="6" />
            </ResourceDictionary>
            """);
        Assert.Equal(["Border#A.Margin=6", "Setter.Padding=10,6", "Setter#K.Margin=0,0,5,0", "EdgeRow.Gap=6"], Spacings(d));
        Assert.False(OnGrid("10,6"));
        Assert.True(OnGrid("28,16,16,16"));
        Assert.Matches(ThicknessInCode(), "Margin = new Thickness(0, 0, 14, 4)");
    }

    [GeneratedRegex(@"new Thickness\((?<v>[-0-9., ]+)\)")]
    private static partial Regex ThicknessInCode();
}
