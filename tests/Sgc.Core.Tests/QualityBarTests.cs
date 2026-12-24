// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>The verified quality bar: the published footprint (the manual steps are in .github\RELEASE_CHECKLIST.md).</summary>
public sealed class QualityBarTests : IDisposable
{
    private const long MiB = 1048576;
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public QualityBarTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    [Fact]
    public void TheIdleFootprint()
    {
        FootprintSample[] s = [new(0, 40 * MiB, 1.0), new(10, 50 * MiB, 1.0), new(100, 44 * MiB, 1.8)];
        Footprint f = Footprint.Measure(s, 4)!;
        Assert.Equal(44 * MiB, f.MemoryBytes);
        Assert.Equal(0.2, f.CpuPercent, 9);                          // 0.8 s over 100 s, shared by 4
        Assert.Equal("Idle, a release build uses about 44 MB of memory (Commit size in Task Manager's Details "
            + "tab) and 0.2% of the processor.", f.ReadmeText());
        Assert.Equal(45 * MiB, Footprint.Measure([new(0, 40 * MiB, 1), new(60, 50 * MiB, 1)], 1)!.MemoryBytes);
    }

    [Fact]
    public void NoFootprintFromTooLittle()
    {
        Assert.Null(Footprint.Measure([new(0, MiB, 0)], 4));
        Assert.Null(Footprint.Measure([new(0, MiB, 0), new(10, MiB, 1)], 0));
        Assert.Null(Footprint.Measure([new(5, MiB, 0), new(5, MiB, 1)], 4));
    }

    [Fact]
    public void AnIdleProcessorReadsUnderATenth()
    {
        Footprint f = Footprint.Measure([new(0, 30 * MiB, 2), new(60, 30 * MiB, 1.9)], 8)!;   // a counter that went back counts as none
        Assert.Equal(0, f.CpuPercent);
        Assert.Equal("Idle, a release build uses about 30 MB of memory (Commit size in Task Manager's Details tab) "
            + "and under 0.1% of the processor.", f.ReadmeText());
    }

    [Fact]
    public void ARegressionAgainstTheLastRelease()
    {
        var last = new Footprint(40 * MiB, 0.2);
        Assert.True(new Footprint(50 * MiB, 0.2).IsWorseThan(last));       // 25% more memory
        Assert.False(new Footprint(44 * MiB, 0.2).IsWorseThan(last));      // 10% more
        Assert.True(new Footprint(40 * MiB, 0.8).IsWorseThan(last));
        Assert.False(new Footprint(40 * MiB, 0.6).IsWorseThan(last));
        Assert.False(new Footprint(30 * MiB, 0.1).IsWorseThan(last));
    }
}
