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
/// Draws a list of names and values in a real window in every mode at 100% and 150%, wide and narrow.
/// Narrow, every value goes under its name at the start; wide, each sits at the end of its line.
/// </summary>
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class RowListPictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];
    private static readonly (string Name, string Value)[] Rows =
    [
        ("November 2026", "52 connections, 3.48 GB data used"),
        ("October 2026", "1,284 connections, 12.9 GB data used"),
        ("15 Sep to 30 Sep 2026", "218 connections, 940 MB data used"),
    ];

    private static (Window Window, List<TextBlock> Names, List<TextBlock> Values) Build(BrandMode mode, double width)
    {
        EdgeRowList list = new() { Width = width };
        List<TextBlock> names = [], values = [];
        foreach ((string name, string value) in Rows)
        {
            TextBlock n = new() { Text = name };
            n.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Body");
            TextBlock v = new() { Text = value };
            v.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Secondary");
            names.Add(n);
            values.Add(v);
            _ = list.Children.Add(new EdgeRow { Gap = 8, Margin = new Thickness(0, 0, 0, 8), Children = { n, v } });
        }
        Window window = new()
        {
            Content = new Border { Padding = new Thickness(24), Child = list },
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false
        };
        BrandTheme.Use(window, mode);
        window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
        return (window, names, values);
    }

    [Fact]
    public void NarrowValuesSitUnderTheirNamesAndThePicturesAreWritten() => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            foreach ((string label, double width) in new[] { ("wide", 420.0), ("narrow", 240.0) })
            {
                (Window window, List<TextBlock> names, List<TextBlock> values) = Build(mode, width);
                Looks.ShowOutOfSight(window);
                try
                {
                    for (int i = 0; i < values.Count; i++)
                    {
                        Point name = names[i].TranslatePoint(new Point(0, 0), window);
                        Point value = values[i].TranslatePoint(new Point(0, 0), window);
                        if (label == "narrow")
                        {
                            Assert.Equal(name.X, value.X, 1);
                            Assert.True(value.Y >= name.Y + names[i].ActualHeight, $"{mode}: {Rows[i].Value} is not under its name");
                        }
                        else
                        {
                            // centred on one line
                            Assert.Equal(name.Y + (names[i].ActualHeight / 2), value.Y + (values[i].ActualHeight / 2), 1);
                            Assert.Equal(24 + width, value.X + values[i].ActualWidth, 1);   // at the end of its line
                        }
                    }

                    if (dir is null) { continue; }
                    Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
                    foreach (double scale in Scales)
                    {
                        Looks.LayOutAt(window, scale);
                        BitmapSource picture = Looks.Picture(window, scale, back);
                        PngBitmapEncoder png = new();
                        png.Frames.Add(BitmapFrame.Create(picture));
                        using FileStream file = File.Create(Path.Combine(dir,
                            $"row-list-{label}-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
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

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void At225PercentEveryValueIsUnderItsNameAndTheNextNameIsFartherAwayThanItsOwnValue(BrandMode mode) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            (Window window, List<TextBlock> names, List<TextBlock> values) = Build(mode, 340);
            Looks.ShowOutOfSight(window);
            try
            {
                Looks.Settle(window);
                for (int i = 0; i < values.Count; i++)
                {
                    Point name = names[i].TranslatePoint(new Point(0, 0), window);
                    Point value = values[i].TranslatePoint(new Point(0, 0), window);
                    Assert.Equal(name.X, value.X, 1);
                    double within = value.Y - (name.Y + names[i].ActualHeight);   // the name's foot to its value
                    Assert.True(within >= 0, $"{mode}: {Rows[i].Value} overlaps its name");
                    Assert.True(value.X + values[i].ActualWidth <= 24 + 340 + 0.5, $"{mode}: {Rows[i].Value} runs past the list");
                    if (i == values.Count - 1) { continue; }
                    Point next = names[i + 1].TranslatePoint(new Point(0, 0), window);
                    double between = next.Y - (value.Y + values[i].ActualHeight);   // a value's foot to the next name
                    Assert.True(between >= within + 8 - 0.5,
                        $"{mode}: the next month is {between} below {Rows[i].Value}, its own value {within} below its name");
                }
            }
            finally { window.Close(); }
        }
    });
}
