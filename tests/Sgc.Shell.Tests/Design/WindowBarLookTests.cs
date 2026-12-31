// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using static Sgc.Shell.Tests.Design.BarWindows;

namespace Sgc.Shell.Tests.Design;

/// <summary>The looks of the family's title bar: its colours in every set, its line, its mark and its pictures.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class WindowBarLookTests
{
    [HiddenDesktopFact]
    public void TheKeyboardsRingIsSeenOnTheCornerButton() => Sta.Run(() =>
    {
        PropertyInfo always = typeof(KeyboardNavigation).GetProperty("AlwaysShowFocusVisual", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("AlwaysShowFocusVisual is not in this version of WPF");
        object? was = always.GetValue(null);
        always.SetValue(null, true);
        try
        {
            foreach (BrandMode mode in (BrandMode[])[BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast])
            {
                Window window = Open(mode: mode, at: new Point(200, 100));
                try
                {
                    Button button = Named(window, "Move window");
                    _ = window.Activate();
                    _ = Keyboard.Focus(button);
                    Looks.Settle(window);
                    System.Windows.Shapes.Rectangle ring = Assert.Single(Tree.Descendants<System.Windows.Shapes.Rectangle>(window),
                        static each => each.Name == "ARing");
                    Assert.Equal(((SolidColorBrush)window.FindResource("Brand.FocusOnTitleBar")).Color,
                        ((SolidColorBrush)ring.Stroke).Color);
                    Rect on = new(button.PointToScreen(default), button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight)));
                    Assert.True(on.Contains(new Rect(ring.PointToScreen(default),
                        ring.PointToScreen(new Point(ring.ActualWidth, ring.ActualHeight)))), "the ring is not on the button");
                    if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is not { Length: > 0 } dir) { continue; }
                    foreach (double scale in (double[])[1, 1.5])
                    {
                        Save(Looks.Picture(window, scale, ((SolidColorBrush)window.FindResource("Brand.TitleBar")).Color), dir,
                            $"window-bar-ring-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png");
                    }
                }
                finally { window.Close(); }
            }
        }
        finally { always.SetValue(null, was); }
    });

    [HiddenDesktopFact]
    public void AMarkThatCanBeMadeAgainFollowsWindowsAndStopsWithTheWindow() => Sta.Run(() =>
    {
        Window window = new()
        {
            Title = "Sample",
            Width = 420,
            Height = 376,
            Left = 200,
            Top = 100,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        BrandTheme.Use(window, BrandMode.Light);
        List<ImageSource> made = [];
        WindowBar.Give(window, () =>
        {
            made.Add(Mark());
            return made[^1];
        });
        Assert.Single(made);
        window.Show();
        Looks.Settle(window);
        Image shown = Tree.Descendants<Image>(WindowBar.GetBar(window)!).First(i => made.Contains(i.Source));
        BrandTheme.WindowsChanged();   // Windows' theme or high contrast was switched
        Assert.True(Sta.Until(() => made.Count >= 2), "the mark was not made again");
        Assert.Same(made[^1], shown.Source);
        window.Close();
        int then = made.Count;
        BrandTheme.WindowsChanged();
        Assert.False(Sta.Until(() => made.Count > then, TimeSpan.FromMilliseconds(500)), "a closed window's mark was made again");
    });

    [HiddenDesktopFact]
    public void ItColoursTheWindowsEdgeByItself() => Sta.Run(() =>
    {
        ItColours(high: false);
        ItColours(high: true);
    });

    private static void ItColours(bool high)
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = BrandTitleBar.Watch(set), contrast = Contrast.Force(high), dark = BrandTheme.Force(BrandMode.Dark);
        Window window = Open(mode: high ? BrandMode.HighContrast : BrandMode.Dark, at: new Point(200, 100));
        try
        {
            IntPtr handle = Handle(window);
            Assert.Contains(set,
                s => s.Window == handle && s.Attribute == BrandTitleBar.AttributeUseImmersiveDarkMode && s.Value == (high ? 0 : 1));
            Assert.Contains(set,
                s => s.Window == handle
                    && s.Attribute == BrandTitleBar.AttributeBorderColor
                    && s.Value == (high ? BrandTitleBar.Default : BrandTitleBar.Edge));
        }
        finally { window.Close(); }
    }

    /// <summary>High contrast switched while the window is open:
    /// Windows' edge gets its colour, and the part that moves the window grows with the wider border.</summary>
    [HiddenDesktopFact]
    public void AnOpenWindowFollowsHighContrast() => Sta.Run(() =>
    {
        int followers = BrandTheme.FollowerCount;
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = BrandTitleBar.Watch(set), dark = BrandTheme.Force(BrandMode.Dark);
        IDisposable contrast = Contrast.Force(false);
        Window window = Open(mode: BrandMode.Dark, at: new Point(200, 100));
        try
        {
            IntPtr handle = Handle(window);
            WindowBar bar = WindowBar.GetBar(window)!;
            int EdgeColour() => set.Last(s => s.Window == handle && s.Attribute == BrandTitleBar.AttributeBorderColor).Value;
            void Moves()
            {
                Assert.Equal(Caption, Native.SendMessage(handle, 0x84, IntPtr.Zero, At(bar, 100, bar.ActualHeight - 1)));
                Assert.Equal(Client, Native.SendMessage(handle, 0x84, IntPtr.Zero, At(bar, 100, bar.ActualHeight + 2)));
            }
            Assert.Equal(BrandTitleBar.Edge, EdgeColour());
            Moves();
            foreach (bool high in (bool[])[true, false])
            {
                contrast.Dispose();
                contrast = Contrast.Force(high);
                BrandTheme.Use(window, high ? BrandMode.HighContrast : BrandMode.Dark);
                BrandTheme.WindowsChanged();
                Looks.Settle(window);
                Assert.Equal(high ? 2 : 0, window.BorderThickness.Top);
                Assert.Equal(high ? BrandTitleBar.Default : BrandTitleBar.Edge, EdgeColour());
                Moves();
            }
        }
        finally
        {
            window.Close();
            contrast.Dispose();
        }
        Assert.Equal(followers, BrandTheme.FollowerCount);
    });

    private static Color Token(Window window, string token) => ((SolidColorBrush)window.FindResource("Brand." + token)).Color;

    private static readonly FieldInfo Active = typeof(Window).GetField("IsActivePropertyKey",
        BindingFlags.NonPublic | BindingFlags.Static)!,
            Pointed = typeof(UIElement).GetField("IsMouseOverPropertyKey", BindingFlags.NonPublic | BindingFlags.Static)!;

    private static void Activate(Window window, bool on)
    {
        window.SetValue((DependencyPropertyKey)Active.GetValue(null)!, on);
        typeof(Window).GetMethod(on ? "OnActivated" : "OnDeactivated",
            BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [EventArgs.Empty]);
    }

    /// <summary>The bar takes the colour of what is under it, and its name and signs are the ones for that colour.
    /// About's band has the picture's colour.</summary>
    [Theory]
    [InlineData(BarOver.Page, "TitleBar")]
    [InlineData(BarOver.Picture, "TitleBarSky")]
    [InlineData(BarOver.Band, "Header")]
    [InlineData(BarOver.Notice, "TitleBarNotice")]
    public void TheBarTakesTheColourOfWhatIsUnderIt(BarOver over, string surface) => Sta.Run(() =>
    {
        foreach (BrandMode mode in (BrandMode[])[BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast])
        {
            Window window = Open(mode: mode, over: over);
            try
            {
                WindowBar bar = WindowBar.GetBar(window)!;
                TextBlock name = Assert.Single(bar.Children.OfType<TextBlock>());
                Button corner = Named(window, "Move window"), close = Named(window, "Close");
                static Color Ink(Control button) => ((SolidColorBrush)button.Foreground).Color;
                Assert.Equal(Token(window, surface), ((SolidColorBrush)bar.Background).Color);
                foreach (bool active in (bool[])[true, false])
                {
                    Activate(window, active);
                    Looks.Settle(window);
                    Assert.Equal(Token(window, active ? "TitleBarText" : "TitleBarMuted"), ((SolidColorBrush)name.Foreground).Color);
                    Assert.All((Button[])[corner, close],
                        b => Assert.Equal(Token(window, active ? "TitleBarText" : "TitleBarInactive"), Ink(b)));
                }
                foreach (Button button in (Button[])[corner, close])
                {
                    button.SetValue((DependencyPropertyKey)Pointed.GetValue(null)!, true);
                    Looks.Settle(window);
                }
                // white on Windows' red
                Assert.Equal((Token(window, "OnTitleBarButton"), Token(window, "OnTitleBarClose")), (Ink(corner), Ink(close)));
                Assert.Equal(Token(window, "TitleBarButtonHover"), ((SolidColorBrush)BrandMotion.GetHoverFill(corner)!).Color);
                Assert.Equal(Token(window, "HeaderCloseHover"), ((SolidColorBrush)BrandMotion.GetHoverFill(close)!).Color);
                Border tile = Assert.Single(bar.Children.OfType<Border>());
                bool tiled = mode == BrandMode.Light;   // a mark is made for a dark bar
                Assert.Equal(tiled ? 14 : 16, ((FrameworkElement)tile.Child).ActualWidth, 0.7);
                if (tiled)
                {
                    Assert.True(BrandContrast.Ratio(((SolidColorBrush)tile.Background).Color,
                        ((SolidColorBrush)bar.Background).Color) >= BrandContrast.Shape);
                }
                if (mode == BrandMode.Light)
                {
                    Assert.True(BrandContrast.Ratio(Colors.White, ((SolidColorBrush)bar.Background).Color) < 1.5);
                }
            }
            finally { window.Close(); }
        }
    });

    /// <summary>Windows switched between light and dark while the window is open: the bar and what Windows draws of the window follow. On
    /// Windows 10 only the second line is there to set.</summary>
    [Theory]
    [InlineData(BarOver.Page, BrandTitleBar.LightPage)]
    [InlineData(BarOver.Picture, BrandTitleBar.LightSky)]
    [InlineData(BarOver.Band, BrandTitleBar.LightSky)]
    [InlineData(BarOver.Notice, BrandTitleBar.LightNotice)]
    public void AnOpenWindowFollowsLightAndDark(BarOver over, int light) => Sta.Run(() =>
    {
        foreach (bool older in (bool[])[false, true])
        {
            List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
            using IDisposable watch = older ? BrandTitleBar.PretendOlderWindows(set) : BrandTitleBar.Watch(set),
                usual = Contrast.Force(false);
            IDisposable now = BrandTheme.Force(BrandMode.Light);
            Window window = Open(over: over);
            try
            {
                int Last(int attribute) => set.Last(s => s.Window == Handle(window) && s.Attribute == attribute).Value;
                foreach (bool dark in (bool[])[false, true, false])
                {
                    now.Dispose();
                    now = BrandTheme.Force(dark ? BrandMode.Dark : BrandMode.Light);
                    BrandTheme.Use(window, BrandTheme.Current);
                    BrandTheme.WindowsChanged();
                    Looks.Settle(window);
                    Assert.Equal(dark ? 1 : 0, Last(BrandTitleBar.AttributeUseImmersiveDarkMode));
                    Color bar = ((SolidColorBrush)WindowBar.GetBar(window)!.Background).Color;
                    if (older)
                    {
                        Assert.DoesNotContain(set,
                            s => s.Attribute is BrandTitleBar.AttributeCaptionColor or BrandTitleBar.AttributeBorderColor);
                    }
                    else
                    {
                        int asked = Last(BrandTitleBar.AttributeCaptionColor);
                        Assert.Equal((dark ? BrandTitleBar.Surface : light, dark ? BrandTitleBar.Text : BrandTitleBar.LightText,
                            dark ? BrandTitleBar.Edge : BrandTitleBar.Default),
                            (asked, Last(BrandTitleBar.AttributeTextColor), Last(BrandTitleBar.AttributeBorderColor)));
                        Assert.Equal(bar, Color.FromRgb((byte)asked, (byte)(asked >> 8), (byte)(asked >> 16)));   // the two never differ
                    }
                    Assert.Equal(dark, BrandContrast.Ratio(Colors.White, bar) > 4.5);
                }
            }
            finally
            {
                window.Close();
                now.Dispose();
            }
        }
    });

    /// <summary>The bar and the page are one colour, so a line comes between them while something of the page is out of sight under the
    /// bar. Nothing moves for it, and a list further down brings none.</summary>
    [Fact]
    public void ALineMarksTheBarOffWhileThePageUnderItIsScrolled() => Sta.Run(() =>
    {
        ScrollViewer page = new() { Content = new Border { Height = 900 }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            list = new() { Content = new Border { Height = 900 }, Height = 100, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Window window = Open();
        try
        {
            DockPanel both = new();
            DockPanel.SetDock(list, Dock.Bottom);
            _ = both.Children.Add(list);
            _ = both.Children.Add(page);
            window.Content = both;
            Looks.Settle(window);
            WindowBar bar = WindowBar.GetBar(window)!;
            (double tall, Point at) = (bar.ActualHeight, page.TranslatePoint(default, window));
            System.Windows.Shapes.Rectangle line = Assert.Single(Tree.Descendants<System.Windows.Shapes.Rectangle>(window),
                static r => r.Name == "AScrolled");
            bool Marked(ScrollViewer area, double to)
            {
                area.ScrollToVerticalOffset(to);
                Looks.Settle(window);
                Assert.Equal(line.IsVisible, WindowBar.GetScrolled(window));
                Assert.Equal((tall, at), (bar.ActualHeight, page.TranslatePoint(default, window)));
                return line.IsVisible;
            }
            Assert.False(line.IsVisible);
            Assert.False(Marked(list, 50));
            Assert.True(Marked(page, 50));
            Assert.True(Marked(list, 0));
            Assert.Equal(Token(window, "Border"), ((SolidColorBrush)line.Fill).Color);
            Assert.InRange(line.ActualHeight, 1, 1.5);   // whole pixels of the screen it is on
            Assert.Equal(bar.ActualHeight, line.TranslatePoint(new Point(0, line.ActualHeight), bar).Y, 0.5);
            Assert.False(Marked(page, 0));
        }
        finally { window.Close(); }
    });

    private static Color Of(WindowBar bar) => ((SolidColorBrush)bar.Background).Color;

    private static Border Part(BarOver over, double height)
    {
        Border part = new() { Height = height };
        WindowBar.SetUnder(part, over);
        DockPanel.SetDock(part, Dock.Top);
        return part;
    }

    /// <summary>A notice comes over the picture and goes, and the picture leaves its room to the words: the bar and what Windows draws of
    /// the window change with what touches the bar, and only then.</summary>
    [Fact]
    public void TheBarFollowsWhatTouchesIt() => Sta.Run(() =>
    {
        foreach (BrandMode mode in (BrandMode[])[BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast])
        {
            List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
            using IDisposable watch = BrandTitleBar.Watch(set), high = Contrast.Force(mode == BrandMode.HighContrast),
                now = BrandTheme.Force(mode);
            Window window = Open(mode: mode, over: BarOver.Picture);
            try
            {
                Border notice = Part(BarOver.Notice, 40), picture = Part(BarOver.Picture, 100);
                notice.Visibility = Visibility.Collapsed;
                DockPanel all = new();
                foreach (UIElement one in (UIElement[])[notice, picture, new Border()]) { _ = all.Children.Add(one); }
                window.Content = all;
                Is("TitleBarSky", BrandTitleBar.LightSky);
                notice.Visibility = Visibility.Visible;
                Is("TitleBarNotice", BrandTitleBar.LightNotice);
                picture.Height = 0;
                Is("TitleBarNotice", BrandTitleBar.LightNotice);
                notice.Visibility = Visibility.Collapsed;
                Is("TitleBar", BrandTitleBar.LightPage);
                picture.Height = 100;
                Is("TitleBarSky", BrandTitleBar.LightSky);
                int asked = set.Count;
                all.Children[2].InvalidateMeasure();
                Looks.Settle(window);
                Assert.Equal(asked, set.Count);
                all.Children.Remove(picture);
                Is("TitleBar", BrandTitleBar.LightPage);
            }
            finally { window.Close(); }

            void Is(string token, int light)
            {
                Looks.Settle(window);
                Assert.Equal(Token(window, token), Of(WindowBar.GetBar(window)!));
                int asked = set.Last(s => s.Window == Handle(window) && s.Attribute == BrandTitleBar.AttributeCaptionColor).Value;
                Assert.Equal(mode switch { BrandMode.Light => light, BrandMode.Dark => BrandTitleBar.Surface, _ => BrandTitleBar.Default }, asked);
            }
        }
    });

    /// <summary>About's band scrolls off: the bar has its colour, and no line, until the page itself is under it.</summary>
    [Fact]
    public void TheLineWaitsUntilTheBandHasScrolledOff() => Sta.Run(() =>
    {
        Window window = Open(over: BarOver.Band);
        try
        {
            StackPanel page = new();
            _ = page.Children.Add(Part(BarOver.Band, 100));
            _ = page.Children.Add(new Border { Height = 900 });
            ScrollViewer area = new() { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            window.Content = area;
            foreach ((double to, bool off) in ((double, bool)[])[(0, false), (1, false), (99, false), (100, true), (300, true), (50, false), (0, false)])
            {
                area.ScrollToVerticalOffset(to);
                Looks.Settle(window);
                Assert.Equal((to, Token(window, off ? "TitleBar" : "TitleBarSky"), off),
                    (to, Of(WindowBar.GetBar(window)!), WindowBar.GetScrolled(window)));
            }
        }
        finally { window.Close(); }
    });

    /// <summary>
    /// The colour comes in the same layout as what touches the bar, so no picture is drawn with the last one, and it changes once for each
    /// time the band goes or comes: neither a quick scroll nor a window that is moved or resized makes it go to and fro.
    /// </summary>
    [Fact]
    public void TheColourComesWithTheLayoutAndOnlyOnce() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = BrandTitleBar.Watch(set);
        Window window = Open(over: BarOver.Band);
        try
        {
            StackPanel all = new() { Children = { Part(BarOver.Band, 100), new Border { Height = 900 } } };
            ScrollViewer page = new() { Content = all };
            window.Content = page;
            Looks.Settle(window);
            int Asked() => set.Count(s => s.Attribute == BrandTitleBar.AttributeCaptionColor);
            int before = Asked();
            foreach (int to in Enumerable.Range(0, 60).Concat(Enumerable.Range(0, 60).Reverse()))
            {
                page.ScrollToVerticalOffset(to * 5);
                window.UpdateLayout();
                Assert.Equal((to, Token(window, to >= 20 ? "TitleBar" : "TitleBarSky"), to >= 20),
                    (to, Of(WindowBar.GetBar(window)!), WindowBar.GetScrolled(window)));
            }
            Assert.Equal(before + 2, Asked());
            for (int step = 1; step <= 20; step++)
            {
                (window.Left, window.Width, window.Height) = (window.Left + step, window.Width + step, window.Height + step);
                window.UpdateLayout();
                Assert.Equal(Token(window, "TitleBarSky"), Of(WindowBar.GetBar(window)!));
            }
            Assert.Equal(before + 2, Asked());
        }
        finally { window.Close(); }
    });

    /// <summary>WPF raises Loaded before it draws: when the first drawing is done the bar has the colour of what is under it.</summary>
    [Fact]
    public void TheFirstPictureHasTheRightColour() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable now = BrandTheme.Force(BrandMode.Light), watch = BrandTitleBar.Watch(set);
        Border away = Part(BarOver.Band, 40);
        away.Visibility = Visibility.Collapsed;
        Window window = new()
        {
            Width = 400, Height = 300, Content = new DockPanel { Children = { away, Part(BarOver.Notice, 40), new Border() } },
        };
        BrandWindow.Prepare(window);
        WindowBar.Give(window, new DrawingImage(), over: BarOver.Picture);
        Color? first = null;
        _ = window.Dispatcher.InvokeAsync(() => first = Of(WindowBar.GetBar(window)!), System.Windows.Threading.DispatcherPriority.Loaded);
        Looks.ShowOutOfSight(window);
        try
        {
            Assert.True(Sta.Until(() => first is not null));
            Assert.Equal(Token(window, "TitleBarNotice"), first);
            Assert.DoesNotContain(set, static s => s.Attribute == BrandTitleBar.AttributeCaptionColor && s.Value == BrandTitleBar.LightPage);
        }
        finally { window.Close(); }
    });

    /// <summary>A text box scrolls inside itself while it passes under the bar: the page is still scrolled.</summary>
    [Fact]
    public void WhatScrollsInsideThePageLeavesTheLine() => Sta.Run(() =>
    {
        Window window = Open();
        try
        {
            ScrollViewer inner = new() { Height = 100, Content = new Border { Height = 300 } };
            StackPanel all = new() { Children = { inner, new Border { Height = 900 } } };
            ScrollViewer page = new() { Content = all };
            window.Content = page;
            Looks.Settle(window);
            page.ScrollToVerticalOffset(50);
            foreach (double to in (double[])[10, 0])
            {
                inner.ScrollToVerticalOffset(to);
                Looks.Settle(window);
                Assert.True(WindowBar.GetScrolled(window));
            }
        }
        finally { window.Close(); }
    });

    /// <summary>A window put away keeps its bar as it was, and has the right one when it comes back.</summary>
    [Fact]
    public void AWindowPutAwayKeepsItsBar() => Sta.Run(() =>
    {
        Window window = Open(over: BarOver.Page);
        try
        {
            Border picture = Part(BarOver.Picture, 100);
            window.Content = new DockPanel { Children = { picture, new Border() } };
            Looks.Settle(window);
            Assert.Equal(Token(window, "TitleBarSky"), Of(WindowBar.GetBar(window)!));
            window.Hide();
            picture.Height = 50;
            Looks.Settle(window);
            Assert.Equal(Token(window, "TitleBarSky"), Of(WindowBar.GetBar(window)!));
            picture.Height = 0;
            Assert.Equal(Token(window, "TitleBar"), FirstBack(window));
        }
        finally { window.Close(); }
    });

    /// <summary>The bar's colour once the window is drawn again: WPF draws before it runs what waits at Loaded.</summary>
    private static Color FirstBack(Window window)
    {
        Color? first = null;
        _ = window.Dispatcher.InvokeAsync(() => first = Of(WindowBar.GetBar(window)!), System.Windows.Threading.DispatcherPriority.Loaded);
        window.Show();
        Assert.True(Sta.Until(() => first is not null));
        return first!.Value;
    }

    /// <summary>A page that got shorter while its window was away is no longer scrolled. One that did not still is.</summary>
    [Theory]
    [InlineData(900, true)]
    [InlineData(50, false)]
    public void AWindowWithoutPartsLooksAtItsPageWhenItComesBack(double height, bool scrolled) => Sta.Run(() =>
    {
        Window window = Open();
        try
        {
            Border words = new() { Height = 900 };
            ScrollViewer page = new() { Content = words };
            window.Content = page;
            Looks.Settle(window);
            page.ScrollToVerticalOffset(50);
            Looks.Settle(window);
            Assert.True(WindowBar.GetScrolled(window));
            window.Hide();
            words.Height = height;
            window.UpdateLayout();
            Looks.Settle(window);
            Assert.Equal(scrolled ? 50 : 0, page.VerticalOffset);
            window.Show();
            Looks.Settle(window);
            Assert.Equal(scrolled, WindowBar.GetScrolled(window));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ThePartThatWentWhileTheWindowWasAwayTakesItsColourWithIt() => Sta.Run(() =>
    {
        Window window = Open(over: BarOver.Page);
        try
        {
            DockPanel all = new() { Children = { Part(BarOver.Picture, 100), new Border() } };
            window.Content = all;
            Looks.Settle(window);
            Assert.Equal(Token(window, "TitleBarSky"), Of(WindowBar.GetBar(window)!));
            window.Hide();
            all.Children.RemoveAt(0);
            Looks.Settle(window);
            Assert.Equal(Token(window, "TitleBar"), FirstBack(window));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void TheFamilysPartsSayWhatTheyAre() => Sta.Run(() =>
    {
        BrandHeader band = new();
        BrandTheme.Use(band, BrandMode.Light);
        band.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Banner");
        Assert.Equal((BarOver.Picture, BarOver.Notice, BarOver.Band),
            (WindowBar.GetUnder(new RingPicture()), WindowBar.GetUnder(new NoticeStrip()), WindowBar.GetUnder(band)));
    });

    [Fact]
    public void ItsPictures() => Sta.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is not { Length: > 0 } dir) { return; }
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            foreach (BrandMode mode in (BrandMode[])[BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast])
            {
                foreach ((ResizeMode sizes,
                    BarOver over) in ((ResizeMode, BarOver)[])[(ResizeMode.CanMinimize, BarOver.Page),
                        (ResizeMode.CanMinimize, BarOver.Picture), (ResizeMode.CanMinimize, BarOver.Band),
                        (ResizeMode.CanMinimize, BarOver.Notice),
                        (ResizeMode.CanResize, BarOver.Page)])
                {
                    Window window = Open(sizes, mode, title: "Puddle Jumper settings", over: over);
                    try
                    {
                        void Look(string name)
                        {
                            Looks.Settle(window);
                            foreach (Border fill in Looks.Walk(window).OfType<Border>())
                            {
                                fill.BeginAnimation(UIElement.OpacityProperty, null);
                            }
                            foreach (double scale in (double[])[1, 1.5])
                            {
                                Save(Looks.Picture(window, scale, Colors.White), dir,
                                    $"bar-{sizes.ToString().ToLowerInvariant()}-{over.ToString().ToLowerInvariant()}-{name}-"
                                        + $"{mode.ToString().ToLowerInvariant()}-{scale * 100:0}"
                                        + $"{(percent > 100 ? "-text" + percent : "")}.png");
                            }
                        }
                        Look("inactive");
                        Activate(window, on: true);
                        Look("active");
                        Button close = Named(window, "Close"), corner = Named(window, "Move window");
                        close.SetValue((DependencyPropertyKey)Pointed.GetValue(null)!, true);
                        Look("close");
                        close.SetValue((DependencyPropertyKey)Pointed.GetValue(null)!, false);
                        corner.SetValue((DependencyPropertyKey)Pointed.GetValue(null)!, true);
                        Look("corner");
                    }
                    finally { window.Close(); }
                }
            }
        }
    });

    private static void Save(BitmapSource picture, string dir, string name)
    {
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        _ = Directory.CreateDirectory(dir);
        using FileStream file = File.Create(Path.Join(dir, name));
        png.Save(file);
    }
}
