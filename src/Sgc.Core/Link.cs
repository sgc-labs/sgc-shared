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
using System.Globalization;
using System.Net.NetworkInformation;

namespace Sgc.Core;

/// <summary>What kind of adapter carries the connection.</summary>
public enum LinkKind
{
    /// <summary>No adapter, or one that is not up.</summary>
    None,

    /// <summary>
    /// A network cable (Ethernet). Windows also reports some virtual adapters as Ethernet, such as
    /// TAP-based VPNs (OpenVPN's TAP-Windows) and Hyper-V's vEthernet; they show here too, with the
    /// nominal speed the driver gives.
    /// </summary>
    Wired,

    /// <summary>Wi-Fi.</summary>
    WiFi,

    /// <summary>Mobile broadband (a SIM).</summary>
    Mobile,

    /// <summary>Any other adapter type, such as a tunnel or PPP; its speed means little, so none is shown.</summary>
    Other,
}

/// <summary>The Wi-Fi band in use.</summary>
public enum WifiBand
{
    /// <summary>Not known (not Wi-Fi, or not read).</summary>
    Unknown,

    /// <summary>2.4 GHz: further reach, usually slower and busier.</summary>
    Band24,

    /// <summary>5 GHz.</summary>
    Band5,

    /// <summary>6 GHz (Wi-Fi 6E and 7).</summary>
    Band6,
}

/// <summary>
/// What the WLAN API says about a Wi-Fi adapter's connection (WlanQueryInterface's current connection,
/// and the access point's entry in WlanGetNetworkBssList).
/// </summary>
/// <param name="Connected">True when the adapter is connected to a network.</param>
/// <param name="SignalQuality">Signal quality, 0 to 100 (Windows maps -100 dBm to 0 and -50 dBm or better to 100).</param>
/// <param name="ReceiveKbps">The connection's receive rate in kilobits a second.</param>
/// <param name="TransmitKbps">The connection's transmit rate in kilobits a second.</param>
/// <param name="CenterFrequencyKHz">The access point's channel centre frequency in kHz; 0 when not found.</param>
public sealed record WlanReading(bool Connected, int SignalQuality, long ReceiveKbps, long TransmitKbps, long CenterFrequencyKHz);

/// <summary>
/// The connection detail for the quality tooltip (issue sgc-labs/MALP#6): adapter kind, link speed, and for
/// Wi-Fi the signal and band. Never on the widget; no SSID (it needs location consent) and no public IP.
/// </summary>
/// <param name="Kind">The adapter's kind.</param>
/// <param name="ReceiveMbps">Link speed down in megabits a second; null when not known.</param>
/// <param name="TransmitMbps">Link speed up in megabits a second; null when not known.</param>
/// <param name="SignalPercent">Wi-Fi signal quality, 0 to 100; null when not Wi-Fi or not read.</param>
/// <param name="Band">The Wi-Fi band; <see cref="WifiBand.Unknown"/> when not Wi-Fi or not read.</param>
public sealed record LinkInfo(LinkKind Kind, double? ReceiveMbps, double? TransmitMbps, int? SignalPercent, WifiBand Band = WifiBand.Unknown)
{
    /// <summary>Below this signal quality (about -80 dBm) Wi-Fi is weak.</summary>
    public const int WeakBelow = 40;

    /// <summary>From this signal quality (about -65 dBm) Wi-Fi is strong.</summary>
    public const int StrongFrom = 70;

    /// <summary>No connection to describe (no adapter, not up, or Wi-Fi not connected to a network).</summary>
    public static LinkInfo None { get; } = new(LinkKind.None, null, null, null);

    /// <summary>True for Wi-Fi with a signal below <see cref="WeakBelow"/>.</summary>
    public bool WeakSignal => Kind == LinkKind.WiFi && SignalPercent < WeakBelow;

    /// <summary>
    /// Builds the detail from what Windows reports: the adapter's type, whether it is up, its speed in
    /// bits a second (NetworkInterface.Speed; 0 or less when not known) and, for Wi-Fi, the WLAN
    /// reading (null when it could not be read). The WLAN rates win over the adapter's speed. Wi-Fi
    /// that the WLAN API says is not connected is <see cref="None"/>.
    /// </summary>
    public static LinkInfo FromReadings(NetworkInterfaceType type, bool up, long speedBitsPerSecond, WlanReading? wlan)
    {
        LinkKind kind = KindOf(type);
        if (!up || kind == LinkKind.None) { return None; }
        double? nic = speedBitsPerSecond > 0 ? speedBitsPerSecond / 1e6 : null;
        if (kind == LinkKind.Other) { return new LinkInfo(kind, null, null, null); }
        if (kind != LinkKind.WiFi) { return new LinkInfo(kind, nic, nic, null); }
        if (wlan is null) { return new LinkInfo(kind, nic, nic, null); }
        if (!wlan.Connected) { return None; }
        double? rx = wlan.ReceiveKbps > 0 ? wlan.ReceiveKbps / 1e3 : nic;
        double? tx = wlan.TransmitKbps > 0 ? wlan.TransmitKbps / 1e3 : nic;
        return new LinkInfo(kind, rx, tx, Math.Clamp(wlan.SignalQuality, 0, 100), BandOf(wlan.CenterFrequencyKHz));
    }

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

    /// <summary>The band of a channel centre frequency in kHz.</summary>
    public static WifiBand BandOf(long centerFrequencyKHz) => centerFrequencyKHz switch
    {
        >= 2_400_000 and < 2_500_000 => WifiBand.Band24,
        >= 5_150_000 and < 5_925_000 => WifiBand.Band5,
        >= 5_925_000 and <= 7_125_000 => WifiBand.Band6,
        _ => WifiBand.Unknown,
    };

    /// <summary>A band's name: '2.4 GHz', '5 GHz', '6 GHz'; '' when not known.</summary>
    public static string BandName(WifiBand band) => band switch
    {
        WifiBand.Band24 => (2.4).ToString("0.0", CultureInfo.CurrentCulture) + " GHz",
        WifiBand.Band5 => "5 GHz",
        WifiBand.Band6 => "6 GHz",
        _ => string.Empty,
    };

    /// <summary>A signal quality in a word: 'strong', 'fair' or 'weak'.</summary>
    public static string SignalWord(int percent) => percent >= StrongFrom ? "strong" : percent >= WeakBelow ? "fair" : "weak";

    /// <summary>A link speed: '5.5 Mbps' below 10, '867 Mbps', '1 Gbps', '2.5 Gbps'.</summary>
    public static string FormatSpeed(double mbps)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        // compare what will be printed, so 999.6 is '1 Gbps', not '1,000 Mbps'
        if (Math.Round(mbps, MidpointRounding.AwayFromZero) >= 1000) { return FrameworkNumber.Format(mbps / 1000, "0.#", c) + " Gbps"; }
        if (mbps >= 10) { return FrameworkNumber.Format(mbps, "N0", c) + " Mbps"; }
        return FrameworkNumber.Format(mbps, "0.#", c) + " Mbps";
    }

    /// <summary>
    /// The tooltip line: 'Wi-Fi on 5 GHz, signal 72% (strong), link speed 867 Mbps', 'Wired (Ethernet),
    /// link speed 1 Gbps'. Down and up are given apart when they differ. '' with no connection.
    /// </summary>
    public string Text()
    {
        string head = Kind switch
        {
            LinkKind.Wired => "Wired (Ethernet)",
            LinkKind.WiFi => Band == WifiBand.Unknown ? "Wi-Fi" : "Wi-Fi on " + BandName(Band),
            LinkKind.Mobile => "Mobile broadband",
            LinkKind.Other => "Another kind of connection (not Wi-Fi or a cable)",
            _ => string.Empty,
        };
        if (head.Length == 0) { return string.Empty; }
        var parts = new List<string> { head };
        if (SignalPercent is int s) { parts.Add(string.Format(CultureInfo.CurrentCulture, "signal {0}% ({1})", s, SignalWord(s))); }
        string? speed = SpeedText();
        if (speed is not null) { parts.Add("link speed " + speed); }
        return string.Join(", ", parts);
    }

    /// <summary>
    /// The tooltip's advice when this PC to the router is poor on weak Wi-Fi; '' otherwise.
    /// <paramref name="router"/> is that leg's last minute; nothing answering at all is poor too.
    /// </summary>
    public string WeakSignalHint(LegStats? router)
    {
        // the router leg judged on its own: Summary counts 100% loss as poor only on its first argument
        if (!WeakSignal || router is null || Quality.Summary(router, null) != "poor") { return string.Empty; }
        return "This PC to the router is poor and the Wi-Fi signal is weak. Next: move the PC closer to the router, or use a cable";
    }

    private string? SpeedText()
    {
        if (ReceiveMbps is not double rx)
        {
            return TransmitMbps is double only ? FormatSpeed(only) + " up" : null;
        }
        if (TransmitMbps is not double tx) { return FormatSpeed(rx) + " down"; }
        string down = FormatSpeed(rx), up = FormatSpeed(tx);
        return down == up ? down : down + " down, " + up + " up";
    }
}

/// <summary>Reads the connection detail of one network adapter.</summary>
public interface ILinkReader
{
    /// <summary>
    /// The detail for the adapter with this id (NetworkInterface.Id, a GUID in braces); <see cref="LinkInfo.None"/>
    /// when there is no such adapter or it is not up. Never throws: what cannot be read is left out.
    /// It lists the adapters and, for Wi-Fi, opens the WLAN API on each call, which can take a while:
    /// call it off the UI thread.
    /// </summary>
    LinkInfo Read(string? adapterId);
}

/// <summary>
/// Watches the Wi-Fi band for the quiet notice folded into issue sgc-labs/MALP#6 from sgc-labs/MALP#5: the PC silently
/// dropping from 5 or 6 GHz to 2.4 GHz while it stays on Wi-Fi. Leaving Wi-Fi (a cable, mobile, no
/// connection) or a gap in the readings longer than <see cref="MostGap"/> (the PC asleep) forgets the
/// band, so coming back on 2.4 GHz is not a drop. A Wi-Fi reading whose band could not be read is
/// passed over. Give it a reading every minute or so.
/// </summary>
public sealed class BandWatch
{
    /// <summary>A longer gap between readings than this forgets the band: the PC may have slept and woken elsewhere.</summary>
    public static readonly TimeSpan MostGap = TimeSpan.FromMinutes(10);

    private DateTime _lastAt;

    /// <summary>The last band known; <see cref="WifiBand.Unknown"/> before any, and after leaving Wi-Fi.</summary>
    public WifiBand Last { get; private set; }

    /// <summary>
    /// Takes a reading made at <paramref name="utcNow"/>; the notice when it is a drop from 5 or 6 GHz
    /// to 2.4 GHz, else ''.
    /// </summary>
    public string Next(LinkInfo link, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (Last != WifiBand.Unknown && (utcNow - _lastAt > MostGap || utcNow < _lastAt)) { Last = WifiBand.Unknown; }
        if (link.Kind != LinkKind.WiFi)
        {
            Last = WifiBand.Unknown;
            return string.Empty;
        }
        if (link.Band == WifiBand.Unknown) { return string.Empty; }
        WifiBand before = Last;
        Last = link.Band;
        _lastAt = utcNow;
        return Notice(before, link.Band);
    }

    /// <summary>The notice for a change of band: only a drop from 5 or 6 GHz to 2.4 GHz has one.</summary>
    public static string Notice(WifiBand before, WifiBand after)
    {
        if (after != WifiBand.Band24 || before is not (WifiBand.Band5 or WifiBand.Band6)) { return string.Empty; }
        return "Wi-Fi moved from " + LinkInfo.BandName(before) + " to " + LinkInfo.BandName(after) + ", which is usually slower and busier. Next: move the PC closer to the router";
    }
}
