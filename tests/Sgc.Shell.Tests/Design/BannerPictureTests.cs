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

    [Theory]
    [InlineData(320, 120)]
    [InlineData(420, 240)]
    [InlineData(640, 400)]
    public void ItsStarsReachAcrossTheBandAtEverySize(double width, double height) => Sta.Run(() =>
    {
        BannerStars stars = new() { Fill = Brushes.White };
        stars.Measure(new Size(width, height));
        stars.Arrange(new Rect(0, 0, width, height));
        stars.UpdateLayout();
        Rect drawn = VisualTreeHelper.GetDrawing(stars).Bounds;
        Assert.True(drawn.Left < width * 0.15 && drawn.Right > width * 0.85,
            $"the stars reach from {drawn.Left:0} to {drawn.Right:0} of {width}");
        Assert.True(drawn.Top < height * 0.15 && drawn.Bottom > height * 0.8,
            $"the stars reach from {drawn.Top:0} to {drawn.Bottom:0} of {height}");
        Assert.True(new Rect(0, 0, width, height).Contains(drawn));
    });

    /// <summary>The mark stands in the middle of the upper half, and words go from one gutter (28 of 630) to the other below it.</summary>
    [Fact]
    public void NoStarIsBehindTheMarkOrAWord() =>
        Assert.All(BannerStars.s_stars, s => Assert.True(s.Y < 0.45 ? s.X is < 0.38 or > 0.62 : s.X is < 0.04 or > 0.96, $"{s}"));

    [Fact]
    public void AtTheLargestTextTheBannersMarkStopsAtOneAndAHalfTimesInEverySetAndThePicturesAreWrittenForTheGallery() => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        using IDisposable text = TextScale.Force(225);
        foreach (BrandMode mode in Modes)
        {
            // a plain ring: the library holds no app's mark
            Viewbox mark = new() { Child = new Ellipse { Width = 10, Height = 10, StrokeThickness = 1.5 } };
            ((Ellipse)mark.Child).SetResourceReference(Shape.StrokeProperty, "Brand.HeaderText");
            BrandHeader banner = new() { Title = "Sample App", Mark = mark, Actions = new TextBlock { Text = "Version 1.0.0" } };
            banner.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Banner");
            TextBlock body = new()
            {
                Text = "The words under the banner start here.",
                Margin = new Thickness(28, 16, 28, 28),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            };
            body.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Body");
            StackPanel page = new() { Width = 440 };
            _ = page.Children.Add(banner);
            _ = page.Children.Add(body);
            Window window = new()
            {
                Content = page,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false
            };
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
                    Assert.True(Math.Abs(drawn - (token * 1.5)) < 0.5,
                        $"{mode} at {scale:0.#}: the mark is {drawn:0.#} px, not {token * 1.5:0.#}");
                    Assert.True(banner.ActualHeight < 360,
                        $"{mode} at {scale:0.#}: the banner is {banner.ActualHeight:0} px, half a 720-high screen or more");

                    BitmapSource picture = Looks.Picture(window, scale, back);
                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(System.IO.Path.Join(dir,
                        $"banner-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}-text225.png"));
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
