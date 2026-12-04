// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The design system's tokens (issue #223): contrast of every pairing, the three sets say the same things, high contrast has no colour of its own.</summary>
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
            Assert.Equal(255, fore.A);   // a pairing is only worked out between colours with no see-through
            Assert.Equal(255, back.A);
            double ratio = BrandContrast.Ratio(fore, back);
            if (ratio < p.Minimum) { weak.Add($"{p.Foreground} on {p.Background} ({p.Use}): {ratio:0.00}, needs {p.Minimum}"); }
        }
        Assert.Empty(weak);
    });

    [GeneratedRegex(@"(?:(?:BorderBrush|Stroke)=""|Property=""(?:BorderBrush|Stroke)"" Value="")\{DynamicResource Brand\.(?<key>[A-Za-z]+)\}|<Border [^>]*Height=""[0-9]"" Background=""\{DynamicResource Brand\.(?<key>[A-Za-z]+)\}")]
    private static partial Regex LineToken();

    [Fact]
    public void EveryEdgeOrLineAStyleDrawsIsCheckedForContrastOrSaysWhyNot() => Sta.Run(() =>
    {
        // an edge drawn in a token that no pairing checks would pass the contrast test however faint it was: each one is checked, or the reason it need not be is written down
        string[] lines = [.. LineToken().Matches(Source("BrandStyles.xaml")).Select(m => m.Groups["key"].Value).Distinct(StringComparer.Ordinal)];
        Assert.Contains("Border", lines);
        Assert.Contains("BorderControl", lines);
        Assert.Contains("Hairline", lines);
        HashSet<string> checkedAsShapes = [.. BrandContrast.Pairings.Where(p => p.Minimum >= BrandContrast.Shape).Select(p => p.Foreground)];
        Assert.All(lines, token => Assert.True(checkedAsShapes.Contains(token) || BrandContrast.UncheckedLines.ContainsKey(token),
            $"Brand.{token} is drawn as an edge or a line, and no pairing checks it and BrandContrast.UncheckedLines does not say why it need not be"));
        Assert.All(BrandContrast.UncheckedLines.Keys, token => Assert.False(checkedAsShapes.Contains(token), $"Brand.{token} is checked by a pairing and said not to be"));
    });

    public static TheoryData<BrandMode> AllSets => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(AllSets))]
    public void TheProgressBarsFillStandsOutFromItsTrackAndTheTrackFromTheWindowAsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        // the pixels, not the tokens: what the fill meets at its end is the track, and where the bar ends is the track's edge on the window (WCAG 2.2, 1.4.11: 3 to 1)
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
        Assert.True(BrandContrast.Ratio(fill, track) >= BrandContrast.Shape, $"{mode}: the fill's end {fill} on the track {track}: {BrandContrast.Ratio(fill, track):0.00}");
        Assert.True(BrandContrast.Ratio(edge, window) >= BrandContrast.Shape, $"{mode}: the track's edge {edge} on the window {window}: {BrandContrast.Ratio(edge, window):0.00}");
        Assert.NotEqual(track, edge);   // the samples are where they are meant to be: inside the track, and on its edge
    });

    [Fact]
    public void TheThreeSetsHoldTheSameTokens() => Sta.Run(() =>
    {
        List<string> light = [.. Brushes(BrandMode.Light).Keys.Order(StringComparer.Ordinal)];
        Assert.Equal<IEnumerable<string>>(light, Brushes(BrandMode.Dark).Keys.Order(StringComparer.Ordinal));
        Assert.Equal<IEnumerable<string>>(light, Brushes(BrandMode.HighContrast).Keys.Order(StringComparer.Ordinal));
        Assert.Contains("Window", light);
        // the pairings only name tokens that exist
        foreach (BrandPairing p in BrandContrast.Pairings) { Assert.Contains(p.Foreground, light); Assert.Contains(p.Background, light); }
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
            Dictionary<string, object> all = BrandTheme.Tokens(mode).Cast<System.Collections.DictionaryEntry>().ToDictionary(e => (string)e.Key, e => e.Value!);
            foreach (string key in used) { Assert.True(tokens.ContainsKey(key) || all.ContainsKey("Brand." + key), $"{mode}: Brand.{key}"); }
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
            Assert.True(brush.Color == Colors.Transparent || system.Contains(brush.Color), $"Brand.{name} is {brush.Color}, not a system colour");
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
        // a colour in a style or template is one that high contrast and the dark theme cannot change (the few literals are fully see-through or black for a shadow or mask)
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
                Assert.StartsWith("Brand.Style.", (string)entry.Key, StringComparison.Ordinal);
                if (style.TargetType == typeof(Window))
                {
                    // a window cannot sit in a panel: it takes the style, and its template (the one thing here that is not a control) is a plain Border
                    Window window = new() { Style = style };
                    Assert.NotNull(window.Style);
                    built++;
                    continue;
                }
                if (!typeof(FrameworkElement).IsAssignableFrom(style.TargetType) || style.TargetType.IsAbstract) { continue; }   // the focus rectangle's style has no element of its own
                FrameworkElement element = (FrameworkElement)Activator.CreateInstance(style.TargetType)!;
                element.Style = style;
                if (element is ContextMenu menu)
                {
                    // a menu has no parent of its own (it is shown in a popup): it holds the look itself and is measured where it is
                    menu.Resources.MergedDictionaries.Add(BrandTheme.Tokens(mode));
                    menu.Resources.MergedDictionaries.Add(BrandTheme.Styles());
                    _ = menu.Items.Add(new MenuItem { Header = "Open" });
                    menu.ApplyTemplate();
                    menu.Measure(new Size(400, 400));
                    Assert.True(menu.IsMeasureValid, (string)entry.Key);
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
