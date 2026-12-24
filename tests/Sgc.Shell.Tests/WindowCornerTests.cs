// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell.Tests;

/// <summary>Where a corner or the middle of a screen is for a window (<see cref="WindowCorner.Place"/>): plain numbers, no
/// window.</summary>
public sealed class WindowCornerTests
{
    private const int Near = 16;

    /// <summary>A screen 1920 x 1032, left of the main one, with the taskbar at its top.</summary>
    private static readonly PixelRect Area = new(-1920, 48, 0, 1080);

    public static TheoryData<ScreenSpot> Corners =>
        [ScreenSpot.TopLeft, ScreenSpot.TopRight, ScreenSpot.BottomLeft, ScreenSpot.BottomRight];

    /// <summary>A window of that size, sent to a corner of the area or of another one.</summary>
    private static PixelRect Sent(int width, int height, ScreenSpot spot, PixelRect[]? family = null,
        PixelRect? area = null, int gap = 0) =>
        WindowCorner.Place(new PixelRect(300, 300, 300 + width, 300 + height), area ?? Area, spot, gap, family ?? [], Near);

    /// <summary>A rectangle given for the bottom right corner, by how far its right and bottom are from there,
    /// turned over to another corner.</summary>
    private static PixelRect In(ScreenSpot spot, int fromSide, int fromEnd, int width, int height)
    {
        int left = spot is ScreenSpot.TopLeft or ScreenSpot.BottomLeft ? Area.Left + fromSide : Area.Right - fromSide - width;
        int top = spot is ScreenSpot.TopLeft or ScreenSpot.TopRight ? Area.Top + fromEnd : Area.Bottom - fromEnd - height;
        return new PixelRect(left, top, left + width, top + height);
    }

    [Theory]
    [InlineData(ScreenSpot.TopLeft, 0, -1920, 48)]
    [InlineData(ScreenSpot.TopRight, 0, -420, 48)]
    [InlineData(ScreenSpot.BottomLeft, 0, -1920, 704)]
    [InlineData(ScreenSpot.BottomRight, 0, -420, 704)]
    [InlineData(ScreenSpot.Centre, 0, -1170, 376)]
    [InlineData(ScreenSpot.TopLeft, 12, -1908, 60)]
    [InlineData(ScreenSpot.TopRight, 12, -432, 60)]
    [InlineData(ScreenSpot.BottomLeft, 12, -1908, 692)]
    [InlineData(ScreenSpot.BottomRight, 12, -432, 692)]
    [InlineData(ScreenSpot.Centre, 12, -1170, 376)]
    public void AWindowGoesToEachPlaceAtItsOwnSize(ScreenSpot spot, int gap, int left, int top) =>
        Assert.Equal(new PixelRect(left, top, left + 420, top + 376), Sent(420, 376, spot, gap: gap));

    [Theory]
    [InlineData(0, 0, 1920, 1032)]     // the taskbar at the bottom
    [InlineData(0, 48, 1920, 1080)]    // at the top
    [InlineData(62, 0, 1920, 1080)]    // at the left
    [InlineData(0, 0, 1858, 1080)]     // at the right
    [InlineData(2560, -300, 5120, 1080)]   // another screen, higher than the main one
    public void TheTaskbarStaysClearWhicheverSideItIsOn(int left, int top, int right, int bottom)
    {
        PixelRect area = new(left, top, right, bottom);
        Assert.Equal((left, top),
            (Sent(420, 376, ScreenSpot.TopLeft, area: area).Left, Sent(420, 376, ScreenSpot.TopLeft, area: area).Top));
        Assert.Equal((right, bottom),
            (Sent(420, 376, ScreenSpot.BottomRight, area: area).Right, Sent(420, 376, ScreenSpot.BottomRight, area: area).Bottom));
    }

    [Theory]
    [InlineData(ScreenSpot.TopLeft)]
    [InlineData(ScreenSpot.TopRight)]
    [InlineData(ScreenSpot.BottomLeft)]
    [InlineData(ScreenSpot.BottomRight)]
    [InlineData(ScreenSpot.Centre)]
    public void OneBiggerThanTheAreaBeginsAtItsTopLeft(ScreenSpot spot)
    {
        Assert.Equal(new PixelRect(-1920, 48, 80, 1148), Sent(2000, 1100, spot, gap: 12));
        Assert.Equal(new PixelRect(-1920, 48, 80, 1148), Sent(2000, 1100, spot, [In(spot, 0, 0, 420, 376)]));
    }

    [Fact]
    public void TheGapGivesWayBeforeTheWindowLeavesTheArea() =>
        Assert.Equal(new PixelRect(-1920, 60, -5, 160), Sent(1915, 100, ScreenSpot.TopRight, gap: 12));

    [Theory]
    [MemberData(nameof(Corners))]
    public void ASecondAndAThirdGoOnAlongTheSameSideOfTheScreen(ScreenSpot spot)
    {
        PixelRect first = In(spot, 0, 0, 420, 376), second = In(spot, 0, 376, 425, 129), third = In(spot, 0, 505, 420, 376);
        Assert.Equal(second, Sent(425, 129, spot, [first]));
        Assert.Equal(third, Sent(420, 376, spot, [first, second]));
        Assert.Equal(third, Sent(420, 376, spot, [second, first]));   // in whatever order Windows lists them
    }

    [Theory]
    [MemberData(nameof(Corners))]
    public void SendingOneAgainMovesNone(ScreenSpot spot)
    {
        PixelRect first = In(spot, 0, 0, 420, 376), second = In(spot, 0, 376, 425, 129), third = In(spot, 0, 505, 420, 376),
            beside = In(spot, 425, 0, 420, 700);
        Assert.Equal(first, Sent(420, 376, spot, [second, third, beside]));
        Assert.Equal(second, Sent(425, 129, spot, [first, third, beside]));
        Assert.Equal(third, Sent(420, 376, spot, [first, second, beside]));
        Assert.Equal(beside, Sent(420, 700, spot, [first, second, third]));
    }

    [Theory]
    [MemberData(nameof(Corners))]
    public void WithNoRoomAlongTheSideItGoesBeside(ScreenSpot spot)
    {
        PixelRect tall = In(spot, 0, 0, 420, 800);
        Assert.Equal(In(spot, 420, 0, 420, 376), Sent(420, 376, spot, [tall]));
        // and a third beside the second
        Assert.Equal(In(spot, 840, 0, 420, 376), Sent(420, 376, spot, [tall, In(spot, 420, 0, 420, 376)]));
        // clear of the wider one of the two
        Assert.Equal(In(spot, 425, 0, 420, 700), Sent(420, 700, spot, [In(spot, 0, 0, 420, 376), In(spot, 0, 376, 425, 129)]));
    }

    [Theory]
    [MemberData(nameof(Corners))]
    public void WithNoRoomAtAllItGoesIntoTheCorner(ScreenSpot spot) =>
        Assert.Equal(In(spot, 0, 0, 1000, 700), Sent(1000, 700, spot, [In(spot, 0, 0, 1000, 700)]));

    [Theory]
    [MemberData(nameof(Corners))]
    public void AWindowBesideTheLineIsNotPassedAlongTheSide(ScreenSpot spot)
    {
        PixelRect first = In(spot, 0, 0, 420, 376), beside = In(spot, 420, 0, 420, 700);
        Assert.Equal(In(spot, 0, 376, 420, 129), Sent(420, 129, spot, [first, beside]));
        // five too wide to stand on the first: not left hanging above the second
        Assert.Equal(In(spot, 840, 0, 425, 129), Sent(425, 129, spot, [first, beside]));
        PixelRect tall = In(spot, 0, 0, 420, 700), low = In(spot, 420, 0, 420, 376), above = In(spot, 0, 700, 425, 129);
        Assert.Equal(above, Sent(425, 129, spot, [tall, low]));
        Assert.Equal(above, Sent(425, 129, spot, [low, tall]));   // the same whichever was used last
    }

    [Fact]
    public void ExactlyEnoughRoomIsRoom()
    {
        Assert.Equal(In(ScreenSpot.BottomRight, 0, 656, 420, 376),
            Sent(420, 376, ScreenSpot.BottomRight, [In(ScreenSpot.BottomRight, 0, 0, 420, 656)]));
        Assert.Equal(In(ScreenSpot.BottomRight, 420, 0, 420, 376),
            Sent(420, 376, ScreenSpot.BottomRight, [In(ScreenSpot.BottomRight, 0, 0, 420, 657)]));
    }

    [Theory]
    [InlineData(17, 0)]     // not against the side
    [InlineData(0, 17)]     // not against the bottom
    [InlineData(500, 0)]
    public void AWindowThatIsNotInTheCornerDoesNotCount(int fromSide, int fromEnd) =>
        Assert.Equal(In(ScreenSpot.BottomRight, 0, 0, 420, 376),
            Sent(420, 376, ScreenSpot.BottomRight, [In(ScreenSpot.BottomRight, fromSide, fromEnd, 420, 376)]));

    [Fact]
    public void OneAFewPixelsOffTheCornerIsStillInIt() =>
        Assert.Equal(In(ScreenSpot.BottomRight, 0, 382, 420, 376),
            Sent(420, 376, ScreenSpot.BottomRight, [In(ScreenSpot.BottomRight, 10, 6, 420, 376)]));

    [Fact]
    public void AWindowInTheMiddleOfTheScreenIsNotInTheLine() =>
        Assert.Equal(In(ScreenSpot.BottomRight, 0, 376, 420, 376),
            Sent(420, 376, ScreenSpot.BottomRight,
                [In(ScreenSpot.BottomRight, 0, 0, 420, 376), In(ScreenSpot.BottomRight, 200, 500, 420, 376)]));

    [Fact]
    public void ALineWithAMissingWindowIsFilledWhereThereIsRoomAndPassedWhereThereIsNot()
    {
        PixelRect first = In(ScreenSpot.BottomRight, 0, 0, 420, 376), upper = In(ScreenSpot.BottomRight, 0, 505, 420, 300);
        Assert.Equal(In(ScreenSpot.BottomRight, 0, 376, 425, 129), Sent(425, 129, ScreenSpot.BottomRight, [first, upper]));
        Assert.Equal(In(ScreenSpot.BottomRight, 0, 805, 425, 200), Sent(425, 200, ScreenSpot.BottomRight, [first, upper]));
    }

    [Fact]
    public void AGapIsLeftAtTheScreensEdgesAndNotBetweenWindows() =>
        Assert.Equal(In(ScreenSpot.BottomRight, 12, 388, 425, 129),
            Sent(425, 129, ScreenSpot.BottomRight, [In(ScreenSpot.BottomRight, 12, 12, 420, 376)], gap: 12));

    [Fact]
    public void OneSentWithAnotherGapIsStillInTheCorner()
    {
        Assert.Equal(In(ScreenSpot.BottomRight, 12, 376, 425, 129),
            Sent(425, 129, ScreenSpot.BottomRight, [In(ScreenSpot.BottomRight, 0, 0, 420, 376)], gap: 12));
        Assert.Equal(In(ScreenSpot.BottomRight, 0, 141, 420, 376),
            Sent(420, 376, ScreenSpot.BottomRight, [In(ScreenSpot.BottomRight, 12, 12, 425, 129)]));
    }

    [Fact]
    public void TheMiddleIsTheMiddleWhateverIsThere() =>
        Assert.Equal(Sent(420, 376, ScreenSpot.Centre), Sent(420, 376, ScreenSpot.Centre, [Sent(420, 376, ScreenSpot.Centre)]));
}
