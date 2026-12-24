// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Draws the edged button on the dark band in a real window, in every set at 100% and 150%,
/// and checks that its edge shows against the band.
/// </summary>
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class HeaderButtonPictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    /// <summary>
    /// Links side by side on the band sit 8 px apart (sgc-labs/sgc-shared#178): in high contrast each link is boxed, and two with no gap
    /// drew one box edge against the next. The picture is the gallery's for the pair, as the apps' bands place them.
    /// </summary>
    [Fact]
    public void LinksSideBySideOnTheBandAreEightPixelsApartAndTheirBoxesDoNotTouch() => Sta.Run(() =>
    {
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            StackPanel row = new() { Orientation = Orientation.Horizontal };
            Button first = Link("Settings", new Thickness(0, 0, 8, 0)), second = Link("About", new Thickness(0));
            row.Children.Add(first);
            row.Children.Add(second);
            Border band = new() { Child = row, Padding = new Thickness(24) };
            band.SetResourceReference(Border.BackgroundProperty, "Brand.Header");
            Window window = new()
            {
                Content = band,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false
            };
            BrandTheme.Use(window, mode);
            Looks.ShowOutOfSight(window);
            try
            {
                if (mode == BrandMode.HighContrast)
                {
                    ContrastStandIn.Set(window.Resources, on: true);
                    Looks.Settle(window);
                }
                Color back = ((SolidColorBrush)window.FindResource("Brand.Header")).Color;
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);
                    BitmapSource picture = Looks.Picture(window, scale, back);
                    Looks.Pixels pixels = new(picture);
                    Point end = first.TransformToAncestor(band).Transform(new Point(first.ActualWidth, first.ActualHeight / 2)),
                        start = second.TransformToAncestor(band).Transform(new Point(0, second.ActualHeight / 2));
                    Assert.Equal(8, Math.Round(start.X - end.X), 0);
                    int y = (int)(end.Y * scale);
                    Assert.Equal(0,
                        pixels.NotBackground(back, (int)Math.Ceiling(end.X * scale), y - 1, (int)Math.Floor(start.X * scale), y + 1));
                    if (mode == BrandMode.HighContrast)
                    {
                        Assert.True(pixels.NotBackground(back, (int)(end.X * scale) - 3, y - 1, (int)Math.Ceiling(end.X * scale),
                            y + 1) > 0, $"{mode} at {scale:0.#}: the first link has no box on the band");
                    }

                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(dir,
                        $"header-links-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                    png.Save(file);
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    private static Button Link(string words, Thickness margin)
    {
        Button button = new() { Content = words, Margin = margin };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header");
        return button;
    }

    [Theory]
    [InlineData("Brand.Style.Button.Header.Edged", "edged")]
    [InlineData("Brand.Style.Button.Header.Primary", "primary")]
    public void TheEdgeShowsOnTheBandInEverySetAndScaleAndThePicturesAreWrittenForTheGallery(string style, string name) => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            Button button = new() { Content = "Get version 1.2.3", HorizontalAlignment = HorizontalAlignment.Left };
            button.SetResourceReference(FrameworkElement.StyleProperty, style);
            Border band = new() { Child = button, Padding = new Thickness(24), Width = 320 };
            band.SetResourceReference(Border.BackgroundProperty, "Brand.Header");
            Window window = new()
            {
                Content = band,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false
            };
            BrandTheme.Use(window, mode);
            Looks.ShowOutOfSight(window);
            try
            {
                if (mode == BrandMode.HighContrast)
                {
                    // a real contrast theme cannot be switched on from a test:
                    // the stand-in gives the system colour keys "High contrast black"'s colours
                    ContrastStandIn.Set(window.Resources, on: true);
                    Looks.Settle(window);
                    Assert.Equal(Colors.Black, ((SolidColorBrush)window.FindResource("Brand.Header")).Color);
                }
                Color back = ((SolidColorBrush)window.FindResource("Brand.Header")).Color;
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);   // the positions read below are then the picture's (sgc-labs/PuddleJumper#229)
                    BitmapSource picture = Looks.Picture(window, scale, back);
                    Looks.Pixels pixels = new(picture);
                    Point left = button.TransformToAncestor(band).Transform(new Point(0, button.ActualHeight / 2));
                    int x = (int)(left.X * scale), y = (int)(left.Y * scale);
                    Assert.True(pixels.NotBackground(back, x, y - 1, x + 2, y + 1) > 0,
                        $"{mode} at {scale:0.#}: the button has no edge on the band");

                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(dir,
                        $"header-button-{name}-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                    png.Save(file);
                }
            }
            finally
            {
                window.Close();
            }
        }
    });
}
