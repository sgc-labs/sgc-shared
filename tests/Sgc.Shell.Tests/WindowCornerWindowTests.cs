// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.TestSupport;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell.Tests;

/// <summary>Real windows sent to a corner (<see cref="WindowCorner"/>), on the same made-up screen.</summary>
[Trait("Tier", "Window")]
public sealed partial class WindowSnapWindowTests
{
    private static readonly ScreenSpot[] FourCorners = [ScreenSpot.TopLeft, ScreenSpot.TopRight, ScreenSpot.BottomLeft, ScreenSpot.BottomRight];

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
        Window first = desk.Open(Area.Left + 900, Area.Top + 400), second = desk.Open(Area.Left + 1400, Area.Top + 100, 425, 129), third = desk.Open(Area.Left + 100, Area.Top + 100, 300, 200);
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
        Window meter = desk.Open(Area.Left + 100, Area.Top + 100, 425, 129, ResizeMode.NoResize, window: new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true });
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
        PixelRect second = new((int)work.Left, (int)work.Top, (int)work.Right, (int)work.Bottom), main = Placement.UsableAreaOf(new PixelRect(0, 0, 100, 100))!.Value;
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
}
