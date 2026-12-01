// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;
using System.Text.Json;

namespace Midway.Core;

/// <summary>
/// Issue #103: a one-time correction that makes the data allowance match the provider's count. A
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
/// Changing what is counted (the service's own bytes, or the network, issue #105) after the
/// correction is made shifts the result by the difference; the app clears it then.
/// </para>
/// </summary>
/// <param name="PeriodStart">The start of the allowance period it was made in.</param>
/// <param name="SetAt">The local time it was made.</param>
/// <param name="ProviderBytes">The provider's figure for the period so far, in bytes.</param>
/// <param name="CountedBytes">What the meter had counted for the period when it was made, in bytes.</param>
public sealed record UsageCorrection(DateTime PeriodStart, DateTime SetAt, double ProviderBytes, double CountedBytes)
{
    /// <summary>What is added to the meter's count: the provider's figure less what had been counted (may be below zero).</summary>
    public double Offset => ProviderBytes - CountedBytes;

    /// <summary>
    /// Makes the correction from the figure the person typed in (GB, decimal as the provider
    /// counts): the period is the one <paramref name="now"/> falls in, and the count is the
    /// allowance's own for that period so far.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The figure is below zero or not a number.</exception>
    public static UsageCorrection Create(IReadOnlyDictionary<string, double[]> days, double providerGB, int resetDay, bool countService, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (!double.IsFinite(providerGB) || providerGB < 0) { throw new ArgumentOutOfRangeException(nameof(providerGB), providerGB, "The provider's figure is a number of GB, 0 or more."); }
        (DateTime start, _) = Allowance.Period(now, resetDay);
        return new UsageCorrection(start, now, providerGB * 1e9, Allowance.Counted(days, start, now, countService));
    }

    /// <summary>True when it was made in the period that starts on <paramref name="periodStart"/>.</summary>
    public bool AppliesTo(DateTime periodStart) => PeriodStart.Date == periodStart.Date;

    /// <summary>The meter's count for the period with the correction added; never below zero.</summary>
    public double Apply(double counted) => Math.Max(0.0, counted + Offset);

    /// <summary>
    /// The one line that explains a corrected figure, from the corrected total now:
    /// 'Corrected to your provider's 12.00 GB on 5 Nov 14:20, plus 3.50 GB counted since'.
    /// </summary>
    public string Text(double usedNow)
    {
        CultureInfo au = CultureInfo.GetCultureInfo("en-AU");
        return "Corrected to your provider's " + Formats.FormatTotal(ProviderBytes) + " on " + SetAt.ToString("d MMM HH:mm", au) +
               ", plus " + Formats.FormatTotal(Math.Max(0.0, usedNow - ProviderBytes)) + " counted since";
    }

    /// <summary>The correction as it is kept beside the history: one JSON object, invariant numbers and dates.</summary>
    public string ToJson()
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        return string.Format(inv, "{{\"periodStart\":\"{0:yyyy-MM-dd}\",\"setAt\":\"{1:yyyy-MM-ddTHH:mm:ss}\",\"providerBytes\":{2:0},\"countedBytes\":{3:0}}}",
            PeriodStart, SetAt, ProviderBytes, CountedBytes);
    }

    /// <summary>
    /// Reads what <see cref="ToJson"/> wrote; null for nothing, for text that is not such an object,
    /// or for figures that cannot be right (below zero, not numbers), so a damaged file means no
    /// correction rather than a wrong one.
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
            if (!double.IsFinite(provider) || provider < 0 || !double.IsFinite(counted) || counted < 0) { return null; }
            return new UsageCorrection(start, set, provider, counted);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
