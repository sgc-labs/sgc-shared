// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace Midway.Core;

/// <summary>
/// Formats and parses numbers the way Windows PowerShell 5.1 (.NET Framework) does, so the ported
/// <c>-f</c> and <c>AppendFormat</c> calls of Midway.ps1 give the same text on .NET 10. No PowerShell
/// function of its own: it stands in for the runtime underneath them.
/// </summary>
internal static class FrameworkNumber
{
    /// <summary>
    /// The .NET Framework rounds a double to 15 significant digits before formatting, rounds halves
    /// away from zero, and never prints a minus sign in front of a zero ("0.0", not "-0.0").
    /// Converting to decimal first gives the same 15 digits.
    /// </summary>
    public static string Format(double value, string format, IFormatProvider provider)
    {
        if (!double.IsFinite(value) || Math.Abs(value) >= 7.9e28) { return value.ToString(format, provider); }
        decimal m = (decimal)value;
        string s = m.ToString(format, provider);
        if (m <= 0 && s.AsSpan().IndexOfAnyInRange('1', '9') < 0) { s = decimal.Zero.ToString(format, provider); }
        return s;
    }

    /// <summary>
    /// double.TryParse as the .NET Framework has it: a number too large fails instead of becoming
    /// infinity, and only the exact words NaN, Infinity and -Infinity give those values.
    /// </summary>
    public static bool TryParseDouble(string? text, NumberStyles styles, out double value)
    {
        if (!double.TryParse(text, styles, CultureInfo.InvariantCulture, out value)) { value = 0; return false; }
        if (double.IsFinite(value)) { return true; }
        if (text!.Trim() is "NaN" or "Infinity" or "-Infinity") { return true; }
        value = 0;
        return false;
    }
}
