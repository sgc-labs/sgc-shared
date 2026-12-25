// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell.Design;
using Xunit;

namespace Sgc.Shell.Tests.Design;

/// <summary>How something walks through an app's picture: its two paces, and the one clock that drives it.</summary>
[Trait("Tier", "Window")]
public sealed class BrandWalkTests
{
    private static readonly DependencyProperty s_progress = DependencyProperty.RegisterAttached("Walked", typeof(double),
        typeof(BrandWalkTests), new PropertyMetadata(1.0));

    [Theory]
    [InlineData(0.06)]
    [InlineData(0.5)]
    [InlineData(1)]
    public void AWalkGoesEvenlyAndStopsSoftly(double stop)
    {
        double[] ways = [.. Enumerable.Range(0, 1001).Select(i => BrandMotion.EvenThenStop(i / 1000.0, stop))];
        double[] steps = [.. ways.Zip(ways.Skip(1), (from, to) => to - from)];
        Assert.Equal(0, ways[0]);
        Assert.Equal(1, ways[^1], 1e-9);
        double pace = (1 + stop) / 1000;
        int evenly = (int)Math.Floor((1 - stop) / pace);
        Assert.All(steps.Take(evenly), step => Assert.Equal(pace, step, 1e-9));
        Assert.All(steps, step => Assert.InRange(step, 0, pace + 1e-9));
        Assert.InRange(steps[^1], 0, pace * 0.01);
        Assert.Equal(1, BrandMotion.EvenThenStop(1.2, stop), 1e-9);
        Assert.Equal(0, BrandMotion.EvenThenStop(-0.2, stop), 1e-9);
    }

    [Fact]
    public void ALeavingStartsSoftlyAndGoesOnEvenly()
    {
        TimeSpan start = TimeSpan.FromMilliseconds(120);
        double Come(int ms) => BrandMotion.StartThenEven(TimeSpan.FromMilliseconds(ms), start).TotalMilliseconds;
        Assert.Equal(0, Come(-10));
        Assert.Equal(0, Come(0));
        Assert.InRange(Come(10), 0, 1);
        Assert.Equal(16, Come(1016) - Come(1000), 0.01);
        Assert.Equal(2000 - 120, Come(2000), 0.01);
    }

    [Fact]
    public void ARunIsThereAtOnceWhenNothingShouldMove() => Sta.Run(() =>
    {
        using IDisposable still = MotionPreference.Force(still: true);
        Border page = new() { Height = 20 };
        using PartSheet sheet = new(page, BrandMode.Light, 100);
        int ends = 0;
        BrandMotion.Run(page, s_progress, BrandMotion.Walk, () => ends++);
        Assert.Equal((1, 1.0, false), (ends, (double)page.GetValue(s_progress), page.HasAnimatedProperties));
    });

    [Fact]
    public void ARunEndsOnceAndLeavesNoClock() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        Border page = new() { Height = 20 };
        using PartSheet sheet = new(page, BrandMode.Light, 100);
        int ends = 0;
        BrandMotion.Run(page, s_progress, TimeSpan.FromMilliseconds(60), () => ends++);
        Assert.Equal((0, 0.0, true), (ends, (double)page.GetValue(s_progress), page.HasAnimatedProperties));
        Assert.True(Sta.Until(() => ends > 0));
        Assert.Equal((1, 1.0, false), (ends, (double)page.GetValue(s_progress), page.HasAnimatedProperties));
    });

    [Fact]
    public void ARunThatIsPutToRestNeverCallsItsEnd() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        Border page = new() { Height = 20 };
        using PartSheet sheet = new(page, BrandMode.Light, 100);
        List<string> ends = [];
        BrandMotion.Run(page, s_progress, TimeSpan.FromMilliseconds(40), () => ends.Add("first"));
        BrandMotion.Rest(page, s_progress, 0.5);
        Assert.Equal((0.5, false), ((double)page.GetValue(s_progress), page.HasAnimatedProperties));
        BrandMotion.Run(page, s_progress, TimeSpan.FromMilliseconds(80), () => ends.Add("second"));
        Assert.True(Sta.Until(() => ends.Count > 0));
        Assert.Equal(["second"], ends);
    });
}
