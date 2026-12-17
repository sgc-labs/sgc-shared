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
/// The edged button on the dark band (sgc-labs/PuddleJumper#111), drawn in a real window in every set at 100% and 150%. The pictures are checked as well as
/// written: the button's edge shows against the band.
/// </summary>
[Trait("Screen", "Size")]
public sealed class HeaderButtonPictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    [Fact]
    public void TheEdgeShowsOnTheBandInEverySetAndScaleAndThePicturesAreWrittenForTheGallery() => Sta.Run(() =>
    {
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;   // set it to look at the pictures: nothing is written otherwise
        foreach (BrandMode mode in Modes)
        {
            Button button = new() { Content = "Get version 1.2.3", HorizontalAlignment = HorizontalAlignment.Left };
            button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header.Edged");
            Border band = new() { Child = button, Padding = new Thickness(24), Width = 320 };
            band.SetResourceReference(Border.BackgroundProperty, "Brand.Header");
            Window window = new() { Content = band, SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, ShowInTaskbar = false };
            BrandTheme.Use(window, mode);
            Looks.ShowOutOfSight(window);
            try
            {
                if (mode == BrandMode.HighContrast)
                {
                    // a real contrast theme cannot be switched on from a test: the stand-in gives the system colour keys "High contrast black"'s colours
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
                    Assert.True(pixels.NotBackground(back, x, y - 1, x + 2, y + 1) > 0, $"{mode} at {scale:0.#}: the button has no edge on the band");

                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(dir, $"header-button-edged-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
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
