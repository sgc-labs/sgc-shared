// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// A picture of a framed window covers only its client area.
/// Sized to the whole window, it showed a strip of backdrop at the right and bottom.
/// </summary>
[Trait("Tier", "Window")]
public sealed class LooksPictureTests
{
    [Fact]
    public void APictureOfAFramedWindowIsItsContentToTheEdges() => Sta.Run(() =>
    {
        Color fill = Color.FromRgb(0x20, 0x80, 0x40), back = Color.FromRgb(0xF0, 0x00, 0xF0);
        Window window = new()
        {
            Width = 300,
            Height = 200,
            Content = new Border { Background = new SolidColorBrush(fill) },
            ShowInTaskbar = false
        };
        Looks.ShowOutOfSight(window);
        try
        {
            Looks.Pixels pixels = new(Looks.Picture(window, 1, back));
            Assert.True(pixels.Width < 300 && pixels.Height < 200,
                $"the picture is {pixels.Width} x {pixels.Height}: the frame is not in it");
            Assert.Equal(fill, pixels.At(pixels.Width - 1, pixels.Height - 1));
            Assert.Equal(fill, pixels.At(0, 0));
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>
    /// A rounded border drawn at another scale than its window's is solid to its middle when its fill is its own colour
    /// (sgc-labs/PuddleJumper#209): WPF's Border keeps the pen it first drew with, and laid out again without clearing it, a switch that
    /// was on had a faint ring inside its edge. The window is at the machine's own scale,
    /// so the case at the other scale is the one that draws afresh.
    /// </summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void ARoundedBorderInAPictureHasNoRingInsideItsEdge(double picture) => Sta.Run(() =>
    {
        Border pill = new()
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 44,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1.5),
            BorderBrush = Brushes.Black,
            Background = Brushes.Black,
            Margin = new Thickness(10)
        };
        Window window = new()
        {
            Width = 300,
            Height = 200,
            Content = new StackPanel { Background = Brushes.White, Children = { pill } },
            ShowInTaskbar = false,
            UseLayoutRounding = true
        };
        Looks.ShowOutOfSight(window);
        try
        {
            Looks.Pixels pixels = new(Looks.Picture(window, picture, Colors.White));
            int middle = (int)(22 * picture);
            // from the margin, across the left edge, to the middle
            int[] across = [.. Enumerable.Range(0, (int)(32 * picture)).Select(x => (int)pixels.At(x, middle).R)];
            // a seam where the border meets the fill is a shade off black at any scale; the ring a kept pen left was more than half white
            int edge = Array.FindIndex(across, grey => grey < 64);
            Assert.True(edge >= 0, "the pill is not where it was looked for");
            Assert.All(across[edge..], grey => Assert.InRange(grey, 0, 63));
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>
    /// A picture is laid out for the scale it is drawn at (sgc-labs/PuddleJumper#209): a window laid out for 150% and drawn at 100% had
    /// one-unit dividers two pixels thick, and one laid out for 100% and drawn at 150% had them blurred at an edge.
    /// </summary>
    [Theory]
    [InlineData(1.5, 1.0, 1)]
    [InlineData(1.0, 1.5, 2)]
    public void EveryDividerInAPictureIsTheSameThickness(double screen, double picture, int rows) => Sta.Run(() =>
    {
        Color line = Color.FromRgb(0x10, 0x20, 0x30);
        StackPanel stack = new() { Background = Brushes.White };
        foreach (double above in new double[] { 7, 8, 9, 10, 11, 12 })
        {
            _ = stack.Children.Add(new Border
            {
                Height = 1,
                Margin = new Thickness(0, above, 0, 0),
                Background = new SolidColorBrush(line)
            });
        }
        Window window = new() { Width = 300, Height = 200, Content = stack, ShowInTaskbar = false, UseLayoutRounding = true };
        Looks.ShowOutOfSight(window);
        try
        {
            Looks.LayOutAt(window, screen);
            Looks.Pixels pixels = new(Looks.Picture(window, picture, Colors.White));
            List<int> thickness = [];
            for (int y = 0, run = 0; y < pixels.Height; y++)
            {
                Color at = pixels.At(10, y);
                Assert.True(at == line || at == Colors.White, $"row {y} is {at}: a divider's edge is between pixels");
                if (at == line) { run++; }
                else if (run > 0)
                {
                    thickness.Add(run);
                    run = 0;
                }
            }
            Assert.Equal(Enumerable.Repeat(rows, 6), thickness);
            Assert.Null(Looks.OtherScale(window, screen));   // and the window is left as it was
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>
    /// A window laid out for a scale is laid out for it to the last element, whatever the machine's own scale is
    /// (sgc-labs/PuddleJumper#229): a one-unit line is a whole number of that scale's pixels. Set before the window was shown, the scale
    /// reached the window alone, and every test that set it so ran at the machine's.
    /// </summary>
    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(1.5, 4 / 3.0)]
    [InlineData(2.0, 1.0)]
    [InlineData(1.25, 0.8)]
    public void AWindowIsLaidOutForTheScaleToItsLastElement(double scale, double line) => Sta.Run(() =>
    {
        Border inner = new()
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = Brushes.Black,
            VerticalAlignment = VerticalAlignment.Top
        };
        Window window = new()
        {
            Width = 300,
            Height = 200,
            Content = new StackPanel { Children = { inner } },
            ShowInTaskbar = false,
            UseLayoutRounding = true
        };
        _ = Assert.Throws<InvalidOperationException>(() => Looks.LayOutAt(window, scale));   // not shown yet: it would not keep it
        Looks.ShowOutOfSight(window);
        try
        {
            Looks.LayOutAt(window, scale);
            Assert.Null(Looks.OtherScale(window, scale));
            Assert.Equal(scale, VisualTreeHelper.GetDpi(inner).DpiScaleX, 3);
            Assert.Equal(line, inner.ActualHeight, 3);
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>A part hidden until now builds its template during the layout,
    /// and what it builds is at the scale too (sgc-labs/PuddleJumper#229).</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void APartShownForTheFirstTimeIsLaidOutForTheScaleToo(double scale) => Sta.Run(() =>
    {
        Button hidden = new() { Content = "Share", Visibility = Visibility.Collapsed };
        Window window = new()
        {
            Width = 300,
            Height = 200,
            Content = new StackPanel { Children = { hidden } },
            ShowInTaskbar = false,
            UseLayoutRounding = true
        };
        Looks.ShowOutOfSight(window);
        try
        {
            Assert.Equal(0, VisualTreeHelper.GetChildrenCount(hidden));   // nothing built yet
            hidden.Visibility = Visibility.Visible;
            Looks.LayOutAt(window, scale);
            Assert.True(VisualTreeHelper.GetChildrenCount(hidden) > 0);
            Assert.Null(Looks.OtherScale(window, scale));
        }
        finally
        {
            window.Close();
        }
    });
}
