// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The design system's tokens: contrast of every pairing, the three sets say the same things,
/// high contrast has no colour of its own.</summary>
[Trait("Tier", "Window")]
public sealed partial class BrandTokenTests
{
    public static TheoryData<BrandMode> Sets => new() { BrandMode.Light, BrandMode.Dark };

    private static Dictionary<string, Brush> Brushes(BrandMode mode) =>
        BrandTheme.Tokens(mode).Cast<System.Collections.DictionaryEntry>()
            .Where(e => e.Value is Brush)
            .ToDictionary(e => ((string)e.Key)["Brand.".Length..], e => (Brush)e.Value!, StringComparer.Ordinal);

    private static Color Of(Dictionary<string, Brush> tokens, string name) => ((SolidColorBrush)tokens[name]).Color;

    private static string Source(string file) => File.ReadAllText(Path.Combine(Repo.Src("Sgc.Shell"), "Design", file));

    [Theory]
    [MemberData(nameof(Sets))]
    public void EveryPairingOfTheDesignHasTheContrastItNeeds(BrandMode mode) => Sta.Run(() =>
    {
        Dictionary<string, Brush> tokens = Brushes(mode);
        List<string> weak = [];
        foreach (BrandPairing p in BrandContrast.Pairings)
        {
            Color fore = Of(tokens, p.Foreground), back = Of(tokens, p.Background);
            if (p.Under is { } under) { back = BrandContrast.Over(back, Of(tokens, under)); }
            Assert.Equal(255, fore.A);   // a pairing is only worked out between colours with no see-through
            Assert.Equal(255, back.A);
            double ratio = BrandContrast.Ratio(fore, back);
            if (ratio < p.Minimum) { weak.Add($"{p.Foreground} on {p.Background} ({p.Use}): {ratio:0.00}, needs {p.Minimum}"); }
        }
        Assert.Empty(weak);
    });

    [GeneratedRegex(@"^\{DynamicResource Brand\.(?<key>[A-Za-z]+)\}$")]
    private static partial Regex TokenReference();

    [GeneratedRegex(@"^\{TemplateBinding (?<property>[A-Za-z]+)\}$")]
    private static partial Regex TemplateBindingReference();

    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>A line rather than a shape: one side of at most 3 pixels set and the other
    /// not (both that small is a dot, such as a star).</summary>
    private static bool IsThin(XElement? element)
    {
        static bool Small(XElement e, string side) =>
            double.TryParse((string?)e.Attribute(side), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double v)
            && v <= 3;
        return element is not null && (Small(element, "Height") ^ Small(element, "Width"));
    }

    /// <summary>
    /// Every token the styles draw as an edge or a line, read from the XAML as XML so the order of attributes does not matter: a
    /// <c>BorderBrush</c> or <c>Stroke</c> wherever it is set, and the <c>Background</c> or <c>Fill</c> of a thin element, set on it, by a
    /// trigger naming it, or through a <c>TemplateBinding</c> to what its style sets (the divider's line).
    /// </summary>
    private static SortedSet<string> LineTokens(XDocument styles)
    {
        SortedSet<string> found = new(StringComparer.Ordinal);
        void Add(string? value, XElement at)
        {
            if (value is null) { return; }
            Match token = TokenReference().Match(value.Trim());
            if (token.Success)
            {
                _ = found.Add(token.Groups["key"].Value);
                return;
            }
            Match binding = TemplateBindingReference().Match(value.Trim());
            if (!binding.Success) { return; }
            // A TemplateBinding takes whatever the style sets. A standalone template (the buttons') gets its colours from the
            // button styles' setters, read below.
            XElement? style = at.Ancestors().FirstOrDefault(a => a.Name.LocalName == "Style");
            foreach (XElement setter in style?.Elements()
                .Where(s => s.Name.LocalName == "Setter" && (string?)s.Attribute("Property") == binding.Groups["property"].Value)
                ?? [])
            {
                Add((string?)setter.Attribute("Value"), setter);
            }
        }
        foreach (XElement e in styles.Descendants())
        {
            if (e.Name.LocalName == "Setter")
            {
                string? property = (string?)e.Attribute("Property");
                string? target = (string?)e.Attribute("TargetName");
                XElement? named = target is null ? null
                    : e.Ancestors()
                        .FirstOrDefault(a => a.Name.LocalName == "ControlTemplate")?.Descendants()
                            .FirstOrDefault(d => (string?)d.Attribute(Xaml + "Name") == target);
                if (property is "BorderBrush" or "Stroke" or "d:BrandMotion.HoverEdge" or "d:BrandMotion.PressEdge"
                    || (property is "Background" or "Fill" && IsThin(named)))
                {
                    Add((string?)e.Attribute("Value"), e);
                }
                continue;
            }
            Add((string?)e.Attribute("BorderBrush"), e);
            Add((string?)e.Attribute("Stroke"), e);
            if (IsThin(e))
            {
                Add((string?)e.Attribute("Background"), e);
                Add((string?)e.Attribute("Fill"), e);
            }
        }
        return found;
    }

    /// <summary>
    /// The surfaces each checked edge or line is drawn on, so each pair is checked by name. A new line token shows up as missing;
    /// a known token on a new surface does not, so add it here by hand.
    /// </summary>
    private static readonly Dictionary<string, string[]> EdgesDrawnOn = new(StringComparer.Ordinal)
    {
        ["Accent"] = ["Window", "Card"],                 // the primary button's edge, the switch's track when on
        ["AccentHover"] = ["Window", "Card"],
        ["AccentPressed"] = ["Window", "Card"],
        ["AccentText"] = ["Window", "Card", "Well"],     // the disclosure's chevron, in its text colour; Well when hovered
        ["Blue"] = ["Window"],                           // the working emblem's ring around the hero
        // a secondary button, the switch's track, a number box, the progress bar's track, the menu
        ["BorderControl"] = ["Window", "Card", "Well"],
        // the outline of a removal button (its label is checked as text as well); Well when hovered
        ["DangerText"] = ["Window", "Card", "Well"],
        ["Focus"] = ["Window", "Card"],
        ["FocusOnHeader"] = ["Header"],
        ["HeaderMuted"] = ["Header", "HeaderHover", "HeaderPressed"],   // the edged button on the band (About, under the version)
        ["OnAccent"] = ["Accent"],                       // the tick in a ticked box
        // the hero's shapes, and its ring while checking (on the card's edge, over the window)
        ["Paused"] = ["Window", "Card"],
        ["Warning"] = ["Window", "Card"],
        ["Problem"] = ["Window", "Card"],
        ["PausedOnHeader"] = ["Header"],                 // a state mark on the band: the ring and the two edged shapes
        ["WarningOnHeader"] = ["Header"],
        ["ProblemOnHeader"] = ["Header"],
        ["QuietEdge"] = ["Window", "Card", "Well"],      // the outline of a quiet button
        ["TextSecondary"] = ["Window", "Card"],          // the info glyph's ring at rest (AccentText on Well when hovered)
    };

    [Fact]
    public void EveryEdgeOrLineAStyleDrawsIsCheckedForContrastOrSaysWhyNot() => Sta.Run(() =>
    {
        // An edge in an unchecked token would pass however faint. Each one is checked on every surface it is drawn on,
        // or the reason it need not be is recorded.
        SortedSet<string> lines = LineTokens(XDocument.Parse(Source("BrandStyles.xaml")));
        Assert.Contains("Border", lines);
        Assert.Contains("BorderControl", lines);
        Assert.Contains("Hairline", lines);
        Assert.Equal(EdgesDrawnOn.Keys.Order(StringComparer.Ordinal), lines.Where(t => !BrandContrast.UncheckedLines.ContainsKey(t)));
        List<string> missing = [.. EdgesDrawnOn.SelectMany(e => e.Value.Select(surface => (Token: e.Key, Surface: surface)))
            .Where(pair => !BrandContrast.Pairings.Any(p => p.Foreground == pair.Token
                && p.Background == pair.Surface
                && p.Minimum >= BrandContrast.Shape))
            .Select(pair => $"Brand.{pair.Token} on Brand.{pair.Surface}")];
        Assert.True(missing.Count == 0, "drawn as an edge or a line and not checked: " + string.Join(", ", missing));
        Assert.All(BrandContrast.UncheckedLines.Keys, token => Assert.DoesNotContain(BrandContrast.Pairings, p => p.Foreground == token));
    });

    [Fact]
    public void TheEdgeScanFindsALineHoweverItIsWritten() => Sta.Run(() =>
    {
        // the scan above is only as good as what it reads: each way a style can draw a line, in a token no pairing has
        const string Head =
            """<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" """
            + """xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">""";
        static SortedSet<string> Scan(string body) => LineTokens(XDocument.Parse(Head + body + "</ResourceDictionary>"));
        Assert.Equal(["A"],
            Scan("""<Style TargetType="Separator"><Setter Property="Background" Value="{DynamicResource Brand.A}"/>"""
                + """<Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Separator">"""
                + """<Border Height="1" Background="{TemplateBinding Background}"/></ControlTemplate></Setter.Value></Setter></Style>"""));
        Assert.Equal(["B"], Scan("""<Border Background="{DynamicResource Brand.B}" Height="1.5" />"""));
        Assert.Equal(["C"], Scan("""<Rectangle Width="1" Fill="{DynamicResource Brand.C}" />"""));
        Assert.Equal(["D"],
            Scan("""<ControlTemplate><Border x:Name="ALine" Height="2" /><ControlTemplate.Triggers>"""
                + """<Trigger Property="IsEnabled" Value="False"><Setter TargetName="ALine" Property="Background" """
                + """Value="{DynamicResource Brand.D}"/></Trigger></ControlTemplate.Triggers></ControlTemplate>"""));
        Assert.Equal(["E"], Scan("""<Ellipse Stroke="{DynamicResource Brand.E}" />"""));
        // a dot and a surface
        Assert.Empty(Scan("""<Ellipse Width="2" Height="2" Fill="{DynamicResource Brand.F}" />"""
            + """<Border Height="40" Background="{DynamicResource Brand.G}" />"""));
    });

    public static TheoryData<BrandMode> AllSets => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(AllSets))]
    public void TheProgressBarsFillStandsOutFromItsTrackAndTheTrackFromTheWindowAsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        // the pixels, not the tokens: what the fill meets at its end is the track,
        // and where the bar ends is the track's edge on the window (WCAG 2.2, 1.4.11: 3 to 1)
        ProgressBar bar = new() { Width = 200, Value = 0.5 };
        Border host = new() { Padding = new Thickness(10), Child = bar, SnapsToDevicePixels = true };
        if (mode == BrandMode.HighContrast)
        {
            host.Resources[SystemColors.WindowColorKey] = Colors.Black;   // a stand-in for Windows' "High contrast black"
            host.Resources[SystemColors.WindowTextColorKey] = Colors.White;
            host.Resources[SystemColors.HighlightColorKey] = Color.FromRgb(0x1A, 0xEB, 0xFF);
        }
        BrandTheme.Use(host, mode);
        host.SetResourceReference(Border.BackgroundProperty, "Brand.Window");
        bar.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ProgressBar");
        host.Measure(new Size(220, 100));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();
        Assert.Equal(8, bar.ActualHeight);
        RenderTargetBitmap picture = new(220, (int)host.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(host);
        Looks.Pixels px = new(picture);
        Color fill = px.At(107, 14), track = px.At(113, 14), edge = px.At(160, 10), window = px.At(160, 5);
        Assert.True(BrandContrast.Ratio(fill, track) >= BrandContrast.Shape,
            $"{mode}: the fill's end {fill} on the track {track}: {BrandContrast.Ratio(fill, track):0.00}");
        Assert.True(BrandContrast.Ratio(edge, window) >= BrandContrast.Shape,
            $"{mode}: the track's edge {edge} on the window {window}: {BrandContrast.Ratio(edge, window):0.00}");
        Assert.NotEqual(track, edge);   // the samples are where they are meant to be: inside the track, and on its edge
    });

    [Theory]
    [InlineData("Brand.Blue")]
    [InlineData("Brand.Orange")]
    public void InHighContrastTheBrandColoursAreTheTextColourNotTheHighlight(string token) => Sta.Run(() =>
    {
        // the highlight colour is for what is selected or has the keyboard; the working emblem's ring is neither
        Border host = new();
        host.Resources[SystemColors.WindowColorKey] = Colors.Black;   // a stand-in for Windows' "High contrast black"
        host.Resources[SystemColors.WindowTextColorKey] = Colors.White;
        host.Resources[SystemColors.HighlightColorKey] = Color.FromRgb(0x1A, 0xEB, 0xFF);
        BrandTheme.Use(host, BrandMode.HighContrast);
        Assert.Equal(Colors.White, ((SolidColorBrush)host.FindResource(token)).Color);
    });

    [Theory]
    [InlineData("Brand.Style.Button.Primary")]
    [InlineData("Brand.Style.Button.Secondary")]
    [InlineData("Brand.Style.Button.Quiet")]
    [InlineData("Brand.Style.Button.QuietDanger")]
    [InlineData("Brand.Style.Button.Header")]
    [InlineData("Brand.Style.Button.Header.Edged")]
    [InlineData("Brand.Style.Button.Header.Primary")]
    [InlineData("Brand.Style.TextBox")]
    public void InHighContrastAControlThatIsOffHasItsEdgeInWindowsDisabledColour(string style) => Sta.Run(() =>
    {
        // A greyed Delete logs or Limit speed box kept a bright WindowText edge round its grey text, so it looked as if it could be used
        Color grey = Color.FromRgb(0xA6, 0xA6, 0xA6);
        Control control = style.EndsWith("TextBox", StringComparison.Ordinal)
            ? new TextBox { Text = "20" }
            : new Button { Content = "Delete logs" };
        control.IsEnabled = false;
        Border host = new() { Child = control };
        host.Resources[SystemColors.WindowColorKey] = Colors.Black;   // a stand-in for Windows' "High contrast black"
        host.Resources[SystemColors.WindowTextColorKey] = Colors.White;
        host.Resources[SystemColors.HighlightColorKey] = Color.FromRgb(0x1A, 0xEB, 0xFF);
        host.Resources[SystemColors.GrayTextColorKey] = grey;
        BrandTheme.Use(host, BrandMode.HighContrast);
        control.SetResourceReference(FrameworkElement.StyleProperty, style);
        host.Measure(new Size(300, 100));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();
        Brush? edge = control is TextBox box ? ((Border)box.Template.FindName("ABox", box)).BorderBrush : control.BorderBrush;
        Assert.Equal(grey, Assert.IsType<SolidColorBrush>(edge).Color);
        Assert.Equal(grey, Assert.IsType<SolidColorBrush>(control.Foreground).Color);   // the edge is the colour of the text it goes round
    });

    [Fact]
    public void TheProgressBarsFillIsOneColourFromEndToEnd() => Sta.Run(() =>
    {
        foreach (BrandMode mode in (BrandMode[])[BrandMode.Light, BrandMode.Dark])
        {
            ProgressBar bar = new() { Width = 200, Value = 0.5 };
            Border host = new() { Padding = new Thickness(10), Child = bar, SnapsToDevicePixels = true };
            BrandTheme.Use(host, mode);
            host.SetResourceReference(Border.BackgroundProperty, "Brand.Window");
            bar.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ProgressBar");
            host.Measure(new Size(220, 100));
            host.Arrange(new Rect(host.DesiredSize));
            host.UpdateLayout();
            RenderTargetBitmap picture = new(220, (int)host.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            picture.Render(host);
            Looks.Pixels px = new(picture);
            Color Of(string token) => ((SolidColorBrush)host.FindResource(token)).Color;
            foreach (int along in (int[])[10, 50, 90]) { Assert.Equal(Of("Brand.Accent"), px.At(10 + along, 14)); }
            Assert.Equal(Of("Brand.Card"), px.At(10 + 150, 14));   // the empty half is the track
        }
    });

    [Theory]
    [InlineData(BrandMode.Light, 3.0)]
    [InlineData(BrandMode.Dark, 4.0)]
    public void TextThatIsOffCanStillBeReadOnEverySurface(BrandMode mode, double least) => Sta.Run(() =>
    {
        // WCAG exempts text that is off, but a greyed setting still says what it is: 3 to 1 at least, and 4 to 1 in the dark set, where a
        // dim grey on the darkest well was hard to read. It stays well below the notes' colour, so off still looks off.
        Dictionary<string, Brush> tokens = Brushes(mode);
        Color Of(string key) => ((SolidColorBrush)tokens[key]).Color;
        foreach (string surface in (string[])["Window", "Card", "Well"])
        {
            double ratio = BrandContrast.Ratio(Of("TextDisabled"), Of(surface));
            Assert.True(ratio >= least, $"{mode}: Brand.TextDisabled on Brand.{surface}: {ratio:0.00}");
            Assert.True(BrandContrast.Ratio(Of("TextSecondary"), Of(surface)) > ratio + 1,
                $"{mode}: off text is as strong as a note on Brand.{surface}");
        }
        // the band's buttons go off too, and there the quiet colour they are told from is its own
        double band = BrandContrast.Ratio(Of("TextDisabled"), Of("Header"));
        Assert.True(band >= least, $"{mode}: Brand.TextDisabled on Brand.Header: {band:0.00}");
        Assert.True(BrandContrast.Ratio(Of("HeaderText"), Of("Header")) > band + 1,
            $"{mode}: off text is as strong as a link on Brand.Header");
    });

    [Fact]
    public void TheTrayBadgeWearsTheFamilysStateColoursFromTheLightSet() => Sta.Run(() =>
    {
        // The badge is drawn on a white disc, so it uses the light set's state colours (DESIGN_SYSTEM section 13, item 5).
        Dictionary<string, Brush> light = Brushes(BrandMode.Light);
        foreach (Sgc.Core.SummaryLevel level in Enum.GetValues<Sgc.Core.SummaryLevel>())
        {
            Color badge = TrayIconPainter.DotColour(level);
            Assert.Equal(((SolidColorBrush)light[level.ToString()]).Color, badge);
            Assert.True(BrandContrast.Ratio(badge, Colors.White) >= BrandContrast.Shape, $"{level} on the white disc");
        }

        Assert.True(BrandContrast.Ratio(TrayIconPainter.DotColour(Sgc.Core.SummaryLevel.Paused), Colors.White) > 5,
            "the paused ring on a light taskbar");
    });

    [Fact]
    public void TheThreeSetsHoldTheSameTokens() => Sta.Run(() =>
    {
        List<string> light = [.. Brushes(BrandMode.Light).Keys.Order(StringComparer.Ordinal)];
        Assert.Equal<IEnumerable<string>>(light, Brushes(BrandMode.Dark).Keys.Order(StringComparer.Ordinal));
        Assert.Equal<IEnumerable<string>>(light, Brushes(BrandMode.HighContrast).Keys.Order(StringComparer.Ordinal));
        Assert.Contains("Window", light);
        // the pairings only name tokens that exist
        foreach (BrandPairing p in BrandContrast.Pairings)
        {
            Assert.Contains(p.Foreground, light);
            Assert.Contains(p.Background, light);
        }
    });

    [GeneratedRegex(@"DynamicResource Brand\.(?<key>[A-Za-z]+)")]
    private static partial Regex UsedToken();

    [Fact]
    public void EveryTokenAStyleUsesIsInEverySet() => Sta.Run(() =>
    {
        string styles = Source("BrandStyles.xaml");
        string[] used = [.. UsedToken().Matches(styles).Select(m => m.Groups["key"].Value).Distinct()];
        Assert.NotEmpty(used);
        foreach (BrandMode mode in Enum.GetValues<BrandMode>())
        {
            Dictionary<string, Brush> tokens = Brushes(mode);
            Dictionary<string, object> all = BrandTheme.Tokens(mode)
                .Cast<System.Collections.DictionaryEntry>()
                .ToDictionary(e => (string)e.Key, e => e.Value!);
            foreach (string key in used)
            {
                Assert.True(tokens.ContainsKey(key) || all.ContainsKey("Brand." + key), $"{mode}: Brand.{key}");
            }
        }
    });

    [Fact]
    public void HighContrastHasNoColourOfItsOwn() => Sta.Run(() =>
    {
        // the file: every colour is one of Windows' system colours, looked up when it is used; the only literal is "Transparent"
        string file = Source("BrandHighContrast.xaml");
        Assert.DoesNotMatch(@"Color=""#", file);
        Assert.DoesNotMatch(@"Color=""(?!Transparent"")(?!\{DynamicResource \{x:Static SystemColors\.[A-Za-z]+ColorKey\}\})", file);

        // the dictionary as loaded: each brush is a system colour (or see-through), nothing else
        HashSet<Color> system =
        [
            SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.GrayTextColor, SystemColors.HighlightColor,
            SystemColors.HighlightTextColor, SystemColors.HotTrackColor,
        ];
        Border host = new();
        host.Resources.MergedDictionaries.Add(BrandTheme.Tokens(BrandMode.HighContrast));
        host.Measure(new Size(10, 10));
        foreach (string name in Brushes(BrandMode.HighContrast).Keys)
        {
            SolidColorBrush brush = Assert.IsType<SolidColorBrush>(host.FindResource("Brand." + name));
            Assert.True(brush.Color == Colors.Transparent || system.Contains(brush.Color),
                $"Brand.{name} is {brush.Color}, not a system colour");
        }
    });

    [Fact]
    public void HighContrastFollowsWhateverColoursWindowsGives() => Sta.Run(() =>
    {
        // Windows' own theme, simulated the way a window would see it: the system colour keys held nearby
        Border host = new();
        host.Resources[SystemColors.WindowTextColorKey] = Colors.Red;
        host.Resources[SystemColors.WindowColorKey] = Colors.Lime;
        host.Resources.MergedDictionaries.Add(BrandTheme.Tokens(BrandMode.HighContrast));
        host.Measure(new Size(10, 10));
        Assert.Equal(Colors.Red, ((SolidColorBrush)host.FindResource("Brand.Text")).Color);
        Assert.Equal(Colors.Lime, ((SolidColorBrush)host.FindResource("Brand.Window")).Color);
    });

    [Fact]
    public void TheStylesDoNotWriteAColourOfTheirOwn() => Sta.Run(() =>
    {
        // a colour in a style or template is one that high contrast and the dark theme cannot change (the
        // few literals are fully see-through or black for a shadow or mask)
        Regex literal = new(@"#[0-9A-Fa-f]{6,8}\b");
        foreach (string line in Source("BrandStyles.xaml").Split('\n'))
        {
            foreach (Match m in literal.Matches(line))
            {
                Assert.True(m.Value is "#FF000000" or "#00000000", line.Trim());   // the halo's soft edge (an opacity mask)
            }
        }
    });

    [Fact]
    public void EveryStyleResolvesAndBuildsItsControl() => Sta.Run(() =>
    {
        foreach (BrandMode mode in Enum.GetValues<BrandMode>())
        {
            ResourceDictionary styles = BrandTheme.Styles();
            Border host = new();
            host.Resources.MergedDictionaries.Add(BrandTheme.Tokens(mode));
            host.Resources.MergedDictionaries.Add(styles);
            if (mode == BrandMode.HighContrast) { host.Resources[SystemColors.WindowTextColorKey] = Colors.White; }
            int built = 0;
            foreach (System.Collections.DictionaryEntry entry in Flatten(styles))
            {
                if (entry.Value is not Style style) { continue; }
                // the one implicit style: a tooltip given as plain words has no place to name a style
                if (entry.Key is Type implicitFor)
                {
                    Assert.Equal(typeof(ToolTip), implicitFor);
                    continue;
                }
                Assert.StartsWith("Brand.Style.", (string)entry.Key, StringComparison.Ordinal);
                if (style.TargetType == typeof(Window))
                {
                    // a window cannot sit in a panel: it takes the style,
                    // and its template (the one thing here that is not a control) is a plain Border
                    Window window = new() { Style = style };
                    Assert.NotNull(window.Style);
                    built++;
                    continue;
                }
                // the focus rectangle's style has no element of its own
                if (!typeof(FrameworkElement).IsAssignableFrom(style.TargetType) || style.TargetType.IsAbstract) { continue; }
                FrameworkElement element = (FrameworkElement)Activator.CreateInstance(style.TargetType)!;
                element.Style = style;
                if (element is ContextMenu or ToolTip)
                {
                    // a menu and a tooltip have no parent of their own (each is shown in a popup):
                    // each holds the look itself and is measured where it is
                    element.Resources.MergedDictionaries.Add(BrandTheme.Tokens(mode));
                    element.Resources.MergedDictionaries.Add(BrandTheme.Styles());
                    if (element is ContextMenu menu) { _ = menu.Items.Add(new MenuItem { Header = "Open" }); }
                    element.ApplyTemplate();
                    element.Measure(new Size(400, 400));
                    Assert.True(element.IsMeasureValid, (string)entry.Key);
                    built++;
                    continue;
                }
                StackPanel panel = new();
                panel.Children.Add(element);
                host.Child = panel;
                host.Measure(new Size(400, 400));
                host.Arrange(new Rect(0, 0, 400, 400));
                host.UpdateLayout();
                Assert.True(element.IsMeasureValid, (string)entry.Key);
                built++;
            }
            Assert.True(built >= 25, $"{mode}: only {built} styles");
        }
    });

    private static IEnumerable<System.Collections.DictionaryEntry> Flatten(ResourceDictionary d)
    {
        foreach (System.Collections.DictionaryEntry e in d) { yield return e; }
        foreach (ResourceDictionary inner in d.MergedDictionaries)
        {
            foreach (System.Collections.DictionaryEntry e in Flatten(inner)) { yield return e; }
        }
    }

    [Fact]
    public void ReadingWindowsPicksTheSetAndSwapReplacesTheTokens() => Sta.Run(() =>
    {
        ResourceDictionary resources = new();
        resources.MergedDictionaries.Add(BrandTheme.Tokens(BrandMode.Light));
        resources.MergedDictionaries.Add(BrandTheme.Styles());
        Assert.True(BrandTheme.Swap(resources, BrandMode.Dark));
        Assert.Equal(Color.FromRgb(0x14, 0x17, 0x1B), ((SolidColorBrush)resources["Brand.Window"]).Color);
        Assert.True(BrandTheme.Swap(resources, BrandMode.HighContrast));
        Assert.IsType<SolidColorBrush>(resources["Brand.Window"]);
        Assert.False(BrandTheme.Swap(new ResourceDictionary(), BrandMode.Dark));   // no tokens there: nothing to swap
        using (BrandTheme.Force(BrandMode.Dark)) { Assert.Equal(BrandMode.Dark, BrandTheme.Current); }
    });

    [Fact]
    public void TheTextStylesFollowWindowsTextSize() => Sta.Run(() =>
    {
        Border host = new();
        host.Resources.MergedDictionaries.Add(BrandTheme.Tokens(BrandMode.Light));
        host.Resources.MergedDictionaries.Add(BrandTheme.Styles());
        TextBlock hero = new() { Text = "Ready" };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Hero");
        host.Child = hero;
        host.Measure(new Size(400, 400));
        Assert.Equal(28, hero.FontSize);
        Assert.Equal(34, hero.LineHeight);
        using (TextScale.Force(150))
        {
            Assert.Equal(42, hero.FontSize);
            Assert.Equal(51, hero.LineHeight);
        }
    });
}
