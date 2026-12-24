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
/// What "Check connection" measured: the adapter, 20 probes each to the router, the provider's first router and, when one was chosen, a
/// public address, and one name lookup. A leg that was not measured is null.
/// </summary>
public sealed record CheckInput
{
    /// <summary>The adapter that reaches the internet is connected.</summary>
    public bool AdapterUp { get; init; }

    /// <summary>How this PC reaches the router: Wi-Fi, a cable (Wired), mobile broadband, or another kind or not known.</summary>
    public LinkKind Link { get; init; }

    /// <summary>The Wi-Fi band, such as '5 GHz'; null or empty for a cable or when not known.</summary>
    public string? WiFiBand { get; init; }

    /// <summary>The adapter's link speed in bits a second; 0 when not known.</summary>
    public long LinkBitsPerSecond { get; init; }

    /// <summary>The router's address (the default gateway); null or empty with none.</summary>
    public string? Router { get; init; }

    /// <summary>The probes to the router.</summary>
    public ProbeRun? RouterRun { get; init; }

    /// <summary>The provider's first router (found with a probe whose TTL runs out there); null or empty when not found.</summary>
    public string? Hop { get; init; }

    /// <summary>
    /// The probes to the provider's first router: pings, or where it ignores pings, probes whose TTL runs out there. A silent run means it
    /// answered neither.
    /// </summary>
    public ProbeRun? HopRun { get; init; }

    /// <summary>The public address the person chose; null or empty with none.</summary>
    public string? Target { get; init; }

    /// <summary>The probes to that address.</summary>
    public ProbeRun? TargetRun { get; init; }

    /// <summary>The name lookup: one that reached a DNS server, not this PC's own cache.</summary>
    public DnsResult Dns { get; init; }

    /// <summary>
    /// The DNS server the lookup asked; null or empty when not known. A found name proves the path past the router only for a public IPv4
    /// server: the router's DNS can answer from cache with the line down, and many routers hand out their own global IPv6 address as the
    /// DNS server.
    /// </summary>
    public string? DnsServer { get; init; }
}
