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
/// The marks of a CSV file. A spreadsheet opens one as a table only when its cells are parted by the list separator Windows is set to, and
/// reads a number only with Windows' decimal mark: 'a;1,5' where it is written so, 'a,1.5' elsewhere.
/// </summary>
/// <param name="Separator">What stands between two cells.</param>
/// <param name="DecimalMark">What stands before a number's decimals.</param>
public sealed record CsvFormat(string Separator, string DecimalMark)
{
    /// <summary>A comma and a point, the same on every PC.</summary>
    public static CsvFormat Plain { get; } = new(",", ".");

    /// <summary>The marks set in Windows; a semicolon where one mark would stand for both or the separator is no single character.</summary>
    /// <param name="culture">The person's own format settings; the current ones when left out.</param>
    public static CsvFormat Windows(CultureInfo? culture = null)
    {
        CultureInfo c = culture ?? CultureInfo.CurrentCulture;
        string separator = c.TextInfo.ListSeparator.Trim(' '), mark = c.NumberFormat.NumberDecimalSeparator;
        return new CsvFormat(separator.Length == 1 && separator != mark ? separator : ";", mark);
    }

    /// <summary>One line of cells, with its end. A cell is written as it is: none may hold the separator, a quote or a line end.</summary>
    public string Row(IEnumerable<string> cells) => string.Join(Separator, cells) + "\r\n";

    /// <summary>The line of column names, from names with commas between them.</summary>
    public string Header(string names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return Row(names.Split(','));
    }

    /// <summary>A number in digits and the decimal mark, without marks between thousands.</summary>
    /// <param name="value">The number.</param>
    /// <param name="format">'0', '0.#' or the like.</param>
    public string Number(double value, string format) =>
        FrameworkNumber.Format(value, format, CultureInfo.InvariantCulture).Replace(".", DecimalMark, StringComparison.Ordinal);
}
