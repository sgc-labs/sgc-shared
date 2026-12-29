// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests;

/// <summary>
/// The family's small windows, a question, a notice and the progress window, as one column wide as the main window (DESIGN_SYSTEM.md
/// section 5): with the family's title bar once the app has given its mark, and with Windows' own until then. With <c>SGC_LOOKS_DIR</c> set
/// to a folder they are drawn there in every set and at every text size.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SmallWindowTests
{
    private static readonly ConfirmCopy s_words = new("Reset settings?", "Your settings go back to how they were at first.",
        "Totals and logs are kept.", "Reset settings", "Cancel");

    private static readonly int[] s_sizes = [100, 150, 225];

    private static DrawingImage Mark()
    {
        DrawingImage mark = new(new GeometryDrawing(null, new Pen(Brushes.LightSkyBlue, 3),
            new EllipseGeometry(new Point(14, 14), 12, 12)));
        mark.Freeze();
        return mark;
    }

    private static readonly (string Name, Func<Window> Make)[] s_windows =
    [
        ("question", () => new ConfirmWindow("Sample App", s_words)),
        ("removal",
            () => new ConfirmWindow("Sample App",
                s_words with { Question = "Remove the sample?", Line = "It is deleted for good.", Yes = "Remove sample",
                    Removes = true, AsksForPermission = true })),
        ("notice",
            () => ConfirmWindow.Notice("Sample App", "It was not removed", "Remove it from Windows' list of apps.", "Open installed apps")),
        ("progress", Working),
        ("progress-failed", () =>
        {
            ProgressWindow w = Working();
            w.End(new ElevatedResult(false, "Windows stopped it (error 5).", false));
            return w;
        }),
        ("progress-done", () =>
        {
            ProgressWindow w = Working();
            w.End(new ElevatedResult(true, string.Empty, false));
            return w;
        }),
        ("progress-long", Refused),
        ("progress-open", () =>
        {
            ProgressWindow w = Refused();
            w.AMore.IsExpanded = true;
            return w;
        }),
    ];

    private static ProgressWindow Refused()
    {
        ProgressWindow w = Working();
        w.Headlines = new ProgressHeadlines("Sample App's settings are saved", "Sample App's settings were not saved");
        w.End(new ElevatedResult(false, ElevatedLauncher.NotProtected, true));
        return w;
    }

    private static ProgressWindow Working()
    {
        ProgressWindow w = new("Sample App") { HeldOpen = true };
        w.Step(new ElevatedProgress(1, 3, "Resetting the settings"));
        return w;
    }

    private static CaptionButton[] Buttons(Window w) => [.. Tree.Descendants<CaptionButton>(Assert.IsType<WindowBar>(WindowBar.GetBar(w)))];

    /// <summary>Runs a test on a thread of its own that has a mark, as an app with the family's title bar has.</summary>
    private static void WithAMark(Action test) => Sta.Run(() =>
    {
        BrandWindow.AppMarkForTest = Mark;
        try { test(); }
        finally { BrandWindow.AppMarkForTest = null; }
    });

    [Fact]
    public void TheProgressWindowsBarKeepsTheAppsNameWhenTheRunHasEnded() => WithAMark(() =>
    {
        ProgressWindow w = Refused();
        Assert.Equal("Sample App", Assert.Single(WindowBar.GetBar(w)!.Children.OfType<TextBlock>()).Text);
        Assert.Equal("Sample App: Sample App's settings were not saved", w.Title);   // the taskbar and a screen reader hear how it ended
        w.Close();
    });

    [Theory]
    [InlineData(100, 420)]
    [InlineData(149, 420)]
    [InlineData(150, 630)]
    [InlineData(225, 630)]
    public void EachIsOneColumnWideWithTheFamilysTitleBarAndOnlyClose(int size, double width) => WithAMark(() =>
    {
        using IDisposable text = TextScale.Force(size);
        foreach ((string name, Func<Window> make) in s_windows)
        {
            Window w = make();
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            try
            {
                Assert.True(Math.Abs(w.ActualWidth - width) < 0.5, $"{name} at {size}%: {w.ActualWidth} wide");
                CaptionButton close = Assert.Single(Buttons(w));
                Assert.Equal(CaptionPart.Close, close.Part);
                Assert.True(close.ActualWidth >= 24 && close.ActualHeight >= 24,
                    $"{name} at {size}%: Close is {close.ActualWidth} by {close.ActualHeight}");
                Assert.Empty(Tree.Descendants<MoveWindowButton>(w));
                Assert.Contains(Tree.Descendants<Image>(WindowBar.GetBar(w)!), i => i.Source is not null);
                // nothing under the page: the window is as high as what it says
                FrameworkElement page = (FrameworkElement)w.Content;
                double end = page.TransformToAncestor(w).Transform(new Point(0, page.ActualHeight)).Y;
                Assert.True(Math.Abs(end - Looks.ClientSize(w).Height) <= 1.5,
                    $"{name} at {size}%: the page ends at {end} in {Looks.ClientSize(w).Height}");
            }
            finally { Close(w); }
        }
    });

    [Fact]
    public void WithNoMarkTheyKeepWindowsOwnTitleBar() => Sta.Run(() =>
    {
        foreach ((_, Func<Window> make) in s_windows)
        {
            Window w = make();
            Looks.ShowOutOfSight(w);
            Assert.Null(WindowBar.GetBar(w));
            Close(w);
        }
    });

    /// <summary>The end of a run is said as setup's results are: a small shape beside the headline, and no large emblem.</summary>
    [Theory]
    [InlineData(true, "AGood")]
    [InlineData(false, "AProblem")]
    public void TheEndOfARunHasTheSmallShapeOfSetupsResults(bool done, string shape) => WithAMark(() =>
    {
        ProgressWindow w = Working();
        w.End(new ElevatedResult(done, "Windows stopped it (error 5).", false));
        Looks.ShowOutOfSight(w);
        w.UpdateLayout();
        FrameworkElement drawn = Assert.IsType<FrameworkElement>(w.AHero.Template.FindName(shape, w.AHero), exactMatch: false);
        Assert.True(drawn.IsVisible);
        Assert.True(drawn.ActualHeight <= 14, $"the shape is {drawn.ActualHeight} high");
        Assert.Equal(!done, w.ALine.IsVisible);
        Close(w);
    });

    /// <summary>While the run is going Close looks off and does nothing, in the family's title bar as in Windows' own;
    /// when it has ended it closes the window.</summary>
    [Fact]
    public void TheBarsCloseIsOffWhileTheProgressWindowIsHeld() => WithAMark(() =>
    {
        ProgressWindow w = Working();
        Looks.ShowOutOfSight(w);
        CaptionButton close = Buttons(w)[0];
        Assert.False(close.IsEnabled);
        Assert.Equal(w.FindResource("Brand.TextDisabled"), close.Foreground);
        Assert.True(w.CloseCommandGreyed);
        w.Close();
        Assert.True(w.IsVisible);
        w.End(new ElevatedResult(true, null, false));
        Assert.True(close.IsEnabled);
        Assert.False(w.CloseCommandGreyed);
        close.Choose();
        Assert.True(Sta.Until(() => !w.IsVisible), "Close did not close the ended window");
    });

    /// <summary>A window that grows with the text but is no column grows step by step.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyAWindowOfTheColumnKeepsItsWidthUntilTheTextIsLarge(bool column) => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(149);
        Window w = new() { Width = 420, Height = 200, MinWidth = 400 };
        TextScale.SetColumn(w, column);
        TextScale.SetGrows(w, true);
        Looks.ShowOutOfSight(w);
        Assert.Equal(column, Math.Abs(w.Width - 420) < 0.5);
        Assert.Equal(column, Math.Abs(w.MinWidth - 400) < 0.5);
        Assert.True(w.Height > 200, "its height did not grow with the text");
        w.Close();
    });

    [Fact]
    public void ThePicturesInEverySetAndTextSize() => WithAMark(() =>
    {
        string? folder = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } f ? f : null;
        Func<BrandMode> was = BrandTheme.Reader;
        try
        {
            foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast })
            {
                BrandTheme.Reader = () => mode;
                using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
                foreach (int size in s_sizes)
                {
                    using IDisposable text = TextScale.Force(size);
                    foreach ((string name, Func<Window> make) in s_windows)
                    {
                        Window w = make();
                        Looks.ShowOutOfSight(w);
                        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(w.Resources, on: true); }
                        Looks.Settle(w);
                        BitmapSource picture = Looks.Picture(w, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(picture).Count(Colors.Magenta));
                        Close(w);
                        if (folder is null) { continue; }
                        _ = Directory.CreateDirectory(folder);
                        PngBitmapEncoder png = new();
                        png.Frames.Add(BitmapFrame.Create(picture));
                        using FileStream file = File.Create(Path.Join(folder,
                            string.Create(CultureInfo.InvariantCulture, $"small-{name}-{mode}-{size}.png").ToLowerInvariant()));
                        png.Save(file);
                    }
                }
            }
        }
        finally { BrandTheme.Reader = was; }
    });

    private static void Close(Window w)
    {
        if (w is ProgressWindow progress) { progress.HeldOpen = false; }
        w.Close();
    }
}
