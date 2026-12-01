// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Midway.Core;

/// <summary>
/// Issue #105: the network the PC is on, as the app reads it from Windows and passes in (this class
/// reads nothing itself): the connection profile's name, and the default gateway's hardware address
/// when known. Never the Wi-Fi SSID: on Windows 11 24H2 and later reading it needs location consent,
/// which a meter should not ask for.
/// <para>
/// Decision: a network is known by its profile name, compared without regard to case, because that
/// is the name the person sees in Windows and picks in Settings; the gateway is used only when the
/// profile has no name. With neither, the network is not known and no network allowance counts it.
/// </para>
/// </summary>
/// <param name="ProfileName">The connection profile's name ('Phone hotspot', 'Network 2'); null or blank when Windows gives none.</param>
/// <param name="Gateway">The default gateway's hardware address (any of 'aa:bb:cc:dd:ee:ff', 'AA-BB-...', 'aabbccddeeff'), or null.</param>
public sealed partial record NetworkIdentity(string? ProfileName, string? Gateway)
{
    /// <summary>What a network allowance is kept under: the profile name, else 'gateway ' and the address, else ''.</summary>
    public string Key
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(ProfileName)) { return ProfileName.Trim(); }
            string g = NormalGateway(Gateway);
            return g.Length > 0 ? "gateway " + g : string.Empty;
        }
    }

    /// <summary>The name shown: the profile name, or 'Unnamed network (AA-BB-CC-DD-EE-FF)', or 'Unknown network'.</summary>
    public string Name
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(ProfileName)) { return ProfileName.Trim(); }
            string g = NormalGateway(Gateway);
            return g.Length > 0 ? "Unnamed network (" + g + ")" : "Unknown network";
        }
    }

    /// <summary>True when the network can be told apart from others (it has a <see cref="Key"/>).</summary>
    public bool IsKnown => Key.Length > 0;

    /// <summary>True when this is the network kept under <paramref name="key"/> (without regard to case).</summary>
    public bool Matches(string? key) => IsKnown && string.Equals(Key, key?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>A hardware address as six upper-case pairs joined by '-'; anything else trimmed and upper-cased; '' for none.</summary>
    public static string NormalGateway(string? gateway)
    {
        if (string.IsNullOrWhiteSpace(gateway)) { return string.Empty; }
        string hex = MacSeparators().Replace(gateway, string.Empty).ToUpperInvariant();
        if (!Hex12().IsMatch(hex)) { return gateway.Trim().ToUpperInvariant(); }
        var sb = new StringBuilder(17);
        for (int i = 0; i < 12; i += 2) { if (i > 0) { sb.Append('-'); } sb.Append(hex, i, 2); }
        return sb.ToString();
    }

    [GeneratedRegex(@"[\s:\-.]")]
    private static partial Regex MacSeparators();

    [GeneratedRegex("^[0-9A-F]{12}$")]
    private static partial Regex Hex12();
}

/// <summary>A network seen by the meter: its key, the name last seen, and the last day it carried traffic ('yyyy-MM-dd').</summary>
public sealed record KnownNetwork(string Key, string Name, string LastDay);

/// <summary>
/// Issue #105: each network's bytes per local day, so an allowance can count one network only (the
/// laptop whose home broadband is unlimited and whose phone hotspot has 20 GB). Kept beside the
/// history, in the same day slots 0 to 3 (download, upload, the service's in and out), for 400 days
/// as the history is.
/// <para>
/// Decisions: bytes read while the network is not known (<see cref="NetworkIdentity.IsKnown"/>)
/// count only towards 'all networks', which the history keeps; a reading belongs to the network the
/// PC was on when it was taken, so a change of network inside a reading interval goes wholly to the
/// one it was read on; the allowance's period, limit and service rule are the same as for all
/// networks, only the bytes differ.
/// </para>
/// </summary>
public sealed partial class NetworkUsage
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Dictionary<string, Entry> _networks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The networks seen, the most recently used first (then by name), for the 'Applies to' choice.</summary>
    public IReadOnlyList<KnownNetwork> Networks =>
        _networks.Select(kv => new KnownNetwork(kv.Key, kv.Value.Name, kv.Value.Days.Keys.DefaultIfEmpty(string.Empty).Max(StringComparer.Ordinal) ?? string.Empty))
                 .OrderByDescending(n => n.LastDay, StringComparer.Ordinal).ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Adds one reading to the day of <paramref name="at"/> (local time) for the network it was read
    /// on; one that is not known is left out. The name kept is the latest spelling seen.
    /// </summary>
    public void Add(NetworkIdentity network, double download, double upload, double serviceIn, double serviceOut, DateTime at)
    {
        ArgumentNullException.ThrowIfNull(network);
        if (!network.IsKnown) { return; }
        if (!_networks.TryGetValue(network.Key, out Entry? e)) { e = new Entry(network.Name); _networks[network.Key] = e; }
        e.Name = network.Name;
        string day = at.ToString("yyyy-MM-dd", Inv);
        if (!e.Days.TryGetValue(day, out double[]? d)) { d = new double[4]; e.Days[day] = d; }
        d[0] += download; d[1] += upload; d[2] += serviceIn; d[3] += serviceOut;
    }

    /// <summary>One network's days, in the history's day form (slots 0 to 3); empty for a network never seen.</summary>
    public IReadOnlyDictionary<string, double[]> Days(string? key) =>
        key is not null && _networks.TryGetValue(key.Trim(), out Entry? e) ? e.Days : new Dictionary<string, double[]>();

    /// <summary>The name kept for a network, or the key itself for one never seen.</summary>
    public string NameOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _networks.TryGetValue(key.Trim(), out Entry? e) ? e.Name : key.Trim();
    }

    /// <summary>
    /// The allowance counted on one network only, as <see cref="Allowance.Status"/> counts all of
    /// them, and named in its text; null when no allowance is set.
    /// </summary>
    public AllowanceStatus? Status(string key, double limitGB, int resetDay, bool countService, DateTime now, UsageCorrection? correction = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        AllowanceStatus? s = Allowance.Status(Days(key), limitGB, resetDay, countService, now, correction);
        return s is null ? null : s with { Network = NameOf(key) };
    }

    /// <summary>Drops days older than 400, as the history does, and networks left with none.</summary>
    public void Limit(DateTime now)
    {
        string cut = now.AddDays(-400).ToString("yyyy-MM-dd", Inv);
        foreach (KeyValuePair<string, Entry> kv in _networks.ToArray())
        {
            foreach (string k in kv.Value.Days.Keys.Where(k => string.CompareOrdinal(k, cut) < 0).ToArray()) { kv.Value.Days.Remove(k); }
            if (kv.Value.Days.Count == 0) { _networks.Remove(kv.Key); }
        }
    }

    /// <summary>
    /// The text kept beside the history: {"v":1,"networks":{key:{"name":..,"days":{day:[4 numbers]}}}},
    /// networks and days in order, whole bytes, invariant numbers.
    /// </summary>
    public string ToJson()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteNumber("v", 1);
            w.WriteStartObject("networks");
            foreach (KeyValuePair<string, Entry> kv in _networks.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                w.WriteStartObject(kv.Key);
                w.WriteString("name", kv.Value.Name);
                w.WriteStartObject("days");
                foreach (KeyValuePair<string, double[]> d in kv.Value.Days.OrderBy(d => d.Key, StringComparer.Ordinal))
                {
                    w.WriteStartArray(d.Key);
                    foreach (double x in d.Value) { w.WriteNumberValue(Math.Round(x)); }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
                w.WriteEndObject();
            }
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>
    /// Reads what <see cref="ToJson"/> wrote. Entries that are not right (a day that is not a date,
    /// fewer than 4 numbers, a figure below zero) are skipped; text that is not such a file throws
    /// and changes nothing.
    /// </summary>
    /// <exception cref="InvalidDataException">The text is not a version 1 network usage file.</exception>
    public void Import(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var networks = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("v", out JsonElement v) || v.ValueKind != JsonValueKind.Number || v.GetRawText() != "1") { throw new InvalidDataException("not a network usage file (version 1)"); }
            if (r.TryGetProperty("networks", out JsonElement all) && all.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty n in all.EnumerateObject())
                {
                    string key = n.Name.Trim();
                    if (key.Length == 0 || n.Value.ValueKind != JsonValueKind.Object) { continue; }
                    string name = n.Value.TryGetProperty("name", out JsonElement nm) && nm.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(nm.GetString()) ? nm.GetString()!.Trim() : key;
                    var e = new Entry(name);
                    if (n.Value.TryGetProperty("days", out JsonElement days) && days.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty d in days.EnumerateObject())
                        {
                            if (!DayKey().IsMatch(d.Name) || d.Value.ValueKind != JsonValueKind.Array || d.Value.GetArrayLength() < 4) { continue; }
                            var b = new double[4];
                            bool ok = true;
                            for (int i = 0; i < 4 && ok; i++) { ok = d.Value[i].ValueKind == JsonValueKind.Number && d.Value[i].TryGetDouble(out b[i]) && double.IsFinite(b[i]) && b[i] >= 0; }
                            if (ok) { e.Days[d.Name] = b; }
                        }
                    }
                    if (e.Days.Count > 0) { networks[key] = e; }
                }
            }
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("not a network usage file: " + ex.Message, ex);
        }
        _networks.Clear();
        foreach (KeyValuePair<string, Entry> kv in networks) { _networks[kv.Key] = kv.Value; }
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex DayKey();

    private sealed class Entry(string name)
    {
        public string Name { get; set; } = name;

        public Dictionary<string, double[]> Days { get; } = new(StringComparer.Ordinal);
    }
}

/// <summary>Issue #105: the allowance's 'Applies to' choice in words.</summary>
public static class NetworkAllowance
{
    /// <summary>
    /// The tooltip's line for an allowance on one network, from the network the PC is on now:
    /// 'Counting now: this PC is on Phone hotspot', 'Not counting now: this PC is on Home, not
    /// Phone hotspot', or 'Not counting now: this PC's network is not known'; '' for an allowance
    /// on all networks (an empty or null key).
    /// </summary>
    public static string NowLine(string? key, string chosenName, NetworkIdentity? current)
    {
        if (string.IsNullOrWhiteSpace(key)) { return string.Empty; }
        if (current is null || !current.IsKnown) { return "Not counting now: this PC's network is not known"; }
        if (current.Matches(key)) { return "Counting now: this PC is on " + current.Name; }
        return "Not counting now: this PC is on " + current.Name + ", not " + chosenName;
    }

    /// <summary>The 'Applies to' choice's label: 'All networks' for an empty or null key, else the network's name.</summary>
    public static string AppliesTo(string? key, NetworkUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        return string.IsNullOrWhiteSpace(key) ? "All networks" : usage.NameOf(key);
    }
}
