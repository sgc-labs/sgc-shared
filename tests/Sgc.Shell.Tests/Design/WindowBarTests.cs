// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The family's title bar (<see cref="WindowBar"/>): what Windows still does for a window that has it (move, minimise, close, its menu, a
/// maximised size), what a screen reader and the Tab key find in it, and its looks.
/// Most run on the hidden desktop: they need a window on a real screen.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class WindowBarTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const int Caption = 2, Client = 1;

    private static DrawingImage Mark()
    {
        DrawingImage mark = new(new GeometryDrawing(Brushes.DeepSkyBlue, null, new EllipseGeometry(new Point(8, 8), 8, 8)));
        mark.Freeze();
        return mark;
    }

    private static Window Open(ResizeMode sizes = ResizeMode.CanMinimize, BrandMode mode = BrandMode.Light, Point? at = null,
        bool fit = false, string title = "Sample", BarOver over = BarOver.Page)
    {
        StackPanel page = new();
        _ = page.Children.Add(new Button { Content = "First", Height = 40 });
        _ = page.Children.Add(new Button { Content = "Last", Height = 40 });
        Window window = new() { Title = title, Content = page, ResizeMode = sizes, ShowInTaskbar = false };
        window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        if (fit) { (window.SizeToContent, page.Width) = (SizeToContent.WidthAndHeight, 300); }
        else { (window.Width, window.Height) = (420, 376); }
        BrandTheme.Use(window, mode);
        WindowBar.Give(window, Mark(), over: over);
        if (at is { } place)
        {
            (window.WindowStartupLocation, window.Left, window.Top, window.ShowActivated) = (WindowStartupLocation.Manual,
                place.X, place.Y, false);
            window.Show();
        }
        else { Looks.ShowOutOfSight(window); }
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, on: true); }
        Looks.Settle(window);
        return window;
    }

    private static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;

    private static IntPtr At(Visual on, double x, double y)
    {
        Point p = on.PointToScreen(new Point(x, y));
        return ((int)p.Y << 16) | ((int)p.X & 0xFFFF);
    }

    private static Button Named(Window window, string name) =>
        Looks.ControlView(window).OfType<ButtonAutomationPeer>().Where(p => p.GetName() == name).Select(p => (Button)p.Owner).Single();

    private static void Invoke(Button button) =>
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)).Invoke();

    /// <summary>Why the bar is ours: Windows' own shows a greyed Maximise beside Minimise in a window that cannot be sized,
    /// also with the frame drawn into the window.</summary>
    [HiddenDesktopFact]
    public void WindowsOwnButtonsKeepAGreyMaximise() => Sta.Run(() =>
    {
        foreach (bool glass in (bool[])[false, true])
        {
            Window window = new()
            {
                Width = 420,
                Height = 376,
                Left = 200,
                Top = 100,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ResizeMode = ResizeMode.CanMinimize,
                ShowActivated = false,
                ShowInTaskbar = false
            };
            if (glass)
            {
                WindowChrome.SetWindowChrome(window,
                    new WindowChrome { GlassFrameThickness = new Thickness(-1), UseAeroCaptionButtons = true, CaptionHeight = 32 });
            }
            window.Show();
            try
            {
                Looks.Settle(window);
                TitleBarInfo bar = new() { Size = Marshal.SizeOf<TitleBarInfo>(), State = new int[6], Place = new Box[6] };
                _ = Native.TitleBar(Handle(window), 0x033F, IntPtr.Zero, ref bar);
                output.WriteLine($"glass {glass}: minimise {bar.State[2]:X} {bar.Place[2]}, maximise {bar.State[3]:X} {bar.Place[3]}, "
                    + $"close {bar.State[5]:X} {bar.Place[5]}");
                // 1: unavailable; 8000: not shown
                Assert.Equal((0, 1, 0), (bar.State[2] & 0x8001, bar.State[3] & 0x8001, bar.State[5] & 0x8001));
                Assert.True(bar.Place[3].Right > bar.Place[3].Left);
            }
            finally { window.Close(); }
        }
    });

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

    [Fact]
    public void AWindowNobodyGaveItToKeepsWindowsOwnBar() => Sta.Run(() =>
    {
        Window window = new();
        window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        BrandTheme.Use(window, BrandMode.Light);
        Looks.ShowOutOfSight(window);
        Assert.Null(WindowBar.GetBar(window));
        Assert.Null(WindowChrome.GetWindowChrome(window));
        Assert.DoesNotContain(Tree.Descendants<WindowBar>(window), static _ => true);
        window.Close();
    });

    [Fact]
    public void AScreenReaderFindsMinimiseAndCloseAndTabReachesTheCornerButtonLast() => Sta.Run(() =>
    {
        Window window = Open();
        try
        {
            Assert.Equal(["First", "Last", "Move window", "Minimise", "Close"],
                Looks.ControlView(window)
                    .Where(p => p.GetAutomationControlType() == AutomationControlType.Button)
                    .Select(p => p.GetName()));
            List<string> stops = [.. Looks.TabStops(window)
                .OfType<UIElement>()
                .Select(e => UIElementAutomationPeer.CreatePeerForElement(e).GetName())];
            Assert.Equal(["First", "Last", "Move window"], stops);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(100, 32, 46)]
    [InlineData(150, 36, 69)]
    [InlineData(225, 48, 69)]
    public void ItIsAsHighAsItsTextNeeds(int percent, double height, double width) => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(percent);
        Window window = Open();
        try
        {
            Looks.LayOutAt(window, 1);
            WindowBar bar = WindowBar.GetBar(window)!;
            Assert.Equal(height, bar.ActualHeight, 3);
            Assert.All(["Move window", "Minimise", "Close"], name =>
            {
                Button button = Named(window, name);
                Assert.Equal(new Size(width, height), button.RenderSize);
            });
            Button close = Named(window, "Close");
            Assert.Equal(Looks.ClientSize(window).Width,
                close.TransformToAncestor(window).Transform(new Point(close.ActualWidth, 0)).X, 1.0);
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void WindowsMovesTheWindowByTheBarAndNotByItsButtons() => Sta.Run(() =>
    {
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            Window window = Open(at: new Point(200, 100));
            try
            {
                WindowBar bar = WindowBar.GetBar(window)!;
                long Hit(Visual on, double x, double y) => Native.SendMessage(Handle(window), 0x84, IntPtr.Zero, At(on, x, y));
                Assert.Equal(Caption, Hit(bar, 20, 1));   // also its first row: a window that cannot be sized has no edge to pull
                Assert.Equal(Caption, Hit(bar, 100, bar.ActualHeight - 2));
                Assert.Equal(Client, Hit(bar, 100, bar.ActualHeight + 4));
                foreach (string name in (string[])["Move window", "Minimise", "Close"])
                {
                    Assert.Equal(Client, Hit(Named(window, name), 4, 1));
                }
            }
            finally { window.Close(); }
        }
    });

    /// <summary>The top right corner is under the buttons, and still sizes the window.</summary>
    [HiddenDesktopFact]
    public void AWindowThatCanBeSizedIsSizedByItsTopEdgeAndCornersAlsoOverTheButtons() => Sta.Run(() =>
    {
        const int left = 10, right = 11, top = 12, topLeft = 13, topRight = 14, maximise = 9;
        Window window = Open(ResizeMode.CanResize, at: new Point(200, 100));
        try
        {
            WindowBar bar = WindowBar.GetBar(window)!;
            long Hit(Visual on, double x, double y) => Native.SendMessage(Handle(window), 0x84, IntPtr.Zero, At(on, x, y));
            foreach (string name in (string[])["Move window", "Minimise", "Maximise"])
            {
                Assert.Equal(top, Hit(Named(window, name), 20, 1));
                Assert.Equal(name == "Maximise" ? maximise : Client, Hit(Named(window, name), 20, 16));
            }
            Button close = Named(window, "Close");
            Assert.Equal((top, topRight, right, Client),
                (Hit(close, 20, 1), Hit(close, close.ActualWidth - 1, 1), Hit(close, close.ActualWidth - 1, 16), Hit(close, 20, 16)));
            Assert.Equal((topLeft, left, top, Caption), (Hit(bar, 1, 1), Hit(bar, 1, 16), Hit(bar, 100, 1), Hit(bar, 100, 16)));
            window.WindowState = WindowState.Maximized;
            Looks.Settle(window);
            Assert.Equal(Client, Hit(close, close.ActualWidth - 1, 1));   // the corner of the screen closes a maximised window
            Assert.Equal(maximise, Hit(Named(window, "Restore"), 20, 1));
        }
        finally { window.Close(); }
    });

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

    /// <summary>Settings, About and Connections have no button in the taskbar:
    /// by themselves they would become a stub over it, with the main window switched off behind.</summary>
    [HiddenDesktopFact]
    public void AWindowWithNoButtonInTheTaskbarIsMinimisedWithItsOwner() =>
        MinimisedWithItsOwner(second => Invoke(Named(second, "Minimise")));

    /// <summary>The same from Windows' own menu (Alt+Space).</summary>
    [HiddenDesktopFact]
    public void WindowsOwnMenuMinimisesItWithItsOwnerToo() =>
        MinimisedWithItsOwner(second => _ = Native.SendMessage(Handle(second), 0x0112, 0xF020, IntPtr.Zero));

    private static void MinimisedWithItsOwner(Action<Window> minimise) => Sta.Run(() =>
    {
        Window main = Open(at: new Point(200, 100));
        main.ShowInTaskbar = true;
        Window second = new()
        {
            Title = "Second",
            Width = 420,
            Height = 300,
            Owner = main,
            ResizeMode = ResizeMode.CanMinimize,
            ShowInTaskbar = false,
            ShowActivated = false
        };
        second.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        BrandTheme.Use(second, BrandMode.Light);
        WindowBar.Give(second, Mark());
        second.Show();
        try
        {
            using IDisposable held = ModalOwner.Hold(main);
            Looks.Settle(second);
            minimise(second);
            Assert.True(Sta.Until(() => main.WindowState == WindowState.Minimized), "the owner was not minimised");
            Assert.Equal(WindowState.Normal, second.WindowState);
            Assert.False(Native.IsWindowVisible(Handle(second)));   // Windows hides it with its owner
            main.WindowState = WindowState.Normal;
            Looks.Settle(second);
            Assert.True(Native.IsWindowVisible(Handle(second)));
        }
        finally
        {
            second.Close();
            main.Close();
        }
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
    public void ItCanBeGivenToAWindowThatHasAHandleButNotTwice() => Sta.Run(() =>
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
        _ = new WindowInteropHelper(window).EnsureHandle();
        WindowBar.Give(window, Mark());
        _ = Assert.Throws<InvalidOperationException>(() => WindowBar.Give(window, Mark()));
        window.Show();
        try
        {
            Looks.Settle(window);
            // the bar is asked
            Assert.Equal(9, Native.SendMessage(Handle(window), 0x84, IntPtr.Zero, At(Named(window, "Maximise"), 20, 16)));
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void ADoubleClickOnTheBarMaximisesOnlyAWindowThatCanBeSized() => Sta.Run(() =>
    {
        foreach (ResizeMode sizes in (ResizeMode[])[ResizeMode.CanMinimize, ResizeMode.CanResize])
        {
            Window window = Open(sizes, at: new Point(200, 100));
            try
            {
                _ = Native.SendMessage(Handle(window), 0xA3, Caption, At(WindowBar.GetBar(window)!, 60, 10));
                Looks.Settle(window);
                Assert.Equal(sizes == ResizeMode.CanResize ? WindowState.Maximized : WindowState.Normal, window.WindowState);
            }
            finally { window.Close(); }
        }
    });

    [HiddenDesktopFact]
    public void ItsButtonsMinimiseMaximiseAndClose() => Sta.Run(() =>
    {
        Window window = Open(ResizeMode.CanResize, at: new Point(200, 100));
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        Invoke(Named(window, "Maximise"));
        Looks.Settle(window);
        Assert.Equal(WindowState.Maximized, window.WindowState);
        Invoke(Named(window, "Restore"));
        Looks.Settle(window);
        Assert.Equal(WindowState.Normal, window.WindowState);
        Button close = Named(window, "Close");
        Invoke(Named(window, "Minimise"));
        Looks.Settle(window);
        Assert.Equal(WindowState.Minimized, window.WindowState);
        window.WindowState = WindowState.Normal;
        Looks.Settle(window);
        Invoke(close);
        Looks.Settle(window);
        Assert.True(closed);
    });

    /// <summary>Windows 11 shows its layouts over the button when the window answers "Maximise button" there,
    /// and then the mouse's messages come from Windows.</summary>
    [HiddenDesktopFact]
    public void WindowsKnowsWhereMaximiseIsAndTheButtonStillLightsAndWorks() => Sta.Run(() =>
    {
        Window window = Open(ResizeMode.CanResize, at: new Point(200, 100));
        try
        {
            const int maximise = 9;
            Button button = Named(window, "Maximise");
            nint Tell(int message, nint w) => Native.SendMessage(Handle(window), message, w, At(button, 20, 16));
            Assert.Equal(maximise, Tell(0x84, 0));
            Assert.Equal(Client, Native.SendMessage(Handle(window), 0x84, IntPtr.Zero, At(Named(window, "Close"), 20, 16)));
            Assert.Equal(Client, Native.SendMessage(Handle(window), 0x84, IntPtr.Zero, At(Named(window, "Minimise"), 20, 16)));
            _ = Tell(0xA0, maximise);
            Assert.True(WindowBar.GetPointedAt(button));
            _ = Tell(0xA1, maximise);
            Assert.True(button.IsPressed);
            _ = Tell(0x2A2, 0);   // the pointer leaves with the button held: letting go elsewhere chooses nothing
            Assert.False(WindowBar.GetPointedAt(button) || button.IsPressed);
            _ = Tell(0xA2, maximise);
            Assert.Equal(WindowState.Normal, window.WindowState);
            _ = Tell(0xA1, maximise);
            _ = Tell(0xA2, maximise);
            Looks.Settle(window);
            Assert.Equal(WindowState.Maximized, window.WindowState);
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void ARightClickAndAltSpaceOpenWindowsOwnMenu() => Sta.Run(() =>
    {
        (int Click, int Keys) Opened(Window window)
        {
            int opened = 0;
            HwndSource.FromHwnd(Handle(window)).AddHook((IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (message == 0x117)   // WM_INITMENUPOPUP: a menu is about to show; it is taken away again, or it would wait for a person
                {
                    opened++;
                    _ = Native.PostMessage(h, 0x1F, IntPtr.Zero, IntPtr.Zero);
                }
                return IntPtr.Zero;
            });
            _ = Native.SendMessage(Handle(window), 0xA5, Caption, (110 << 16) | 260);
            Looks.Settle(window);
            int click = opened;
            _ = Native.SendMessage(Handle(window), 0x112, 0xF100, ' ');
            Looks.Settle(window);
            return (click, opened - click);
        }

        Window plain = new()
        {
            Width = 420,
            Height = 376,
            Left = 200,
            Top = 100,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ResizeMode = ResizeMode.CanMinimize,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        plain.Show();
        Window window = Open(at: new Point(200, 100));
        try
        {
            (int Click, int Keys) windows = Opened(plain), ours = Opened(window);
            output.WriteLine($"a plain window {windows}, ours {ours}");
            Assert.Equal(1, ours.Click);
            Assert.Equal(windows.Keys, ours.Keys);
            if (windows.Keys == 0)
            {
                output.WriteLine("Alt+Space was NOT tested: Windows opened no menu for a plain window either on this desktop.");
            }
        }
        finally
        {
            plain.Close();
            window.Close();
        }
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
        using FileStream file = File.Create(Path.Combine(dir, name));
        png.Save(file);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left, Top, Right, Bottom;

        public override readonly string ToString() => $"({Left},{Top} to {Right},{Bottom})";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TitleBarInfo
    {
        public int Size;
        public Box Bar;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public int[] State;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public Box[] Place;
    }

    private static class Native
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(nint window);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint TitleBar(IntPtr window, int message, IntPtr w, ref TitleBarInfo info);

        [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out Box place);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int left, int top, int width, int height, uint how);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetClientRect(IntPtr window, out Box place);
    }
}
