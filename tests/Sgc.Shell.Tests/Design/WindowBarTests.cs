// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Sgc.Shell.Design;
using static Sgc.Shell.Tests.Design.BarWindows;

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
}
