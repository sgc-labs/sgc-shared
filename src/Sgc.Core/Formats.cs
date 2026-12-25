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

namespace Sgc.Core;

/// <summary>The text helpers both apps share. Numbers are written in the current culture.</summary>
public static class Formats
{
    /// <summary>
    /// Bytes a second in the chosen unit, 'MB/s' and 'KB/s' in any case; anything else is megabits a second. In Automatic it is the
    /// family's middle unit, for a figure with no stepping of its own, such as an alert level (<see cref="RateFigure"/> writes the stepped
    /// ones).
    /// </summary>
    public static double ConvertRate(double bytesPerSec, string? unit)
    {
        if (string.Equals(unit, "MB/s", StringComparison.OrdinalIgnoreCase)
            || string.Equals(unit, RateUnits.AutoBytes, StringComparison.OrdinalIgnoreCase)) { return bytesPerSec / 1e6; }
        if (string.Equals(unit, "KB/s", StringComparison.OrdinalIgnoreCase)) { return bytesPerSec / 1e3; }
        return bytesPerSec * 8 / 1e6;
    }

    /// <summary>A day of the month as a sentence says it: "1st", "12th", "23rd".</summary>
    public static string DayOfMonth(int day) => day.ToString(CultureInfo.InvariantCulture) + (day switch
    {
        1 or 21 or 31 => "st",
        2 or 22 => "nd",
        3 or 23 => "rd",
        _ => "th",
    });

    /// <summary>A rate: no decimals from 100 up, one below.</summary>
    public static string FormatRate(double bytesPerSec, string? unit)
    {
        double v = ConvertRate(bytesPerSec, unit);
        return v >= 100 ? N(v, "N0") : N(v, "N1");
    }

    /// <summary>
    /// A small rate that would show as 0.0 gets three decimals,
    /// and '&lt;0.001' below that.
    /// </summary>
    public static string FormatRateFine(double bytesPerSec, string? unit)
    {
        double v = ConvertRate(bytesPerSec, unit);
        if (v >= 0.1 || v <= 0) { return FormatRate(bytesPerSec, unit); }
        if (v < 0.001) { return "<0.001"; }
        return N(v, "N3");
    }

    /// <summary>
    /// Bytes as GB, MB or KB (decimal units), to three significant figures with no trailing zero: "12.9 GB", "940 MB", "4.62 MB". Digits
    /// that do not show are dropped, not rounded, as StrFormatByteSizeEx can: "999 MB" never becomes "1,000 MB".
    /// </summary>
    public static string FormatTotal(double bytes)
    {
        if (!double.IsFinite(bytes) || bytes <= 0) { return "0 KB"; }
        (double scale, string unit) = bytes >= 1e9 ? (1e9, " GB") : bytes >= 1e6 ? (1e6, " MB") : (1e3, " KB");
        double v = bytes / scale;
        if (v >= 7.9e27) { return v.ToString("#,0", CultureInfo.CurrentCulture) + unit; }
        decimal d = FrameworkNumber.ToDecimal(v);   // 15 digits first, as elsewhere here
        decimal p = d >= 100 ? 1m : d >= 10 ? 10m : 100m;
        return (decimal.Truncate(d * p) / p).ToString("#,0.##", CultureInfo.CurrentCulture) + unit;
    }

    /// <summary>A time: whole hours as 'n h', anything else as minutes, rounded up.</summary>
    public static string FormatMinutes(long seconds)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        if (seconds >= 3600 && seconds % 3600 == 0) { return string.Format(culture, "{0} h", seconds / 3600); }
        // a whole number, so the long prints as PowerShell prints the double (and -0 prints as 0)
        return string.Format(culture, "{0} min", (long)Math.Ceiling(seconds / 60.0));
    }

    /// <summary>'? clients' when not known (below zero), '1 client', 'n clients', with a thousands separator from 1,000 up.</summary>
    public static string FormatCount(int n, string one, string many)
    {
        if (n < 0) { return "? " + many; }
        if (n == 1) { return "1 " + one; }
        return string.Format(CultureInfo.CurrentCulture, "{0:N0} {1}", n, many);
    }

    /// <summary>A graph's ceiling, with fewer decimals the larger it is; tiny ones keep up to five.</summary>
    public static string FormatScale(double v)
    {
        if (v >= 10) { return N(v, "N0"); }
        if (v >= 1) { return N(v, "N1"); }
        if (v >= 0.1) { return N(v, "N2"); }
        if (!double.IsFinite(v) || Math.Abs(v) >= 7.9e28) { return v.ToString("0.#####", CultureInfo.CurrentCulture); }
        return FrameworkNumber.ToDecimal(v).ToString("0.#####", CultureInfo.CurrentCulture);   // 15 digits first, as the .NET Framework did
    }

    /// <summary>
    /// A user-set amount in GB, truncated rather than rounded so a notice never names a figure above the usage it is compared with. Two
    /// decimals from 1 GB, four below, and up to ten when it would truncate to 0.
    /// </summary>
    public static string FormatAmount(double v)
    {
        if (!double.IsFinite(v) || Math.Abs(v) >= 1e15) { return v.ToString("#,0.##", CultureInfo.CurrentCulture); }
        decimal d = FrameworkNumber.ToDecimal(v);                    // 15 digits, as the .NET Framework did: a typed 2.3 is 2.3
        decimal p = Math.Abs(v) >= 1 ? 100m : 10000m;
        decimal t = decimal.Truncate(d * p) / p;
        if (t is 0 && v is not 0) { return d.ToString("0.##########", CultureInfo.CurrentCulture); }
        return t.ToString("#,0.####", CultureInfo.CurrentCulture);
    }

    /// <summary>A round ceiling (1, 2 or 5 times a power of ten) a little above the peak; 1 for none.</summary>
    public static double NiceMax(double peak)
    {
        if (peak <= 0) { return 1.0; }
        double p = peak * 1.15;
        double b = Math.Pow(10, Math.Floor(Math.Log10(p)));
        double m = p / b;
        return m <= 1 ? b : m <= 2 ? 2 * b : m <= 5 ? 5 * b : 10 * b;
    }

    private static string N(double value, string format) => FrameworkNumber.Format(value, format, CultureInfo.CurrentCulture);
}
