// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The family's scroll area, drawn in a real window in every set at 100% and 150%,
/// with the pictures written for the gallery.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ScrollStyleTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    private static (Window Window, ScrollViewer Viewer) Build(BrandMode mode, int lines)
    {
        TextBlock text = new()
        {
            Text = string.Join("\n", Enumerable.Range(1, lines).Select(n => $"Line {n}")),
            Margin = new Thickness(16)
        };
        text.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Body");
        ScrollViewer viewer = new()
        {
            Content = text,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        viewer.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ScrollViewer");
        Window window = new() { Content = viewer, Width = 320, Height = 200, WindowStyle = WindowStyle.None, ShowInTaskbar = false };
        BrandTheme.Use(window, mode);
        window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
        return (window, viewer);
    }

    private static ScrollBar Bar(ScrollViewer viewer) => (ScrollBar)viewer.Template.FindName("PART_VerticalScrollBar", viewer);

    [Theory]
    [InlineData(4, false)]
    [InlineData(60, true)]
    public void AMenuLongerThanTheScreenScrollsAndAShortOneHasNoBar(int rows, bool scrolls) => Sta.Run(() =>
    {
        foreach (BrandMode mode in Modes)
        {
            Border page = new() { Width = 40, Height = 40, Focusable = true };
            using PartSheet sheet = new(page, mode, 200);
            ContextMenu menu = new() { PlacementTarget = page, Placement = PlacementMode.Bottom };
            menu.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ContextMenu");
            foreach (int n in Enumerable.Range(1, rows))
            {
                MenuItem row = new() { Header = $"Row {n}" };
                row.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
                _ = menu.Items.Add(row);
            }
            page.ContextMenu = menu;
            PartSheet.LetHoldTheMouse(menu);
            _ = sheet.Window.Activate();
            Assert.Same(page, Keyboard.Focus(page));   // a menu takes the keyboard from the window it is opened in
            menu.IsOpen = true;
            try
            {
                Looks.Settle(sheet.Window);
                menu.UpdateLayout();
                ScrollViewer area = PartSheet.Inside<ScrollViewer>(menu);
                Assert.False(area.Focusable);
                Assert.Equal(scrolls ? Visibility.Visible : Visibility.Collapsed, area.ComputedVerticalScrollBarVisibility);
                Assert.Equal(0, area.VerticalOffset);
                Assert.True(menu.ActualHeight <= SystemParameters.VirtualScreenHeight, $"{mode}: {menu.ActualHeight:0} high");
                PartSheet.Keep(menu, $"menu-of-{rows}-{mode.ToString().ToLowerInvariant()}");

                // every row can be reached with the keys, and the wheel turns the rows
                MenuItem first = (MenuItem)menu.Items[0]!, last = (MenuItem)menu.Items[^1]!;
                Assert.Same(first, Keyboard.Focus(first));
                Seen(Key.Up, last);
                Assert.Equal(scrolls, area.VerticalOffset > 0);
                Seen(Key.Down, first);
                Assert.Equal(0, area.VerticalOffset);
                foreach (int n in Enumerable.Range(1, rows - 1)) { Seen(Key.Down, (MenuItem)menu.Items[n]!); }
                double end = area.VerticalOffset;
                last.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0,
                    Mouse.MouseWheelDeltaForOneLine) { RoutedEvent = Mouse.MouseWheelEvent });
                Looks.Settle(sheet.Window);
                Assert.Equal(scrolls, area.VerticalOffset < end);

                void Seen(Key key, MenuItem row)
                {
                    _ = InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(row)!, 0,
                        key) { RoutedEvent = Keyboard.KeyDownEvent });
                    Looks.Settle(sheet.Window);
                    Assert.Same(row, Keyboard.FocusedElement);
                    Rect place = row.TransformToAncestor(area).TransformBounds(new Rect(row.RenderSize));
                    Assert.True(place.Top >= -0.5 && place.Bottom <= area.ActualHeight + 0.5,
                        $"{mode}: after {key} {row.Header} is at {place} in {area.RenderSize}");
                }
            }
            finally { menu.IsOpen = false; }
        }
    });

    [Fact]
    public void TheThumbIsOnTheFamilysTokenInEverySetAndScrollsAndThePicturesAreWritten() => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            (Window window, ScrollViewer viewer) = Build(mode, 200);
            Looks.ShowOutOfSight(window);
            try
            {
                ScrollBar bar = Bar(viewer);
                Assert.Equal(Visibility.Visible, bar.Visibility);
                Assert.Equal(12, bar.ActualWidth, 3);
                Track track = (Track)bar.Template.FindName("PART_Track", bar);
                Assert.True(track.Thumb.ActualHeight >= 24, $"{mode}: a long page leaves a thumb of {track.Thumb.ActualHeight:0.#}");
                Assert.NotNull(viewer.FocusVisualStyle);
                Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);   // the positions read below are then the picture's (sgc-labs/PuddleJumper#229)
                    BitmapSource picture = Looks.Picture(window, scale, back);
                    Point at = track.Thumb.TransformToAncestor(viewer)
                        .Transform(new Point(track.Thumb.ActualWidth / 2, track.Thumb.ActualHeight / 2));
                    int x = (int)(at.X * scale), y = (int)(at.Y * scale);
                    Assert.True(new Looks.Pixels(picture).NotBackground(back, x - 1, y - 1, x + 1, y + 1) > 0,
                        $"{mode} at {scale:0.#}: no thumb is drawn");
                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Join(dir,
                        $"scroll-area-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                    png.Save(file);
                }
                viewer.ScrollToEnd();
                viewer.UpdateLayout();
                Assert.Equal(viewer.ScrollableHeight, bar.Value, 3);
            }
            finally
            {
                window.Close();
            }
        }
    });

    /// <summary>sgc-labs/sgc-shared#84: a wheel turned over the margin or a gap in a family scroll area moves it, in every set; the style's
    /// own background takes the mouse where nothing else does.</summary>
    [Fact]
    public void TheWheelOverAMarginOrAGapMovesTheAreaInEverySet() => Sta.Run(() =>
    {
        foreach (BrandMode mode in Modes)
        {
            (Window window, ScrollViewer viewer) = Build(mode, 200);
            Looks.ShowOutOfSight(window);
            try
            {
                Assert.Empty(Tree.ScrollAreasThatMissTheWheel(window));
                // the margin round the text (16 wide, nothing of the page's own under it) and the gap
                // beside the scroll bar's column: the corner of the area
                foreach (Point inArea in new[] { new Point(3, 3), new Point(8, 100) })
                {
                    viewer.ScrollToTop();
                    viewer.UpdateLayout();
                    if (window.InputHitTest(viewer.TranslatePoint(inArea, window)) is not UIElement under)
                    {
                        Assert.Fail($"{mode}: nothing at {inArea} takes the mouse");
                        return;
                    }
                    under.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0,
                        -120) { RoutedEvent = UIElement.MouseWheelEvent });
                    viewer.UpdateLayout();
                    Assert.True(viewer.VerticalOffset > 0,
                        $"{mode}: the wheel over {under.GetType().Name} at {inArea} did not move the area");
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    [Fact]
    public void TheStylesTemplateRootHasABrushSoItTakesTheMouse() => Sta.Run(() =>
    {
        foreach (BrandMode mode in Modes)
        {
            (Window window, ScrollViewer viewer) = Build(mode, 200);
            Looks.ShowOutOfSight(window);
            try
            {
                viewer.ApplyTemplate();
                Panel root = Assert.IsAssignableFrom<Panel>(VisualTreeHelper.GetChild(viewer, 0));
                Assert.NotNull(root.Background);   // a null brush is not hit-tested: the wheel over a margin or a gap would miss the area
            }
            finally
            {
                window.Close();
            }
        }
    });

    /// <summary>The bar has a visible track, not only a thumb: with the thumb at the top, the stretch of the bar below it is drawn, in
    /// every set at 100% and 150% (sgc-labs/PuddleJumper#243: at large text the thumb alone was faint
    /// and the person could not see how much more there was).</summary>
    [Fact]
    public void TheBarHasAVisibleTrackBelowTheThumbInEverySet() => Sta.Run(() =>
    {
        foreach (BrandMode mode in Modes)
        {
            (Window window, ScrollViewer viewer) = Build(mode, 200);
            Looks.ShowOutOfSight(window);
            try
            {
                ScrollBar bar = Bar(viewer);
                Border track = (Border)bar.Template.FindName("ATrack", bar);
                Assert.True(track.ActualHeight > 100, $"{mode}: the track is {track.ActualHeight:0.#} long");
                Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);
                    BitmapSource picture = Looks.Picture(window, scale, back);
                    Point at = track.TransformToAncestor(viewer).Transform(new Point(0, track.ActualHeight - 12));
                    int x0 = (int)(at.X * scale), x1 = (int)((at.X + track.ActualWidth) * scale), y = (int)(at.Y * scale);
                    Assert.True(new Looks.Pixels(picture).NotBackground(back, x0, y, x1, y + 2) > 0,
                        $"{mode} at {scale:0.#}: no track is drawn below the thumb");
                }
            }
            finally
            {
                window.Close();
            }
        }
    });

    [Fact]
    public void NoBarIsDrawnWhileEverythingFits() => Sta.Run(() =>
    {
        (Window window, ScrollViewer viewer) = Build(BrandMode.Light, 2);
        Looks.ShowOutOfSight(window);
        try
        {
            Assert.NotEqual(Visibility.Visible, Bar(viewer).Visibility);
        }
        finally
        {
            window.Close();
        }
    });

    private static Border Foot(ScrollViewer viewer) => (Border)viewer.Template.FindName("AFoot", viewer);

    [Fact]
    public void ATextLongerThanItsAreaEndsClearOfWhatFollowsWithALineWhileThereIsMore() => Sta.Run(() =>
    {
        foreach (BrandMode mode in Modes)
        {
            (Window window, ScrollViewer viewer) = Build(mode, 60);
            ScrollAccess.SetFoot(viewer, true);
            Looks.ShowOutOfSight(window);
            try
            {
                Looks.Settle(window);
                Color line = ((SolidColorBrush)window.FindResource("Brand.Border")).Color;
                Assert.Equal(viewer.ActualHeight - 8, viewer.ViewportHeight, 0.5);
                Assert.Equal(line, Assert.IsType<SolidColorBrush>(Foot(viewer).BorderBrush).Color);
                if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } dir)
                {
                    BitmapSource picture = Looks.Picture(window, 1, ((SolidColorBrush)window.FindResource("Brand.Window")).Color);
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Join(dir, $"scroll-foot-{mode.ToString().ToLowerInvariant()}-100.png"));
                    png.Save(file);
                }
                viewer.ScrollToEnd();
                Looks.Settle(window);
                Assert.Null(Foot(viewer).BorderBrush);                                       // nothing more below
                Assert.Equal(viewer.ActualHeight - 8, viewer.ViewportHeight, 0.5);           // its room stays, so nothing jumps
                Assert.Equal(viewer.ScrollableHeight, viewer.VerticalOffset, 0.5);
                viewer.LineUp();
                Looks.Settle(window);
                Assert.NotNull(Foot(viewer).BorderBrush);
            }
            finally
            {
                window.Close();
            }
        }
    });

    [Theory]
    [InlineData(-8, false)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(8, true)]
    [InlineData(9, true)]
    public void TheFootIsThereOnlyWhereTheTextIsLongerThanTheWholeArea(double over, bool shown) => Sta.Run(() =>
    {
        (Window window, ScrollViewer viewer) = Build(BrandMode.Light, 1);
        Border text = new();
        viewer.Content = text;
        ScrollAccess.KeyboardReachable(viewer, "Text");
        ScrollAccess.SetFoot(viewer, true);
        Looks.ShowOutOfSight(window);
        try
        {
            double[] befores = [500, 10];
            foreach (double from in befores)   // the same from a longer text as from a shorter one
            {
                text.Height = from;
                Looks.Settle(window);
                text.Height = viewer.ActualHeight + over;
                Looks.Settle(window);
                Assert.Equal(shown, ScrollAccess.GetFootShown(viewer));
                Assert.Equal(shown, viewer.IsTabStop);
                Assert.Equal(shown ? Visibility.Visible : Visibility.Collapsed, Foot(viewer).Visibility);
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void AnAreaThatDidNotAskHasNoFoot() => Sta.Run(() =>
    {
        (Window window, ScrollViewer viewer) = Build(BrandMode.Light, 60);
        Looks.ShowOutOfSight(window);
        try
        {
            Looks.Settle(window);
            Assert.Equal(viewer.ActualHeight, viewer.ViewportHeight, 0.5);
        }
        finally
        {
            window.Close();
        }
    });
}
