// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.Shell.Design;
using Sgc.Shell.Tests.Design;
using Sgc.TestSupport;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell.Tests;

/// <summary>Real windows sent to a corner (<see cref="WindowCorner"/>), on the same made-up screen.</summary>
[Trait("Tier", "Window")]
public sealed partial class WindowSnapWindowTests
{
    private static readonly ScreenSpot[] FourCorners = [ScreenSpot.TopLeft, ScreenSpot.TopRight,
        ScreenSpot.BottomLeft, ScreenSpot.BottomRight];

    /// <summary>Whether the edges a person sees are at that corner of the area.</summary>
    private static void AssertIn(ScreenSpot spot, PixelRect area, Window window)
    {
        PixelRect at = Frame(window);
        bool left = spot is ScreenSpot.TopLeft or ScreenSpot.BottomLeft, top = spot is ScreenSpot.TopLeft or ScreenSpot.TopRight;
        Assert.Equal((left ? area.Left : area.Right, top ? area.Top : area.Bottom), (left ? at.Left : at.Right, top ? at.Top : at.Bottom));
    }

    [Theory]
    [InlineData(ResizeMode.CanResize)]
    [InlineData(ResizeMode.CanMinimize)]
    public void AWindowSentToAPlaceMeetsItWithItsSeenEdgesAtItsOwnSize(ResizeMode sizes) => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 900, Area.Top + 400, sizes: sizes);
        PixelRect before = Outer(window);
        foreach (ScreenSpot spot in FourCorners)
        {
            WindowCorner.Send(window, spot);
            AssertIn(spot, Area, window);
        }
        WindowCorner.Send(window, ScreenSpot.Centre);
        PixelRect frame = Frame(window);
        Assert.InRange(Math.Abs(Area.Left + Area.Right - frame.Left - frame.Right), 0, 1);
        Assert.InRange(Math.Abs(Area.Top + Area.Bottom - frame.Top - frame.Bottom), 0, 1);
        Assert.Equal(before, Outer(window).At(before.Left, before.Top));
        Assert.False(window.IsActive);
    });

    [Fact]
    public void ASecondAndAThirdWindowLineUpAndTheFirstStays() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window first = desk.Open(Area.Left + 900, Area.Top + 400), second = desk.Open(Area.Left + 1400, Area.Top + 100, 425, 129),
            third = desk.Open(Area.Left + 100, Area.Top + 100, 300, 200);
        WindowCorner.Send(first, ScreenSpot.BottomRight);
        PixelRect one = Frame(first);
        WindowCorner.Send(second, ScreenSpot.BottomRight);
        PixelRect two = Frame(second);
        Assert.Equal((Area.Right, one.Top), (two.Right, two.Bottom));
        WindowCorner.Send(third, ScreenSpot.BottomRight);
        PixelRect three = Frame(third);
        Assert.Equal((Area.Right, two.Top), (three.Right, three.Bottom));
        foreach (Window again in (Window[])[first, second, third]) { WindowCorner.Send(again, ScreenSpot.BottomRight); }
        Assert.Equal((one, two, three), (Frame(first), Frame(second), Frame(third)));
        first.Close();
        Assert.Equal((two, three), (Frame(second), Frame(third)));
    });

    [Theory]
    [InlineData("minimised")]
    [InlineData("hidden")]
    [InlineData("another program's")]
    public void AWindowThatDoesNotCountLeavesTheCornerFree(string which) => Sta.Run(() =>
    {
        using Desk desk = new();
        Window there = desk.Open(Area.Left + 900, Area.Top + 400), sent = desk.Open(Area.Left + 100, Area.Top + 100, 425, 129);
        WindowCorner.Send(there, ScreenSpot.TopRight);
        if (which == "minimised") { there.WindowState = WindowState.Minimized; }
        else if (which == "hidden") { there.Hide(); }
        else { WindowSnap.SetSnaps(there, false); }
        WindowCorner.Send(sent, ScreenSpot.TopRight);
        AssertIn(ScreenSpot.TopRight, Area, sent);
    });

    [Fact]
    public void AMinimisedOrClosedWindowIsNotSentAnywhere() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 900, Area.Top + 400);
        PixelRect before = Frame(window);
        window.WindowState = WindowState.Minimized;
        WindowCorner.Send(window, ScreenSpot.TopLeft);
        window.WindowState = WindowState.Normal;
        Assert.Equal(before, Frame(window));
        window.Close();
        WindowCorner.Send(window, ScreenSpot.TopLeft);
        WindowCorner.KeepInside(window);
    });

    [Fact]
    public void ThePlaceIsSaidOnlyOnceTheWindowIsThere() => Sta.Run(() =>
    {
        using Desk desk = new();
        Rescaled window = new();
        desk.Open(Area.Left + 900, Area.Top + 400, window: window);
        List<PixelRect> said = [];
        WindowCorner.Send(window, ScreenSpot.TopLeft, () => said.Add(Frame(window)));
        Looks.Settle(window);
        AssertIn(ScreenSpot.TopLeft, Area, window);
        Assert.Equal([Frame(window)], said);
        said.Clear();
        window.ChangeScale();   // its size is still to come
        WindowCorner.Send(window, ScreenSpot.BottomRight, () => said.Add(Frame(window)));
        Looks.Settle(window);
        AssertIn(ScreenSpot.BottomRight, Area, window);
        Assert.Equal([Frame(window)], said);
        said.Clear();
        window.WindowState = WindowState.Minimized;   // not sent, so there is nothing to say
        WindowCorner.Send(window, ScreenSpot.TopLeft, () => said.Add(Frame(window)));
        WindowCorner.Send(new Window(), ScreenSpot.TopLeft, () => said.Add(default));   // never shown
        Looks.Settle(window);
        Assert.Empty(said);
    });

    [Fact]
    public void AMaximisedWindowIsSentAtItsOwnSizeAndAHiddenOneIsLeftAlone() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 900, Area.Top + 400);
        PixelRect before = Outer(window);
        window.WindowState = WindowState.Maximized;
        Looks.Settle(window);
        WindowCorner.Send(window, ScreenSpot.BottomRight);
        Looks.Settle(window);
        Assert.Equal(WindowState.Normal, window.WindowState);
        AssertIn(ScreenSpot.BottomRight, Area, window);
        Assert.Equal(before, Outer(window).At(before.Left, before.Top));
        window.WindowState = WindowState.Maximized;
        Looks.Settle(window);
        window.Hide();
        WindowCorner.Send(window, ScreenSpot.TopLeft);
        Assert.Equal(WindowState.Maximized, window.WindowState);
        WindowCorner.Send(new Window(), ScreenSpot.TopLeft);   // never shown: nothing to move
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASeeThroughWindowWithAGapAndAnOrdinaryOneWithoutStandOnEachOther(bool seeThroughFirst) => Sta.Run(() =>
    {
        using Desk desk = new();
        Window main = desk.Open(Area.Left + 900, Area.Top + 400);
        Window meter = desk.Open(Area.Left + 100, Area.Top + 100, 425, 129, ResizeMode.NoResize,
            window: new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true });
        Assert.Equal(Outer(meter), Frame(meter));   // no invisible border
        int gap = (int)Math.Round(12 * VisualTreeHelper.GetDpi(meter).DpiScaleX);
        if (!seeThroughFirst) { WindowCorner.Send(main, ScreenSpot.BottomRight); }
        WindowCorner.Send(meter, ScreenSpot.BottomRight, 12);
        if (seeThroughFirst) { WindowCorner.Send(main, ScreenSpot.BottomRight); }
        PixelRect ordinary = Frame(main), clear = Frame(meter);
        Assert.Equal((Area.Right, Area.Right - gap), (ordinary.Right, clear.Right));
        Assert.Equal(seeThroughFirst ? (clear.Top, Area.Bottom - gap) : (Area.Bottom, ordinary.Top), (ordinary.Bottom, clear.Bottom));
    });

    [Fact]
    public void AWindowIsPulledInsideOnlyWhenItReachesOut() => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 900, Area.Top + 400);
        WindowCorner.KeepInside(window);
        AssertAt(Area.Left + 900, Area.Top + 400, window);
        PutFrame(window, Area.Right - 100, Area.Bottom - 50);
        WindowCorner.KeepInside(window);
        AssertIn(ScreenSpot.BottomRight, Area, window);
    });

    [TwoScreensFact]
    public void EachScreenHasItsOwnCornersAtItsOwnScale() => Sta.RunOnNewThread(() =>
    {
        TwoScreensFactAttribute.ScaleAsTheAppsDo();
        using Desk desk = new(realScreen: true);
        Rect work = TwoScreensFactAttribute.Second().Work;
        PixelRect second = new((int)work.Left, (int)work.Top, (int)work.Right, (int)work.Bottom),
            main = Placement.UsableAreaOf(new PixelRect(0, 0, 100, 100))!.Value;
        Window there = desk.Open(second.Left + 200, second.Top + 200), sent = desk.Open(second.Left + 700, second.Top + 100, 425, 129);
        WindowCorner.Send(there, ScreenSpot.BottomLeft);
        Settled(there);
        AssertIn(ScreenSpot.BottomLeft, second, there);
        WindowCorner.Send(sent, ScreenSpot.BottomLeft);
        Settled(sent);
        Assert.Equal((second.Left, Frame(there).Top), (Frame(sent).Left, Frame(sent).Bottom));
        WindowCorner.SendOnMainScreen(sent, ScreenSpot.BottomLeft);
        Settled(sent);
        AssertIn(ScreenSpot.BottomLeft, main, sent);
        AssertIn(ScreenSpot.BottomLeft, second, there);

        static void Settled(Window window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    });

    /// <summary>The usable area of the main screen while a taskbar hides at one of its edges: two pixels less there.</summary>
    private static PixelRect LessAt(int edge, PixelRect area) => new(
        area.Left + (edge == 0 ? HiddenTaskbar.Room : 0), area.Top + (edge == 1 ? HiddenTaskbar.Room : 0),
        area.Right - (edge == 2 ? HiddenTaskbar.Room : 0), area.Bottom - (edge == 3 ? HiddenTaskbar.Room : 0));

    /// <summary>The usable area of the main screen, whatever this PC's own taskbar does.</summary>
    private static PixelRect WithNothingHidden()
    {
        HiddenTaskbar.HidesAt = _ => false;
        try { return Placement.UsableAreaOf(new PixelRect(0, 0, 100, 100))!.Value; }
        finally { HiddenTaskbar.HidesAt = null; }
    }

    /// <summary>Does something at each edge a taskbar can hide at (left, top, right, bottom), with the area that is then left.</summary>
    private static void WhereATaskbarHides(Action<int, PixelRect> test)
    {
        PixelRect all = WithNothingHidden();
        try
        {
            for (int edge = 0; edge < 4; edge++)
            {
                int hides = edge;
                HiddenTaskbar.HidesAt = asked => asked == hides;
                test(edge, LessAt(edge, all));
            }
        }
        finally { HiddenTaskbar.HidesAt = null; }
    }

    /// <summary>A window kept in front that covers the edge a taskbar hides at would keep it from coming out.</summary>
    [HiddenDesktopFact]
    public void SentToACornerItLeavesTwoPixelsWhereATaskbarHides() => Sta.Run(() =>
    {
        using Desk desk = new(realScreen: true);
        Window window = desk.Open(300, 200, 425, 300);
        WhereATaskbarHides((_, area) =>
        {
            foreach (ScreenSpot spot in FourCorners)
            {
                WindowCorner.Send(window, spot);
                AssertIn(spot, area, window);
                PutFrame(window, 300, 200);
                WindowCorner.SendOnMainScreen(window, spot, 0);
                AssertIn(spot, area, window);
            }
        });
    });

    [HiddenDesktopFact]
    public void PulledBackInsideItLeavesTwoPixelsWhereATaskbarHides() => Sta.Run(() =>
    {
        using Desk desk = new(realScreen: true);
        Window window = desk.Open(300, 200, 425, 300);
        WhereATaskbarHides((_, area) =>
        {
            foreach (ScreenSpot spot in FourCorners)
            {
                PixelRect now = Frame(window);
                bool left = spot is ScreenSpot.TopLeft or ScreenSpot.BottomLeft, top = spot is ScreenSpot.TopLeft or ScreenSpot.TopRight;
                PutFrame(window, left ? area.Left - 40 : area.Right - (now.Right - now.Left) + 40,
                    top ? area.Top - 40 : area.Bottom - (now.Bottom - now.Top) + 40);
                WindowCorner.KeepInside(window);
                AssertIn(spot, area, window);
            }
        });
    });

    [HiddenDesktopFact]
    public void DroppedNearAnEdgeItLeavesTwoPixelsWhereATaskbarHides() => Sta.Run(() =>
    {
        using Desk desk = new(realScreen: true);
        Window window = desk.Open(300, 200, 425, 300);
        WhereATaskbarHides((_, area) =>
        {
            foreach (ScreenSpot spot in FourCorners)
            {
                PixelRect now = Frame(window);
                bool left = spot is ScreenSpot.TopLeft or ScreenSpot.BottomLeft, top = spot is ScreenSpot.TopLeft or ScreenSpot.TopRight;
                Drag(window, left ? area.Left + 5 : area.Right - (now.Right - now.Left) - 5,
                    top ? area.Top + 5 : area.Bottom - (now.Bottom - now.Top) - 5);
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                AssertIn(spot, area, window);
            }
        });
    });

    /// <summary>One kept in front that grows past the edge is moved back to before it; its largest size stays the whole usable area, which
    /// a maximised window needs. It is only ever moved up or left.</summary>
    [HiddenDesktopFact(RealScreen = true)]
    public void KeptInFrontAndGrownPastTheRightOrTheBottomItLeavesTwoPixelsWhereATaskbarHides() =>
        Sta.Run(() => GrowsInFront(byItsOwner: false));

    /// <summary>Windows keeps a window in front when it keeps the owner there (Microsoft Learn,
    /// SetWindowPos), and WPF's Topmost of it says nothing of that.</summary>
    [HiddenDesktopFact(RealScreen = true)]
    public void OwnedByOneKeptInFrontAndGrownItLeavesTwoPixelsWhereATaskbarHides() => Sta.Run(() => GrowsInFront(byItsOwner: true));

    private static void GrowsInFront(bool byItsOwner)
    {
        using Desk desk = new(realScreen: true);
        Window front = desk.Open(300, 200, 425, 300);
        Window window = byItsOwner ? desk.Open(320, 220, 425, 300, window: new Window { Owner = front }) : front;
        front.Topmost = true;
        Size most = new(window.MaxWidth, window.MaxHeight);
        WhereATaskbarHides((edge, area) =>
        {
            if (edge < 2) { return; }
            Grow(window, area);
            PixelRect now = Frame(window);
            Assert.True(Math.Abs(area.Right - now.Right) <= 1 && Math.Abs(area.Bottom - now.Bottom) <= 1, $"edge {edge}: {now} in {area}");
            Assert.True(now.Right <= area.Right && now.Bottom <= area.Bottom, $"edge {edge}: {now} in {area}");
            Assert.Equal(most, new Size(window.MaxWidth, window.MaxHeight));
        });
    }

    /// <summary>The area asked about is what comes back, two pixels less where a taskbar hides, and never stretched to the screen the
    /// window is mostly on: one that grew across the edge must still come back.</summary>
    [TwoScreensFact(RealScreen = true)]
    public void KeptInFrontOnAnotherScreenItIsHeldToTheAreaAskedAbout() => Sta.RunOnNewThread(() =>
    {
        TwoScreensFactAttribute.ScaleAsTheAppsDo();
        using Desk desk = new(realScreen: true);
        Window window = desk.Open(300, 200, 425, 300);
        window.Topmost = true;
        PixelRect main = WithNothingHidden();
        Rect second = TwoScreensFactAttribute.Second().Work;
        PixelRect other = new((int)second.Left, (int)second.Top, (int)second.Right, (int)second.Bottom);
        try
        {
            foreach ((PixelRect on, PixelRect asked) in new[] { (other, main), (main, other), (main, main) })
            {
                PutFrame(window, on.Left + 200, on.Top + 200);
                Looks.Settle(window);
                Matrix units = PresentationSource.FromVisual(window)!.CompositionTarget!.TransformFromDevice;
                Rect area = ScrollAccess.WorkInUnits(asked.Left, asked.Top, asked.Right, asked.Bottom, units);
                HiddenTaskbar.HidesAt = _ => false;
                Assert.Equal(area, ScrollAccess.RoomIn(window, area));
                HiddenTaskbar.HidesAt = edge => edge == 3;
                Rect less = ScrollAccess.RoomIn(window, area);
                Assert.Equal((area.Left, area.Top, area.Right), (less.Left, less.Top, less.Right));
                Assert.Equal(HiddenTaskbar.Room * units.M22, area.Bottom - less.Bottom, 0.001);
            }
        }
        finally { HiddenTaskbar.HidesAt = null; }
    });

    /// <summary>Windows Snap and FancyZones put windows flush with the edge: an ordinary one there does not keep the taskbar in, and is not
    /// moved off its place when it is let go of.</summary>
    [HiddenDesktopFact]
    public void AnOrdinaryWindowThatWindowsSnapPutFlushWithTheEdgeATaskbarHidesAtStaysThere() => Sta.Run(() =>
    {
        using Desk desk = new(realScreen: true);
        using IDisposable placed = WindowSnap.UseScreen(_ => null, () => false, () => true);
        Window window = desk.Open(300, 200, 425, 300);
        PixelRect all = WithNothingHidden();
        WhereATaskbarHides((_, _) =>
        {
            foreach (ScreenSpot spot in FourCorners)
            {
                PixelRect now = Frame(window);
                int left = spot is ScreenSpot.TopLeft or ScreenSpot.BottomLeft ? all.Left : all.Right - (now.Right - now.Left);
                int top = spot is ScreenSpot.TopLeft or ScreenSpot.TopRight ? all.Top : all.Bottom - (now.Bottom - now.Top);
                Drag(window, left, top);
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                AssertAt(left, top, window);
            }
        });
    });

    [HiddenDesktopFact]
    public void ReopenedWhereItWasLeftFlushItLeavesTwoPixelsWhereATaskbarHides() => Sta.Run(() =>
    {
        using Desk desk = new(realScreen: true);
        DirectoryInfo folder = Directory.CreateTempSubdirectory("sgc-places-");
        try
        {
            using IDisposable places = Placement.UseFile(Path.Join(folder.FullName, "windows.json"));
            PixelRect all = WithNothingHidden();
            WhereATaskbarHides((_, area) =>
            {
                foreach (ScreenSpot spot in FourCorners)
                {
                    Window left = Remembered(), again;
                    PixelRect now = Frame(left);
                    PutFrame(left, spot is ScreenSpot.TopLeft or ScreenSpot.BottomLeft ? all.Left : all.Right - (now.Right - now.Left),
                        spot is ScreenSpot.TopLeft or ScreenSpot.TopRight ? all.Top : all.Bottom - (now.Bottom - now.Top));
                    left.Close();
                    again = Remembered();
                    AssertIn(spot, area, again);
                    again.Close();
                }
            });
        }
        finally { folder.Delete(recursive: true); }

        // with the family's title bar, as every window that remembers its place
        static Window Remembered()
        {
            Window window = new()
            {
                Width = 425,
                Height = 300,
                ResizeMode = ResizeMode.CanResize,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 300,
                Top = 200,
                ShowActivated = false,
                ShowInTaskbar = false
            };
            window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
            BrandTheme.Use(window, BrandMode.Light);
            Placement.SetRemembers(window, "corner");
            ScrollAccess.FitToScreen(window);
            WindowBar.Give(window, BarWindows.Mark());
            window.Show();
            Looks.Settle(window);
            return window;
        }
    });

    /// <summary>Puts a window near the bottom right of an area and makes it too large to stay there.</summary>
    private static void Grow(Window window, PixelRect area)
    {
        (window.Width, window.Height) = (425, 300);
        Looks.Settle(window);
        PixelRect now = Frame(window);
        PutFrame(window, area.Right - (now.Right - now.Left) - 10, area.Bottom - (now.Bottom - now.Top) - 10);
        (window.Width, window.Height) = (525, 400);
        Looks.Settle(window);
    }
}
