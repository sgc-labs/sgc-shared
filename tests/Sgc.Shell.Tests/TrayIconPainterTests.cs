// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>How the tray painter scales a mark's map to the size Windows asks for.</summary>
[Trait("Tier", "Window")]
public sealed class TrayIconPainterTests
{
    private const int MapSize = 24;
    private const int InkRows = 10;   // the badge's disc starts at 11.4 on a 24 grid (7.6 of 16), so ink above row 10 is never under it

    /// <summary>Sizes Windows asks for that are not a whole multiple of the 24 map (175%, 225%, 275%, 350%), and two that are.</summary>
    public static TheoryData<int> Sizes => [28, 36, 44, 56, 24, 48];

    private static TrayMarkSet OneMap(Func<int, int, bool> ink)
    {
        string text = string.Join("\n",
            Enumerable.Range(0, MapSize).Select(y => new string([.. Enumerable.Range(0, MapSize).Select(x => ink(x, y) ? 'X' : '.')])));
        TrayMarkLook look = new([TrayPixelMap.Parse(text)], new Dictionary<char, Color> { ['X'] = Colors.White });
        return new(look, look, look);
    }

    private static double[] Alpha(BitmapSource picture)
    {
        byte[] bgra = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(bgra, picture.PixelWidth * 4, 0);
        return [.. Enumerable.Range(0, picture.PixelWidth * picture.PixelHeight).Select(i => bgra[(i * 4) + 3] / 255.0)];
    }

    private static double InkAbove(int size, TrayMarkSet marks)
    {
        double[] alpha = Alpha(TrayIconPainter.Render(marks, SummaryLevel.Good,
            new TrayLook(false, false, Colors.White, Colors.Black, size)));
        int rows = (int)Math.Floor((double)InkRows * size / MapSize) + 1;   // every row the ink reaches, and none the badge does
        return Enumerable.Range(0, rows * size).Sum(i => alpha[i]);
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryColumnOfTheMapCountsTheSameAtEverySize(int size) => Sta.Run(() =>
    {
        // nearest-neighbour drew some map columns twice and some once at 28 and 36, so a round ring came out lumpy
        // a one-pixel column of 10 map pixels, in pixels of this size
        double want = InkRows * (size / (double)MapSize) * (size / (double)MapSize);
        for (int column = 0; column < MapSize; column++)
        {
            int c = column;
            double got = InkAbove(size, OneMap((x, y) => x == c && y < InkRows));
            Assert.True(Math.Abs(got - want) < 0.05 * want + 0.02,
                $"{size} px, map column {c}: {got:0.00} pixels of ink, wanted {want:0.00}");
        }
    });

    [Theory]
    [MemberData(nameof(Sizes))]
    public void AFilledMapLeavesNoGapAndNoDoubledPixel(int size) => Sta.Run(() =>
    {
        double[] alpha = Alpha(TrayIconPainter.Render(OneMap((_, y) => y < InkRows), SummaryLevel.Good,
            new TrayLook(false, false, Colors.White, Colors.Black, size)));
        int full = (int)Math.Floor((double)InkRows * size / MapSize);   // rows wholly inside the ink
        for (int i = 0; i < full * size; i++)
        {
            Assert.True(alpha[i] > 0.99, $"{size} px, pixel {i % size},{i / size}: {alpha[i]:0.000} covered");
        }
    });

    [Theory]
    [InlineData(28)]
    [InlineData(36)]
    public void ARingStaysRoundAndCentred(int size) => Sta.Run(() =>
    {
        // a ring of radius 4 round the map's (5, 5): the centre of its ink and its spread are the same across and down
        double cx = 5, cy = 5;
        TrayMarkSet ring = OneMap((x, y) =>
        {
            double d = Math.Sqrt(((x + 0.5 - cx) * (x + 0.5 - cx)) + ((y + 0.5 - cy) * (y + 0.5 - cy)));
            return d is >= 3 and < 4.2;
        });
        double[] alpha = Alpha(TrayIconPainter.Render(ring, SummaryLevel.Good,
            new TrayLook(false, false, Colors.White, Colors.Black, size)));
        int rows = (int)Math.Floor((double)InkRows * size / MapSize) + 1;
        double sum = 0, sx = 0, sy = 0;
        for (int i = 0; i < rows * size; i++)
        {
            int row = i / size;
            sum += alpha[i];
            sx += alpha[i] * ((i % size) + 0.5);
            sy += alpha[i] * (row + 0.5);
        }
        double mx = sx / sum, my = sy / sum, want = cx * size / MapSize;
        double vx = 0, vy = 0;
        for (int i = 0; i < rows * size; i++)
        {
            int row = i / size;
            vx += alpha[i] * Math.Pow((i % size) + 0.5 - mx, 2);
            vy += alpha[i] * Math.Pow(row + 0.5 - my, 2);
        }
        Assert.True(Math.Abs(mx - want) < 0.05 && Math.Abs(my - want) < 0.05,
            $"{size} px: the ring's centre is at {mx:0.00},{my:0.00}, wanted {want:0.00}");
        Assert.True(Math.Abs(vx - vy) < 0.01 * vx, $"{size} px: the ring is {vx:0.0} wide and {vy:0.0} high (spread)");
    });

    [Fact]
    public void WhileCheckingTheMarkIsDrawnAloneWithNoBadge() => Sta.Run(() =>
    {
        // the badge's ring means paused: while the app is still checking it has no state to show, so there is no disc and no shape
        TrayMarkSet marks = OneMap((_, y) => y < InkRows);
        TrayLook look = new(false, false, Colors.White, Colors.Black, MapSize);
        double[] alone = Alpha(TrayIconPainter.Render(marks, look));
        for (int i = InkRows * MapSize; i < alone.Length; i++) { Assert.Equal(0, alone[i]); }
        double[] badged = Alpha(TrayIconPainter.Render(marks, SummaryLevel.Paused, look));
        Assert.Equal(1, badged[(18 * MapSize) + 14], 3);   // on the badge: the same place is empty without one
        for (int i = 0; i < InkRows * MapSize; i++) { Assert.Equal(badged[i], alone[i]); }
        using System.Drawing.Icon icon = TrayIconPainter.RenderIcon(marks, look);
        Assert.Equal(MapSize, icon.Width);
    });
}
