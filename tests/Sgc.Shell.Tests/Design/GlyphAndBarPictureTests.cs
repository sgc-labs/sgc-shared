// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The family's drawn glyphs, its thin bars and the history chart and calendar on one page, in every set, at 100%, 150% and 225% text and
/// at 100% and 150% display scale, with the pictures written for the gallery (sgc-shared#147).
/// </summary>
[Trait("Tier", "Window")]
public sealed class GlyphAndBarPictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly int[] TextSizes = [100, 150, 225];
    private static readonly double[] Scales = [1.0, 1.5];
    private static readonly DateTime Now = new(2026, 11, 20, 12, 0, 0);

    private static Dictionary<string, double[]> Days() => new()
    {
        ["2026-11-20"] = [10e9, 2e9, 0, 0, 0, 0],
        ["2026-11-14"] = [5e9, 0, 0, 0, 0, 0],
        ["2026-11-03"] = [3.8e9, 0.4e9, 0, 0, 0, 0],
        ["2026-10-31"] = [40e9, 0, 30e9, 0, 0, 0],
        ["2026-10-15"] = [20e9, 0, 0, 0, 0, 0],
        ["2026-03-01"] = [1e9, 0, 0, 0, 0, 0],
    };

    private static T Styled<T>(T element, string style) where T : FrameworkElement
    {
        element.SetResourceReference(FrameworkElement.StyleProperty, style);
        return element;
    }

    private static Window Page(BrandMode mode)
    {
        WrapPanel glyphs = new() { Margin = new Thickness(0, 0, 0, 12) };
        _ = glyphs.Children.Add(Styled(new ToggleButton(), "Brand.Style.InfoGlyph"));
        _ = glyphs.Children.Add(Styled(new ToggleButton { IsChecked = true }, "Brand.Style.InfoGlyph"));
        _ = glyphs.Children.Add(Styled(new CheckBox { Content = "Ticked", IsChecked = true, VerticalAlignment = VerticalAlignment.Center },
            "Brand.Style.CheckBox"));

        Menu menu = new() { Margin = new Thickness(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Left };
        _ = menu.Items.Add(Styled(new MenuItem { Header = "Ticked entry", IsCheckable = true, IsChecked = true }, "Brand.Style.MenuItem"));
        _ = menu.Items.Add(Styled(new MenuItem { Header = "Plain entry" }, "Brand.Style.MenuItem"));
        MenuItem marked = Styled(new MenuItem { Header = "Marked entry" }, "Brand.Style.MenuItem");
        Tree.Mark(marked);
        _ = menu.Items.Add(marked);
        menu.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel)));
        // a context menu's surface; the menu itself opens in a popup, which a picture cannot hold
        menu.SetResourceReference(Control.BackgroundProperty, "Brand.Card");

        ProgressBar bar = Styled(new ProgressBar
        {
            Value = 0.6,
            Width = 240,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 12)
        }, "Brand.Style.ProgressBar");

        TextBlock lines = Styled(new TextBlock { Text = string.Join("\n", Enumerable.Range(1, 40).Select(n => $"Line {n}")) },
            "Brand.Style.Text.Body");
        ScrollViewer scroll = Styled(new ScrollViewer
        {
            Content = lines,
            Height = 64,
            Width = 240,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 12)
        }, "Brand.Style.ScrollViewer");

        MonthChartView chart = new()
        {
            Width = 420,
            Height = 150,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 12)
        };
        chart.SetResourceReference(MonthChartView.ForegroundProperty, "Brand.Text");
        chart.Show(MonthChart.Build(Days(), true, Now, 50, 1));

        CalendarView calendar = new()
        {
            Today = DateOnly.FromDateTime(Now),
            Earliest = new DateOnly(2026, 3, 1),
            Source = (y,
                m) => CalendarMonth.Build(Days(), [], y, m, DateOnly.FromDateTime(Now),
                    CultureInfo.GetCultureInfo("en-GB"), TimeZoneInfo.Utc),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        calendar.SetResourceReference(Control.ForegroundProperty, "Brand.Text");
        calendar.Show(2026, 11);

        StackPanel page = new() { Margin = new Thickness(24) };
        foreach (UIElement child in new UIElement[] { glyphs, menu, bar, scroll, chart, calendar }) { _ = page.Children.Add(child); }
        Window window = new()
        {
            Content = page,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false
        };
        BrandTheme.Use(window, mode);
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, on: true); }
        window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
        return window;
    }

    [Fact]
    public void TheGlyphsBarsAndChartsAreDrawnInEverySetAndTextSizeAndThePicturesAreWritten() => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (int text in TextSizes)
        {
            using IDisposable size = TextScale.Force(text);
            foreach (BrandMode mode in Modes)
            {
                using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
                Window window = Page(mode);
                Looks.ShowOutOfSight(window);
                try
                {
                    Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
                    foreach (double scale in Scales)
                    {
                        Looks.LayOutAt(window, scale);
                        BitmapSource picture = Looks.Picture(window, scale, back);
                        Looks.Pixels pixels = new(picture);
                        Assert.True(pixels.NotBackground(back, 0, 0, picture.PixelWidth - 1, picture.PixelHeight - 1) > 0,
                            $"{mode} at {text}% text, {scale:0.#}: nothing is drawn");
                        if (dir is null) { continue; }
                        PngBitmapEncoder png = new();
                        png.Frames.Add(BitmapFrame.Create(picture));
                        using FileStream file = File.Create(Path.Combine(dir,
                            $"glyphs-bars-charts-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}-text{text}.png"));
                        png.Save(file);
                    }
                }
                finally
                {
                    window.Close();
                }
            }
        }
    });
}
