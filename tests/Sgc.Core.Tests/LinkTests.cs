// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Net.NetworkInformation;
using Sgc.Core;

namespace Sgc.Core.Tests;

public sealed class LinkTests
{
    [Fact]
    public void AdapterTypesHaveKinds()
    {
        Assert.Equal(LinkKind.Wired, LinkInfo.KindOf(NetworkInterfaceType.Ethernet));
        Assert.Equal(LinkKind.Wired, LinkInfo.KindOf(NetworkInterfaceType.GigabitEthernet));
        Assert.Equal(LinkKind.WiFi, LinkInfo.KindOf(NetworkInterfaceType.Wireless80211));
        Assert.Equal(LinkKind.Mobile, LinkInfo.KindOf(NetworkInterfaceType.Wwanpp));
        Assert.Equal(LinkKind.Other, LinkInfo.KindOf(NetworkInterfaceType.Tunnel));
        Assert.Equal(LinkKind.Other, LinkInfo.KindOf(NetworkInterfaceType.Unknown));
        Assert.Equal(LinkKind.None, LinkInfo.KindOf(NetworkInterfaceType.Loopback));
    }
}
