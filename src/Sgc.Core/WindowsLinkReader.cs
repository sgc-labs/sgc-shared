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
using System.Buffers.Binary;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Sgc.Core;

/// <summary>
/// Reads an adapter's connection detail on Windows: its kind and speed from NetworkInterface, and for Wi-Fi the signal, rates and band from
/// the WLAN API (wlanapi.dll). With the WLAN service stopped or the API missing (Server Core), it gives what it has.
/// </summary>
public sealed class WindowsLinkReader : ILinkReader
{
    /// <inheritdoc/>
    public LinkInfo Read(string? adapterId)
    {
        if (string.IsNullOrEmpty(adapterId)) { return LinkInfo.None; }
        NetworkInterface? nic;
        try
        {
            nic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => string.Equals(n.Id, adapterId, StringComparison.OrdinalIgnoreCase));
        }
        catch (NetworkInformationException)
        {
            return LinkInfo.None;
        }
        if (nic is null) { return LinkInfo.None; }
        long speed;
        try
        {
            speed = nic.Speed;
        }
        catch (NetworkInformationException)
        {
            speed = -1;
        }
        bool up = nic.OperationalStatus == OperationalStatus.Up;
        WlanReading? wlan = up && nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && Guid.TryParse(nic.Id, out Guid g)
            ? Wlan.Query(g)
            : null;
        return LinkInfo.FromReadings(nic.NetworkInterfaceType, up, speed, wlan);
    }
}

/// <summary>
/// The WLAN API calls (wlanapi.h, windot11.h). The buffers are copied out of native memory and read by offset, so the reading can be
/// tested.
/// </summary>
internal static class Wlan
{
    /// <summary>sizeof(WLAN_CONNECTION_ATTRIBUTES) up to the end of its association attributes.</summary>
    internal const int ConnectionSize = 588;

    /// <summary>
    /// Offsets in WLAN_CONNECTION_ATTRIBUTES: isState; then wlanAssociationAttributes (at 520, after the 256-character profile name).
    /// </summary>
    internal const int StateAt = 0, BssidAt = 560, SignalAt = 576, RxRateAt = 580, TxRateAt = 584;

    /// <summary>WLAN_BSS_LIST: two DWORDs, then the entries of sizeof(WLAN_BSS_ENTRY) each.</summary>
    internal const int ListHeader = 8, EntrySize = 360;

    /// <summary>Offsets in WLAN_BSS_ENTRY: dot11Bssid and ulChCenterFrequency (kHz).</summary>
    internal const int EntryBssidAt = 40, EntryFrequencyAt = 92;

    /// <summary>What WlanQueryInterface gives for the current connection when there is none (ERROR_INVALID_STATE).</summary>
    internal const int ErrorInvalidState = 5023;

    private const int WlanInterfaceStateConnected = 1;
    private const int OpcodeCurrentConnection = 7;
    private const int MostListBytes = 4 << 20;

    /// <summary>The reading for a Wi-Fi adapter: not connected when the WLAN API says so; null when it cannot say.</summary>
    public static WlanReading? Query(Guid adapter)
    {
        IntPtr handle = IntPtr.Zero;
        try
        {
            if (NativeMethods.WlanOpenHandle(2, IntPtr.Zero, out _, out handle) != 0) { return null; }   // 2: Vista and later
            int error = NativeMethods.WlanQueryInterface(handle, ref adapter, OpcodeCurrentConnection, IntPtr.Zero, out int size,
                out IntPtr data, IntPtr.Zero);
            if (error == ErrorInvalidState) { return Disconnected; }
            if (error != 0 || data == IntPtr.Zero) { return null; }   // ERROR_NOT_FOUND for an adapter that is not Wi-Fi
            byte[] connection;
            try
            {
                if (size < ConnectionSize) { return null; }
                connection = new byte[ConnectionSize];
                Marshal.Copy(data, connection, 0, ConnectionSize);
            }
            finally
            {
                NativeMethods.WlanFreeMemory(data);
            }
            WlanReading reading = ParseConnection(connection);
            if (!reading.Connected) { return reading; }
            return reading with { CenterFrequencyKHz = FrequencyOf(handle, adapter, connection.AsSpan(BssidAt, 6)) };
        }
        catch (DllNotFoundException)
        {
            return null;         // no wlanapi.dll (Server Core without the wireless feature)
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (handle != IntPtr.Zero) { _ = NativeMethods.WlanCloseHandle(handle, IntPtr.Zero); }
        }
    }

    private static readonly WlanReading Disconnected = new(false, 0, 0, 0, 0);

    /// <summary>Reads WLAN_CONNECTION_ATTRIBUTES: connected or not, signal quality and the rates (kbps).</summary>
    internal static WlanReading ParseConnection(ReadOnlySpan<byte> b)
    {
        if (b.Length < ConnectionSize) { throw new ArgumentException("too short for WLAN_CONNECTION_ATTRIBUTES", nameof(b)); }
        bool connected = BinaryPrimitives.ReadInt32LittleEndian(b[StateAt..]) == WlanInterfaceStateConnected;
        if (!connected) { return Disconnected; }
        return new WlanReading(true,
            (int)Math.Min(100u, BinaryPrimitives.ReadUInt32LittleEndian(b[SignalAt..])),
            BinaryPrimitives.ReadUInt32LittleEndian(b[RxRateAt..]),
            BinaryPrimitives.ReadUInt32LittleEndian(b[TxRateAt..]),
            0);
    }

    /// <summary>Reads WLAN_BSS_LIST: the centre frequency (kHz) of the entry with this BSSID; 0 when it is not there.</summary>
    internal static long FindFrequency(ReadOnlySpan<byte> list, ReadOnlySpan<byte> bssid)
    {
        if (list.Length < ListHeader) { return 0; }
        uint items = BinaryPrimitives.ReadUInt32LittleEndian(list[4..]);
        for (long i = 0; i < items; i++)
        {
            long at = ListHeader + i * EntrySize;
            if (at + EntrySize > list.Length) { break; }
            ReadOnlySpan<byte> e = list.Slice((int)at, EntrySize);
            if (e.Slice(EntryBssidAt, 6).SequenceEqual(bssid)) { return BinaryPrimitives.ReadUInt32LittleEndian(e[EntryFrequencyAt..]); }
        }
        return 0;
    }

    private static long FrequencyOf(IntPtr handle, Guid adapter, ReadOnlySpan<byte> bssid)
    {
        // every network in the last scan (no SSID given); the one connected to is found by its BSSID
        if (NativeMethods.WlanGetNetworkBssList(handle, ref adapter, IntPtr.Zero, 3, 0, IntPtr.Zero, out IntPtr list) != 0
            || list == IntPtr.Zero)
        {
            return 0;
        }
        try
        {
            int total = Marshal.ReadInt32(list);
            if (total < ListHeader || total > MostListBytes) { return 0; }
            byte[] bytes = new byte[total];
            Marshal.Copy(list, bytes, 0, total);
            return FindFrequency(bytes, bssid);
        }
        finally
        {
            NativeMethods.WlanFreeMemory(list);
        }
    }

    private static class NativeMethods
    {
        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int WlanOpenHandle(int clientVersion, IntPtr reserved, out int negotiatedVersion, out IntPtr clientHandle);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int WlanCloseHandle(IntPtr clientHandle, IntPtr reserved);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int WlanQueryInterface(IntPtr clientHandle, ref Guid interfaceGuid, int opCode, IntPtr reserved,
            out int dataSize, out IntPtr data, IntPtr opcodeValueType);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int WlanGetNetworkBssList(IntPtr clientHandle, ref Guid interfaceGuid, IntPtr ssid, int bssType,
            int securityEnabled, IntPtr reserved, out IntPtr bssList);

        [DllImport("wlanapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern void WlanFreeMemory(IntPtr memory);
    }
}
