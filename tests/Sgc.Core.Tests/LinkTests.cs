// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Buffers.Binary;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>Wi-Fi signal, link speed and band for the quality tooltip (with the notice).</summary>
public sealed class LinkTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public LinkTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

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

    [Fact]
    public void ACableShowsItsSpeed()
    {
        Assert.Equal("Wired (Ethernet), link speed 1 Gbps",
            LinkInfo.FromReadings(NetworkInterfaceType.Ethernet, true, 1_000_000_000, null).Text());
        Assert.Equal("Wired (Ethernet), link speed 100 Mbps",
            LinkInfo.FromReadings(NetworkInterfaceType.Ethernet, true, 100_000_000, null).Text());
        // speed not known
        Assert.Equal("Wired (Ethernet)", LinkInfo.FromReadings(NetworkInterfaceType.Ethernet, true, -1, null).Text());
        Assert.Same(LinkInfo.None, LinkInfo.FromReadings(NetworkInterfaceType.Ethernet, false, 1_000_000_000, null));       // unplugged
        Assert.Equal("", LinkInfo.None.Text());
        Assert.Equal("Mobile broadband, link speed 150 Mbps",
            LinkInfo.FromReadings(NetworkInterfaceType.Wwanpp, true, 150_000_000, null).Text());
        Assert.Equal("Another kind of connection (not Wi-Fi or a cable)",
            LinkInfo.FromReadings(NetworkInterfaceType.Tunnel, true, 100_000_000_000, null).Text());
        Assert.Equal("Another kind of connection (not Wi-Fi or a cable)",
            LinkInfo.FromReadings(NetworkInterfaceType.Ppp, true, 56_000, null).Text());
    }

    [Fact]
    public void WiFiShowsBandSignalAndSpeed()
    {
        LinkInfo w = LinkInfo.FromReadings(NetworkInterfaceType.Wireless80211, true, 866_700_000,
            new WlanReading(true, 72, 866_700, 866_700, 5_200_000));
        Assert.Equal(LinkKind.WiFi, w.Kind);
        Assert.Equal(WifiBand.Band5, w.Band);
        Assert.Equal(72, w.SignalPercent);
        Assert.False(w.WeakSignal);
        Assert.Equal("Wi-Fi on 5 GHz, signal 72% (strong), link speed 867 Mbps", w.Text());

        LinkInfo apart = LinkInfo.FromReadings(NetworkInterfaceType.Wireless80211, true, 0,
            new WlanReading(true, 35, 144_400, 65_000, 2_452_000));
        Assert.Equal("Wi-Fi on 2.4 GHz, signal 35% (weak), link speed 144 Mbps down, 65 Mbps up", apart.Text());
        Assert.True(apart.WeakSignal);

        // the WLAN API could not say: the adapter's own speed, no signal
        Assert.Equal("Wi-Fi, link speed 144 Mbps",
            LinkInfo.FromReadings(NetworkInterfaceType.Wireless80211, true, 144_000_000, null).Text());
        // the WLAN API says it is not connected to a network: nothing to describe
        Assert.Same(LinkInfo.None,
            LinkInfo.FromReadings(NetworkInterfaceType.Wireless80211, true, 144_000_000, new WlanReading(false, 0, 0, 0, 0)));
        Assert.Equal("Wi-Fi", LinkInfo.FromReadings(NetworkInterfaceType.Wireless80211, true, 0, null).Text());
        // rates of 0 fall back to the adapter's speed; the access point not in the scan list leaves the band out
        Assert.Equal("Wi-Fi, signal 50% (fair), link speed 300 Mbps",
            LinkInfo.FromReadings(NetworkInterfaceType.Wireless80211, true, 300_000_000, new WlanReading(true, 50, 0, 0, 0)).Text());
        Assert.Equal(100,
            LinkInfo.FromReadings(NetworkInterfaceType.Wireless80211, true, 0, new WlanReading(true, 140, 1, 1, 0)).SignalPercent);
    }

    [Fact]
    public void SpeedsSignalsAndBands()
    {
        Assert.Equal("5.5 Mbps", LinkInfo.FormatSpeed(5.5));
        Assert.Equal("1 Mbps", LinkInfo.FormatSpeed(1));
        Assert.Equal("54 Mbps", LinkInfo.FormatSpeed(54));
        Assert.Equal("867 Mbps", LinkInfo.FormatSpeed(866.7));
        Assert.Equal("1 Gbps", LinkInfo.FormatSpeed(1000));
        Assert.Equal("1 Gbps", LinkInfo.FormatSpeed(999.5));                // rounds up to 1,000 Mbps: written as 1 Gbps
        Assert.Equal("1 Gbps", LinkInfo.FormatSpeed(999.99));
        Assert.Equal("999 Mbps", LinkInfo.FormatSpeed(999.49));
        Assert.Equal("10 Mbps", LinkInfo.FormatSpeed(9.96));
        Assert.Equal("1.2 Gbps", LinkInfo.FormatSpeed(1201));
        Assert.Equal("2.5 Gbps", LinkInfo.FormatSpeed(2500));
        Assert.Equal("weak", LinkInfo.SignalWord(39));
        Assert.Equal("fair", LinkInfo.SignalWord(40));
        Assert.Equal("fair", LinkInfo.SignalWord(69));
        Assert.Equal("strong", LinkInfo.SignalWord(70));
        Assert.Equal(WifiBand.Band24, LinkInfo.BandOf(2_412_000));
        Assert.Equal(WifiBand.Band24, LinkInfo.BandOf(2_484_000));
        Assert.Equal(WifiBand.Band5, LinkInfo.BandOf(5_180_000));
        Assert.Equal(WifiBand.Band5, LinkInfo.BandOf(5_885_000));
        Assert.Equal(WifiBand.Band6, LinkInfo.BandOf(5_955_000));
        Assert.Equal(WifiBand.Band6, LinkInfo.BandOf(6_135_000));
        Assert.Equal(WifiBand.Band6, LinkInfo.BandOf(7_115_000));
        Assert.Equal(WifiBand.Unknown, LinkInfo.BandOf(0));
        Assert.Equal(WifiBand.Unknown, LinkInfo.BandOf(60_480_000));      // 60 GHz (WiGig)
        Assert.Equal("2.4 GHz", LinkInfo.BandName(WifiBand.Band24));
        Assert.Equal("", LinkInfo.BandName(WifiBand.Unknown));
    }

    [Fact]
    public void TheTipBlamesWeakWiFiOnlyWhenTheRouterLegIsPoor()
    {
        var poor = new LegStats(20, 40, 30, 10);
        var good = new LegStats(20, 3, 1, 0);
        LinkInfo weak = new(LinkKind.WiFi, 54, 54, 30, WifiBand.Band24);
        Assert.Equal("This PC to the router is poor and the Wi-Fi signal is weak. Next: move the PC closer to the router, or use a cable",
            weak.WeakSignalHint(poor));
        Assert.Equal("", weak.WeakSignalHint(good));
        // the worst case: the router did not answer at all
        Assert.Equal("This PC to the router is poor and the Wi-Fi signal is weak. Next: move the PC closer to the router, or use a cable",
            weak.WeakSignalHint(new LegStats(20, -1, -1, 100)));
        // a strong signal is not the cause
        Assert.Equal("", new LinkInfo(LinkKind.WiFi, 54, 54, 80, WifiBand.Band24).WeakSignalHint(new LegStats(20, -1, -1, 100)));
        Assert.Equal("", weak.WeakSignalHint(null));
        Assert.Equal("", (weak with { SignalPercent = 80 }).WeakSignalHint(poor));
        Assert.Equal("", (weak with { SignalPercent = null }).WeakSignalHint(poor));
        Assert.Equal("", new LinkInfo(LinkKind.Wired, 1000, 1000, null).WeakSignalHint(poor));
    }

    private static readonly DateTime T0 = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);

    private static LinkInfo OnWiFi(WifiBand band) => new(LinkKind.WiFi, 300, 300, 60, band);

    private static DateTime Minute(int n) => T0.AddMinutes(n);

    [Fact]
    public void ADropTo24GHzIsNoticedOnce()
    {
        var watch = new BandWatch();
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Band5), Minute(0)));
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Unknown), Minute(1)));          // the band not read: passed over
        Assert.Equal(WifiBand.Band5, watch.Last);
        Assert.Equal("Wi-Fi moved from 5 GHz to 2.4 GHz, which is usually slower and busier. Next: move the PC closer to the router",
            watch.Next(OnWiFi(WifiBand.Band24), Minute(2)));
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Band24), Minute(3)));           // once
        Assert.Equal(WifiBand.Band24, watch.Last);
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Band6), Minute(4)));            // up is not a notice
        Assert.StartsWith("Wi-Fi moved from 6 GHz to 2.4 GHz", watch.Next(OnWiFi(WifiBand.Band24), Minute(5)), StringComparison.Ordinal);
        Assert.Equal("", new BandWatch().Next(OnWiFi(WifiBand.Band24), Minute(0)));  // on 2.4 GHz from the start
        Assert.Equal("", BandWatch.Notice(WifiBand.Band6, WifiBand.Band5));
    }

    [Fact]
    public void LeavingWiFiOrALongGapIsNotADrop()
    {
        // 5 GHz, then a cable for hours, then Wi-Fi on 2.4 GHz: not a silent drop
        var watch = new BandWatch();
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Band5), Minute(0)));
        Assert.Equal("", watch.Next(new LinkInfo(LinkKind.Wired, 1000, 1000, null), Minute(1)));
        Assert.Equal(WifiBand.Unknown, watch.Last);
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Band24), Minute(2)));

        // Wi-Fi not connected (LinkInfo.None) in between
        watch = new BandWatch();
        watch.Next(OnWiFi(WifiBand.Band5), Minute(0));
        Assert.Equal("", watch.Next(LinkInfo.None, Minute(1)));
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Band24), Minute(2)));

        // asleep at home on 5 GHz, awake on 2.4 GHz elsewhere: no reading in between
        watch = new BandWatch();
        watch.Next(OnWiFi(WifiBand.Band5), Minute(0));
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Band24), Minute(0) + BandWatch.MostGap + TimeSpan.FromSeconds(1)));

        // a gap up to the limit still counts, so does one spent on unread bands
        watch = new BandWatch();
        watch.Next(OnWiFi(WifiBand.Band5), Minute(0));
        watch.Next(OnWiFi(WifiBand.Unknown), Minute(5));
        Assert.StartsWith("Wi-Fi moved", watch.Next(OnWiFi(WifiBand.Band24), Minute(0) + BandWatch.MostGap), StringComparison.Ordinal);

        // the clock set back: the band is forgotten rather than trusted
        watch = new BandWatch();
        watch.Next(OnWiFi(WifiBand.Band5), Minute(30));
        Assert.Equal("", watch.Next(OnWiFi(WifiBand.Band24), Minute(0)));
        Assert.Throws<ArgumentNullException>(() => watch.Next(null!, Minute(0)));
    }

    [Fact]
    public void TheConnectionAttributesAreReadByOffset()
    {
        var b = new byte[Wlan.ConnectionSize];
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(Wlan.StateAt), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(Wlan.SignalAt), 72);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(Wlan.RxRateAt), 866_700);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(Wlan.TxRateAt), 650_000);
        Assert.Equal(new WlanReading(true, 72, 866_700, 650_000, 0), Wlan.ParseConnection(b));
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(Wlan.StateAt), 4);       // disconnected
        Assert.False(Wlan.ParseConnection(b).Connected);
        Assert.Throws<ArgumentException>(() => Wlan.ParseConnection(new byte[100]));
    }

    [Fact]
    public void TheAccessPointsFrequencyIsFoundByItsBssid()
    {
        byte[] mine = [0xf0, 0xa7, 0x31, 0xff, 0x52, 0x28], other = [0xfa, 0xa7, 0x31, 0xff, 0x55, 0x2e];
        var list = new byte[Wlan.ListHeader + 2 * Wlan.EntrySize + 50];          // information elements follow the entries
        BinaryPrimitives.WriteInt32LittleEndian(list, list.Length);
        BinaryPrimitives.WriteInt32LittleEndian(list.AsSpan(4), 2);
        other.CopyTo(list, Wlan.ListHeader + Wlan.EntryBssidAt);
        BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(Wlan.ListHeader + Wlan.EntryFrequencyAt), 2_452_000);
        mine.CopyTo(list, Wlan.ListHeader + Wlan.EntrySize + Wlan.EntryBssidAt);
        BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(Wlan.ListHeader + Wlan.EntrySize + Wlan.EntryFrequencyAt), 5_200_000);
        Assert.Equal(5_200_000, Wlan.FindFrequency(list, mine));
        Assert.Equal(2_452_000, Wlan.FindFrequency(list, other));
        Assert.Equal(0, Wlan.FindFrequency(list, new byte[6]));
        // cut short: not read past the end
        Assert.Equal(0, Wlan.FindFrequency(list.AsSpan(0, Wlan.ListHeader + Wlan.EntrySize + 10), mine));
        Assert.Equal(0, Wlan.FindFrequency([], mine));
    }

    [Fact]
    public void TheOffsetsMatchTheWindowsHeaders()
    {
        // the structures of wlanapi.h and windot11.h, laid out by the marshaller
        int assoc = (int)Marshal.OffsetOf<ConnectionAttributes>(nameof(ConnectionAttributes.Association));
        Assert.Equal(520, assoc);
        Assert.Equal(Wlan.BssidAt, assoc + (int)Marshal.OffsetOf<AssociationAttributes>(nameof(AssociationAttributes.Bssid)));
        Assert.Equal(Wlan.SignalAt, assoc + (int)Marshal.OffsetOf<AssociationAttributes>(nameof(AssociationAttributes.SignalQuality)));
        Assert.Equal(Wlan.RxRateAt, assoc + (int)Marshal.OffsetOf<AssociationAttributes>(nameof(AssociationAttributes.RxRate)));
        Assert.Equal(Wlan.TxRateAt, assoc + (int)Marshal.OffsetOf<AssociationAttributes>(nameof(AssociationAttributes.TxRate)));
        Assert.Equal(Wlan.ConnectionSize, assoc + Marshal.SizeOf<AssociationAttributes>());
        Assert.Equal(Wlan.EntrySize, Marshal.SizeOf<BssEntry>());
        Assert.Equal(Wlan.EntryBssidAt, (int)Marshal.OffsetOf<BssEntry>(nameof(BssEntry.Bssid)));
        Assert.Equal(Wlan.EntryFrequencyAt, (int)Marshal.OffsetOf<BssEntry>(nameof(BssEntry.CenterFrequency)));
    }

    [Fact]
    public void ReadingTheRealAdaptersNeverThrows()
    {
        var reader = new WindowsLinkReader();
        Assert.Same(LinkInfo.None, reader.Read(null));
        Assert.Same(LinkInfo.None, reader.Read("{00000000-0000-0000-0000-000000000000}"));
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            LinkInfo info = reader.Read(nic.Id);
            Assert.NotNull(info.Text());
            if (nic.OperationalStatus != OperationalStatus.Up) { Assert.Same(LinkInfo.None, info); }
        }
    }

#pragma warning disable CS0649 // laid out, never filled

    [StructLayout(LayoutKind.Sequential)]
    private struct Ssid
    {
        public uint Length;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Bytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AssociationAttributes
    {
        public Ssid Ssid;
        public int BssType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public byte[] Bssid;
        public int PhyType;
        public uint PhyIndex;
        public uint SignalQuality;
        public uint RxRate;
        public uint TxRate;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ConnectionAttributes
    {
        public int State;
        public int Mode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string ProfileName;
        public AssociationAttributes Association;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RateSet
    {
        public uint Length;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 126)] public ushort[] Rates;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BssEntry
    {
        public Ssid Ssid;
        public uint PhyId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public byte[] Bssid;
        public int BssType;
        public int PhyType;
        public int Rssi;
        public uint LinkQuality;
        public byte InRegDomain;
        public ushort BeaconPeriod;
        public ulong Timestamp;
        public ulong HostTimestamp;
        public ushort CapabilityInformation;
        public uint CenterFrequency;
        public RateSet Rates;
        public uint IeOffset;
        public uint IeSize;
    }

#pragma warning restore CS0649
}
