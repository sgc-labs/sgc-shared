// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// In a real window, a stat tile's figure that fits by shrinking is drawn whole, never ellipsized. Only a figure too wide
/// even at the floor is cut, and only then does the tile show it whole in a tooltip and take the keyboard. Checked against
/// the drawn glyphs, with and without the family's style (whole-pixel layout), at 100, 125, 150 and 225 percent text.
/// </summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class FigureFitTests
{
    private static readonly string[] Figures = ["5", "1,234", "9,999", "12,345", "123,456", "1,234,567", "123,456,789,012"];

    /// <summary>What a text block draws, as characters: "12,3…" when it cut the text short.</summary>
    private static string Drawn(TextBlock text)
    {
        StringBuilder said = new();
        Collect(VisualTreeHelper.GetDrawing(text), said);
        return said.ToString();

        static void Collect(Drawing? drawing, StringBuilder into)
        {
            switch (drawing)
            {
                case DrawingGroup group:
                    foreach (Drawing inner in group.Children) { Collect(inner, into); }
                    break;
                case GlyphRunDrawing glyphs when glyphs.GlyphRun.Characters is { } characters:
                    _ = into.Append(characters.ToArray());
                    break;
            }
        }
    }

    private static T Find<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (DependencyObject d in Descendants(root)) { if (d is T found) { return found; } }
        throw new InvalidOperationException($"no {typeof(T).Name}");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject deeper in Descendants(child)) { yield return deeper; }
        }
    }

    /// <summary>A window with the family's look and a column of tiles, every figure at every width from <paramref name="from"/> to
    /// <paramref name="to"/>.</summary>
    private static (Window Window, List<StatTile> Tiles) Column(BrandMode mode, bool rounding, double from, double to, double step)
    {
        StackPanel column = new();
        List<StatTile> tiles = [];
        foreach (string figure in Figures)
        {
            for (double width = from; width <= to; width += step)
            {
                StatTile tile = new() { Header = "Today", Content = figure, Width = width, HorizontalAlignment = HorizontalAlignment.Left };
                tile.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                tiles.Add(tile);
                _ = column.Children.Add(tile);
            }
        }
        Window window = new() { Content = column, Width = 600, Height = 800, ShowInTaskbar = false };
        BrandTheme.Use(window, mode);
        window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        if (!rounding) { window.UseLayoutRounding = false; }   // a window of an app that does not use the family's window style
        Looks.ShowOutOfSight(window);
        Looks.Settle(window);
        return (window, tiles);
    }

    public static TheoryData<int, bool> Sizes =>
        new() { { 100, true }, { 125, true }, { 150, true }, { 225, true }, { 100, false }, { 225, false } };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void AFigureIsDrawnWholeUnlessItIsCutAndACutFigureIsShownWholeInATooltipAndReachedByTheKeyboard(int percent,
        bool rounding) => Sta.Run(() =>
    {
        using (TextScale.Force(percent))
        {
            (Window window, List<StatTile> tiles) = Column(BrandMode.Light, rounding, 120, 262, 7);
            try
            {
                Assert.Equal(rounding, window.UseLayoutRounding);
                List<string> wrong = [];
                int shrunk = 0, cut = 0;
                foreach (StatTile tile in tiles)
                {
                    FigureFit fit = Find<FigureFit>(tile);
                    TextBlock text = (TextBlock)fit.Child;
                    string figure = (string)tile.Content, drawn = Drawn(text);
                    string where =
                        $"\"{figure}\" in a {tile.Width}-wide tile at {percent}% (scale {fit.Scale:0.###}, cut "
                            + $"{fit.IsCut}) is drawn \"{drawn}\"";
                    if (fit.IsCut)
                    {
                        cut++;
                        if (fit.Scale > fit.MinScale + 0.001) { wrong.Add(where + ": cut above the floor"); }
                        if (!drawn.EndsWith('…')) { wrong.Add(where + ": said to be cut, and drawn whole"); }
                        if (!Equals(tile.ToolTip, figure) || !tile.Focusable || !tile.IsTabStop)
                        {
                            wrong.Add(where + ": cut, with no tooltip of the whole figure or no tab stop");
                        }
                    }
                    else
                    {
                        if (fit.Scale < 1) { shrunk++; }
                        if (drawn != figure) { wrong.Add(where + ": not cut, yet not drawn whole"); }
                        if (tile.ToolTip is not null || tile.Focusable) { wrong.Add(where + ": whole, with a tooltip or a tab stop"); }
                    }
                    // and drawn inside the tile's own room, whatever its size
                    Rect drawnAt = text.TransformToAncestor(tile)
                        .TransformBounds(new Rect(new Size(Math.Min(text.ActualWidth, text.DesiredSize.Width), text.ActualHeight)));
                    if (drawnAt.Right > tile.ActualWidth - 19 + 0.75)
                    {
                        wrong.Add(where + $": it ends at {drawnAt.Right:0.##}, past the tile's room at {tile.ActualWidth - 19}");
                    }
                }
                Assert.True(shrunk > 0, "no figure was drawn smaller: the widths mean nothing at this text size");
                if (percent >= 150) { Assert.True(cut > 0, "no figure was cut: the widths mean nothing at this text size"); }
                Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
            }
            finally { window.Close(); }
        }
    });

    private static readonly int[] ChangeSizes = [150, 225];

    private static readonly double[] ChangeWidths = [140, 170, 200];

    [Theory]
    [InlineData("9,999", "10,000")]
    [InlineData("10,000", "9,999")]
    [InlineData("1,234", "123,456,789,012")]
    [InlineData("123,456,789,012", "1,234")]
    public void AFigureThatChangesInPlaceIsFittedAgainAsIfItHadBeenThereFromTheStart(string before, string after) => Sta.Run(() =>
    {
        foreach (int percent in ChangeSizes)
        {
            using (TextScale.Force(percent))
            {
                foreach (double width in ChangeWidths)
                {
                    StatTile changing = new()
                    {
                        Header = "Today",
                        Content = before,
                        Width = width,
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    StatTile fresh = new()
                    {
                        Header = "Today",
                        Content = after,
                        Width = width,
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    changing.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                    fresh.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                    Window window = new()
                    {
                        Content = new StackPanel { Children = { changing, fresh } },
                        Width = 600,
                        Height = 600,
                        ShowInTaskbar = false
                    };
                    BrandTheme.Use(window, BrandMode.Light);
                    window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
                    try
                    {
                        Looks.ShowOutOfSight(window);
                        Looks.Settle(window);
                        changing.Content = after;   // a live count that grows (or falls) while the window is open
                        Looks.Settle(window);
                        FigureFit now = Find<FigureFit>(changing), want = Find<FigureFit>(fresh);
                        string where = $"\"{before}\" became \"{after}\" in a {width}-wide tile at {percent}%";
                        Assert.True(Math.Abs(want.Scale - now.Scale) < 0.001,
                            $"{where}: drawn at {now.Scale:0.###}, where a tile that had it from the start draws it at {want.Scale:0.###}");
                        Assert.Equal(want.IsCut, now.IsCut);
                        Assert.Equal(Drawn((TextBlock)want.Child), Drawn((TextBlock)now.Child));
                        Assert.Equal(fresh.ToolTip, changing.ToolTip);
                    }
                    finally { window.Close(); }
                }
            }
        }
    });

    [Fact]
    public void ACutTileTakesTheFamilysFocusRing() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            StatTile tile = new()
            {
                Header = "Today",
                Content = "123,456,789,012",
                Width = 128,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            tile.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
            Window window = new() { Content = tile, Width = 400, Height = 300, ShowInTaskbar = false };
            BrandTheme.Use(window, BrandMode.Light);
            window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
            try
            {
                Looks.ShowOutOfSight(window);
                Looks.Settle(window);
                Assert.True(tile.IsTabStop, "the figure is cut, so the tile is a tab stop");
                // the ring every other control of the family has, not WPF's dotted one
                Assert.Same(window.FindResource("Brand.Style.FocusVisual"), tile.FocusVisualStyle);
            }
            finally { window.Close(); }
        }
    });
}
