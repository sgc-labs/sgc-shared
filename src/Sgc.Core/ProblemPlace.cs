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

/// <summary>Where a problem starts, nearest to this PC first.</summary>
public enum ProblemPlace
{
    /// <summary>No problem was found in what was measured.</summary>
    None,

    /// <summary>
    /// This PC's network adapter: not connected, or its link to the default gateway when that link
    /// is mobile broadband, another kind, or not known.
    /// </summary>
    Adapter,

    /// <summary>The Wi-Fi between this PC and the router.</summary>
    WiFi,

    /// <summary>The cable between this PC and the router.</summary>
    Cable,

    /// <summary>
    /// The default gateway itself: the home router on Wi-Fi, a cable or an unknown link kind, or the far
    /// end of another kind of link. On mobile broadband that router is the network's (<see cref="Provider"/>).
    /// </summary>
    Router,

    /// <summary>
    /// The line from the router to the provider, or the provider's first router; on mobile broadband,
    /// the mobile network itself, from its first router on.
    /// </summary>
    Provider,

    /// <summary>The wider internet, past the provider.</summary>
    Internet,

    /// <summary>Looking up website names (DNS), with every measured leg answering.</summary>
    NameLookup,
}
