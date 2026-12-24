// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A dark band at the top of a page that scrolls reaches the window's edge, scroll bar or not.</summary>
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class ScrolledBandTests
{
    private const double High = 200, Band = 120;

    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];

    private static (Window Window, ScrollViewer Viewer, Border Band, FrameworkElement Page) Show(BrandMode mode, double page)
    {
        Border band = new() { Height = Band };
        band.SetResourceReference(Border.BackgroundProperty, "Brand.Header");
        Border rest = new() { Height = page - Band };
        ScrollViewer viewer = new()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel { Children = { band, rest } }
        };
        viewer.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ScrollViewer");
        ScrolledBand behind = new();
        behind.SetResourceReference(ScrolledBand.FillProperty, "Brand.Header");
        behind.Follow(viewer, band);
        Grid cell = new() { Width = 300, Height = High, Children = { behind, viewer } };
        cell.SetResourceReference(Panel.BackgroundProperty, "Brand.Window");
        Window window = new()
        {
            Content = cell,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false
        };
        BrandTheme.Use(window, mode);
        Looks.ShowOutOfSight(window);
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, on: true); }
        Looks.Settle(window);
        return (window, viewer, band, rest);
    }

    private static Color Colour(Window window, string key) => ((SolidColorBrush)window.FindResource(key)).Color;

    private static ScrollBar Bar(ScrollViewer viewer) => (ScrollBar)viewer.Template.FindName("PART_VerticalScrollBar", viewer);

    /// <summary>The bar's outermost pixels, which the thumb and the track leave free, and those the track alone covers.</summary>
    private static (int Edge, int Middle) Columns(double scale) => ((int)(299 * scale), (int)(294 * scale));

    [Fact]
    public void TheBandReachesTheEdgeBesideTheScrollBarAsItScrollsAway() => Sta.Run(() =>
    {
        foreach (BrandMode mode in Modes)
        {
            (Window window, ScrollViewer viewer, _, _) = Show(mode, page: 1000);
            try
            {
                Assert.Equal(Visibility.Visible, viewer.ComputedVerticalScrollBarVisibility);
                Color header = Colour(window, "Brand.Header"), surface = Colour(window, "Brand.Window");
                foreach (double scrolled in (double[])[0, 50, 119, 300])
                {
                    viewer.ScrollToVerticalOffset(scrolled);
                    Looks.Settle(window);
                    double foot = Math.Max(0, Band - scrolled);
                    foreach (double scale in (double[])[1.0, 1.5])
                    {
                        Looks.LayOutAt(window, scale);
                        BitmapSource picture = Looks.Picture(window, scale, surface);
                        Looks.Pixels pixels = new(picture);
                        (int edge, _) = Columns(scale);
                        int to = (int)(foot * scale), end = (int)(High * scale);
                        if (to > 2) { Assert.Equal(0, pixels.NotBackground(header, edge, 0, edge + 1, to - 1)); }
                        Assert.Equal(0, pixels.NotBackground(surface, edge, to + 1, edge + 1, end));
                    }
                }
            }
            finally { window.Close(); }
        }
    });

    [Fact]
    public void BesideTheBandTheBarHasItsThumbAndNoTrack() => Sta.Run(() =>
    {
        foreach (BrandMode mode in Modes)
        {
            (Window window, ScrollViewer viewer, _, _) = Show(mode, page: 1000);   // the thumb is 40 of 200 high
            try
            {
                viewer.ScrollToVerticalOffset(20);   // the thumb from 4 to 44, the band down to 100
                Looks.Settle(window);
                Color header = Colour(window, "Brand.Header"), surface = Colour(window, "Brand.Window"),
                    thumb = Colour(window, "Brand.BorderControl");
                Looks.Pixels pixels = new(Looks.Picture(window, 1, surface));
                (_, int middle) = Columns(1);
                Assert.Equal(0, pixels.NotBackground(thumb, middle, 15, middle + 1, 35));
                Assert.Equal(0, pixels.NotBackground(header, 288, 60, 300, 98));
                Assert.True(pixels.NotBackground(surface, 288, 110, 300, 190) > 0, $"{mode}: no track on the page");
                // WCAG 1.4.11
                Assert.True(Contrast(thumb, header) >= 3, $"{mode}: the thumb is {Contrast(thumb, header):0.00} on the band");
                viewer.ScrollToVerticalOffset(400);
                Looks.Settle(window);
                Assert.Null(((UIElement)Bar(viewer).Template.FindName("ATrack", Bar(viewer))).Clip);   // the band is gone: a whole track
            }
            finally { window.Close(); }
        }
    });

    [Fact]
    public void ItFollowsABandThatGrowsAndIsNothingToThePerson() => Sta.Run(() =>
    {
        (Window window, ScrollViewer viewer, Border band, FrameworkElement rest) = Show(BrandMode.Light, page: 180);
        try
        {
            Assert.Equal(Visibility.Collapsed, viewer.ComputedVerticalScrollBarVisibility);
            band.Height = 150;   // now the page scrolls
            Looks.Settle(window);
            Assert.Equal(Visibility.Visible, viewer.ComputedVerticalScrollBarVisibility);
            Looks.Pixels pixels = new(Looks.Picture(window, 1, Colour(window, "Brand.Window")));
            Assert.Equal(0, pixels.NotBackground(Colour(window, "Brand.Header"), 299, 0, 300, 149));
            ScrolledBand behind = ((Grid)window.Content).Children.OfType<ScrolledBand>().Single();
            Assert.False(behind.IsHitTestVisible || behind.Focusable);
            Assert.Null(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(behind));
            _ = Assert.Throws<InvalidOperationException>(() => behind.Follow(viewer, rest));
        }
        finally { window.Close(); }
    });

    private static double Contrast(Color a, Color b)
    {
        (double x, double y) = (Light(a), Light(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Light(Color c) => (0.2126 * Part(c.R)) + (0.7152 * Part(c.G)) + (0.0722 * Part(c.B));

    private static double Part(byte value)
    {
        double v = value / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }
}
