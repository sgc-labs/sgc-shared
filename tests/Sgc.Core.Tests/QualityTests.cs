// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// The connection quality, address and adapter assertions of tests\Test-Chappaai.ps1 (issues sgc-labs/Chappaai#55,
/// sgc-labs/Chappaai#113, sgc-labs/Chappaai#116).
/// </summary>
public sealed class QualityTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;
    private readonly DateTime _t1 = DateTime.UtcNow;

    public QualityTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    private List<double[]> Samples(double[] ms, int agoSeconds = 0) =>
        ms.Select((m, i) => new[] { (double)_t1.AddSeconds(-agoSeconds - 3 * (ms.Length - i)).Ticks, m }).ToList();

    [Fact]
    public void MedianJitterAndLossOverTheLastMinute()
    {
        long since = _t1.AddMinutes(-1).Ticks;
        LegStats s = Quality.Leg(Samples([10, 12, 11, -1, 13]), since)!;
        Assert.Equal(5, s.N);
        Assert.Equal(11.5, s.Median);
        Assert.Equal(20, s.Loss);
        Assert.Equal((2 + 1 + 2) / 3.0, s.Jitter, 6);
        Assert.Null(Quality.Leg(Samples([10, 10], 120), since));      // older readings
        Assert.Null(Quality.Leg(Samples([-2, -2]), since));           // a leg that is not measured
        LegStats all = Quality.Leg(Samples([-1, -1, -1]), since)!;
        Assert.Equal(-1, all.Median);
        Assert.Equal(100, all.Loss);
    }

    [Fact]
    public void GoodFairAndPoor()
    {
        var g = new LegStats(5, 12, 2, 0); var f = new LegStats(5, 90, 10, 0); var p = new LegStats(5, 30, 5, 8);
        var all = new LegStats(3, -1, -1, 100);
        Assert.Equal("good", Quality.Summary(g, null));
        Assert.Equal("fair", Quality.Summary(f, null));
        Assert.Equal("poor", Quality.Summary(p, null));
        Assert.Equal("good", Quality.Summary(null, g));               // the router alone when the internet leg is not measured
        Assert.Equal("poor", Quality.Summary(all, g));                // total loss is poor
        Assert.Equal("", Quality.Summary(null, null));
    }

    [Fact]
    public void TimesAndBusyLineLatency()
    {
        Assert.Equal("<1 ms", Quality.FormatMs(0.4));
        Assert.Equal("9 ms", Quality.FormatMs(9.3));
        Assert.Equal("?", Quality.FormatMs(-1));
        List<double[]> load = [.. Enumerable.Range(0, 10).Select(_ => new[] { 10.0, 1000 }), .. Enumerable.Range(0, 10).Select(_ => new[] { 110.0, 900000 })];
        Assert.Equal(100, Quality.Bufferbloat(load));
        Assert.Null(Quality.Bufferbloat(load.Take(7)));
    }

    [Fact]
    public void OutagesAreSummedForADayAndAMonth()
    {
        DateTime now = _t1;
        var list = new List<Outage> { new(now.AddMinutes(-20).Ticks, now.AddMinutes(-20).AddSeconds(12).Ticks, "internet") };
        Assert.Matches(@"^Outages: 1 in 24 h \(0 min in all\), 1 in 30 days \(0 min in all\); the last ended .+ \(internet\)$", Quality.OutageSummary(list, now));
        Assert.Equal("", Quality.OutageSummary([], now));
        Assert.Equal("", Quality.OutageSummary([new(now.AddDays(-40).Ticks, now.AddDays(-40).AddMinutes(5).Ticks, "internet")], now));
    }

    [Theory]
    [InlineData("203.0.113.7", true)]
    [InlineData("8.8.8.8", true)]
    [InlineData("192.168.1.2", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("172.20.1.1", false)]
    [InlineData("100.64.3.4", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("300.1.1.1", false)]
    [InlineData("1.2.3", false)]
    [InlineData("", false)]
    public void PublicAddresses(string a, bool isPublic) => Assert.Equal(isPublic, NetworkAddress.IsPublicIPv4(a));

    [Theory]
    [InlineData("100.72.0.1", "cgnat")]
    [InlineData("192.168.0.1", "private")]
    [InlineData("10.1.2.3", "private")]
    [InlineData("172.20.0.1", "private")]
    [InlineData("203.0.113.1", "")]
    [InlineData("x", "")]
    public void TheNextRouter(string a, string kind) => Assert.Equal(kind, NetworkAddress.HopKind(a));

    [Fact]
    public void TheMeterReadsAdaptersThatReachTheInternet()
    {
        MeterAdapter[] seen = [new("eth", true), new("eth-wfp", false), new("eth-npcap", false), new("meshvpn", false), new("vethernet", false)];
        Assert.Equal(["eth"], MeterAdapters.Select(seen, "auto").Select(a => a.Id));
        Assert.Equal(["eth", "vethernet"], MeterAdapters.Select(seen, "vethernet").Select(a => a.Id));
        MeterAdapter[] vpn = [new("wifi", true), new("wireguard", true), new("wsl", false)];
        Assert.Equal(["wifi", "wireguard"], MeterAdapters.Select(vpn, "auto").Select(a => a.Id));
        MeterAdapter[] none = [new("a", false), new("b", false)];
        Assert.Equal(2, MeterAdapters.Select(none, "auto").Count);
    }
}
