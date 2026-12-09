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
using System.Net;
using System.Net.Sockets;

namespace Sgc.Core;

/// <summary>One leg's last minute: probes counted, median and jitter in ms (-1 when nothing answered), loss in %.</summary>
public sealed record LegStats(int N, double Median, double Jitter, double Loss);

/// <summary>An outage: UTC ticks it started and ended, and 'internet' or 'local network'.</summary>
public sealed record Outage(long StartTicks, long EndTicks, string Kind);

/// <summary>
/// Ports the connection quality arithmetic of Chappaai.ps1 (issue sgc-labs/Chappaai#55): Get-LegStats, Get-RespSummary,
/// Format-Ms, Get-Bufferbloat and Get-OutageSummary. Samples are @(UTC ticks, ms): -1 unanswered,
/// -2 not measured.
/// </summary>
public static class Quality
{
    /// <summary>Ports Get-LegStats: the samples since <paramref name="sinceTicks"/>, read from the newest back; null with none.</summary>
    public static LegStats? Leg(IReadOnlyList<double[]> samples, long sinceTicks)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var s = new List<double>();
        for (int i = samples.Count - 1; i >= 0; i--)
        {
            if (samples[i][0] < sinceTicks) { break; }
            if (samples[i][1] != -2) { s.Add(samples[i][1]); }
        }
        if (s.Count == 0) { return null; }
        s.Reverse();
        List<double> ok = s.Where(v => v >= 0).ToList();
        double loss = 100.0 * (s.Count - ok.Count) / s.Count;
        if (ok.Count == 0) { return new LegStats(s.Count, -1, -1, loss); }
        List<double> sorted = ok.Order().ToList();
        double med = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        double j = 0;
        for (int i = 1; i < ok.Count; i++) { j += Math.Abs(ok[i] - ok[i - 1]); }
        return new LegStats(s.Count, med, ok.Count > 1 ? j / (ok.Count - 1) : 0.0, loss);
    }

    /// <summary>Ports Get-RespSummary: 'good', 'fair', 'poor' or '' from the internet leg when measured, else the router.</summary>
    public static string Summary(LegStats? net, LegStats? router)
    {
        LegStats? l = net is { Median: >= 0 } ? net : router is { Median: >= 0 } ? router : null;
        if (net is { Loss: >= 100 }) { return "poor"; }
        if (l is null) { return string.Empty; }
        if (l.Median < 50 && l.Jitter < 20 && l.Loss < 1) { return "good"; }
        if (l.Median < 150 && l.Jitter < 50 && l.Loss < 5) { return "fair"; }
        return "poor";
    }

    /// <summary>Ports Format-Ms: '?' for none, '&lt;1 ms', else whole milliseconds.</summary>
    public static string FormatMs(double ms)
    {
        if (ms < 0) { return "?"; }
        if (ms < 1) { return "<1 ms"; }
        return FrameworkNumber.Format(ms, "N0", CultureInfo.CurrentCulture) + " ms";
    }

    /// <summary>
    /// Ports Get-Bufferbloat: how much the internet leg's latency rises when the line is busy, from what
    /// already flows (@(ms, bytes a second) pairs): the median above 60% of the busiest against below
    /// 20%; null until there are 5 of each.
    /// </summary>
    public static double? Bufferbloat(IEnumerable<double[]> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        List<double[]> pairs = load.Where(p => p[0] >= 0).ToList();
        if (pairs.Count < 10) { return null; }
        double peak = pairs.Max(p => p[1]);
        if (peak <= 0) { return null; }
        List<double> idle = pairs.Where(p => p[1] < 0.2 * peak).Select(p => p[0]).Order().ToList();
        List<double> busy = pairs.Where(p => p[1] > 0.6 * peak).Select(p => p[0]).Order().ToList();
        if (idle.Count < 5 || busy.Count < 5) { return null; }
        return busy[busy.Count / 2] - idle[idle.Count / 2];
    }

    /// <summary>Ports Get-OutageSummary: the outages of the last 24 hours and 30 days in a line, or '' with none.</summary>
    public static string OutageSummary(IReadOnlyList<Outage> outages, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(outages);
        if (outages.Count == 0) { return string.Empty; }
        var parts = new List<string>();
        foreach ((string name, DateTime from) in new[] { ("24 h", nowUtc.AddHours(-24)), ("30 days", nowUtc.AddDays(-30)) })
        {
            List<Outage> inside = outages.Where(o => o.EndTicks >= from.Ticks).ToList();
            if (inside.Count == 0) { continue; }
            double secs = inside.Sum(o => (o.EndTicks - Math.Max(o.StartTicks, from.Ticks)) / 1e7);
            parts.Add(string.Format(CultureInfo.CurrentCulture, "{0} in {1} ({2} min in all)", inside.Count, name, FrameworkNumber.Format(secs / 60, "N0", CultureInfo.CurrentCulture)));
        }
        if (parts.Count == 0) { return string.Empty; }
        Outage last = outages[^1];
        string ended = new DateTime(last.EndTicks, DateTimeKind.Utc).ToLocalTime().ToString("d MMM HH:mm", CultureInfo.GetCultureInfo("en-AU"));
        return "Outages: " + string.Join(", ", parts) + "; the last ended " + ended + " (" + last.Kind + ")";
    }
}

/// <summary>
/// Ports Test-PublicIPv4 and Get-HopKind (issue sgc-labs/Chappaai#113) from Chappaai.ps1: what an IPv4 address says
/// about where it is.
/// </summary>
public static class NetworkAddress
{
    /// <summary>An IPv4 address the internet could reach: not private, loopback, link-local, CGNAT, multicast or reserved.</summary>
    public static bool IsPublicIPv4(string? text)
    {
        if (!TryV4(text, out byte[] b)) { return false; }
        if (b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224) { return false; }
        if ((b[0] == 169 && b[1] == 254) || (b[0] == 192 && b[1] == 168)) { return false; }
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) { return false; }
        return !(b[0] == 100 && b[1] >= 64 && b[1] <= 127);
    }

    /// <summary>The router after this home's: 'cgnat' (100.64.0.0/10), 'private', or '' (public, or unknown).</summary>
    public static string HopKind(string? text)
    {
        if (!TryV4(text, out byte[] b)) { return string.Empty; }
        if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) { return "cgnat"; }
        if (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)) { return "private"; }
        return string.Empty;
    }

    private static bool TryV4(string? text, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(text) || !System.Text.RegularExpressions.Regex.IsMatch(text, @"^\d{1,3}(\.\d{1,3}){3}$")) { return false; }
        if (!IPAddress.TryParse(text, out IPAddress? ip) || ip.AddressFamily != AddressFamily.InterNetwork) { return false; }
        bytes = ip.GetAddressBytes();
        return true;
    }
}

/// <summary>An adapter the meter may read: its id, and whether it has a default gateway.</summary>
public sealed record MeterAdapter(string Id, bool Gateway);

/// <summary>Ports Select-MeterNics (issue sgc-labs/Chappaai#116): which adapters the meter reads.</summary>
public static class MeterAdapters
{
    /// <summary>
    /// Those that reach the internet (a default gateway), plus the one chosen in Settings; with none
    /// that has a gateway, all of them.
    /// </summary>
    public static IReadOnlyList<MeterAdapter> Select(IReadOnlyList<MeterAdapter> all, string? chosen)
    {
        ArgumentNullException.ThrowIfNull(all);
        List<MeterAdapter> gw = all.Where(a => a.Gateway || (!string.IsNullOrEmpty(chosen) && a.Id == chosen)).ToList();
        return gw.Any(a => a.Gateway) ? gw : all;
    }
}
