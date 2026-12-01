// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;

namespace Midway.Core;

/// <summary>One reading of the app's own process while idle: seconds since the first, private memory in bytes, and processor time used so far in seconds.</summary>
public sealed record FootprintSample(double Seconds, long PrivateBytes, double CpuSeconds);

/// <summary>
/// The published footprint (issue #117): idle memory in bytes and processor use as a percentage of
/// the whole PC (as Task Manager counts it), measured on a release build.
/// </summary>
public sealed record Footprint(long MemoryBytes, double CpuPercent)
{
    /// <summary>A rise beyond this share of the last release's memory is a regression.</summary>
    public const double MemoryRise = 0.2;

    /// <summary>A rise beyond this many percentage points of the last release's processor use is a regression.</summary>
    public const double CpuRise = 0.5;

    /// <summary>
    /// The footprint of idle readings: the median memory, and the processor time used between the
    /// first and last reading over the time between them, shared by <paramref name="processors"/>.
    /// Null with fewer than two readings, no time between them, or no processors.
    /// </summary>
    public static Footprint? Measure(IReadOnlyList<FootprintSample> samples, int processors)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count < 2 || processors < 1) { return null; }
        double span = samples[^1].Seconds - samples[0].Seconds;
        if (span <= 0) { return null; }
        List<long> mem = samples.Select(s => s.PrivateBytes).Order().ToList();
        long median = mem.Count % 2 == 1 ? mem[mem.Count / 2] : (mem[mem.Count / 2 - 1] + mem[mem.Count / 2]) / 2;
        double cpu = Math.Max(0, samples[^1].CpuSeconds - samples[0].CpuSeconds) / span / processors * 100;
        return new Footprint(median, cpu);
    }

    /// <summary>The README's line. Memory is in Task Manager's MB (2^20 bytes).</summary>
    public string ReadmeText()
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        string cpu = CpuPercent < 0.1 ? "under 0.1%" : FrameworkNumber.Format(CpuPercent, "N1", c) + "%";
        return "Idle, a release build uses about " + FrameworkNumber.Format(MemoryBytes / 1048576.0, "N0", c) + " MB of memory and " + cpu + " of the processor, as Task Manager counts them.";
    }

    /// <summary>Whether this is clearly heavier than <paramref name="previous"/>: memory up by more than 20%, or processor use by more than half a percentage point.</summary>
    public bool IsWorseThan(Footprint previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        return MemoryBytes > previous.MemoryBytes * (1 + MemoryRise) || CpuPercent > previous.CpuPercent + CpuRise;
    }
}

/// <summary>A manual test step before a release: a short id and the step in words.</summary>
public sealed record ReleaseCheck(string Id, string Step);

/// <summary>The verified quality bar (issue #117): the manual steps every release must pass.</summary>
public static class ReleaseChecks
{
    /// <summary>Every step, in the order they are done.</summary>
    public static IReadOnlyList<ReleaseCheck> All { get; } =
    [
        new("sleep", "Put the PC to sleep and wake it: the widget is back where it was, counting."),
        new("monitors", "Add a monitor, then remove the one the widget is on: the widget stays on a screen that is there."),
        new("dpi", "Change the display scale while it runs: the widget redraws sharp, at the right size."),
        new("explorer", "Restart Windows Explorer: the tray icon comes back."),
        new("remote", "Connect by Remote Desktop, then back at the PC: the widget shows and counts in both."),
        new("touch", "On a touch screen, press and hold the widget: the menu opens."),
        new("footprint", "Measure idle memory and processor use on the release build, and update the README if it changed."),
    ];

    /// <summary>The steps not yet passed, in order; empty when the release may go out.</summary>
    public static IReadOnlyList<ReleaseCheck> Outstanding(IEnumerable<string> passed)
    {
        ArgumentNullException.ThrowIfNull(passed);
        var done = new HashSet<string>(passed, StringComparer.Ordinal);
        return All.Where(c => !done.Contains(c.Id)).ToList();
    }
}
