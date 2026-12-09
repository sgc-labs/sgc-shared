// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Globalization;

namespace Sgc.Core;

/// <summary>
/// One reading of the app's own process while idle: seconds since the first, private memory in
/// bytes (Process.PrivateMemorySize64, which Task Manager's Details tab shows as Commit size), and
/// processor time used so far in seconds.
/// </summary>
public sealed record FootprintSample(double Seconds, long PrivateBytes, double CpuSeconds);

/// <summary>
/// The published footprint (issue sgc-labs/MALP#5): idle private memory (commit size) in bytes and processor
/// use as a percentage of the whole PC (processor time over the time measured, shared by the logical
/// processors), measured on a release build. This is not Task Manager's CPU column: on Windows 11 that
/// shows processor utility, which scales with clock speed, so it can read differently.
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

    /// <summary>
    /// The README's line. Memory is in Task Manager's MB (2^20 bytes), and named as its Commit size,
    /// not its Memory column (the private working set, which is smaller).
    /// </summary>
    public string ReadmeText()
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        string cpu = CpuPercent < 0.1 ? "under 0.1%" : FrameworkNumber.Format(CpuPercent, "N1", c) + "%";
        return "Idle, a release build uses about " + FrameworkNumber.Format(MemoryBytes / 1048576.0, "N0", c) + " MB of memory (Commit size in Task Manager's Details tab) and " + cpu + " of the processor.";
    }

    /// <summary>Whether this is clearly heavier than <paramref name="previous"/>: memory up by more than 20%, or processor use by more than half a percentage point.</summary>
    public bool IsWorseThan(Footprint previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        return MemoryBytes > previous.MemoryBytes * (1 + MemoryRise) || CpuPercent > previous.CpuPercent + CpuRise;
    }
}
