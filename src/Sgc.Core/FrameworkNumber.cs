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

/// <summary>
/// Formats and parses numbers the way Windows PowerShell 5.1 (.NET Framework) does, so the ported
/// <c>-f</c> and <c>AppendFormat</c> calls of Chappaai.ps1 give the same text on .NET 11. No PowerShell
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
        decimal m = ToDecimal(value);
        string s = m.ToString(format, provider);
        if (m <= 0 && s.AsSpan().IndexOfAnyInRange('1', '9') < 0) { s = decimal.Zero.ToString(format, provider); }
        return s;
    }

    /// <summary>
    /// A double as a decimal of 15 significant digits, as the .NET Framework and .NET 10 converted it
    /// (a typed 2.3 is 2.3, 1.005 is 1.005). .NET 11 converts exactly (2.2999999999999998), so the
    /// 15 digits are taken from the text instead. The caller keeps the value below 7.9e28.
    /// </summary>
    public static decimal ToDecimal(double value)
        => decimal.Parse(value.ToString("E14", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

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
