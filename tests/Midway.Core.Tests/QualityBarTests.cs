// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;
using Midway.Core;

namespace Midway.Core.Tests;

/// <summary>The verified quality bar (issue #117): the published footprint and the manual release steps.</summary>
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
        Assert.Equal("Idle, a release build uses about 44 MB of memory and 0.2% of the processor, as Task Manager counts them.", f.ReadmeText());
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
        Assert.Equal("Idle, a release build uses about 30 MB of memory and under 0.1% of the processor, as Task Manager counts them.", f.ReadmeText());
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

    [Fact]
    public void TheManualStepsBeforeARelease()
    {
        Assert.Equal(["sleep", "monitors", "dpi", "explorer", "remote", "touch", "footprint"], ReleaseChecks.All.Select(c => c.Id));
        Assert.All(ReleaseChecks.All, c => Assert.EndsWith(".", c.Step, StringComparison.Ordinal));
        Assert.Empty(ReleaseChecks.Outstanding(ReleaseChecks.All.Select(c => c.Id)));
        Assert.Equal(["dpi", "touch"], ReleaseChecks.Outstanding(["sleep", "monitors", "explorer", "remote", "footprint", "unknown"]).Select(c => c.Id));
        Assert.Equal(7, ReleaseChecks.Outstanding([]).Count);
    }
}
