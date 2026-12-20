// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A window that grows with Windows' Text size comes back to the size it was designed at, on any screen.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class TextScaleGrowthTests
{
    private static Window Grower()
    {
        Window w = new() { Width = 480, Height = 580, MinWidth = 380, MinHeight = 360 };
        TextScale.SetGrows(w, true);
        Looks.ShowOutOfSight(w);
        return w;
    }

    [Theory]
    [InlineData(1100, 700, 225)]   // a small screen: 225% is held to 92% of the height
    [InlineData(1100, 700, 150)]
    [InlineData(2000, 1400, 225)]   // a big one: it grows as asked
    public void AfterTheScreenHeldItBackAWindowComesBackToTheSizeItWasDesignedAt(double width, double height, int percent) => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, width, height));
        Window w = Grower();
        Assert.Equal(580, w.Height);
        using (TextScale.Force(percent))
        {
            double wanted = 580 * TextScale.GrowthFor(percent / 100.0);
            Assert.Equal(Math.Min(wanted, height * 0.92), w.Height, 0.5);
            Assert.Equal(Math.Min(480 * TextScale.GrowthFor(percent / 100.0), width * 0.92), w.Width, 0.5);
            using (TextScale.Force(100))
            {
                Assert.Equal(580, w.Height, 0.5);   // not the clamped height divided by the growth
                Assert.Equal(480, w.Width, 0.5);
                Assert.Equal(360, w.MinHeight, 0.5);
            }
            Assert.Equal(Math.Min(wanted, height * 0.92), w.Height, 0.5);   // and up again to the same
        }
        Assert.Equal(580, w.Height, 0.5);
        w.Close();
    });

    [Fact]
    public void ASizeThePersonChoseWhileTheTextWasBigIsKeptInProportion() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 2000, 1400));
        Window w = Grower();
        using (TextScale.Force(225))
        {
            double growth = TextScale.GrowthFor(2.25);
            w.Height = 800;   // dragged to this
            using (TextScale.Force(100)) { Assert.Equal(800 / growth, w.Height, 0.5); }
        }
        w.Close();
    });

    [Theory]
    [InlineData(2000, 1400, 150)]
    [InlineData(2000, 1400, 225)]
    [InlineData(500, 1400, 225)]   // a narrow screen: the smallest width is held to 92% of it, and the width is never under it
    public void TheSmallestWidthGrowsWithTheTextAndComesBack(double width, double height, int percent) => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, width, height));
        Window w = Grower();
        Assert.Equal(380, w.MinWidth);
        using (TextScale.Force(percent))
        {
            double growth = TextScale.GrowthFor(percent / 100.0);
            double least = Math.Min(380 * growth, width * 0.92);
            Assert.Equal(least, w.MinWidth, 0.5);
            Assert.True(w.Width >= w.MinWidth - 0.5, $"{w.Width} is under its smallest width {w.MinWidth}");
            w.Width = 100;   // dragged as small as it goes
            Assert.Equal(least, w.ActualWidth, 1.0);
            using (TextScale.Force(100))
            {
                Assert.Equal(380, w.MinWidth, 0.5);   // not the clamped width divided by the growth
                Assert.Equal(380, w.ActualWidth, 1.0);
            }
        }
        Assert.Equal(380, w.MinWidth, 0.5);
        w.Close();
    });

    [Fact]
    public void AWindowThatStartsAtBigTextIsHeldToTheScreenAndComesBackToItsDesign() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1100, 700));
        using (TextScale.Force(225))
        {
            Window w = Grower();
            Assert.Equal(700 * 0.92, w.Height, 0.5);
            using (TextScale.Force(100)) { Assert.Equal(580, w.Height, 0.5); }
            w.Close();
        }
    });
}
