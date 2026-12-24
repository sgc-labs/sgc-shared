// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using static Sgc.Shell.Tests.Design.BrandHost;

namespace Sgc.Shell.Tests.Design;

/// <summary>A big figure fits its tile at every text size, and one that is cut is shown whole in a tooltip.</summary>
[Trait("Tier", "Window")]
public sealed class StatTileTests
{
    [Theory]
    [InlineData("5", 100, false)]                    // a small figure is never made bigger or smaller
    [InlineData("1,234", 100, true)]                 // a big one in a narrow tile at big text is made to fit
    public void AFigureThatIsTooBigForItsTileIsDrawnSmallerAndNeverCutOff(string figure, double tile, bool shrinks) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            (Border host, _, FigureFit fit, TextBlock text) = Tile(figure, tile);
            Rect drawn = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
            Assert.True(drawn.Right <= host.ActualWidth + 0.5, $"the figure ends at {drawn.Right}, past the tile's {host.ActualWidth}");
            double shown = drawn.Width / text.ActualWidth;
            if (shrinks) { Assert.True(shown < 0.95 && shown >= fit.MinScale - 0.001, $"the figure was drawn at {shown}"); }
            else { Assert.Equal(1.0, shown, 0.01); }
            Assert.Equal(shown, fit.Scale, 0.01);
        }
    });

    [Fact]
    public void AFigureTooBigEvenAtHalfItsSizeIsNeverDrawnSmallerThanHalfAndIsCutWithAnEllipsisNotWrapped() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            const string figure = "123,456,789,012";
            (Border host, StatTile stat, FigureFit fit, TextBlock text) = Tile(figure, 90);
            Assert.Equal(0.5, fit.Scale, 0.001);   // the floor, not smaller
            Rect drawn = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
            Assert.True(drawn.Right <= host.ActualWidth + 0.5, $"the figure ends at {drawn.Right}, past the tile's {host.ActualWidth}");
            // one line (the height is one line's), cut short, not wrapped
            Assert.Equal(TextWrapping.NoWrap, text.TextWrapping);
            Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming);
            (Border _, StatTile _, FigureFit _, TextBlock one) = Tile("1", 90);
            Assert.Equal(one.ActualHeight, text.ActualHeight, 0.5);
            Assert.True(text.ActualWidth * fit.Scale <= 90 + 0.5);
            // and the whole figure is in what a screen reader says, though the eye sees it cut
            Assert.Contains(figure, UIElementAutomationPeer.CreatePeerForElement(stat).GetName());
        }
    });

    [Fact]
    public void AFigureCutWithAnEllipsisIsShownWholeInATooltipAndTheKeyboardCanReachItAndAWholeFigureIsNeither() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            const string figure = "123,456,789,012";
            (Border host, StatTile stat, FigureFit fit, _) = Tile(figure, 90);
            host.UpdateLayout();
            Assert.True(fit.IsCut, "the figure is cut in a tile this narrow");
            Assert.Equal(figure, stat.ToolTip);   // not "123,45…" alone: the whole figure, for hover and for keyboard focus
            Assert.True(stat.Focusable && stat.IsTabStop, "the keyboard can reach the tile while its figure is cut");
            Assert.True(ToolTipService.GetShowsToolTipOnKeyboardFocus(stat) == true);
            // the figure is changed to one that fits: no tooltip, not a tab stop
            stat.Content = "5";
            Assert.True(Sta.Until(() => !stat.Focusable, TimeSpan.FromSeconds(5)));
            Assert.Null(stat.ToolTip);
            Assert.False(stat.IsTabStop);
            // and to a cut one again
            stat.Content = figure;
            Assert.True(Sta.Until(() => stat.Focusable, TimeSpan.FromSeconds(5)));
            Assert.Equal(figure, stat.ToolTip);
            (_, StatTile roomy, _, _) = Tile("1,234", 400);
            Assert.Null(roomy.ToolTip);
            Assert.False(roomy.Focusable);
        }
    });

    [Fact]
    public void AFigureThatStopsBeingCutDoesNotTakeTheKeyboardFromAPersonWhoIsOnTheTileUntilTheyLeaveIt() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            const string figure = "123,456,789,012";
            StatTile stat = new() { Header = "Today", Content = figure, Detail = "connections", Width = 90 + 36 + 2 };
            stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
            Button other = new() { Content = "Other" };
            StackPanel panel = new();
            _ = panel.Children.Add(stat);
            _ = panel.Children.Add(other);
            Window window = new() { Content = panel, Width = 400, Height = 300, ShowInTaskbar = false };
            BrandTheme.Use(window, BrandMode.Light);
            Looks.ShowOutOfSight(window);
            Assert.True(Sta.Until(() => stat.Focusable, TimeSpan.FromSeconds(5)), "the figure is cut, so the keyboard can reach the tile");
            Assert.True(stat.Focus());
            Assert.True(stat.IsKeyboardFocused, "the keyboard is on the tile");
            stat.Content = "5";                                           // a shorter figure: no longer cut
            Assert.True(Sta.Until(() => stat.ToolTip is null, TimeSpan.FromSeconds(5)));   // the tooltip goes at once
            window.UpdateLayout();
            Assert.True(stat.IsKeyboardFocused, "the person's place was not taken from them");
            Assert.True(stat.Focusable && stat.IsTabStop);
            _ = other.Focus();                                             // they leave
            Assert.True(Sta.Until(() => !stat.Focusable && !stat.IsTabStop, TimeSpan.FromSeconds(5)),
                "once they have left, a whole figure is not a tab stop");
            window.Close();
        }
    });

    [Fact]
    public void ATooltipOrFocusabilityTheAppSetOnATileIsTheAppsAndIsNotOverwritten() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            StatTile stat = new()
            {
                Header = "Today",
                Content = "123,456,789,012",
                Detail = "connections",
                Width = 90 + 36 + 2,
                ToolTip = "Today's connections"
            };
            stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
            Window window = new() { Content = stat, Width = 400, Height = 300, ShowInTaskbar = false };
            BrandTheme.Use(window, BrandMode.Light);
            Looks.ShowOutOfSight(window);
            Assert.True(Sta.Until(() => Find<FigureFit>(stat) is { IsCut: true }, TimeSpan.FromSeconds(5)));
            stat.Content = "5";
            stat.Content = "123,456,789,012";
            window.UpdateLayout();
            Assert.Equal("Today's connections", stat.ToolTip);            // not replaced by the figure, and not removed when it was whole
            window.Close();
            StatTile own = new() { Header = "Today", Content = "5", Detail = "connections", Focusable = true, IsTabStop = true };
            own.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
            Window w2 = new() { Content = own, Width = 400, Height = 300, ShowInTaskbar = false };
            BrandTheme.Use(w2, BrandMode.Light);
            Looks.ShowOutOfSight(w2);
            w2.UpdateLayout();
            Assert.True(Sta.Until(() => Find<FigureFit>(own) is not null, TimeSpan.FromSeconds(5)));
            Assert.True(own.Focusable && own.IsTabStop, "a tile the app made focusable stays so while its figure is whole");
            w2.Close();
        }
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void FiguresSideBySideStandLevelWhenOneTilesNameTakesMoreLines(int percent) => Sta.Run(() =>
    {
        using (TextScale.Force(percent))
        {
            StatTile first = new() { Header = "Today", Content = "5", Detail = "350 KB" };
            StatTile second = new() { Header = "Since the twenty-eighth of September", Content = "12", Detail = "1.2 GB" };
            Grid row = new();
            Grid.SetIsSharedSizeScope(row, true);
            foreach (StatTile stat in new[] { first, second })
            {
                stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                Grid.SetColumn(stat, row.ColumnDefinitions.Count);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                _ = row.Children.Add(stat);
            }
            Window window = new() { Content = row, Width = 420, Height = 600, ShowInTaskbar = false };
            BrandTheme.Use(window, BrandMode.Light);
            Looks.ShowOutOfSight(window);
            try
            {
                Looks.Settle(window);
                double Top(FrameworkElement e) => e.TransformToAncestor(row).Transform(default).Y;
                TextBlock Name(StatTile t) => Find<TextBlock>(t)!;
                Assert.True(Name(second).DesiredSize.Height > Name(first).DesiredSize.Height * 1.5,
                    "the second name takes more lines, so the test means something");
                Assert.Equal(Top(Find<FigureFit>(first)!), Top(Find<FigureFit>(second)!), 0.5);
            }
            finally { window.Close(); }
        }
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void At225PercentTwoCardsWithLabelsOfOneAndTwoLinesKeepTheirFiguresOnOneLineAndLevel(BrandMode mode) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            StatTile first = new() { Header = "Connections today", Content = "5", Detail = "350 KB" };
            StatTile second = new() { Header = "Connections since 1 Dec", Content = "1,284", Detail = "12.9 GB" };
            Grid row = new();
            Grid.SetIsSharedSizeScope(row, true);
            foreach (StatTile stat in new[] { first, second })
            {
                stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                Grid.SetColumn(stat, row.ColumnDefinitions.Count);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
                _ = row.Children.Add(stat);
            }
            Window window = new() { Content = row, Width = 720, Height = 700, ShowInTaskbar = false };
            BrandTheme.Use(window, mode);
            Looks.ShowOutOfSight(window);
            try
            {
                Looks.Settle(window);
                double Top(FrameworkElement e) => e.TransformToAncestor(row).Transform(default).Y;
                TextBlock Name(StatTile t) => Find<TextBlock>(t)!;
                Assert.True(Name(second).DesiredSize.Height > Name(first).DesiredSize.Height * 1.5,
                    "one name takes two lines, so the test means something");
                FigureFit one = Find<FigureFit>(first)!, two = Find<FigureFit>(second)!;
                Assert.Equal(Top(one), Top(two), 0.5);
                foreach ((StatTile tile, FigureFit fit) in new[] { (first, one), (second, two) })
                {
                    TextBlock text = (TextBlock)fit.Child;
                    Assert.True(text.ActualHeight < text.FontSize * 2,
                        $"\"{text.Text}\" takes more than one line: {text.ActualHeight} high at {text.FontSize}");
                    Rect drawn = text.TransformToAncestor(row).TransformBounds(new Rect(text.RenderSize));
                    Rect room = tile.TransformToAncestor(row).TransformBounds(new Rect(tile.RenderSize));
                    Assert.True(drawn.Right <= room.Right + 0.5 && drawn.Left >= room.Left - 0.5, $"\"{text.Text}\" runs out of its card");
                }
            }
            finally { window.Close(); }
        }
    });

    private static readonly int[] TextSizes = [100, 150, 225];

    [Fact]
    public void AFigureThatFitsIsNotScaledAtAnyTextSizeAndTheFloorIsHonouredWhenSetHigher() => Sta.Run(() =>
    {
        foreach (int percent in TextSizes)
        {
            using (TextScale.Force(percent))
            {
                (_, _, FigureFit fit, _) = Tile("7", 300);
                Assert.Equal(1.0, fit.Scale);
            }
        }
        using (TextScale.Force(225))
        {
            (_, _, FigureFit fit, _) = Tile("123,456,789,012", 90);
            fit.MinScale = 0.8;
            fit.UpdateLayout();
            Assert.Equal(0.8, fit.Scale, 0.001);
        }
    });

    [Theory]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void ARowOfFiguresAt225PercentStaysInsideItsTilesInDarkAndHighContrast(BrandMode mode) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            StackPanel row = new() { Orientation = Orientation.Horizontal };
            foreach ((string header, string figure) in new[] { ("Today", "5"), ("Helping now", "1,234"), ("All time", "123,456,789") })
            {
                StatTile stat = new()
                {
                    Header = header,
                    Content = figure,
                    Detail = "connections",
                    Width = 150,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                _ = row.Children.Add(stat);
            }
            Border host = new() { Child = row, Padding = new Thickness(12) };
            BrandTheme.Use(host, mode);
            host.Background = (Brush)host.FindResource("Brand.Window");
            host.Measure(new Size(760, 400));
            host.Arrange(new Rect(0, 0, 760, 400));
            host.UpdateLayout();
            // set it to look at the picture: nothing is written otherwise
            if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } dir)
            {
                RenderTargetBitmap picture = new(760, 400, 96, 96, PixelFormats.Pbgra32);
                picture.Render(host);
                PngBitmapEncoder png = new();
                png.Frames.Add(BitmapFrame.Create(picture));
                using FileStream file = File.Create(Path.Combine(dir, $"stat-tiles-225-{mode}.png"));
                png.Save(file);
            }
            Assert.All(row.Children.OfType<StatTile>(), t =>
            {
                // the text itself, where it is drawn (a Decorator's own box can never be wider than the room it was given,
                // so that proves nothing): inside the tile's padding
                FigureFit fit = Find<FigureFit>(t)!;
                TextBlock text = (TextBlock)fit.Child;
                Rect drawn = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
                Rect tile = t.TransformToAncestor(host).TransformBounds(new Rect(t.RenderSize));
                // 18 of padding and the 1 of edge
                Assert.True(drawn.Right <= tile.Right - 19 + 0.5,
                    $"a figure runs out of its tile: it ends at {drawn.Right}, the tile's room at {tile.Right - 19}");
                // the tiles are narrow enough for the test to mean something
                if (t.Content is not "5")
                {
                    Assert.True(fit.Scale < 1.0, $"\"{t.Content}\" needs to be drawn smaller in a tile this narrow at 225%");
                }
            });
        }
    });
}
