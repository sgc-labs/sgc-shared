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
/// What Get-Peers24h returns: 288 five-minute buckets, oldest first; -1 where nothing was read.
/// </summary>
public sealed class Peers24Hours
{
    /// <summary>The most clients at once (CMax).</summary>
    public double[] ClientsMax { get; } = new double[288];

    /// <summary>The average number of clients (CAvg).</summary>
    public double[] ClientsAverage { get; } = new double[288];

    /// <summary>The most peers at once (RMax).</summary>
    public double[] PeersMax { get; } = new double[288];

    /// <summary>The average number of peers (RAvg).</summary>
    public double[] PeersAverage { get; } = new double[288];
}
