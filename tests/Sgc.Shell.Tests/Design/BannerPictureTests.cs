// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The About banner at the largest text (225%), drawn in a real window as wide as an About window in every set at 100% and 150%. The mark
/// stops growing at one and a half times its token, so the banner leaves the words below it room on a 720-high screen.
/// </summary>
[Trait("Tier", "Window")]
public sealed class BannerPictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    [Fact]
    public void AtTheLargestTextTheBannersMarkStopsAtOneAndAHalfTimesInEverySetAndThePicturesAreWrittenForTheGallery() => Sta.Run(() =>
    {
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;   // set it to look at the pictures: nothing is written otherwise
        using IDisposable text = TextScale.Force(225);
        foreach (BrandMode mode in Modes)
        {
            Viewbox mark = new() { Child = new Ellipse { Width = 10, Height = 10, StrokeThickness = 1.5 } };     // a plain ring: the library holds no app's mark
            ((Ellipse)mark.Child).SetResourceReference(Shape.StrokeProperty, "Brand.HeaderText");
            BrandHeader banner = new() { Title = "Sample App", Mark = mark, Actions = new TextBlock { Text = "Version 1.0.0" } };
            banner.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Banner");
            TextBlock body = new() { Text = "The words under the banner start here.", Margin = new Thickness(28, 16, 28, 28), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            body.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Body");
            StackPanel page = new() { Width = 440 };
            _ = page.Children.Add(banner);
            _ = page.Children.Add(body);
            Window window = new() { Content = page, SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, ShowInTaskbar = false };
            BrandTheme.Use(window, mode);
            window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
            Looks.ShowOutOfSight(window);
            try
            {
                double token = (double)window.FindResource("Brand.Size.Mark.About");
                Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);
                    double drawn = mark.TransformToAncestor(page).TransformBounds(new Rect(mark.RenderSize)).Height;
                    Assert.True(Math.Abs(drawn - (token * 1.5)) < 0.5, $"{mode} at {scale:0.#}: the mark is {drawn:0.#} px, not {token * 1.5:0.#}");
                    Assert.True(banner.ActualHeight < 360, $"{mode} at {scale:0.#}: the banner is {banner.ActualHeight:0} px, half a 720-high screen or more");

                    BitmapSource picture = Looks.Picture(window, scale, back);
                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(System.IO.Path.Combine(dir, $"banner-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}-text225.png"));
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
