// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The status hero's four states and its checking ring side by side, drawn in a real window in every set at 100% and 150%. The picture is
/// checked as well as written: the checking emblem's middle is the bare disc, with no state shape in it, while each state's is not.
/// </summary>
[Trait("Tier", "Window")]
public sealed class HeroPictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    private static readonly (SummaryLevel Level, bool Checking, string Headline)[] Heroes =
    [
        (SummaryLevel.Good, false, "Working"),
        (SummaryLevel.Paused, false, "Paused"),
        (SummaryLevel.Warning, false, "Warning"),
        (SummaryLevel.Problem, false, "Problem"),
        (SummaryLevel.Paused, true, "Checking…"),
    ];

    [Fact]
    public void TheCheckingRingHasNoShapeInItInEverySetAndScaleAndThePicturesAreWrittenForTheGallery() => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            StackPanel row = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(24) };
            List<StatusHero> heroes = [];
            foreach ((SummaryLevel level, bool checking, string headline) in Heroes)
            {
                StatusHero hero = new() { Level = level, Checking = checking, Headline = headline, Width = 176 };
                hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
                heroes.Add(hero);
                _ = row.Children.Add(hero);
            }
            Window window = new()
            {
                Content = row,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false
            };
            BrandTheme.Use(window, mode);
            window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
            Looks.ShowOutOfSight(window);
            try
            {
                Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
                Color disc = ((SolidColorBrush)window.FindResource("Brand.Card")).Color;
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);   // the positions read below are then the picture's (sgc-labs/PuddleJumper#229)
                    BitmapSource picture = Looks.Picture(window, scale, back);
                    Looks.Pixels pixels = new(picture);
                    foreach (StatusHero hero in heroes)
                    {
                        FrameworkElement emblem = (FrameworkElement)hero.Template.FindName("AEmblem", hero);
                        Point middle = emblem.TransformToAncestor(row)
                            .Transform(new Point(emblem.ActualWidth / 2, emblem.ActualHeight / 2));
                        int x = (int)((middle.X + row.Margin.Left) * scale), y = (int)((middle.Y + row.Margin.Top) * scale);
                        // the 32 px middle of the disc, where a state's 30 px shape sits
                        int half = (int)(16 * scale);
                        int marked = pixels.NotBackground(disc, x - half, y - half, x + half, y + half);
                        if (hero.Checking) { Assert.True(marked == 0, $"{mode} at {scale:0.#}: the checking emblem has a shape in it"); }
                        else { Assert.True(marked > 0, $"{mode} at {scale:0.#}: the {hero.Level} emblem shows no shape"); }
                    }

                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(dir,
                        $"hero-checking-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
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
