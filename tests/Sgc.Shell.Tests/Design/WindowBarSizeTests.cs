// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;
using static Sgc.Shell.Tests.Design.BarWindows;

namespace Sgc.Shell.Tests.Design;

/// <summary>The size and place of a window with the family's title bar, maximised and not.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class WindowBarSizeTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>A window as high as its content opens in the middle of its owner,
    /// though WPF places it while Windows' own caption is still counted.</summary>
    [HiddenDesktopFact]   // on a real screen: WPF puts a window in the middle of its owner only there
    public void AWindowAsHighAsItsContentOpensInTheMiddle() => Sta.Run(() =>
    {
        Window owner = Open(at: new Point(150, 60));
        Window window = new()
        {
            Title = "Sample",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            Content = new Border { Height = 180 },
            ResizeMode = ResizeMode.CanMinimize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        BrandTheme.Use(window, BrandMode.Light);
        WindowBar.Give(window, Mark());
        window.Show();
        try
        {
            Looks.Settle(window);
            output.WriteLine($"owner {owner.Left}, {owner.Top}, {owner.ActualWidth} x {owner.ActualHeight}; window {window.Left}, "
                + $"{window.Top}, {window.ActualWidth} x {window.ActualHeight}");
            Assert.Equal(owner.Top + (owner.ActualHeight / 2), window.Top + (window.ActualHeight / 2), 1.0);
            Assert.Equal(owner.Left + (owner.ActualWidth / 2), window.Left + (window.ActualWidth / 2), 1.0);
        }
        finally
        {
            window.Close();
            owner.Close();
        }
    });

    /// <summary>One left at the bottom of the screen comes back there.</summary>
    [HiddenDesktopFact]
    public void AWindowLeftAtTheBottomComesBackThere() => Sta.Run(() =>
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sgc-shell-" + Guid.NewGuid().ToString("N"));
        using IDisposable places = Placement.UseFile(System.IO.Path.Combine(folder, "windows.json"));
        Window Again()
        {
            Window window = new()
            {
                Title = "Sample",
                Width = 420,
                SizeToContent = SizeToContent.Height,
                Content = new Border { Height = 180 },
                ResizeMode = ResizeMode.CanMinimize,
                ShowInTaskbar = false,
                ShowActivated = false
            };
            window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
            BrandTheme.Use(window, BrandMode.Light);
            Placement.SetRemembers(window, "sample");   // before the bar, as in a window's XAML
            WindowBar.Give(window, Mark());
            window.Show();
            Looks.Settle(window);
            return window;
        }
        try
        {
            Window first = Again();
            Rect area = SystemParameters.WorkArea;
            (first.Left, first.Top) = (area.Right - first.ActualWidth, area.Bottom - first.ActualHeight);
            Looks.Settle(first);
            (double left, double top) = (first.Left, first.Top);
            first.Close();
            Assert.True(Placement.FinishSaving());
            Window second = Again();
            output.WriteLine($"left at {left}, {top}; back at {second.Left}, {second.Top}");
            (double leftNow, double topNow) = (second.Left, second.Top);
            second.Close();
            Assert.Equal((left, top), (leftNow, topNow));
        }
        finally { System.IO.Directory.Delete(folder, recursive: true); }
    });

    /// <summary>One with more in it than the screen has room for ends at the screen's edge, not a border's width below it.</summary>
    [Fact]
    public void AWindowWithTooMuchInItEndsAtTheScreensEdge() => Sta.Run(() =>
    {
        Rect area = new(-10000, -10000, 1366, 720);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        Window window = new()
        {
            Title = "Sample",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            Content = new ScrollViewer { Content = new Border { Height = 2000 } },
            ResizeMode = ResizeMode.CanMinimize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Left = area.Left + 200,
            Top = area.Top + 300,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        BrandTheme.Use(window, BrandMode.Light);
        WindowBar.Give(window, Mark());
        ScrollAccess.FitToScreen(window);
        window.Show();
        try
        {
            Looks.Settle(window);
            Rect seen = SeenFrame.Of(window);
            output.WriteLine($"seen {seen} in {area}");
            Assert.True(seen.Top >= area.Top - 0.5 && seen.Bottom <= area.Bottom + 0.5, $"{seen} is not inside {area}");
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact(RealScreen = true)]
    public void ItsContentFillsTheWindowAndMaximisedTheWholeUsableScreen() => Sta.Run(() =>
    {
        foreach (ResizeMode sizes in (ResizeMode[])[ResizeMode.CanMinimize, ResizeMode.CanResize])
        {
            Window window = Open(sizes, at: new Point(200, 100));
            try
            {
                // the last is a window made its own size again
                foreach (WindowState state in (WindowState[])[WindowState.Normal, WindowState.Maximized, WindowState.Normal])
                {
                    if (sizes == ResizeMode.CanMinimize && state == WindowState.Maximized) { continue; }
                    window.WindowState = state;
                    Looks.Settle(window);
                    FrameworkElement bar = WindowBar.GetBar(window)!, frame = (FrameworkElement)window.Template.FindName("AFrame", window);
                    _ = Native.GetWindowRect(Handle(window), out Box outer);
                    _ = Native.GetClientRect(Handle(window), out Box inner);
                    Point start = bar.PointToScreen(new Point(0, 0)),
                        end = frame.PointToScreen(new Point(frame.ActualWidth, frame.ActualHeight));
                    double dpi = VisualTreeHelper.GetDpi(window).DpiScaleX;
                    Rect area = SystemParameters.WorkArea;
                    area.Scale(dpi, dpi);
                    output.WriteLine($"{sizes} {state}: window {outer}, client {inner}, bar from {start}, frame to {end}, root "
                        + $"{Looks.ClientSize(window)}, actual {window.ActualWidth} x {window.ActualHeight}, area {area}, beyond "
                        + $"{WindowBar.GetBeyond(window)}");
                    Rect full = state == WindowState.Maximized
                        ? area
                        : new Rect(outer.Left, outer.Top, outer.Right - outer.Left, outer.Bottom - outer.Top);
                    Assert.Equal((full.Left, full.Top), (start.X, start.Y));
                    Assert.Equal(full.Right, end.X, 1.01);
                    Assert.Equal(full.Bottom, end.Y, 1.01);
                }
            }
            finally { window.Close(); }
        }
    });

    /// <summary>A window whose inside covers the whole screen counts as a full screen one,
    /// and a taskbar that hides itself would not come back.</summary>
    [HiddenDesktopFact(RealScreen = true)]
    public void MaximisedItLeavesTwoPixelsWhereATaskbarHides() => Sta.Run(() =>
    {
        try
        {
            foreach ((int edge,
                FlowDirection reads) in new[] { (0, FlowDirection.LeftToRight), (1, FlowDirection.LeftToRight),
                    (2, FlowDirection.LeftToRight), (3, FlowDirection.LeftToRight), (0, FlowDirection.RightToLeft),
                    (2, FlowDirection.RightToLeft) })
            {
                HiddenTaskbar.HidesAt = asked => asked == edge;
                Window window = Open(ResizeMode.CanResize, at: new Point(200, 100));
                window.FlowDirection = reads;
                try
                {
                    IntPtr handle = Handle(window);
                    window.WindowState = WindowState.Maximized;
                    Looks.Settle(window);
                    // the usable part of the screen stands for all of it (HiddenTaskbar.HidesAt)
                    double dpi = VisualTreeHelper.GetDpi(window).DpiScaleX;
                    int across = (int)Math.Round(SystemParameters.WorkArea.Width * dpi),
                        down = (int)Math.Round(SystemParameters.WorkArea.Height * dpi);
                    _ = Native.GetWindowRect(handle, out Box outer);
                    int frame = -outer.Left;
                    Assert.True(frame > 0, $"no frame beyond the screen: {outer}");
                    FrameworkElement bar = WindowBar.GetBar(window)!, whole = (FrameworkElement)window.Template.FindName("AFrame", window);
                    // the points change sides where the window is mirrored
                    Rect filled = new(whole.PointToScreen(default), whole.PointToScreen(new Point(whole.ActualWidth, whole.ActualHeight)));
                    (Point start, Point end) = (filled.TopLeft, filled.BottomRight);
                    _ = Native.GetWindowRect(handle, out outer);
                    _ = Native.GetClientRect(handle, out Box inner);
                    output.WriteLine($"edge {edge} {reads}: bar from {start}, frame to {end}, screen {across} x {down}, window {outer}, "
                        + $"inside {inner}, most {window.MaxWidth} x {window.MaxHeight}, beyond {WindowBar.GetBeyond(window)}");
                    Assert.Equal((edge == 0 ? 2 : 0, edge == 1 ? 2 : 0), (start.X, start.Y));
                    Assert.Equal(across - (edge == 2 ? 2 : 0), end.X, 1.01);
                    Assert.Equal(down - (edge == 3 ? 2 : 0), end.Y, 1.01);
                    Assert.True(edge switch { 0 or 2 => inner.Right == across + frame - 2, _ => inner.Bottom == down + frame - 2 },
                        $"edge {edge}: the inside is {inner}");
                    Assert.Equal(Caption, Native.SendMessage(handle, 0x84, IntPtr.Zero, At(bar, 100, bar.ActualHeight - 2)));
                    Assert.Equal(Client, Native.SendMessage(handle, 0x84, IntPtr.Zero, At(bar, 100, bar.ActualHeight + 4)));

                    HiddenTaskbar.HidesAt = static _ => false;   // the taskbar stops hiding while the window stays maximised
                    // SWP_FRAMECHANGED, and no move, size, order or activation
                    Assert.True(Native.SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, 0x37));
                    Looks.Settle(window);
                    filled = new(whole.PointToScreen(default), whole.PointToScreen(new Point(whole.ActualWidth, whole.ActualHeight)));
                    Assert.Equal(new Point(0, 0), filled.TopLeft);
                    Assert.Equal(across, filled.Right, 1.01);
                    Assert.Equal(down, filled.Bottom, 1.01);
                }
                finally { window.Close(); }
            }
        }
        finally { HiddenTaskbar.HidesAt = null; }
    });

    [HiddenDesktopFact]
    public void AMaximisedWindowOfWindowsOwnIsFilledToo() => Sta.Run(() =>
    {
        Border page = new();
        Window window = new()
        {
            Title = "Sample",
            Content = page,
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
        window.Show();
        try
        {
            Size Short()
            {
                Looks.Settle(window);
                _ = Native.GetClientRect(Handle(window), out Box inner);
                double dpi = VisualTreeHelper.GetDpi(window).DpiScaleX;
                output.WriteLine($"{window.WindowState}: client {inner}, page {page.ActualWidth * dpi} x {page.ActualHeight * dpi}, most "
                    + $"{window.MaxWidth} x {window.MaxHeight}");
                return new Size(Math.Abs(inner.Right - (page.ActualWidth * dpi)), Math.Abs(inner.Bottom - (page.ActualHeight * dpi)));
            }
            _ = Short();
            window.WindowState = WindowState.Maximized;
            Size left = Short();
            window.WindowState = WindowState.Normal;
            _ = Short();
            Assert.False(double.IsInfinity(window.MaxWidth));
            Assert.InRange(left.Width, 0, 1.01);
            Assert.InRange(left.Height, 0, 1.01);
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void AWindowSizedToItsContentFitsItWhenFirstShown() => Sta.Run(() =>
    {
        Window window = Open(at: new Point(200, 100), fit: true);
        try
        {
            Size inside = Looks.ClientSize(window);
            output.WriteLine($"inside {inside}, window {window.ActualWidth} x {window.ActualHeight}, hidden border "
                + $"{HiddenBorder.Of(Handle(window))}");
            Assert.Equal(300, inside.Width, 1.0);
            Assert.Equal(32 + 80, inside.Height, 1.0);
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void TheEdgeAPersonSeesIsTheWindowsOwn() => Sta.Run(() =>
    {
        foreach (ResizeMode sizes in (ResizeMode[])[ResizeMode.CanMinimize, ResizeMode.CanResize])
        {
            Window window = Open(sizes, at: new Point(200, 100));
            try
            {
                output.WriteLine($"{sizes}: {HiddenBorder.Of(Handle(window))}");
                Assert.Equal(default, HiddenBorder.Of(Handle(window)));
            }
            finally { window.Close(); }
        }
    });
}
