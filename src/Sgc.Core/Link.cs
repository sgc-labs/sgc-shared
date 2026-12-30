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
using System.Net.NetworkInformation;

namespace Sgc.Core;

/// <summary>What kind of adapter carries the connection.</summary>
public enum LinkKind
{
    /// <summary>No adapter, or one that is not up.</summary>
    None,

    /// <summary>
    /// A network cable (Ethernet). Some virtual adapters report as Ethernet too, such as TAP-based VPNs and Hyper-V's vEthernet.
    /// </summary>
    Wired,

    WiFi,

    /// <summary>Mobile broadband (a SIM).</summary>
    Mobile,

    /// <summary>Any other adapter type, such as a tunnel or PPP.</summary>
    Other,
}

/// <summary>Tells an adapter's kind.</summary>
public static class LinkInfo
{
    /// <summary>
    /// The kind of an adapter type: Ethernet types are wired (virtual adapters that report Ethernet
    /// among them), Wireless80211 is Wi-Fi, Wwanpp is mobile.
    /// </summary>
    public static LinkKind KindOf(NetworkInterfaceType type) => type switch
    {
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.Ethernet3Megabit or NetworkInterfaceType.FastEthernetT
            or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.GigabitEthernet => LinkKind.Wired,
        NetworkInterfaceType.Wireless80211 => LinkKind.WiFi,
        NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => LinkKind.Mobile,
        NetworkInterfaceType.Loopback => LinkKind.None,
        _ => LinkKind.Other,
    };
}
