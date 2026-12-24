// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// The pictures of a window's client area show the edge Windows draws round it, as the high contrast ones must (sgc-labs/sgc-shared#178):
/// the setup window's black page on a black picture had no edge at all.
/// </summary>
[Trait("Tier", "Window")]
public sealed class WindowEdgeTests
{
    [Theory]
    [InlineData(1.0, 1)]
    [InlineData(1.25, 1)]
    [InlineData(1.5, 2)]
    [InlineData(2.25, 2)]
    public void TheEdgeIsOnePixelAt100PercentAndGrowsWithTheScale(double scale, int pixels) =>
        Assert.Equal(pixels, WindowEdge.Thickness(scale));

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void TheEdgeIsAtTheLeftRightAndBottomAndTheWindowIsUntouched(double scale) => Sta.Run(() =>
    {
        Color page = Colors.Black, rim = Colors.White, mark = Color.FromRgb(0x20, 0x80, 0x40);
        const int width = 40, height = 30;
        DrawingVisual drawn = new();
        using (DrawingContext dc = drawn.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(page), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new SolidColorBrush(mark), null, new Rect(0, 0, 4, 4));
            dc.DrawRectangle(new SolidColorBrush(mark), null, new Rect(width - 4, height - 4, 4, 4));
        }
        RenderTargetBitmap client = new(width, height, 96, 96, PixelFormats.Pbgra32);
        client.Render(drawn);
        client.Freeze();

        int e = WindowEdge.Thickness(scale);
        Looks.Pixels edged = new(WindowEdge.Add(client, rim, scale));
        Assert.Equal(width + (2 * e), edged.Width);
        Assert.Equal(height + e, edged.Height);
        for (int y = 0; y < edged.Height; y++)
        {
            for (int x = 0; x < edged.Width; x++)
            {
                bool onEdge = x < e || x >= edged.Width - e || y >= edged.Height - e;
                Color expected = onEdge ? rim : (x - e < 4 && y < 4) || (x - e >= width - 4 && y >= height - 4) ? mark : page;
                Assert.True(expected == edged.At(x, y), $"({x}, {y}) is {edged.At(x, y)}, not {expected}");
            }
        }
    });

    [Fact]
    public void ThePictureOfNothingIsRefused() => Assert.Throws<ArgumentNullException>(() => WindowEdge.Add(null!, Colors.White, 1));
}
