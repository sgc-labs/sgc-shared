// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Net;
using System.Numerics;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// The connection quality, address and adapter assertions of tests\Test-Chappaai.ps1.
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
        var g = new LegStats(5, 12, 2, 0);
        var f = new LegStats(5, 90, 10, 0);
        var p = new LegStats(5, 30, 5, 8);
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
        List<double[]> load = [.. Enumerable.Range(0, 10).Select(_ => new[] { 10.0, 1000 }),
            .. Enumerable.Range(0, 10).Select(_ => new[] { 110.0, 900000 })];
        Assert.Equal(100, Quality.Bufferbloat(load));
        Assert.Null(Quality.Bufferbloat(load.Take(7)));
    }

    [Fact]
    public void OutagesAreSummedForADayAndAMonth()
    {
        DateTime now = _t1;
        var list = new List<Outage> { new(now.AddMinutes(-20).Ticks, now.AddMinutes(-20).AddSeconds(12).Ticks, "internet") };
        Assert.Matches(@"^Outages: 1 in 24 h \(0 min in all\), 1 in 30 days \(0 min in all\); the last ended .+ \(internet\)$",
            Quality.OutageSummary(list, now));
        Assert.Equal("", Quality.OutageSummary([], now));
        Assert.Equal("", Quality.OutageSummary([new(now.AddDays(-40).Ticks, now.AddDays(-40).AddMinutes(5).Ticks, "internet")], now));
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("1.1.1.1", true)]
    [InlineData("9.9.9.9", true)]
    [InlineData("192.168.1.2", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("172.20.1.1", false)]
    [InlineData("100.64.3.4", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("300.1.1.1", false)]
    [InlineData("256.1.1.1", false)]
    [InlineData("1.2.3", false)]
    [InlineData("8.8.8.8.8", false)]
    [InlineData("8.8..8", false)]
    [InlineData("8.8.8.+8", false)]
    [InlineData(" 8.8.8.8", false)]
    [InlineData("8.8.8.8 ", false)]
    [InlineData("8.8.8.8\n", false)]
    [InlineData("8.8.8.\u0668", false)]      // a digit, but not one of ours
    [InlineData("2001:4860:4860::8888", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void PublicAddresses(string? a, bool isPublic) => Assert.Equal(isPublic, NetworkAddress.IsPublicIPv4(a));

    [Theory]                                  // 010 is 8 to some programs and 10 to others
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void APartWithALeadingZeroIsNotReadAsPublic(int part)
    {
        string[] parts = "8.8.8.8".Split('.');
        foreach (string written in new[] { "08", "010", "00", "008" })
        {
            parts[part] = written;
            Assert.False(NetworkAddress.IsPublicIPv4(string.Join('.', parts)), string.Join('.', parts));
        }
    }

    [Theory]                                  // the IANA IPv4 special-purpose registry, 23 Dec 2026, and multicast
    [InlineData("0.0.0.0/8")]
    [InlineData("10.0.0.0/8")]
    [InlineData("100.64.0.0/10")]
    [InlineData("127.0.0.0/8")]
    [InlineData("169.254.0.0/16")]
    [InlineData("172.16.0.0/12")]
    [InlineData("192.0.0.0/24")]
    [InlineData("192.0.2.0/24")]
    [InlineData("192.31.196.0/24")]
    [InlineData("192.52.193.0/24")]
    [InlineData("192.168.0.0/16")]
    [InlineData("192.175.48.0/24")]
    [InlineData("198.18.0.0/15")]
    [InlineData("198.51.100.0/24")]
    [InlineData("203.0.113.0/24")]
    [InlineData("224.0.0.0/4")]
    [InlineData("240.0.0.0/4")]
    public void NoSpecialIPv4BlockIsPublic(string block) => NoneOf(block, NetworkAddress.IsPublicIPv4);

    // the IANA IPv6 special-purpose registry, 23 Dec 2026, and multicast; 2001::/23 holds its smaller blocks
    [Theory]
    [InlineData("::1/128")]
    [InlineData("::/128")]
    [InlineData("::ffff:0:0/96")]
    [InlineData("64:ff9b::/96")]
    [InlineData("64:ff9b:1::/48")]
    [InlineData("100::/64")]
    [InlineData("100:0:0:1::/64")]
    [InlineData("2001::/23")]
    [InlineData("2001:db8::/32")]
    [InlineData("2002::/16")]
    [InlineData("2620:4f:8000::/48")]
    [InlineData("3fff::/20")]
    [InlineData("5f00::/16")]
    [InlineData("fc00::/7")]
    [InlineData("fe80::/10")]
    [InlineData("ff00::/8")]
    public void NoSpecialIPv6BlockIsPublic(string block) => NoneOf(block, NetworkAddress.IsPublicIPv6);

    // a tunnel makes these addresses from an IPv4 one: they do not say that the internet reaches this PC
    [Theory]
    [InlineData("2002::/16")]                 // 6to4
    [InlineData("2001::/32")]                 // Teredo
    public void ATunnelsIPv6AddressIsNotPublic(string block) => NoneOf(block, NetworkAddress.IsPublicIPv6);

    [Theory]                                  // a block too wide would refuse the address beside it
    [InlineData("192.0.0.0/24")]
    [InlineData("192.0.2.0/24")]
    [InlineData("192.31.196.0/24")]
    [InlineData("192.52.193.0/24")]
    [InlineData("192.175.48.0/24")]
    [InlineData("198.18.0.0/15")]
    [InlineData("198.51.100.0/24")]
    [InlineData("203.0.113.0/24")]
    [InlineData("2001::/23")]
    [InlineData("2001:db8::/32")]
    [InlineData("2620:4f:8000::/48")]
    [InlineData("3fff::/20")]
    public void TheAddressAfterASpecialBlockIsPublic(string block)
    {
        string after = Beside(Edges(block).Last, 1);
        Assert.True(NetworkAddress.IsPublicIPv4(after) || NetworkAddress.IsPublicIPv6(after), after);
    }

    [Theory]
    [InlineData("2001:4860:4860::8888", true)]
    [InlineData("2001:4860:4860:0:0:0:0:8888", true)]
    [InlineData("2001:4860:4860::8888%3", false)]     // a zone
    [InlineData("[2001:4860:4860::8888]", false)]
    [InlineData("[2001:4860:4860::8888]:53", false)]
    [InlineData("2001:4860:4860::8888/64", false)]
    [InlineData(" 2001:4860:4860::8888", false)]
    [InlineData("::ffff:8.8.8.8", false)]             // an IPv4 address in IPv6 clothes
    [InlineData("8.8.8.8", false)]
    [InlineData("2001:4860", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void PublicIPv6Addresses(string? a, bool isPublic) => Assert.Equal(isPublic, NetworkAddress.IsPublicIPv6(a));

    private static void NoneOf(string block, Func<string?, bool> isPublic)
    {
        (byte[] first, byte[] last) = Edges(block);
        Assert.False(isPublic(new IPAddress(first).ToString()), block + " first");
        Assert.False(isPublic(new IPAddress(last).ToString()), block + " last");
    }

    private static (byte[] First, byte[] Last) Edges(string block)
    {
        IPNetwork n = IPNetwork.Parse(block);
        byte[] first = n.BaseAddress.GetAddressBytes();
        byte[] last = [.. first];
        for (int bit = n.PrefixLength; bit < last.Length * 8; bit++) { last[bit / 8] |= (byte)(0x80 >> (bit % 8)); }
        return (first, last);
    }

    private static string Beside(byte[] address, int step) =>
        new IPAddress((new BigInteger(address, isUnsigned: true, isBigEndian: true)
            + step).ToByteArray(isUnsigned: true, isBigEndian: true)).ToString();

    [Theory]
    [InlineData("100.72.0.1", "cgnat")]
    [InlineData("192.168.0.1", "private")]
    [InlineData("10.1.2.3", "private")]
    [InlineData("172.20.0.1", "private")]
    [InlineData("203.0.113.1", "")]
    [InlineData("10.1.2.03", "")]
    [InlineData("x", "")]
    public void TheNextRouter(string a, string kind) => Assert.Equal(kind, NetworkAddress.HopKind(a));

    [Fact]
    public void TheMeterReadsAdaptersThatReachTheInternet()
    {
        MeterAdapter[] seen = [new("eth", true), new("eth-wfp", false), new("eth-npcap", false),
            new("meshvpn", false), new("vethernet", false)];
        Assert.Equal(["eth"], MeterAdapters.Select(seen, "auto").Select(a => a.Id));
        Assert.Equal(["eth", "vethernet"], MeterAdapters.Select(seen, "vethernet").Select(a => a.Id));
        MeterAdapter[] vpn = [new("wifi", true), new("wireguard", true), new("wsl", false)];
        Assert.Equal(["wifi", "wireguard"], MeterAdapters.Select(vpn, "auto").Select(a => a.Id));
        MeterAdapter[] none = [new("a", false), new("b", false)];
        Assert.Equal(2, MeterAdapters.Select(none, "auto").Count);
    }
}
