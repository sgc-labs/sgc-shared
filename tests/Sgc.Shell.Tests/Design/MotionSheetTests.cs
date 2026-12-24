// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Draws the motion sheets (DESIGN_SYSTEM.md section 9): one row per transition, with five frames at 0, 25, 50, 75 and 100% of its time.
/// The real control draws each frame at the value the token's curve gives at that time.
/// With <c>SGC_LOOKS_DIR</c> set to a folder, writes <c>motion-sheet-{set}-{scale}.png</c> there for the light, dark and high contrast sets
/// at 100% and 150%; otherwise only checks that every row moves.
/// </summary>
[Trait("Tier", "Window")]
public sealed class MotionSheetTests
{
    private const int Frames = 5;
    private const double Cell = 132;

    private static readonly double[] Scales = [1.0, 1.5];

    private sealed record Row(string Name, TimeSpan Duration, Func<double, FrameworkElement> Frame);

    // the value a curve gives a time t (0 to 1) into a transition of the token's length that
    // starts after `delay` and lasts `length` of the row's whole time
    private static double At(KeySpline ease, double t, double start = 0,
        double length = 1) => ease.GetSplineProgress(Math.Clamp((t - start) / length, 0, 1));

    // the set the frames are being drawn in: a control takes its style from it at once,
    // so its template (and the parts a frame sets) are there before it is placed
    [ThreadStatic]
    private static FrameworkElement? s_look;

    [ThreadStatic]
    private static BrandMode s_mode;

    private static T Styled<T>(T control, string style) where T : FrameworkElement
    {
        control.Style = (Style)(s_look ?? throw new InvalidOperationException("no set to draw in")).FindResource(style);
        return control;
    }

    private static void DrawIn(BrandMode mode)
    {
        s_mode = mode;
        s_look = new Border();
        BrandTheme.Use(s_look, mode);
    }

    private static T Part<T>(Control control, string name) where T : class
    {
        _ = control.ApplyTemplate();
        return Assert.IsType<T>(control.Template.FindName(name, control), exactMatch: false);
    }

    private static Row[] Rows() =>
    [
        new("Button hover, 167 ms, enter", BrandMotion.Fast, t =>
        {
            Button button = Styled(new Button { Content = "Start sharing" }, "Brand.Style.Button.Primary");
            Part<Border>(button, "AHover").Opacity = At(BrandMotion.EaseEnter, t);
            return button;
        }),
        new("Button press, 167 ms, enter", BrandMotion.Fast, t =>
        {
            Button button = Styled(new Button { Content = "Cancel" }, "Brand.Style.Button.Secondary");
            Part<Border>(button, "APress").Opacity = At(BrandMotion.EaseEnter, t);
            return button;
        }),
        new("Switch on, 167 ms, move", BrandMotion.Fast, t =>
        {
            CheckBox toggle = Styled(new CheckBox { Content = "On" }, "Brand.Style.Switch");
            toggle.IsChecked = true;
            Ellipse knob = Part<Ellipse>(toggle, "AKnob");
            knob.RenderTransform = new TranslateTransform(19 * At(BrandMotion.EaseMove, t), 0);
            Part<Border>(toggle, "ATrackOn").Opacity = At(BrandMotion.EaseMove, t);
            return toggle;
        }),
        new("Learn more opens, 250 ms, enter", BrandMotion.Normal, t =>
        {
            TextBlock said = Styled(new TextBlock
            {
                Text = "It shares a little of your connection.",
                TextWrapping = TextWrapping.Wrap,
                Width = 112
            }, "Brand.Style.Text.Secondary");
            Disclosure learn = Styled(new Disclosure { Header = "Learn more", Content = said }, "Brand.Style.Disclosure");
            learn.IsExpanded = true;
            FrameworkElement text = Part<FrameworkElement>(learn, "AContent");
            double p = At(BrandMotion.EaseEnter, t);
            text.Opacity = p;
            text.OpacityMask = new LinearGradientBrush([new GradientStop(Colors.Black, -0.2 + 1.2 * p),
                new GradientStop(Colors.Transparent, 1.2 * p)], new Point(0, 0), new Point(0, 1));
            Part<Shape>(Part<DisclosureHeader>(learn, "AHeader"), "AChevron").RenderTransform = new RotateTransform(180 * p);
            return learn;
        }),
        new("Progress 20% to 70%, 250 ms, move", BrandMotion.Normal, t =>
        {
            ProgressBar bar = Styled(new ProgressBar { Width = 112, Value = 0.7 }, "Brand.Style.ProgressBar");
            Part<FrameworkElement>(bar, "AReach").SetValue(BrandMotion.ReachedProperty, 0.2 + 0.5 * At(BrandMotion.EaseMove, t));
            return bar;
        }),
        new("Hero, paused to working, 250 ms", BrandMotion.Normal, t =>
        {
            // the old emblem fades out over the fast time with the exit curve;
            // the new one fades in over the normal time with the enter curve
            StatusHero was = Styled(new StatusHero { Level = SummaryLevel.Paused }, "Brand.Style.Hero");
            StatusHero hero = Styled(new StatusHero { Level = SummaryLevel.Good }, "Brand.Style.Hero");
            Image ghost = Part<Image>(hero, "AGhost");
            Border old = new() { Child = was };   // drawn in the set, as the real one is when its picture is taken
            BrandTheme.Use(old, s_mode);
            // the emblem, without the words under it
            ghost.Source = new CroppedBitmap(Picture(old, 104, 204), new Int32Rect(0, 0, 104, 104));
            ghost.Visibility = Visibility.Visible;
            ghost.Opacity = 1 - At(BrandMotion.EaseExit, t, 0, BrandMotion.Fast / BrandMotion.Normal);
            Part<FrameworkElement>(hero, "AMarks").Opacity = At(BrandMotion.EaseEnter, t);
            return hero;
        }),
        new("Ring locks in, 1000 ms, enter", BrandMotion.Signature, t =>
        {
            StatusHero hero = Styled(new StatusHero { Level = SummaryLevel.Good }, "Brand.Style.Hero");
            Ellipse ring = Part<Ellipse>(hero, "AEmblemRing");
            double length = Math.PI * (76 - 3) / 3, p = At(BrandMotion.EaseEnter, t);
            ring.StrokeDashArray = [length, length];
            ring.StrokeDashOffset = length * (1 - p);
            ring.RenderTransformOrigin = new Point(0.5, 0.5);
            ring.RenderTransform = new RotateTransform(-90 - BrandMotion.LockTurn * (1 - p));
            return hero;
        }),
        new("Dialog page enters, 250 ms, enter", BrandMotion.Normal, t =>
        {
            double p = At(BrandMotion.EaseEnter, t);
            StackPanel page = new() { Opacity = p, RenderTransform = new TranslateTransform(0, BrandMotion.Rise * (1 - p)) };
            _ = page.Children.Add(Styled(new TextBlock { Text = "Remove it?", TextWrapping = TextWrapping.Wrap },
                "Brand.Style.Text.Title"));
            _ = page.Children.Add(Styled(new TextBlock
            {
                Text = "Nothing else changes.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            }, "Brand.Style.Text.Body"));
            return page;
        }),
    ];

    private static RenderTargetBitmap Picture(FrameworkElement element, double width, double height, double scale = 1)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        RenderTargetBitmap picture = new((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), 96 * scale,
            96 * scale, PixelFormats.Pbgra32);
        picture.Render(element);
        picture.Freeze();
        return picture;
    }

    private static byte[] Pixels(BitmapSource picture)
    {
        byte[] pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return pixels;
    }

    /// <summary>One frame of a row, drawn alone on the page's colour in the given set.</summary>
    private static Border FrameCell(Row row, int frame, BrandMode mode)
    {
        Border cell = new()
        {
            Width = Cell,
            Height = Cell,
            Padding = new Thickness(8),
            Child = new Grid { Children = { row.Frame(frame / (double)(Frames - 1)) } }
        };
        BrandTheme.Use(cell, mode);
        cell.SetResourceReference(Border.BackgroundProperty, "Brand.Window");
        ((FrameworkElement)((Grid)cell.Child).Children[0]).VerticalAlignment = VerticalAlignment.Center;
        return cell;
    }

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void EveryRowOfTheMotionSheetMovesFromItsFirstFrameToItsLast(BrandMode mode) => Sta.Run(() =>
    {
        DrawIn(mode);
        foreach (Row row in Rows())
        {
            byte[] first = Pixels(Picture(FrameCell(row, 0, mode), Cell, Cell)),
                last = Pixels(Picture(FrameCell(row, Frames - 1, mode), Cell, Cell));
            Assert.False(first.AsSpan().SequenceEqual(last), $"{row.Name}: the first and last frames are the same picture in {mode}");
        }
        // set it to look at the sheets: nothing is written otherwise
        if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } dir)
        {
            foreach (double scale in Scales)
            {
                Write(Sheet(mode),
                    System.IO.Path.Combine(dir, $"motion-sheet-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"), scale);
            }
        }
    });

    private static Border Sheet(BrandMode mode)
    {
        Grid sheet = new() { Margin = new Thickness(24) };
        sheet.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        for (int f = 0; f < Frames; f++) { sheet.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Cell + 8) }); }
        Row[] rows = Rows();
        for (int r = 0; r < rows.Length; r++)
        {
            sheet.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock name = Styled(new TextBlock
            {
                Text = rows[r].Name,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            }, "Brand.Style.Text.Body");
            Grid.SetRow(name, r);
            _ = sheet.Children.Add(name);
            for (int f = 0; f < Frames; f++)
            {
                StackPanel frame = new() { Margin = new Thickness(0, 0, 8, 16) };
                Border cell = FrameCell(rows[r], f, mode);
                cell.SetResourceReference(Border.BorderBrushProperty, "Brand.Border");
                cell.BorderThickness = new Thickness(1);
                _ = frame.Children.Add(cell);
                _ = frame.Children.Add(Styled(new TextBlock
                {
                    Text = $"{rows[r].Duration.TotalMilliseconds * f / (Frames - 1):0} ms",
                    Margin = new Thickness(0, 4, 0, 0)
                }, "Brand.Style.Text.Caption"));
                Grid.SetRow(frame, r);
                Grid.SetColumn(frame, f + 1);
                _ = sheet.Children.Add(frame);
            }
        }
        Border page = new() { Child = sheet };
        BrandTheme.Use(page, mode);
        page.SetResourceReference(Border.BackgroundProperty, "Brand.Window");
        return page;
    }

    private static void Write(FrameworkElement sheet, string file, double scale)
    {
        sheet.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        BitmapSource picture = Picture(sheet, sheet.DesiredSize.Width, sheet.DesiredSize.Height, scale);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream stream = File.Create(file);
        png.Save(stream);
    }
}
