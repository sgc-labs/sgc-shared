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
/// What Get-Resp24h returns: 288 five-minute buckets of latency probes, oldest first.
/// </summary>
public sealed class Probes24Hours
{
    /// <summary>Mean latency in ms; -1 when nothing answered.</summary>
    public double[] Mean { get; } = new double[288];

    /// <summary>Worst latency in ms; -1 when nothing answered.</summary>
    public double[] Worst { get; } = new double[288];

    /// <summary>Loss in per cent; -1 when nothing was sent.</summary>
    public double[] Loss { get; } = new double[288];

    /// <summary>Probes sent.</summary>
    public double[] Sent { get; } = new double[288];

    /// <summary>Probes answered.</summary>
    public double[] Answered { get; } = new double[288];
}
