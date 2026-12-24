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

/// <summary>Draws the tick box and link button (setup's Options) in a real window, in every set at 100% and 150%.
/// Checks that an empty box shows its edge, a ticked one fills with the accent, and both grow with the text.</summary>
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class CheckBoxPictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    private static CheckBox Box(string words, bool ticked, bool enabled = true)
    {
        CheckBox box = new() { Content = words, IsChecked = ticked, IsEnabled = enabled, Margin = new Thickness(0, 0, 0, 8) };
        box.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.CheckBox");
        return box;
    }

    // the text block the style makes for words given as a string
    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? Find<T>(child)) is { } found) { return found; }
        }
        return null;
    }

    [Fact]
    public void TheBoxAndTheLinkShowInEverySetAndScaleAndThePicturesAreWrittenForTheGallery() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            CheckBox empty = Box("Add a desktop shortcut", ticked: false), ticked = Box("Check for new versions", ticked: true),
                off = Box("Not to be changed", ticked: true, enabled: false);
            Button link = new() { Content = "Privacy policy", HorizontalAlignment = HorizontalAlignment.Left };
            link.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Link");
            StackPanel stack = new();
            foreach (UIElement child in new UIElement[] { ticked, empty, off, link }) { _ = stack.Children.Add(child); }
            Border page = new() { Child = stack, Padding = new Thickness(24), Width = 320 };
            page.SetResourceReference(Border.BackgroundProperty, "Brand.Window");
            Window window = new()
            {
                Content = page,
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
                }
                Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
                Color accent = ((SolidColorBrush)window.FindResource("Brand.Accent")).Color;
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);   // the positions read below are then the picture's (sgc-labs/PuddleJumper#229)
                    BitmapSource picture = Looks.Picture(window, scale, back);
                    Looks.Pixels pixels = new(picture);
                    int Drawn(CheckBox box, Color than)
                    {
                        FrameworkElement drawn = (FrameworkElement)box.Template.FindName("ABox", box);
                        Rect at = drawn.TransformToAncestor(page).TransformBounds(new Rect(drawn.RenderSize));
                        return pixels.NotBackground(than, (int)(at.Left * scale), (int)(at.Top * scale),
                            (int)(at.Right * scale), (int)(at.Bottom * scale));
                    }
                    int edge = Drawn(empty, back);
                    Assert.True(edge > 0, $"{mode} at {scale:0.#}: the empty box does not show");
                    // a filled box covers far more of its square than an edge does
                    Assert.True(Drawn(ticked, back) > edge * 2, $"{mode} at {scale:0.#}: the ticked box is not filled");
                    Assert.NotEqual(back, accent);

                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(dir,
                        $"check-box-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                    png.Save(file);
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void TheBoxGrowsWithTheTextAndItsWordsWrap(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        double factor = percent / 100.0;
        CheckBox box = Box("Open Puddle Jumper when I sign in to this computer, every time", ticked: true);
        Border host = new() { Child = box, Width = 240 };
        Window window = new()
        {
            Content = host,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false
        };
        BrandTheme.Use(window, BrandMode.Light);
        Looks.ShowOutOfSight(window);
        try
        {
            FrameworkElement drawn = (FrameworkElement)box.Template.FindName("ABox", box);
            Rect at = drawn.TransformToAncestor(host).TransformBounds(new Rect(drawn.RenderSize));
            Assert.Equal(20 * factor, at.Width, 0.5);
            Assert.True(box.ActualHeight >= 32 * factor - 0.5, $"the row is only {box.ActualHeight}");
            TextBlock words = Assert.IsType<TextBlock>(Find<TextBlock>(box));
            Rect text = words.TransformToAncestor(host).TransformBounds(new Rect(words.RenderSize));
            Assert.True(text.Right <= host.ActualWidth + 0.5, $"the words are cut off: {text}");
            Assert.True(words.ActualHeight > 1.5 * words.FontSize * 1.33, "the words did not wrap");
        }
        finally
        {
            window.Close();
        }
    });
}
