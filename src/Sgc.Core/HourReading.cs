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

namespace Sgc.Core;

/// <summary>
/// One hour of internet probes. WorstMs is -1 when none answered; JitterMs is -1 when fewer than two answered probes were close enough to
/// pair.
/// </summary>
public sealed record HourReading(DateTime StartUtc, double SumMs, int Answered, int Sent, double WorstMs, double JitterMs)
{
    /// <summary>The average latency in ms; -1 when none answered.</summary>
    public double AverageMs => Answered > 0 ? SumMs / Answered : -1;

    /// <summary>The loss in %; 0 when none was sent.</summary>
    public double LossPercent => Sent > 0 ? 100.0 * (Sent - Answered) / Sent : 0;

    /// <summary>The hour as the Statistics sheet's slot of probes (<see cref="Statistics.Latency"/>).</summary>
    public ProbeSlot ToSlot() => new(SumMs, Answered, Sent, WorstMs);
}
