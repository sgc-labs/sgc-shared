// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sgc.Shell.Tests;

/// <summary>The button row, a footer's buttons: one line at the end while they fit;
/// when they do not, more lines, each at the end, as far apart as the buttons.</summary>
[Trait("Tier", "Window")]
public sealed class ButtonRowTests
{
    private static Border Piece(double width, double height = 20) =>
        new() { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left };

    private static Rect Place(UIElement e) =>
        new(VisualTreeHelper.GetOffset(e).X, VisualTreeHelper.GetOffset(e).Y, ((FrameworkElement)e).Width, ((FrameworkElement)e).Height);

    private static ButtonRow Row(double width, params UIElement[] children)
    {
        ButtonRow row = new() { Gap = 8 };
        foreach (UIElement c in children) { _ = row.Children.Add(c); }
        row.Measure(new Size(width, double.PositiveInfinity));
        row.Arrange(new Rect(0, 0, width, row.DesiredSize.Height));
        return row;
    }

    [Fact]
    public void WhileTheyFitTheButtonsAreOneLineAtTheEndInTheirOrder() => Sta.Run(() =>
    {
        Border a = Piece(100), b = Piece(80), c = Piece(60);
        ButtonRow row = Row(400, a, b, c);
        Assert.Equal(20, row.DesiredSize.Height);
        Assert.Equal(new Rect(400 - 60, 0, 60, 20), Place(c));              // the last, the primary one, rightmost
        Assert.Equal(new Rect(400 - 60 - 8 - 80, 0, 80, 20), Place(b));
        Assert.Equal(new Rect(400 - 60 - 8 - 80 - 8 - 100, 0, 100, 20), Place(a));
    });

    [Fact]
    public void WhenTheyDoNotFitTheyWrapEachLineAtTheEndAndTheLinesAreAsFarApartAsTheButtons() => Sta.Run(() =>
    {
        Border a = Piece(150), b = Piece(150), c = Piece(150);
        ButtonRow row = Row(320, a, b, c);   // 150 + 8 + 150 fits in 320, a third does not
        Assert.Equal(20 + 8 + 20, row.DesiredSize.Height);
        Assert.Equal(new Rect(320 - 150 - 8 - 150, 0, 150, 20), Place(a));
        Assert.Equal(new Rect(320 - 150, 0, 150, 20), Place(b));
        Assert.Equal(new Rect(320 - 150, 28, 150, 20), Place(c));          // the next line, at the end, 8 below: never touching
    });

    [Fact]
    public void CentredPutsEachLineInTheMiddle() => Sta.Run(() =>
    {
        Border a = Piece(150), b = Piece(150), c = Piece(150);
        ButtonRow row = new() { Gap = 8, Centred = true };
        foreach (UIElement e in new[] { a, b, c }) { _ = row.Children.Add(e); }
        row.Measure(new Size(320, double.PositiveInfinity));
        row.Arrange(new Rect(0, 0, 320, row.DesiredSize.Height));
        Assert.Equal(new Rect(6, 0, 150, 20), Place(a));
        Assert.Equal(new Rect(6 + 150 + 8, 0, 150, 20), Place(b));
        Assert.Equal(new Rect(85, 28, 150, 20), Place(c));
        row.ClosedUp = true;
        row.Measure(new Size(320, double.PositiveInfinity));
        row.Arrange(new Rect(0, 0, 320, row.DesiredSize.Height));
        Assert.Equal(new Rect(85, 20, 150, 20), Place(c));
        Assert.Equal(40, row.DesiredSize.Height);
    });

    [Fact]
    public void ACollapsedButtonTakesNoRoomAndNoGap() => Sta.Run(() =>
    {
        Border a = Piece(100), b = Piece(80), c = Piece(60);
        b.Visibility = Visibility.Collapsed;
        ButtonRow row = Row(400, a, b, c);
        Assert.Equal(new Rect(400 - 60, 0, 60, 20), Place(c));
        Assert.Equal(new Rect(400 - 60 - 8 - 100, 0, 100, 20), Place(a));
        Assert.Equal(100 + 8 + 60, row.DesiredSize.Width);
    });

    [Fact]
    public void ButtonsOfDifferentHeightsAreCentredOnTheirLine() => Sta.Run(() =>
    {
        Border tall = Piece(100, 40), short_ = Piece(80, 20);
        ButtonRow row = Row(400, tall, short_);
        Assert.Equal(40, row.DesiredSize.Height);
        Assert.Equal(10, Place(short_).Y);
    });
}
