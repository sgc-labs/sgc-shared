// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sgc.Shell.Design;
using Sgc.TestSupport;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell.Tests;

/// <summary>
/// Real windows dropped near one another (<see cref="WindowSnap"/>). The screen is a made-up area far from any real one, unless a test
/// needs Windows' own: a drag is the messages Windows sends for one. Every place here is the frame a person sees, in the units Windows
/// gives this thread for a window's rectangle: the screen's pixels, unless Windows scales the program.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed partial class WindowSnapWindowTests
{
    private const int EnterSizeMove = 0x0231, ExitSizeMove = 0x0232, Moving = 0x0216, Sizing = 0x0214;

    /// <summary>The made-up screen, in the same units.</summary>
    private static readonly PixelRect Area = new(-20000, -20000, -20000 + 2880, -20000 + 1560);

    /// <summary>The made-up screen, the off key, and the windows of one test, which it closes.</summary>
    private sealed class Desk : IDisposable
    {
        private readonly List<IDisposable> _held = [];
        private readonly List<Window> _open = [];

        internal Desk(bool realScreen = false)
        {
            if (realScreen) { return; }
            _held.Add(ScrollAccess.UseWorkArea(InUnits));
            _held.Add(WindowSnap.UseScreen(_ => Area, () => Alt, () => Arranged));
        }

        internal bool Alt { get; set; }

        internal bool Arranged { get; set; }

        private static Rect? InUnits(Window window)
        {
            double scale = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            return new Rect(Area.Left / scale, Area.Top / scale, (Area.Right - Area.Left) / scale, (Area.Bottom - Area.Top) / scale);
        }

        /// <summary>Opens a window that snaps, with its frame's top left there.</summary>
        internal Window Open(int left, int top, double width = 420, double height = 376, ResizeMode sizes = ResizeMode.CanResize,
            bool snaps = true, Window? window = null)
        {
            window ??= new Window();
            (window.Width, window.Height, window.ResizeMode) = (width, height, sizes);
            (window.WindowStartupLocation, window.Left, window.Top) = (WindowStartupLocation.Manual, -13000, -13000);
            (window.ShowActivated, window.ShowInTaskbar) = (false, false);
            WindowSnap.SetSnaps(window, snaps);
            ScrollAccess.FitToScreen(window);
            _open.Add(window);
            window.Show();
            PutFrame(window, left, top);
            Looks.Settle(window);
            PutFrame(window, left, top);
            Assert.Equal((left, top), (Frame(window).Left, Frame(window).Top));
            return window;
        }

        public void Dispose()
        {
            foreach (Window window in _open) { window.Close(); }
            foreach (IDisposable each in _held) { each.Dispose(); }
        }
    }

    private static IntPtr HandleOf(Window window) => new WindowInteropHelper(window).Handle;

    /// <summary>What a person sees of it, in the units this thread is given its rectangle in.</summary>
    private static PixelRect Frame(Window window)
    {
        PixelRect outer = Outer(window);
        Thickness hidden = SeenFrame.Borders(window);
        return new PixelRect(outer.Left + (int)hidden.Left, outer.Top + (int)hidden.Top, outer.Right - (int)hidden.Right,
            outer.Bottom - (int)hidden.Bottom);
    }

    private static PixelRect Outer(Window window)
    {
        Assert.True(NativeMethods.GetWindowRect(HandleOf(window), out PixelRect outer));
        return outer;
    }

    private static void PutFrame(Window window, int left, int top)
    {
        PixelRect outer = Outer(window), frame = Frame(window);
        Placement.MoveTo(HandleOf(window), outer.At(outer.Left + left - frame.Left, outer.Top + top - frame.Top));
    }

    private static void Tell(Window window, int message)
    {
        PixelRect outer = Outer(window);
        _ = NativeMethods.SendMessageW(HandleOf(window), message, IntPtr.Zero, ref outer);
    }

    /// <summary>Acts as a person who drags a window by its title bar and lets go with its frame's top left there.</summary>
    private static void Drag(Window window, int left, int top, Action? inHand = null)
    {
        using IDisposable held = ScreenFollower.UseHeld(w => ReferenceEquals(w, window));
        Tell(window, EnterSizeMove);
        Tell(window, Moving);
        PutFrame(window, left, top);
        inHand?.Invoke();
        Tell(window, ExitSizeMove);
    }

    private static void AssertAt(int left, int top, Window window) => Assert.Equal((left, top), (Frame(window).Left, Frame(window).Top));

    /// <summary>Opens a window in the middle of the screen and one far from it, drags the second to the right of the first, 6 pixels away
    /// and 5 lower, and says whether it went to meet it.</summary>
    private static bool Meets(Desk desk, Window still, Action? before = null)
    {
        Window dragged = desk.Open(Area.Left + 1800, Area.Top + 900, 425, 129, ResizeMode.NoResize);
        before?.Invoke();
        PixelRect at = Frame(still);
        Drag(dragged, at.Right + 6, at.Top + 5);
        PixelRect now = Frame(dragged);
        bool met = now.Left == at.Right && now.Top == at.Top;
        Assert.True(met || (now.Left == at.Right + 6 && now.Top == at.Top + 5),
            $"dropped at {at.Right + 6}, {at.Top + 5} and now at {now.Left}, {now.Top}");
        return met;
    }

    [Theory]
    [InlineData(ResizeMode.CanResize)]
    [InlineData(ResizeMode.CanMinimize)]
    public void AWindowDroppedNearAnotherMeetsItSeenEdgeToSeenEdgeAndOnlyItMoves(ResizeMode sizes) => Sta.Run(() =>
    {
        using Desk desk = new();
        Window still = desk.Open(Area.Left + 600, Area.Top + 300, sizes: sizes);
        PixelRect before = Outer(still);
        Window meter = desk.Open(Area.Left + 1800, Area.Top + 900, 425, 129);
        (double width, double height) = (meter.ActualWidth, meter.ActualHeight);
        PixelRect at = Frame(still);
        Drag(meter, at.Right + 6, at.Top - 5);
        AssertAt(at.Right, at.Top, meter);
        Drag(meter, at.Left + 7, at.Bottom - 4);
        AssertAt(at.Left, at.Bottom, meter);
        Assert.Equal((width, height), (meter.ActualWidth, meter.ActualHeight));
        Assert.Equal(before, Outer(still));
        Drag(still, Area.Left + 1200, Area.Top + 500);   // and nothing follows
        AssertAt(at.Left, at.Bottom, meter);
    });

    /// <summary>In hand and near, a light stands where the two will touch; it moves with the window and goes when the window is let go of.
    /// It is never there for a window far away, or while Alt is held.</summary>
    [Fact]
    public void ALightStandsWhereTheTwoWillTouchOnlyWhileTheWindowIsInHandAndNear() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window still = desk.Open(Area.Left + 600, Area.Top + 300);
        Window dragged = desk.Open(Area.Left + 1800, Area.Top + 900, 425, 429);
        PixelRect at = Frame(still);
        double scale = VisualTreeHelper.GetDpi(dragged).DpiScaleX;
        int near = at.Right + (int)(18 * scale), lower = at.Top + (int)(60 * scale), deep = (int)Math.Round(EdgeLines.Depth * scale);
        Drag(dragged, near, lower, inHand: () =>
        {
            Tell(dragged, Moving);
            PixelRect light = new(at.Right - deep, lower, at.Right, at.Bottom);
            Assert.Equal([light], WindowSnap.LinesOf(dragged));
            double faint = StrengthOf(LineWindows()[0]);
            PutFrame(dragged, at.Right + (int)(6 * scale), lower + 30);
            Tell(dragged, Moving);
            Assert.Equal([light with { Top = lower + 30 }], WindowSnap.LinesOf(dragged));
            Assert.InRange(StrengthOf(LineWindows()[0]), faint + 0.5, 1);
            desk.Alt = true;
            Tell(dragged, Moving);
            Assert.Empty(WindowSnap.LinesOf(dragged));
            desk.Alt = false;
            PutFrame(dragged, at.Right + (int)(40 * scale), lower);
            Tell(dragged, Moving);
            Assert.Empty(WindowSnap.LinesOf(dragged));
            PutFrame(dragged, Area.Left + 700, Area.Top + 5);
            Tell(dragged, Moving);   // the edge of the screen
            PixelRect mine = Frame(dragged);
            Assert.Equal([new PixelRect(mine.Left, Area.Top, mine.Right, Area.Top + deep)], WindowSnap.LinesOf(dragged));
            PutFrame(dragged, near, lower);
            Tell(dragged, Moving);
            _ = Assert.Single(WindowSnap.LinesOf(dragged));
        });
        Assert.Empty(WindowSnap.LinesOf(dragged));
        AssertAt(at.Right, lower, dragged);
    });

    private static double StrengthOf(HwndSource light) => ((Border)light.RootVisual).Child.Opacity;

    [Theory]
    [InlineData(20, 0)]
    [InlineData(12, 0.5)]
    [InlineData(4, 1)]
    [InlineData(0, 1)]
    public void ALightGrowsAsTheWindowComesNearer(double away, double strength) => Assert.Equal(strength, EdgeLines.StrengthAt(away), 6);

    /// <summary>In light it is the darker shade and more of it, to be seen on white.</summary>
    [Theory]
    [InlineData(BrandMode.Dark, "Brand.Accent", 0.50, 0.18)]
    [InlineData(BrandMode.Light, "Brand.AccentPressed", 0.75, 0.30)]
    public void TheLightIsAGlowWithAFineLineInTheShadeOfTheAppsTheme(BrandMode mode, string shade, double line, double glow) => Sta.Run(() =>
    {
        using IDisposable look = BrandTheme.Force(mode);
        using Desk desk = new();
        Window dragged = desk.Open(Area.Left + 600, Area.Top + 300, window: Demo("In your hand", "", mode));
        Color accent = ((SolidColorBrush)dragged.FindResource(shade)).Color;
        Drag(dragged, Area.Left + 6, Area.Top + 300, inHand: () =>
        {
            Tell(dragged, Moving);
            Border[] parts = [.. ((Panel)((Border)Assert.Single(LineWindows()).RootVisual).Child).Children.OfType<Border>()];
            Assert.Equal(Part(glow), ((LinearGradientBrush)parts[0].Background).GradientStops[0].Color);
            Assert.Equal(Part(line), ((SolidColorBrush)parts[1].Background).Color);
        });
        AssertNoneStays();

        Color Part(double part) => Color.FromArgb((byte)Math.Round(255 * part), accent.R, accent.G, accent.B);
    });

    /// <summary>A gradient would be lost in high contrast: a plain line, as strong far away as near.</summary>
    [Fact]
    public void InHighContrastTheLightIsAPlainLine() => Sta.Run(() =>
    {
        using IDisposable contrast = BrandTheme.Force(BrandMode.HighContrast);
        using Desk desk = new();
        Window dragged = desk.Open(Area.Left + 600, Area.Top + 300);
        double scale = VisualTreeHelper.GetDpi(dragged).DpiScaleX;
        Drag(dragged, Area.Left + (int)(17 * scale), Area.Top + 300, inHand: () =>
        {
            Tell(dragged, Moving);
            PixelRect line = Assert.Single(WindowSnap.LinesOf(dragged));
            Assert.Equal((Area.Left, Area.Left + (int)Math.Round(EdgeLines.PlainDepth * scale)), (line.Left, line.Right));
            Panel light = (Panel)((Border)LineWindows()[0].RootVisual).Child;
            Assert.Equal((1.0, 0), (light.Opacity, light.Children.Count));
            Assert.Equal(byte.MaxValue, Assert.IsType<SolidColorBrush>(light.Background).Color.A);
        });
        AssertNoneStays();
    });

    /// <summary>The gallery's demo: a window as large as an app's main window and a narrow one, both of the family.</summary>
    private static Window Demo(string name, string state, BrandMode mode)
    {
        TextBlock title = new() { Text = name, FontSize = 16, FontWeight = FontWeights.SemiBold },
            line = new() { Text = state, FontSize = 14, Margin = new Thickness(16) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Brand.HeaderText");
        line.SetResourceReference(TextBlock.ForegroundProperty, "Brand.Text");
        Border band = new() { Child = title, Padding = new Thickness(16, 4, 16, 12) };
        band.SetResourceReference(Border.BackgroundProperty, "Brand.Header");
        DockPanel.SetDock(band, Dock.Top);
        DockPanel page = new();
        page.Children.Add(band);
        page.Children.Add(line);
        Window window = new() { Content = page, Title = name };
        BrandTheme.Use(window, mode);
        window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
        BrandTitleBar.Apply(window, mode, hideTitle: true);
        return window;
    }

    /// <summary>
    /// Draws the two windows where they came to rest, each filling its seen frame, title bar included: a client area's picture holds no
    /// title bar, so that strip is the band's colour without Windows' buttons.
    /// </summary>
    private static RenderTargetBitmap Together(Window[] windows, double scale, Color backdrop)
    {
        const int Room = 24;
        double drawnAt = PresentationSource.FromVisual(windows[0])!.CompositionTarget!.TransformToDevice.M11;
        PixelRect[] frames = [.. windows.Select(Frame)];
        int left = frames.Min(f => f.Left), top = frames.Min(f => f.Top);
        int Across(int x) => Room + (int)Math.Round((x - left) * scale / drawnAt);
        int Down(int y) => Room + (int)Math.Round((y - top) * scale / drawnAt);
        int width = Across(frames.Max(f => f.Right)) + Room, height = Down(frames.Max(f => f.Bottom)) + Room;
        DrawingVisual page = new();
        using (DrawingContext dc = page.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(backdrop), null, new Rect(0, 0, width, height));
            foreach ((Window window, PixelRect frame) in windows.Zip(frames))
            {
                Rect seen = new(new Point(Across(frame.Left), Down(frame.Top)), new Point(Across(frame.Right), Down(frame.Bottom)));
                Point client = window.PointToScreen(new Point(0, 0));
                BitmapSource picture = Looks.Picture(window, scale, ((SolidColorBrush)window.FindResource("Brand.Window")).Color);
                dc.PushClip(new RectangleGeometry(seen));
                dc.DrawRectangle((Brush)window.FindResource("Brand.Header"), null, seen);
                dc.DrawImage(picture, new Rect(Across((int)client.X), Down((int)client.Y), picture.PixelWidth, picture.PixelHeight));
                dc.Pop();
                double edge = Math.Round(scale, MidpointRounding.AwayFromZero);   // as Windows scales its frame
                dc.DrawRectangle(null, new Pen((Brush)window.FindResource("Brand.HeaderRim"), edge),
                    Rect.Inflate(seen, -edge / 2, -edge / 2));
            }
            foreach (HwndSource light in LineWindows())
            {
                Assert.True(NativeMethods.GetWindowRect(light.Handle, out PixelRect line));
                Matrix units = light.CompositionTarget!.TransformToDevice;
                RenderTargetBitmap drawn = new(line.Right - line.Left, line.Bottom - line.Top, 96 * units.M11, 96 * units.M22,
                    PixelFormats.Pbgra32);
                light.RootVisual.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
                drawn.Render(light.RootVisual);
                Point from = new(Across(line.Left), Down(line.Top));
                dc.DrawImage(drawn, new Rect(from, new Point(Across(line.Right), Down(line.Bottom))));
            }
        }
        RenderTargetBitmap together = new(width, height, 96, 96, PixelFormats.Pbgra32);
        together.Render(page);
        together.Freeze();
        return together;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASnappedPairShowsNothingBetweenTheTwoWindowsAndIsDrawnForTheGallery(bool stacked) => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        Color backdrop = Color.FromRgb(0xFF, 0x00, 0xFF);   // a colour no window has, so that any of it between the two is found
        foreach (BrandMode mode in (BrandMode[])[BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast])
        {
            using Desk desk = new();
            Window still = desk.Open(Area.Left + 600, Area.Top + 300, sizes: ResizeMode.CanMinimize,
                window: Demo("First window", "This one stays where it is.", mode));
            Window dragged = desk.Open(Area.Left + 1800, Area.Top + 900, 300, 160, ResizeMode.CanMinimize,
                window: Demo("Second window", "This one was dropped beside it.", mode));
            PixelRect at = Frame(still);
            Drag(dragged, stacked ? at.Left + 6 : at.Right + 6, stacked ? at.Bottom + 6 : at.Top + 6);
            AssertAt(stacked ? at.Left : at.Right, stacked ? at.Bottom : at.Top, dragged);
            if (mode == BrandMode.HighContrast)
            {
                foreach (Window window in (Window[])[still, dragged])
                {
                    ContrastStandIn.Set(window.Resources, on: true);
                    Looks.Settle(window);
                }
            }
            foreach (double scale in (double[])[1.0, 1.5])
            {
                BitmapSource picture = Together([still, dragged], scale, backdrop);
                byte[] pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
                picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
                int along = 24 + (int)(60 * scale);   // a line through both windows, from room to room
                int length = stacked ? picture.PixelHeight : picture.PixelWidth;
                int between = Enumerable.Range(24, length - 48).Count(i =>
                {
                    int pixel = (stacked ? (i * picture.PixelWidth) + along : (along * picture.PixelWidth) + i) * 4;
                    return pixels[pixel] == backdrop.B && pixels[pixel + 1] == backdrop.G && pixels[pixel + 2] == backdrop.R;
                });
                Assert.Equal(0, between);

                Keep("snapped", mode, scale);
            }
            // last, as drawing a window in hand ends its move
            Drag(dragged, stacked ? at.Left + 6 : at.Right + 6, stacked ? at.Bottom + 6 : at.Top + 6, inHand: () =>
            {
                Tell(dragged, Moving);
                Keep("meeting", mode, 1);
            });

            void Keep(string name, BrandMode mode, double scale)
            {
                if (dir is null) { return; }
                PngBitmapEncoder png = new();
                png.Frames.Add(BitmapFrame.Create(Together([still, dragged], scale, Color.FromRgb(0x7A, 0x86, 0x92))));
                using FileStream file = File.Create(Path.Join(dir,
                    $"{name}-{(stacked ? "stacked" : "side-by-side")}-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                png.Save(file);
            }
        }
    });

    [Fact]
    public void AWindowDroppedNearACornerOfItsScreenGoesFlushAndStaysThereWhenItIsFittedAgain() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 600, Area.Top + 300);
        PixelRect frame = Frame(window);
        int left = Area.Right - (frame.Right - frame.Left), top = Area.Bottom - (frame.Bottom - frame.Top);
        Drag(window, left - 6, top + 5);
        AssertAt(left, top, window);
        ScreenFollower.Of(window).Refit(force: true);
        Looks.Settle(window);
        AssertAt(left, top, window);
        Drag(window, Area.Left + 7, Area.Top + 7);
        AssertAt(Area.Left, Area.Top, window);
    });

    [Fact]
    public void AWindowLeftFlushAgainstAnEdgeReopensThere() => Sta.Run(() =>
    {
        string folder = Path.Join(Path.GetTempPath(), "sgc-snap-" + Guid.NewGuid().ToString("N"));
        try
        {
            using IDisposable places = Placement.UseFile(Path.Join(folder, "windows.json"), _ => Area);
            PixelRect was;
            using (Desk desk = new())
            {
                Window first = new();
                Placement.SetRemembers(first, "main");
                desk.Open(Area.Left + 600, Area.Top + 300, window: first);
                PixelRect frame = Frame(first);
                Drag(first, Area.Right - (frame.Right - frame.Left) + 4, Area.Bottom - (frame.Bottom - frame.Top) + 4);
                was = Frame(first);
                Assert.Equal((Area.Right, Area.Bottom), (was.Right, was.Bottom));
            }
            using (Desk desk = new())
            {
                Window again = new() { Width = 420, Height = 376, ShowActivated = false, ShowInTaskbar = false };
                Placement.SetRemembers(again, "main");
                ScrollAccess.FitToScreen(again);
                again.Show();
                Looks.Settle(again);
                Assert.Equal(was, Frame(again));
                again.Close();
            }
        }
        finally
        {
            _ = Placement.FinishSaving();
            if (Directory.Exists(folder)) { Directory.Delete(folder, recursive: true); }
        }
    });

    [Fact]
    public void AltHeldWhileLettingGoLeavesTheWindowWhereItWasDropped() => Sta.Run(() =>
    {
        using Desk desk = new() { Alt = true };
        Window still = desk.Open(Area.Left + 600, Area.Top + 300);
        Assert.False(Meets(desk, still));
        desk.Alt = false;
        Assert.True(Meets(desk, still));
    });

    [Fact]
    public void TheMetersSeeThroughWindowIsMetAtTheEdgeItDraws() => Sta.Run(() =>
    {
        // a borderless window that Windows draws no frame or shadow for:
        // Windows' frame of it is the whole window, and so is the edge it draws (MALP's MeterWindow.xaml)
        using Desk desk = new();
        Window still = desk.Open(Area.Left + 600, Area.Top + 300);
        Window meter = desk.Open(Area.Left + 1800, Area.Top + 900, 425, 129, ResizeMode.NoResize, window: new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Content = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.White,
                Background = Brushes.Black
            },
        });
        Assert.Equal(Outer(meter), Frame(meter));
        PixelRect at = Frame(still);
        Drag(meter, at.Right + 6, at.Top + 5);
        AssertAt(at.Right, at.Top, meter);
        Drag(meter, Area.Left + 9, Area.Top + 9);
        AssertAt(Area.Left, Area.Top, meter);
        PixelRect alone = Frame(meter);
        Drag(still, alone.Left + 4, alone.Bottom + 6);   // and a main window meets the meter
        AssertAt(alone.Left, alone.Bottom, still);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LettingGoOfAltAfterADropOpensNoMenuAndTheNextAltIsAsUsual(bool pressedInHand) => Sta.Run(() =>
    {
        using Desk desk = new();
        // the menu Windows asks for when Alt is let go of, and the key as WPF hears of it, which shows its access keys
        int menus = 0, seen = 0;
        Window window = new();
        // before the snap adds its own: WPF asks the newest hook first, so a menu the snap refuses does not reach this one
        HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!.AddHook(MenuAskedFor);
        desk.Open(Area.Left + 600, Area.Top + 300, window: window);
        ThreadMessageEventHandler heard = (ref MSG message, ref bool _) =>
        {
            if (message.message == KeyUp && message.wParam == AltKey) { seen++; }
        };
        ComponentDispatcher.ThreadPreprocessMessage += heard;
        try
        {
            if (!pressedInHand) { Press(window, KeyDown, Down); }
            Tell(window, EnterSizeMove);
            Tell(window, Moving);
            PutFrame(window, Area.Left + 5, Area.Top + 5);
            // Windows' move loop hands it to the window itself
            if (pressedInHand) { _ = NativeMethods.SendMessageW(HandleOf(window), KeyDown, AltKey, (IntPtr)Down); }
            desk.Alt = true;
            Tell(window, ExitSizeMove);
            AssertAt(Area.Left + 5, Area.Top + 5, window);
            Press(window, KeyDown, Again);
            desk.Alt = false;
            Press(window, KeyUp, Up);
            Assert.Equal((0, 0), (menus, seen));
            Press(window, KeyDown, Down);
            Press(window, KeyUp, Up);
            Assert.Equal((1, 1), (menus, seen));
        }
        finally { ComponentDispatcher.ThreadPreprocessMessage -= heard; }

        IntPtr MenuAskedFor(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // WM_SYSCOMMAND, SC_KEYMENU: answered here, or a menu would wait for a key
            if (message == 0x0112 && (wParam.ToInt64() & 0xFFF0) == 0xF100) { (menus, handled) = (menus + 1, true); }
            return IntPtr.Zero;
        }
    });

    private const int KeyDown = 0x0104, KeyUp = 0x0105, AltKey = 0x12;   // WM_SYSKEYDOWN, WM_SYSKEYUP, VK_MENU
    // the key's number, whether Alt was down, and whether it was before (Microsoft Learn, WM_SYSKEYDOWN)
    private const int Down = 0x20380001, Again = 0x60380001, Up = unchecked((int)0xC0380001);

    private static void Press(Window window, int message, int state)
    {
        Assert.True(NativeMethods.PostMessageW(HandleOf(window), message, AltKey, state));
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }

    [Fact]
    public void AClickASizingAndAMovePutBackWithEscLeaveTheWindowAlone() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 6, Area.Top + 6);
        Tell(window, EnterSizeMove);
        Tell(window, ExitSizeMove);
        AssertAt(Area.Left + 6, Area.Top + 6, window);
        Tell(window, EnterSizeMove);
        Tell(window, Sizing);
        window.Width += 40;
        Tell(window, ExitSizeMove);
        AssertAt(Area.Left + 6, Area.Top + 6, window);
        // Windows puts it back before it says the move is over
        Drag(window, Area.Left + 300, Area.Top + 300, inHand: () => PutFrame(window, Area.Left + 6, Area.Top + 6));
        AssertAt(Area.Left + 6, Area.Top + 6, window);
        Drag(window, Area.Left + 5, Area.Top + 6);   // and a drag as short as one pixel counts
        AssertAt(Area.Left, Area.Top, window);
    });

    [Fact]
    public void AWindowThatWindowsSnapPlacedIsLeftAlone() => Sta.Run(() =>
    {
        using Desk desk = new() { Arranged = true };
        Window window = desk.Open(Area.Left + 600, Area.Top + 300);
        Drag(window, Area.Left + 6, Area.Top + 6);
        AssertAt(Area.Left + 6, Area.Top + 6, window);
        desk.Arranged = false;
        Drag(window, Area.Left + 7, Area.Top + 6);
        AssertAt(Area.Left, Area.Top, window);
    });

    [Fact]
    public void AZoneThatFancyZonesPutsItInAfterTheDropIsWhereItStays() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 600, Area.Top + 300);
        Drag(window, Area.Left + 6, Area.Top + 6);
        PutFrame(window, Area.Left + 8, Area.Top + 8);   // its own order: the window first, then the mark
        Assert.True(NativeMethods.SetPropW(HandleOf(window), "FancyZones_zones", 1));
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        AssertAt(Area.Left + 8, Area.Top + 8, window);
        _ = NativeMethods.RemovePropW(HandleOf(window), "FancyZones_zones");
    });

    [Fact]
    public void ASizeThatWaitedForTheDropIsSetBeforeItSnaps() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 600, Area.Top + 300);
        double width = window.Width;
        ScreenFollower.Of(window).Grow((_, _) => window.Width = width, (_, _) => { });
        Thickness hidden = SeenFrame.Borders(window);
        // how wide it looks at its new size
        int seen = (int)(600 * VisualTreeHelper.GetDpi(window).DpiScaleX) - (int)hidden.Left - (int)hidden.Right;
        Drag(window, Area.Right - seen - 6, Area.Top + 300, inHand: () =>
        {
            width = 600;   // as a new text size does; the window takes it when it is let go of
            ScreenFollower.Of(window).Refit(force: true);
            Assert.Equal(420, window.Width);
        });
        Assert.Equal((600.0, Area.Right), (window.Width, Frame(window).Right));
    });

    [Fact]
    public void AWindowThatWasPulledIntoViewWhileItsNewSizeWasSetStillSnaps() => Sta.Run(() =>
    {
        using Desk desk = new();
        Rescaled window = new();
        desk.Open(Area.Left + 600, Area.Top + 300, window: window);
        PixelRect at = Frame(window);
        Drag(window, Area.Right - (at.Right - at.Left) - 40, Area.Top + 6, inHand: window.ChangeScale);
        window.Width += 80;   // reaches past the right edge, and the fit takes it back in
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.Equal((Area.Right, Area.Top), (Frame(window).Right, Frame(window).Top));
    });

    [Fact]
    public void AWindowThatFancyZonesPutInAZoneIsLeftAlone() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 600, Area.Top + 300);
        foreach (string mark in (string[])["FancyZones_zones", "FancyZones_zones_max128"])
        {
            Assert.True(NativeMethods.SetPropW(HandleOf(window), mark, 1));
            Drag(window, Area.Left + 6, Area.Top + 6);
            AssertAt(Area.Left + 6, Area.Top + 6, window);
            _ = NativeMethods.RemovePropW(HandleOf(window), mark);
        }
        Drag(window, Area.Left + 7, Area.Top + 6);
        AssertAt(Area.Left, Area.Top, window);
    });

    [Fact]
    public void OnlyAWindowOfTheFamilyThatCanBeSeenIsMet() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window still = desk.Open(Area.Left + 600, Area.Top + 300);
        Assert.True(Meets(desk, still));
        Assert.False(Meets(desk, still, () => WindowSnap.SetSnaps(still, false)));   // as any other program's window
        Assert.True(Meets(desk, still, () => WindowSnap.SetSnaps(still, true)));
        PixelRect at = Frame(still);
        Window cover = desk.Open(at.Left - 40, at.Top - 40, 520, 480, snaps: false);
        Window dragged = desk.Open(Area.Left + 1800, Area.Top + 900, 425, 129);
        Drag(dragged, at.Right + 6, at.Top + 5);
        AssertAt(at.Right + 6, at.Top + 5, dragged);   // wholly behind the other one
        cover.Hide();
        Drag(dragged, at.Right + 5, at.Top + 5);
        AssertAt(at.Right, at.Top, dragged);
        still.Hide();
        Drag(dragged, at.Right + 6, at.Top + 5);
        AssertAt(at.Right + 6, at.Top + 5, dragged);
    });

    [Fact]
    public void TheMarkIsThereWhileSnappingIsOnAndGoneWhenTheWindowCloses() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 600, Area.Top + 300);
        IntPtr handle = HandleOf(window);
        Assert.NotEqual(0, NativeMethods.GetPropW(handle, WindowSnap.Mark));
        WindowSnap.SetSnaps(window, false);
        Assert.Equal(0, NativeMethods.GetPropW(handle, WindowSnap.Mark));
        Drag(window, Area.Left + 6, Area.Top + 6);
        AssertAt(Area.Left + 6, Area.Top + 6, window);
        WindowSnap.SetSnaps(window, true);
        Assert.NotEqual(0, NativeMethods.GetPropW(handle, WindowSnap.Mark));
        nint atClose = -1;
        window.Closed += (_, _) => atClose = NativeMethods.GetPropW(handle, WindowSnap.Mark);
        window.Close();
        Assert.Equal(0, atClose);
    });

    /// <summary>A window that can be told its screen's scale changed.</summary>
    private sealed class Rescaled : Window
    {
        internal void ChangeScale() => OnDpiChanged(new DpiScale(1, 1), new DpiScale(1.5, 1.5));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DroppedOnAScreenOfAnotherScaleItSnapsOnceItsSizeIsSetUnlessSomethingElseHasMovedIt(bool movedSince) => Sta.Run(() =>
    {
        using Desk desk = new();
        Rescaled window = new();
        desk.Open(Area.Left + 600, Area.Top + 300, window: window);
        Drag(window, Area.Left + 6, Area.Top + 6, inHand: window.ChangeScale);
        AssertAt(Area.Left + 6, Area.Top + 6, window);   // its size is still to come
        if (movedSince) { PutFrame(window, Area.Left + 8, Area.Top + 6); }
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        AssertAt(movedSince ? Area.Left + 8 : Area.Left, movedSince ? Area.Top + 6 : Area.Top, window);
    });

    [TwoScreensFact]
    public void DroppedOnTheSecondScreenItSnapsToThatScreensUsableArea() => Sta.RunOnNewThread(() =>
    {
        TwoScreensFactAttribute.ScaleAsTheAppsDo();
        using Desk desk = new(realScreen: true);
        Rect work = TwoScreensFactAttribute.Second().Work;
        Window window = new()
        {
            Width = 420,
            Height = 376,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 200,
            Top = 200,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        WindowSnap.SetSnaps(window, true);
        ScrollAccess.FitToScreen(window);
        window.Show();
        Looks.Settle(window);
        Drag(window, (int)work.Left + 200, (int)work.Top + 200, inHand: () => PutFrame(window, (int)work.Left + 5, (int)work.Top + 5));
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        AssertAt((int)work.Left, (int)work.Top, window);
        window.Close();
    });

    [HiddenDesktopFact(MovesPointer = true)]
    public void AWindowMovedWithTheKeyboardSnapsWhenEnterIsPressedAndNotWhenEscIs() => Sta.Run(() =>
    {
        // Windows' own move loop (Alt+Space, Move) and its real messages. The loop puts the pointer on the window, and that is the PC's own
        // pointer on the hidden desktop too: only on a test machine
        Assert.True(HiddenDesktop.IsHere, "a real move loop runs only on the hidden desktop");
        const int LeftArrow = 0x25, Return = 0x0D, Escape = 0x1B;
        using Desk desk = new(realScreen: true);
        Rect work = SystemParameters.WorkArea;
        Window window = desk.Open(300, 300, sizes: ResizeMode.CanResize);
        double scale = PresentationSource.FromVisual(window)!.CompositionTarget!.TransformToDevice.M11;
        // out of reach, until one press of the arrow key
        int edge = (int)Math.Round(work.Left * scale), near = edge + (int)Math.Round((WindowSnap.Reach + 4) * scale);
        PutFrame(window, near, 300);
        MoveLoop(window, LeftArrow, Escape);
        AssertAt(near, 300, window);
        MoveLoop(window, LeftArrow, Return);
        AssertAt(edge, 300, window);
        PutFrame(window, near, 300);
        MoveLoop(window, LeftArrow, AltKey, WithAlt + Return);
        Assert.InRange(Frame(window).Left, edge + 1, near - 1);   // Alt held for Enter: it stays where the arrow key put it
    });

    private static void MoveLoop(Window window, params int[] keys)
    {
        const int SysCommand = 0x0112, Move = 0xF010, CancelMode = 0x001F;
        IntPtr handle = HandleOf(window);
        Queue<int> waiting = new(keys);
        DispatcherTimer press = new() { Interval = TimeSpan.FromMilliseconds(200) };
        press.Tick += (_, _) =>
        {
            if (!waiting.TryDequeue(out int key)) { press.Stop(); }
            else if (key != AltKey && key < WithAlt) { _ = NativeMethods.PostMessageW(handle, 0x0100, key, IntPtr.Zero); }   // WM_KEYDOWN
            else
            {
                HoldAlt(true);   // a posted message leaves the keys' state as it was, a real one does not
                _ = NativeMethods.PostMessageW(handle, KeyDown, key % WithAlt, Down);
            }
        };
        // a loop the keys did not end is ended anyway, and the test fails
        DispatcherTimer rescue = new() { Interval = TimeSpan.FromSeconds(30) };
        rescue.Tick += (_, _) =>
        {
            rescue.Stop();
            _ = NativeMethods.PostMessageW(handle, CancelMode, IntPtr.Zero, IntPtr.Zero);
        };
        press.Start();
        rescue.Start();
        PixelRect none = default;
        _ = NativeMethods.SendMessageW(handle, SysCommand, Move, ref none);   // returns when the loop ends
        press.Stop();
        rescue.Stop();
        HoldAlt(false);
        Assert.Empty(waiting);
    }

    private const int WithAlt = 0x1000;

    /// <summary>Has Windows say on this thread that Alt is held, or not.</summary>
    private static void HoldAlt(bool held)
    {
        byte[] keys = new byte[256];
        Assert.True(NativeMethods.GetKeyboardState(keys));
        keys[AltKey] = (byte)(held ? 0x80 : 0);
        Assert.True(NativeMethods.SetKeyboardState(keys));
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, ref PixelRect lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetKeyboardState([Out] byte[] keys);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetKeyboardState(byte[] keys);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out PixelRect rect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetPropW(IntPtr window, string name, IntPtr value);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        internal static extern IntPtr GetPropW(IntPtr window, string name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        internal static extern IntPtr RemovePropW(IntPtr window, string name);
    }
}
