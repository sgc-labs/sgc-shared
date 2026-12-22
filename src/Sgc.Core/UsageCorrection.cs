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
using System.Text.Json;

namespace Sgc.Core;

/// <summary>
/// A one-time correction that makes the data allowance match the provider's count. A
/// meter never matches exactly (other devices in the home, LAN transfers, time the PC was off), so
/// the person types in the provider's 'used so far this period' and from then on the allowance is
/// the provider's figure plus what was counted since.
/// <para>
/// Decisions the issue left open, each the simplest that fits it: the correction is an offset only,
/// never a scale (the provider's figure is one number at one moment, which an offset matches
/// exactly and a scale would only guess at); it is made from the moment it is set, by remembering
/// what the meter had counted for the period at that moment (<see cref="CountedBytes"/>), so the
/// bytes counted later the same day are still added; it belongs to the allowance period it was made
/// in (<see cref="PeriodStart"/>) and is ignored from the next reset day on, so changing the reset
/// day also drops it; the day records themselves are never changed, the correction is kept beside
/// them (<see cref="ToJson"/>, <see cref="FromJson"/>) and applied when the allowance is read.
/// </para>
/// <para>
/// It is tied to what it was measured against: the network the allowance counted
/// (<see cref="NetworkKey"/>) and whether the service's own bytes were counted
/// (<see cref="CountService"/>). <see cref="CountedBytes"/> is only right for those, so it is
/// applied only while both are the same (<see cref="AppliesTo(DateTime, string?, bool)"/>);
/// changing either drops it, as a new reset day does, rather than shifting the figure by the
/// difference.
/// </para>
/// </summary>
/// <param name="PeriodStart">The start of the allowance period it was made in.</param>
/// <param name="SetAt">The local time it was made.</param>
/// <param name="ProviderBytes">The provider's figure for the period so far, in bytes.</param>
/// <param name="CountedBytes">What the meter had counted for the period when it was made, in bytes.</param>
/// <param name="NetworkKey">The key of the one network the allowance counted (<see cref="NetworkIdentity.Key"/>), or '' when it counted all networks; kept trimmed.</param>
/// <param name="CountService">Whether the allowance counted the service's own bytes when it was made.</param>
public sealed record UsageCorrection(DateTime PeriodStart, DateTime SetAt, double ProviderBytes, double CountedBytes, string NetworkKey, bool CountService)
{
    private static readonly DateTime LastMonth = new(9999, 12, 1);     // no DateTime is a month after a day in it

    private readonly string _networkKey = NetworkKey?.Trim() ?? string.Empty;

    /// <summary>
    /// The key of the network it was made for, trimmed; '' for all networks. Trimmed when set
    /// with <c>with</c> as well, so <see cref="AppliesTo(DateTime, string?, bool)"/> always matches.
    /// </summary>
    public string NetworkKey
    {
        get => _networkKey;
        init => _networkKey = value?.Trim() ?? string.Empty;
    }

    /// <summary>What is added to the meter's count: the provider's figure less what had been counted (may be below zero).</summary>
    public double Offset => ProviderBytes - CountedBytes;

    /// <summary>
    /// Makes the correction from the figure the person typed in (GB, decimal as the provider
    /// counts): the period is the one <paramref name="now"/> falls in, and the count is the
    /// allowance's own for that period so far. It is made to the whole second and the whole byte,
    /// as <see cref="ToJson"/> keeps it, so one saved and read back equals the one made.
    /// </summary>
    /// <param name="days">The days the allowance counts: the history's for all networks, or one network's (<see cref="NetworkUsage.Days"/>).</param>
    /// <param name="providerGB">The provider's figure, in GB. <see cref="Text"/> shows two decimals of it from 1 GB up and more below that, cut and not rounded.</param>
    /// <param name="resetDay">The allowance's reset day.</param>
    /// <param name="countService">Whether the allowance counts the service's own bytes.</param>
    /// <param name="now">The local time now.</param>
    /// <param name="networkKey">The key of the network <paramref name="days"/> are for; null or '' for all networks.</param>
    /// <exception cref="ArgumentOutOfRangeException">The figure is below zero or not a number.</exception>
    public static UsageCorrection Create(IReadOnlyDictionary<string, double[]> days, double providerGB, int resetDay, bool countService, DateTime now, string? networkKey = null)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (!double.IsFinite(providerGB) || providerGB < 0) { throw new ArgumentOutOfRangeException(nameof(providerGB), providerGB, "The provider's figure is a number of GB, 0 or more."); }
        (DateTime start, _) = Allowance.Period(now, resetDay);
        DateTime setAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        // whole bytes rounded as ToJson's "0" format rounds them
        double provider = Math.Round(providerGB * 1e9, MidpointRounding.AwayFromZero);
        double counted = Math.Round(Allowance.Counted(days, start, now, countService), MidpointRounding.AwayFromZero);
        return new UsageCorrection(start, setAt, provider, counted, networkKey ?? string.Empty, countService);
    }

    /// <summary>True when it was made in the period that starts on <paramref name="periodStart"/>, whatever was counted.</summary>
    public bool AppliesTo(DateTime periodStart) => PeriodStart.Date == periodStart.Date;

    /// <summary>
    /// True when made in the period starting <paramref name="periodStart"/>, for the same network
    /// (case-insensitive; null or '' for all) and the same service-bytes setting.
    /// </summary>
    public bool AppliesTo(DateTime periodStart, string? networkKey, bool countService) =>
        AppliesTo(periodStart) && CountService == countService &&
        string.Equals(NetworkKey, networkKey?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    /// <summary>The meter's count for the period with the correction added; never below zero.</summary>
    public double Apply(double counted) => Math.Max(0.0, counted + Offset);

    /// <summary>
    /// The one line that explains a corrected figure, from the corrected total now:
    /// 'Corrected to your provider's 123.45 GB on 5 Nov 14:20, plus 3.5 GB counted since'.
    /// </summary>
    public string Text(double usedNow)
    {
        CultureInfo au = CultureInfo.GetCultureInfo("en-AU");
        return "Corrected to your provider's " + Formats.FormatAmount(ProviderBytes / 1e9) + " GB on " + SetAt.ToString("d MMM HH:mm", au) +
               ", plus " + Formats.FormatTotal(Math.Max(0.0, usedNow - ProviderBytes)) + " counted since";
    }

    /// <summary>The correction as it is kept beside the history: one JSON object, invariant numbers and dates.</summary>
    public string ToJson()
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        return string.Format(inv, "{{\"periodStart\":\"{0:yyyy-MM-dd}\",\"setAt\":\"{1:yyyy-MM-ddTHH:mm:ss}\",\"providerBytes\":{2:0},\"countedBytes\":{3:0},\"networkKey\":\"{4}\",\"countService\":{5}}}",
            PeriodStart, SetAt, ProviderBytes, CountedBytes, JsonEncodedText.Encode(NetworkKey).ToString(), CountService ? "true" : "false");
    }

    /// <summary>
    /// Reads what <see cref="ToJson"/> wrote. Returns null for empty or malformed text, negative or
    /// non-numeric figures, a period start after the 28th or in December 9999, a set time outside its period, or a missing
    /// network or service setting, so a damaged file means no correction rather than a wrong one.
    /// </summary>
    public static UsageCorrection? FromJson(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) { return null; }
        try
        {
            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) { return null; }
            CultureInfo inv = CultureInfo.InvariantCulture;
            if (!r.TryGetProperty("periodStart", out JsonElement ps) || ps.ValueKind != JsonValueKind.String ||
                !DateTime.TryParseExact(ps.GetString(), "yyyy-MM-dd", inv, DateTimeStyles.None, out DateTime start)) { return null; }
            if (!r.TryGetProperty("setAt", out JsonElement sa) || sa.ValueKind != JsonValueKind.String ||
                !DateTime.TryParseExact(sa.GetString(), "yyyy-MM-ddTHH:mm:ss", inv, DateTimeStyles.None, out DateTime set)) { return null; }
            if (!r.TryGetProperty("providerBytes", out JsonElement pb) || pb.ValueKind != JsonValueKind.Number || !pb.TryGetDouble(out double provider)) { return null; }
            if (!r.TryGetProperty("countedBytes", out JsonElement cb) || cb.ValueKind != JsonValueKind.Number || !cb.TryGetDouble(out double counted)) { return null; }
            if (!r.TryGetProperty("networkKey", out JsonElement nk) || nk.ValueKind != JsonValueKind.String) { return null; }
            if (!r.TryGetProperty("countService", out JsonElement cs) || (cs.ValueKind != JsonValueKind.True && cs.ValueKind != JsonValueKind.False)) { return null; }
            if (!double.IsFinite(provider) || provider < 0 || !double.IsFinite(counted) || counted < 0) { return null; }
            // a period starts on a reset day (1 to 28), and a correction is made inside its own period
            if (start.Day > 28 || start >= LastMonth || set < start || set >= start.AddMonths(1)) { return null; }
            return new UsageCorrection(start, set, provider, counted, nk.GetString() ?? string.Empty, cs.ValueKind == JsonValueKind.True);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)    // the last two: a text that is not whole characters
        {
            return null;
        }
    }
}
