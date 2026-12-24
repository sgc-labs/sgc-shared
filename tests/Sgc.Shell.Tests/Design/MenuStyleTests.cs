// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;
using static Sgc.Shell.Tests.Design.BrandHost;

namespace Sgc.Shell.Tests.Design;

/// <summary>The family's menus: the tick grows with the text, and the marked row can be seen in every set.</summary>
[Trait("Tier", "Window")]
public sealed class MenuStyleTests
{
    [Theory]
    [InlineData(100, 1, 24)]
    [InlineData(225, 2.25, 54)]
    public void ATickInAMenuAndItsColumnGrowWithTheText(int percent, double zoom, double column) => Sta.Run(() =>
    {
        using (TextScale.Force(percent))
        {
            MenuItem item = new() { Header = "Ticked entry", IsCheckable = true, IsChecked = true };
            item.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
            _ = Host(BrandMode.Light, 400, new Menu { Items = { item } });
            System.Windows.Shapes.Path tick = (System.Windows.Shapes.Path)item.Template.FindName("ATick", item);
            FrameworkElement zoomed = (FrameworkElement)tick.Parent;
            Assert.Equal(zoom, ((ScaleTransform)zoomed.LayoutTransform).ScaleX, 0.01);   // the drawn tick grows with the words
            Assert.Equal(column, ((FrameworkElement)zoomed.Parent).Width, 0.01);
            Assert.Equal(Visibility.Visible, tick.Visibility);
            Assert.True(zoomed.ActualWidth * 2 <= column);   // and stays within its column
        }
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void AMenusMarkedRowHasARingAPersonCanSeeAndItsWordsStayStill(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        MenuItem row = new() { Header = "Open" };
        MenuItem next = new() { Header = "Second entry" };
        foreach (MenuItem item in new[] { row, next })
        {
            item.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        }
        Menu menu = new() { Items = { row, next }, ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel))) };
        Border host = Host(mode, 400, menu);
        Border ring = (Border)row.Template.FindName("ARing", row), plate = (Border)row.Template.FindName("APlate", row);
        Rect Words(MenuItem item)
        {
            ContentPresenter words = Tree.Descendants<ContentPresenter>(item).First(static p => p.ContentSource == "Header");
            return words.TransformToAncestor(menu).TransformBounds(new Rect(words.RenderSize));
        }
        Rect before = Words(row), after = Words(next);
        double tall = menu.ActualHeight;
        Assert.Equal(Visibility.Collapsed, ring.Visibility);

        Tree.Mark(row);
        host.UpdateLayout();
        Assert.Equal(Visibility.Visible, ring.Visibility);
        Assert.Equal(new Thickness(2), ring.BorderThickness);
        Assert.Equal(((SolidColorBrush)host.FindResource("Brand.BorderControl")).Color, ((SolidColorBrush)ring.BorderBrush).Color);
        Assert.Equal(((SolidColorBrush)host.FindResource("Brand.Well")).Color, ((SolidColorBrush)plate.Background).Color);
        Assert.Equal(before, Words(row));
        Assert.Equal(after, Words(next));
        Assert.Equal(tall, menu.ActualHeight);
    });

    private sealed class RowUnderThePointer : MenuItem
    {
        public void Highlight(bool on) => IsHighlighted = on;
    }

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void AMenusHighlightedRowHasARingThatStandsOutAndDoesNotMoveItsWords(BrandMode mode) => Sta.Run(() =>
    {
        RowUnderThePointer row = new() { Header = "Stop sharing" };
        row.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        Border host = Host(mode, 400, new Menu { Items = { row } });
        Border ring = (Border)row.Template.FindName("ARing", row), plate = (Border)row.Template.FindName("APlate", row);
        (Point Words, Size Row) Where() =>
            (Tree.Descendants<ContentPresenter>(row)
                .First(p => p.ContentSource == "Header")
                .TransformToAncestor(host)
                .Transform(new Point(0, 0)), row.RenderSize);

        (Point Words, Size Row) still = Where();
        Assert.Equal(Visibility.Collapsed, ring.Visibility);
        row.Highlight(true);
        host.UpdateLayout();
        Assert.Equal(Visibility.Visible, ring.Visibility);
        Assert.Equal(new Thickness(2), ring.BorderThickness);
        Assert.Equal(still, Where());
        Assert.Equal(new Thickness(0), plate.BorderThickness);
        Assert.Same(row.FindResource("Brand.BorderControl"), ring.BorderBrush);
        Assert.Same(row.FindResource("Brand.Well"), plate.Background);
        Assert.All(["Card", "Well"],
            under => Assert.Contains(BrandContrast.Pairings,
                p => (p.Foreground, p.Background) == ("BorderControl", under) && p.Minimum >= 3));
        row.Highlight(false);
        host.UpdateLayout();
        Assert.Equal(still, Where());
    });

    [Fact]
    public void AMenuOfPlainCommandsHasNoTickColumnAndOneWithATickKeepsItForEveryEntry() => Sta.Run(() =>
    {
        static (MenuItem Plain, MenuItem Other, Separator Line) Make(bool ticked)
        {
            MenuItem plain = new() { Header = "Open" };
            MenuItem other = new() { Header = "Second entry", IsCheckable = ticked };
            Separator line = new();
            plain.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
            other.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
            line.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuSeparator");
            _ = Host(BrandMode.Light, 400, new Menu { Items = { plain, line, other } });
            return (plain, other, line);
        }
        static FrameworkElement Column(MenuItem item) => (FrameworkElement)item.Template.FindName("ATickColumn", item);
        static double WordsLeft(MenuItem item)
        {
            ContentPresenter words = Tree.Descendants<ContentPresenter>(item).First(p => p.ContentSource == "Header");
            return words.TransformToAncestor(item).Transform(new Point(0, 0)).X;
        }

        (MenuItem plain, MenuItem other, Separator line) = Make(ticked: false);
        Assert.Equal(Visibility.Collapsed, Column(plain).Visibility);
        Assert.Equal(Visibility.Collapsed, Column(other).Visibility);
        Assert.Equal(line.Margin.Left, WordsLeft(plain), 0.5);   // the divider starts where the words do
        Assert.Equal(line.Margin.Left, line.Margin.Right);   // and ends as far in as they start

        (plain, other, _) = Make(ticked: true);
        Assert.Equal(Visibility.Visible, Column(plain).Visibility);   // the plain entry keeps the column, so the labels line up
        Assert.Equal(Visibility.Visible, Column(other).Visibility);
        Assert.Equal(WordsLeft(other), WordsLeft(plain), 0.5);
    });

    [Fact]
    public void AChoiceTickedButNotTickableByAClickKeepsItsTickAndEveryLabelStaysLinedUpWhenTheTickMoves() => Sta.Run(() =>
    {
        MenuItem first = new() { Header = "First choice", IsChecked = true };   // the current choice: a click does not untick it
        MenuItem second = new() { Header = "Second choice" };
        MenuItem added = new() { Header = "Added later" };
        foreach (MenuItem m in new[] { first, second, added })
        {
            m.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        }
        Menu menu = new() { Items = { first, second } };
        _ = Host(BrandMode.Light, 400, menu);
        static FrameworkElement Column(MenuItem item) => (FrameworkElement)item.Template.FindName("ATickColumn", item);
        static FrameworkElement Tick(MenuItem item) => (FrameworkElement)item.Template.FindName("ATick", item);

        Assert.False(first.IsCheckable);
        Assert.Equal(Visibility.Visible, Column(first).Visibility);
        Assert.Equal(Visibility.Visible, Tick(first).Visibility);
        Assert.True(Tick(first).ActualWidth > 0);   // drawn, not only set: its column is there
        Assert.Equal(Visibility.Visible, Column(second).Visibility);

        first.IsChecked = false;   // the tick moves, one change at a time
        second.IsChecked = true;
        Assert.Equal(Visibility.Visible, Column(first).Visibility);
        Assert.Equal(Visibility.Visible, Column(second).Visibility);
        menu.UpdateLayout();
        Assert.True(Tick(second).ActualWidth > 0);

        menu.Items.Add(added);
        menu.UpdateLayout();
        Assert.Equal(Visibility.Visible, Column(added).Visibility);

        second.IsChecked = false;   // nothing ticked or tickable now: no column anywhere
        foreach (MenuItem m in new[] { first, second, added }) { Assert.Equal(Visibility.Collapsed, Column(m).Visibility); }
    });
}
