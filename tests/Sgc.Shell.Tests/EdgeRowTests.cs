// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sgc.Shell.Tests;

/// <summary>The edge row, the panel the apps' bottom rows are made of:
/// one line while everything fits, the rest on the lines below when it does not.</summary>
[Trait("Tier", "Window")]
public sealed class EdgeRowTests
{
    private static Border Piece(double width, double height = 20) =>
        new() { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left };

    private static Rect Place(UIElement e) =>
        new(VisualTreeHelper.GetOffset(e).X, VisualTreeHelper.GetOffset(e).Y, ((FrameworkElement)e).Width, ((FrameworkElement)e).Height);

    private static EdgeRow Row(double width, params UIElement[] children)
    {
        EdgeRow row = new() { Gap = 10 };
        foreach (UIElement c in children) { _ = row.Children.Add(c); }
        row.Measure(new Size(width, double.PositiveInfinity));
        row.Arrange(new Rect(0, 0, width, row.DesiredSize.Height));
        return row;
    }

    [Fact]
    public void InAListOfRowsOneThatDoesNotFitPutsEveryRowOnTwoLinesAndTheyGoBackWhenThereIsRoom() => Sta.Run(() =>
    {
        EdgeRow fits = new() { Gap = 10, Children = { Piece(100), Piece(80) } };
        EdgeRow wide = new() { Gap = 10, Children = { Piece(200), Piece(180) } };
        EdgeRowList list = new() { Children = { fits, wide } };
        // on two lines, the smallest step apart; the first is followed by a row, so it keeps 8 clear below
        foreach ((double width, double row, double step) in new[] { (500.0, 20.0, 0.0), (300.0, 44.0, 8.0), (500.0, 20.0, 0.0) })
        {
            list.Measure(new Size(width, double.PositiveInfinity));
            list.Arrange(new Rect(0, 0, width, list.DesiredSize.Height));
            Assert.Equal(row + step, fits.DesiredSize.Height);
            Assert.Equal(row, wide.DesiredSize.Height);   // the last row keeps nothing below
        }
    });

    [Fact]
    public void InAListOnTwoLinesTheNextNameIsTwiceAsFarFromAValueAsItsOwnValueIsFromItsName() => Sta.Run(() =>
    {
        Border name = Piece(100), value = Piece(80), nextName = Piece(200), nextValue = Piece(180);
        EdgeRowList list = new() { Children = { new EdgeRow { Gap = 10, Children = { name, value } },
            new EdgeRow { Gap = 10, Children = { nextName, nextValue } } } };
        list.Measure(new Size(300, double.PositiveInfinity));
        list.Arrange(new Rect(0, 0, 300, list.DesiredSize.Height));
        double within = Place(value).Y - (Place(name).Y + 20);   // from the name down to its value
        // from one value down to the next name
        double between = ((EdgeRow)list.Children[1]).TranslatePoint(default,
            list).Y - (((EdgeRow)list.Children[0]).TranslatePoint(default, list).Y + 44);
        Assert.Equal(4, within);
        Assert.Equal(8, between);
        list.Measure(new Size(500, double.PositiveInfinity));
        list.Arrange(new Rect(0, 0, 500, list.DesiredSize.Height));
        Assert.Equal(40, list.DesiredSize.Height);   // on one line each, the rows stand as the app spaced them
    });

    [Fact]
    public void InAListOnTwoLinesEachValueSitsUnderItsName() => Sta.Run(() =>
    {
        Border name = Piece(100), value = Piece(80);
        Border wideName = Piece(200), wideValue = Piece(180);
        EdgeRow fits = new() { Gap = 10, Children = { name, value } };
        EdgeRow wide = new() { Gap = 10, Children = { wideName, wideValue } };
        EdgeRowList list = new() { Children = { fits, wide } };
        list.Measure(new Size(300, double.PositiveInfinity));
        list.Arrange(new Rect(0, 0, 300, list.DesiredSize.Height));
        Assert.Equal(new Rect(0, 24, 80, 20), Place(value));   // 4 below its name, not the row's gap of 10
        Assert.Equal(new Rect(0, 24, 180, 20), Place(wideValue));
        list.Measure(new Size(500, double.PositiveInfinity));
        list.Arrange(new Rect(0, 0, 500, list.DesiredSize.Height));
        Assert.Equal(new Rect(500 - 80, 0, 80, 20), Place(value));   // on one line again: at the end
    });

    [Fact]
    public void LongWordsAloneInAListLeaveTheOtherRowsOnOneLine() => Sta.Run(() =>
    {
        TextBlock words = new() { Text = string.Join(' ', Enumerable.Repeat("word", 60)), TextWrapping = TextWrapping.Wrap };
        EdgeRow alone = new() { Gap = 10, Children = { words } };
        EdgeRow fits = new() { Gap = 10, Children = { Piece(100), Piece(80) } };
        EdgeRowList list = new() { Children = { alone, fits } };
        list.Measure(new Size(300, double.PositiveInfinity));
        list.Arrange(new Rect(0, 0, 300, list.DesiredSize.Height));
        Assert.Equal(20, fits.DesiredSize.Height);
        Assert.True(words.ActualWidth <= 300, $"the words are {words.ActualWidth} wide in a list of 300");
    });

    [Fact]
    public void ALineOfWordsAloneWrapsAtTheEdge() => Sta.Run(() =>
    {
        TextBlock words = new() { Text = string.Join(' ', Enumerable.Repeat("word", 30)), TextWrapping = TextWrapping.Wrap };
        Button hidden = new() { Visibility = Visibility.Collapsed };
        EdgeRow row = new() { Children = { words, hidden } };
        row.Measure(new Size(200, double.PositiveInfinity));
        row.Arrange(new Rect(0, 0, 200, row.DesiredSize.Height));
        Assert.True(words.ActualWidth <= 200, $"the words are {words.ActualWidth} wide in a row of 200");
        Assert.True(words.ActualHeight > 2 * words.FontSize, $"the words did not wrap: {words.ActualHeight} high");
    });

    [Fact]
    public void TheEdgeRowKeepsOneLineWhileEverythingFitsWithTheFirstAtTheStartAndTheRestAtTheEnd() => Sta.Run(() =>
    {
        Border a = Piece(100), b = Piece(80), c = Piece(60);
        EdgeRow row = Row(400, a, b, c);
        Assert.Equal(20, row.DesiredSize.Height);
        Assert.Equal(new Rect(0, 0, 100, 20), Place(a));
        Assert.Equal(new Rect(400 - 60, 0, 60, 20), Place(c));
        Assert.Equal(new Rect(400 - 60 - 10 - 80, 0, 80, 20), Place(b));
    });

    [Fact]
    public void TheEdgeRowPutsTheRestOnTheLinesBelowWhenTheyDoNotFitAndWrapsThemAtTheEnd() => Sta.Run(() =>
    {
        Border a = Piece(150), b = Piece(150), c = Piece(150);
        // 150 + 10 + 150 + 10 + 150 does not fit in 300, nor do the two buttons side by side with the first
        EdgeRow row = Row(300, a, b, c);
        Assert.Equal(new Rect(0, 0, 150, 20), Place(a));
        Assert.Equal(new Rect(150, 30, 150, 20), Place(b));   // 150 + 10 + 150 = 310 does not fit: one each, at the end
        Assert.Equal(new Rect(150, 60, 150, 20), Place(c));
        Assert.Equal(80, row.DesiredSize.Height);
        Border d = Piece(100), e = Piece(100), f = Piece(100);
        _ = Row(300, d, e, f);   // two buttons of 100 fit beside each other below the first, which does not fit beside them
        Assert.Equal(new Rect(0, 0, 100, 20), Place(d));
        Assert.Equal(new Rect(300 - 100 - 10 - 100, 30, 100, 20), Place(e));
        Assert.Equal(new Rect(300 - 100, 30, 100, 20), Place(f));
    });

    [Fact]
    public void ChildrenOfDifferentHeightsAreCentredOnTheirLine() => Sta.Run(() =>
    {
        // a band's name beside smaller links, or a footer's note beside taller buttons: none sits low
        Border a = Piece(100, 40), b = Piece(80, 20), c = Piece(60, 30);
        EdgeRow row = Row(400, a, b, c);
        Assert.Equal(40, row.DesiredSize.Height);
        Assert.Equal(new Rect(0, 0, 100, 40), Place(a));
        Assert.Equal(new Rect(400 - 60 - 10 - 80, 10, 80, 20), Place(b));
        Assert.Equal(new Rect(400 - 60, 5, 60, 30), Place(c));
        Border d = Piece(150, 20), e = Piece(100, 36), f = Piece(100, 20);
        _ = Row(300, d, e, f);   // the buttons below the first: centred on their own line
        Assert.Equal(new Rect(300 - 100 - 10 - 100, 30, 100, 36), Place(e));
        Assert.Equal(new Rect(300 - 100, 38, 100, 20), Place(f));
    });

    [Fact]
    public void ACollapsedChildTakesNoRoomAndNoGap() => Sta.Run(() =>
    {
        Border a = Piece(100), hidden = Piece(300), c = Piece(60);
        hidden.Visibility = Visibility.Collapsed;
        EdgeRow row = Row(200, a, hidden, c);   // 100 + 10 + 60 fits; with the hidden one it would not
        Assert.Equal(20, row.DesiredSize.Height);
        Assert.Equal(new Rect(200 - 60, 0, 60, 20), Place(c));
    });

    [Fact]
    public void AnEdgeRowWithNothingToShowIsNothing() => Sta.Run(() =>
    {
        EdgeRow row = Row(200, new Border { Visibility = Visibility.Collapsed });
        Assert.Equal(new Size(0, 0), row.DesiredSize);
    });
}
