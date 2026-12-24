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
/// The family's text box puts its padding round the text once. WPF hands a text box's Padding to the ScrollViewer that holds its
/// text (<c>TextBoxBase.OnScrollViewerPropertyChanged</c>), and both the built-in ScrollViewer template and the Fluent theme's put it round
/// their content, so the box's own template must not add it again: when it did, a 64 px number box left 12 px for its text and "100" was
/// drawn as "10". Measured in a real window, in the classic theme and in the Fluent one the apps turn on with <c>ThemeMode</c>.
/// </summary>
[Trait("Tier", "Window")]
public sealed class TextBoxPaddingTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    public static TheoryData<bool, string> Cases()
    {
        TheoryData<bool, string> cases = [];
        foreach (bool fluent in new[] { false, true })
        {
            foreach (string text in new[] { "1", "100", "9999" }) { cases.Add(fluent, text); }
        }
        return cases;
    }

    /// <summary>A window holding one number box of the family's style per text, as an app's settings put them:
    /// 64 px wide, the figure at the right.</summary>
    private static (Window Window, List<TextBox> Boxes) Boxes(BrandMode mode, bool fluent, params string[] texts)
    {
        StackPanel column = new() { Margin = new Thickness(16) };
        List<TextBox> boxes = [];
        foreach (string text in texts)
        {
            TextBox box = new()
            {
                Text = text,
                Width = 64,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            box.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.TextBox");
            boxes.Add(box);
            _ = column.Children.Add(box);
        }
        Window window = new()
        {
            Content = column,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false
        };
        if (fluent) { Looks.UseFluent(window, mode == BrandMode.Dark ? Looks.Theme.Dark : Looks.Theme.Light); }
        BrandTheme.Use(window, mode);
        window.SetResourceReference(Control.BackgroundProperty, "Brand.Card");
        return (window, boxes);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ANumberBoxGivesItsTextTheBoxLessItsPaddingOnceAndShowsItWhole(bool fluent, string text) => Sta.Run(() =>
    {
        (Window window, List<TextBox> boxes) = Boxes(BrandMode.Light, fluent, text);
        Looks.ShowOutOfSight(window);
        try
        {
            TextBox box = boxes[0];
            ScrollViewer host = (ScrollViewer)box.Template.FindName("PART_ContentHost", box);
            FrameworkElement presenter = (FrameworkElement)host.Template.FindName("PART_ScrollContentPresenter", host);
            Assert.Equal(new Thickness(12, 4, 12, 4), box.Padding);
            // the content gets the box less its padding, once: 64 - 12 - 12
            Assert.Equal(box.ActualWidth - box.Padding.Left - box.Padding.Right, presenter.ActualWidth, 1);
            // and the number is shown whole: nothing of it is scrolled out of sight
            Assert.True(host.ExtentWidth <= host.ViewportWidth,
                $"'{text}' needs {host.ExtentWidth:0.#} px and has {host.ViewportWidth:0.#} px");
            Assert.Equal(0, host.HorizontalOffset);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void PicturesOfTheNumberBoxForTheGallery() => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is not { Length: > 0 } dir) { return; }
        foreach (BrandMode mode in Modes)
        {
            (Window window, List<TextBox> boxes) = Boxes(mode, fluent: mode != BrandMode.HighContrast, "1", "100", "9999");
            boxes[2].IsEnabled = false;
            Looks.ShowOutOfSight(window);
            try
            {
                foreach (double scale in Scales)
                {
                    Color back = ((SolidColorBrush)window.FindResource("Brand.Card")).Color;
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(Looks.Picture(window, scale, back)));
                    using FileStream file = File.Create(Path.Combine(dir,
                        $"number-box-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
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
