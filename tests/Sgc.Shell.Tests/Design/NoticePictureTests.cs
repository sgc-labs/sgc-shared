// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Draws the notice and state mark in a real window in every mode at 100% and 150%.
/// Checks that the ring mark is hollow and the others filled,
/// and that neither control takes keyboard focus or adds its own content for a screen reader.
/// </summary>
[Trait("Tier", "Window")]
public sealed class NoticePictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];
    private static readonly SummaryLevel[] Levels = [SummaryLevel.Problem, SummaryLevel.Paused, SummaryLevel.Good, SummaryLevel.Warning];

    private static (Window Window, StackPanel Root, ContentControl Notice, List<StateMark> Marks) Build(BrandMode mode)
    {
        TextBlock line = new()
        {
            Text = "A newer version is ready.",
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        line.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Body");
        Button button = new() { Content = "Update" };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Secondary");
        EdgeRow row = new() { Gap = 12 };
        _ = row.Children.Add(line);
        _ = row.Children.Add(button);
        ContentControl notice = new() { Content = row };
        notice.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Notice");

        StackPanel root = new() { Margin = new Thickness(24), Width = 440 };
        _ = root.Children.Add(notice);
        List<StateMark> marks = [];
        foreach (SummaryLevel level in Levels)
        {
            StateMark mark = new() { Level = level, Margin = new Thickness(0, 3, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            mark.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.StateMark");
            marks.Add(mark);
            TextBlock words = new() { Text = level.ToString(), TextWrapping = TextWrapping.Wrap };
            words.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Body");
            DockPanel said = new() { Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(mark, Dock.Left);
            _ = said.Children.Add(mark);
            _ = said.Children.Add(words);
            _ = root.Children.Add(said);
        }
        Window window = new()
        {
            Content = root,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false
        };
        BrandTheme.Use(window, mode);
        window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
        return (window, root, notice, marks);
    }

    [Fact]
    public void EachMarkShowsItsShapeInEverySetAndScaleAndThePicturesAreWrittenForTheGallery() => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            (Window window, StackPanel root, ContentControl notice, List<StateMark> marks) = Build(mode);
            Looks.ShowOutOfSight(window);
            try
            {
                Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
                Assert.Equal(18, marks[0].ActualWidth, 3);
                Assert.Equal(18, marks[0].ActualHeight, 3);
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);   // the positions read below are then the picture's (sgc-labs/PuddleJumper#229)
                    BitmapSource picture = Looks.Picture(window, scale, back);
                    Looks.Pixels pixels = new(picture);
                    foreach (StateMark mark in marks)
                    {
                        Point at = mark.TransformToAncestor(root).Transform(new Point(9, 10));
                        int x = (int)((at.X + root.Margin.Left) * scale), y = (int)((at.Y + root.Margin.Top) * scale);
                        int middle = pixels.NotBackground(back, x - 1, y - 1, x + 1, y + 1);
                        if (mark.Level == SummaryLevel.Paused)
                        {
                            Assert.True(middle == 0, $"{mode} at {scale:0.#}: the ring is not hollow");
                        }
                        else { Assert.True(middle > 0, $"{mode} at {scale:0.#}: the {mark.Level} mark shows no shape"); }
                        // where the ring's line runs, inside the diamond and the disc
                        Point edge = mark.TransformToAncestor(root).Transform(new Point(2.5, 9));
                        int ex = (int)((edge.X + root.Margin.Left) * scale), ey = (int)((edge.Y + root.Margin.Top) * scale);
                        if (mark.Level != SummaryLevel.Warning)
                        {
                            Assert.True(pixels.NotBackground(back, ex - 1, ey - 1, ex + 1, ey + 1) > 0,
                                $"{mode} at {scale:0.#}: the {mark.Level} mark has no edge");
                        }
                    }

                    // the notice is a box in the window: its frame is drawn where it starts
                    Point corner = notice.TransformToAncestor(root).Transform(new Point(0, notice.ActualHeight / 2));
                    int cx = (int)((corner.X + root.Margin.Left) * scale), cy = (int)((corner.Y + root.Margin.Top) * scale);
                    Assert.True(pixels.NotBackground(back, cx, cy - 1, cx + 2, cy + 1) > 0,
                        $"{mode} at {scale:0.#}: the notice has no frame");

                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(dir,
                        $"notice-and-marks-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                    png.Save(file);
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    [Fact]
    public void OnTheDarkBandEachMarkTakesItsOnHeaderColourAndStandsOutFromTheBandInEverySet() => Sta.Run(() =>
    {
        // the band is dark in light and dark alike, so the light set's state colours are too faint on it (WCAG 2.2, 1.4.11: 3 to 1);
        // drawn, not only the tokens: the colour at the middle of each shape, and on the ring's line
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            StackPanel row = new() { Orientation = Orientation.Horizontal };
            List<StateMark> marks = [];
            foreach (SummaryLevel level in Levels)
            {
                StateMark mark = new() { Level = level, OnHeader = true, Margin = new Thickness(0, 0, 12, 0) };
                mark.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.StateMark");
                marks.Add(mark);
                _ = row.Children.Add(mark);
            }
            Border band = new() { Padding = new Thickness(16), Child = row };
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
                Color header = ((SolidColorBrush)window.FindResource("Brand.Header")).Color;
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);
                    BitmapSource picture = Looks.Picture(window, scale, header);
                    Looks.Pixels pixels = new(picture);
                    foreach (StateMark mark in marks)
                    {
                        Color token = ((SolidColorBrush)window.FindResource($"Brand.{mark.Level}OnHeader")).Color;
                        Point at = mark.TransformToAncestor(band)
                            .Transform(mark.Level == SummaryLevel.Paused ? new Point(2.5, 9) : new Point(9, 11));
                        Color drawn = pixels.At((int)(at.X * scale), (int)(at.Y * scale));
                        Assert.True(drawn == token,
                            $"{mode} at {scale:0.#}: the {mark.Level} mark is drawn in {drawn}, not Brand.{mark.Level}OnHeader {token}");
                        double ratio = Looks.Ratio(drawn, header);
                        Assert.True(ratio >= BrandContrast.Shape,
                            $"{mode} at {scale:0.#}: the {mark.Level} mark on the band is {ratio:0.00} to 1");
                    }
                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(dir,
                        $"marks-on-header-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                    png.Save(file);
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    [Fact]
    public void NeitherTakesTheKeyboardNorSaysAnythingOfItsOwnToAScreenReader() => Sta.Run(() =>
    {
        (Window window, _, ContentControl notice, List<StateMark> marks) = Build(BrandMode.Light);
        Looks.ShowOutOfSight(window);
        try
        {
            List<IInputElement> stops = Looks.TabStops(window);
            Assert.DoesNotContain(notice, stops);
            Assert.All(marks, m => Assert.DoesNotContain(m, stops));
            Assert.Single(stops, s => s is Button);                     // the notice's button is still reached
            Assert.All(marks, m => Assert.Null(UIElementAutomationPeer.CreatePeerForElement(m)));   // the words beside it say the state
            List<AutomationPeer> view = Looks.ControlView(window);
            Assert.Contains(view, p => p.GetName() == "A newer version is ready.");   // what is inside the notice is still found
            Assert.Contains(view, p => p.GetName() == "Update");
            Assert.Equal(SummaryLevel.Paused, new StateMark().Level);   // a ring unless told otherwise
            Assert.False(new StateMark().OnHeader);                     // on the window or a card unless told otherwise
        }
        finally
        {
            window.Close();
        }
    });
}
