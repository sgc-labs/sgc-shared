// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The window's one filled button is one plain shape at every screen scale.</summary>
[Trait("Tier", "Window")]
public sealed class FilledButtonTests
{
    private static Button Made(string style, bool on = true)
    {
        Button button = new() { Content = " ", IsEnabled = on, Margin = new Thickness(8) };
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
        return button;
    }

    /// <summary>From the edge inwards along each corner's diagonal the colour goes from the window's to the fill's and never back.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    public void NoPaleLineRunsInsideItsRoundedCorners(double scale) => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            Button button = Made("Brand.Style.Button.Primary");
            using PartSheet sheet = new(button, mode, 200);
            Looks.Pixels seen = sheet.Draw("filled-button", scale);
            Color fill = sheet.Colour("Brand.Accent");
            Rect at = sheet.Place(button);
            (int left, int top) = ((int)Math.Round(at.Left * scale), (int)Math.Round(at.Top * scale));
            (int right, int bottom) = ((int)Math.Round(at.Right * scale) - 1, (int)Math.Round(at.Bottom * scale) - 1);
            int deep = (int)Math.Ceiling(12 * scale);
            foreach ((int x, int y, int dx, int dy) in new[] { (left, top, 1, 1), (right, top, -1, 1), (left, bottom, 1, -1),
                (right, bottom, -1, -1) })
            {
                for (int across = 0; across < deep; across++)
                {
                    int off = 3 * byte.MaxValue;
                    for (int i = 0; i < deep; i++)
                    {
                        int now = Off(seen.At(x + (dx * (across + i)), y + (dy * i)), fill);
                        Assert.True(now <= off + 2, $"{mode} at {scale}: paler again {i} pixels in, {across} from the corner");
                        off = now;
                    }
                    Assert.Equal(0, off);
                }
            }
        }

        static int Off(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    });

    [Fact]
    public void SwitchedOffItHasAnEdgeAndIsAsBigAsBefore() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            Button on = Made("Brand.Style.Button.Primary"), off = Made("Brand.Style.Button.Primary", on: false);
            using PartSheet sheet = new(new StackPanel { Children = { on, off } }, mode, 200);
            _ = sheet.Draw("filled-button-off", 1.5);
            Assert.Equal(on.RenderSize, off.RenderSize);
            Assert.Equal(new Thickness(0), on.BorderThickness);
            Assert.Equal(new Thickness(1), off.BorderThickness);
        }
    });
}
