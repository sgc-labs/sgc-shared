// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell.Tests;

/// <summary>Where a dropped window belongs (<see cref="WindowSnap.Settle"/>): plain numbers, no window. The usable area is 1920 by 1040 and
/// the reach 10, unless a test says otherwise.</summary>
public sealed class WindowSnapTests
{
    private static readonly PixelRect Area = new(0, 0, 1920, 1040);

    /// <summary>A window as big as Puddle Jumper's main one, in the middle of the screen.</summary>
    private static readonly PixelRect Main = Box(500, 300, 420, 376);

    private static PixelRect Box(int left, int top, int width, int height) => new(left, top, left + width, top + height);

    private static void Goes(PixelRect dropped, int left, int top, params PixelRect[] neighbours) =>
        Assert.Equal(dropped.At(left, top), WindowSnap.Settle(dropped, Area, neighbours, 10));

    private static void Stays(PixelRect dropped, params PixelRect[] neighbours) => Goes(dropped, dropped.Left, dropped.Top, neighbours);

    [Theory]
    [InlineData(10, 400, 0, 400)]      // the left edge, from inside
    [InlineData(-10, 400, 0, 400)]     // and from outside
    [InlineData(1490, 400, 1500, 400)]
    [InlineData(1510, 400, 1500, 400)]
    [InlineData(700, 9, 700, 0)]
    [InlineData(700, -9, 700, 0)]
    [InlineData(700, 655, 700, 664)]
    [InlineData(700, 673, 700, 664)]
    [InlineData(6, 660, 0, 664)]       // a corner
    [InlineData(1505, -4, 1500, 0)]
    public void AWindowNearAnEdgeOfItsScreenGoesFlushAgainstIt(int left, int top, int goesLeft, int goesTop) =>
        Goes(Box(left, top, 420, 376), goesLeft, goesTop);

    [Theory]
    [InlineData(11, 400)]
    [InlineData(-11, 400)]
    [InlineData(1489, 400)]
    [InlineData(700, 11)]
    [InlineData(700, 653)]
    [InlineData(700, 675)]
    public void AWindowFurtherAwayStaysWhereItWasDropped(int left, int top) => Stays(Box(left, top, 420, 376), Box(100, 100, 50, 50));

    [Fact]
    public void AScreenLeftOfTheMainOneHasEdgesToo() =>
        Assert.Equal(Box(-420, 0, 420, 376), WindowSnap.Settle(Box(-427, 5, 420, 376), new PixelRect(-1920, 0, 0, 1040), [], 10));

    [Theory]
    [InlineData(927, 306, 920, 300)]   // right of the main window, with a gap: the tops line up
    [InlineData(912, 291, 920, 300)]   // and overlapping it
    [InlineData(68, 306, 75, 300)]     // left of it
    [InlineData(927, 420, 920, 420)]   // the tops are not close: only sideways
    [InlineData(506, 683, 500, 676)]   // below it: the left sides line up
    [InlineData(495, 166, 500, 171)]   // above it
    [InlineData(560, 683, 560, 676)]
    public void AMeterDroppedBesideTheMainWindowMeetsIt(int left, int top, int goesLeft, int goesTop) =>
        Goes(Box(left, top, 425, 129), goesLeft, goesTop, Main);

    [Theory]
    [InlineData(931, 300)]   // out of reach
    [InlineData(927, 681)]   // only the corners are near
    [InlineData(927, 666)]   // side by side for no more than the reach
    public void WindowsThatOnlyComeNearAtACornerOrNotAtAllStayApart(int left, int top) => Stays(Box(left, top, 425, 129), Main);

    [Fact]
    public void OnTopOfAnotherWindowWithNoFacingEdgeNearItStays() => Stays(Box(503, 304, 425, 129), Main);

    [Fact]
    public void TheEdgesThatWillMeetAreTheNeighboursElseTheScreens()
    {
        PixelRect beside = Box(920, 300, 425, 129), corner = Box(0, 0, 420, 376), apart = Box(1200, 700, 300, 200);
        Assert.Equal([new(WindowSnap.Side.Left, Main)], WindowSnap.Meetings(beside, Area, [apart, Main]));
        Assert.Equal([new(WindowSnap.Side.Top, Main)], WindowSnap.Meetings(Box(500, 676, 425, 129), Area, [Main]));
        Assert.Equal([new(WindowSnap.Side.Left, null), new(WindowSnap.Side.Top, null)], WindowSnap.Meetings(corner, Area, [Main]));
        Assert.Empty(WindowSnap.Meetings(apart, Area, [Main]));
        Assert.Empty(WindowSnap.Meetings(Box(920, 676, 425, 129), Area, [Main]));   // only their corners touch
    }

    [Fact]
    public void TheNearestWindowWins()
    {
        PixelRect nearer = Box(400, 300, 516, 376);   // ends at 916
        Goes(Box(913, 500, 425, 129), 916, 500, Main, nearer);
        Goes(Box(913, 500, 425, 129), 916, 500, nearer, Main);
    }

    [Fact]
    public void AScreenEdgeWinsWhenItIsNearerAndAWindowWhenTheyAreEquallyNear()
    {
        Goes(Box(1503, 420, 420, 376), 1500, 420, Box(1000, 300, 495, 376));   // the edge 3 away, the window 8
        Goes(Box(1498, 420, 420, 376), 1496, 420, Box(1000, 300, 496, 376));   // 2 away each
    }

    [Fact]
    public void BesideAWindowTheTopsLineUpBeforeTheScreensEdgeIsLookedAt() => Goes(Box(925, 6, 425, 129), 920, 4, Box(500, 4, 420, 376));

    [Fact]
    public void AWindowIsNeverMovedFurtherOutOfTheScreen()
    {
        Goes(Box(925, 2, 425, 129), 920, 0, Box(500, -6, 420, 376));   // lining up with a top above the screen would hide its own
        // so would meeting a window that is itself mostly off the screen
        Goes(Box(1498, 420, 420, 376), 1500, 420, Box(1925, 300, 420, 376));
        Goes(Box(1496, 420, 430, 376), 1490, 420);   // one already outside comes in
    }

    [Fact]
    public void AWindowWiderThanTheScreenBeginsAtItsLeft() => Goes(Box(5, 400, 2000, 376), 0, 400);

    [Fact]
    public void TheSizeNeverChanges()
    {
        PixelRect[] others = [Main, Box(920, 300, 425, 129)];
        for (int left = -20; left < 1940; left += 7)
        {
            for (int top = -20; top < 1060; top += 13)
            {
                PixelRect dropped = Box(left, top, 300, 200), goes = WindowSnap.Settle(dropped, Area, others, 10);
                Assert.Equal((300, 200), (goes.Right - goes.Left, goes.Bottom - goes.Top));
                Assert.InRange(goes.Left - left, -10, 10);
                Assert.InRange(goes.Top - top, -10, 10);
            }
        }
    }
}
