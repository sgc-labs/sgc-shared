// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace Sgc.Core.Tests;

/// <summary>Made-up readings for the tests of <see cref="ConnectionCheck"/>, whose words are in Australian English.</summary>
public abstract class ConnectionCheckTestBase : IDisposable
{
    private protected readonly CultureInfo _before = CultureInfo.CurrentCulture;

    private protected ConnectionCheckTestBase() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _before;
        GC.SuppressFinalize(this);
    }

    private protected static ProbeRun Same(double ms, int n = 20) => new(Enumerable.Repeat(ms, n));

    private protected static ProbeRun Good => Same(5);

    private protected static ProbeRun Silent => Same(-1);

    private protected static ProbeRun Lossy => new([.. Enumerable.Repeat(5.0, 17), -1, -1, -1]);              // 15% lost: poor

    private protected static ProbeRun Uneven => new(Enumerable.Range(0, 20).Select(i => i % 2 == 0 ? 5.0 : 120.0));   // jitter 115 ms: poor

    private protected static ProbeRun Slow => Same(200);                                                       // poor

    private protected static ProbeRun Sluggish => Same(80);                                                    // fair

    private protected static CheckInput Home(LinkKind link = LinkKind.WiFi,
        ProbeRun? router = null, ProbeRun? hop = null, ProbeRun? target = null,
        DnsResult dns = DnsResult.NotTried) => new()
    {
        AdapterUp = true,
        Link = link,
        Router = "192.168.1.1",
        RouterRun = router,
        Hop = hop is null ? null : "203.0.113.1",
        HopRun = hop,
        Target = target is null ? null : "1.1.1.1",
        TargetRun = target,
        Dns = dns,
    };
}
