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

/// <summary>Which family of units an Automatic setting steps through.</summary>
public enum RateFamily
{
    /// <summary>kbps, Mbps, Gbps.</summary>
    Bits,

    /// <summary>KB/s, MB/s, GB/s.</summary>
    Bytes,
}

/// <summary>What one figure shows: the digits, the unit beside them, and the unit in words for a screen reader.</summary>
/// <param name="Text">The digits, in the current culture ("12.3").</param>
/// <param name="Unit">The unit written beside them ("Mbps").</param>
/// <param name="Words">The unit in words ("megabits a second").</param>
public sealed record RateShow(string Text, string Unit, string Words)
{
    /// <summary>The figure as a screen reader says it: "12.3 megabits a second".</summary>
    public string Spoken => Text + " " + Words;
}

/// <summary>A graph's ceiling in Automatic, in the unit that suits the ceiling itself.</summary>
/// <param name="Max">The ceiling in bytes a second.</param>
/// <param name="Value">The ceiling in <paramref name="Unit"/>: a round 1, 2 or 5 times a power of ten, 1 to 500 (more in the top unit).</param>
/// <param name="Unit">The unit of the scale ("Mbps").</param>
/// <param name="Words">The unit in words.</param>
/// <param name="Divisor">Bytes a second in one of <paramref name="Unit"/>, to draw the graph's own labels in it.</param>
/// <param name="Label">The scale's label, its ceiling written by <see cref="Formats.FormatScale"/>: "max 50 Mbps", "max 2.0 Mbps".</param>
public sealed record RateScale(double Max, double Value, string Unit, string Words, double Divisor, string Label);

/// <summary>
/// The Automatic speed unit (sgc-labs/sgc-shared#13), based on Chappaai.ps1 (Get-UnitFamily, Get-UnitDivisor,
/// Get-AutoLabel, Get-UnitWords, Get-UnitLabelNow, Format-Figure, Get-AutoScale, Step-RateUnit, Get-RateShow and
/// Get-FigureUnit) so the C# apps share one copy. It differs from the PowerShell on purpose: a figure steps up from
/// what prints as 1,000 (999.5), not from 1,000; one that would print past 9,999 below the top unit, or as 0.00 above
/// zero, picks its unit outright; zeros that last <see cref="AutoRateUnit.UpSeconds"/> in a row reset the time towards
/// a step up; before any reading the unit is the smallest, where Get-FigureUnit gives the middle one; and a fixed
/// unit's label is written as Mbps, MB/s or KB/s whatever its case (<see cref="LabelNow"/>). The graph's scale is the
/// same as Get-AutoScale's: its comment's "1 to 999" is at most 500 in practice, as here.
/// A Units setting is one of the fixed units (Mbps, MB/s, KB/s) or Automatic in bits or bytes; in Automatic each
/// figure steps on its own (<see cref="AutoRateUnit"/>, <see cref="RateFigure"/>). Level 0, 1 and 2 are the
/// kilo, mega and giga units of a family. Units are decimal (1 kbps is 1,000 bits a second, 1 KB/s 1,000 bytes),
/// as <see cref="Formats.ConvertRate"/> and Task Manager count them.
/// </summary>
public static class RateUnits
{
    /// <summary>The Units setting for Automatic in bits: kbps to Gbps.</summary>
    public const string AutoBits = "Auto-bits";

    /// <summary>The Units setting for Automatic in bytes: KB/s to GB/s.</summary>
    public const string AutoBytes = "Auto-bytes";

    /// <summary>The highest level: giga.</summary>
    public const int TopLevel = 2;

    /// <summary>
    /// The most a figure shows. A reading that would print as more than this below the top unit picks its unit
    /// outright instead (<see cref="AutoRateUnit"/>), so only a figure in the top unit is ever held at it.
    /// </summary>
    public const double MostShown = 9999;

    // The edges of what a figure prints, compared on the 15-digit decimal that is printed (FrameworkNumber.ToDecimal):
    internal const decimal PrintsThousand = 999.5m;      // prints as 1,000 or more
    internal const decimal PrintsPastMost = 9999.5m;     // prints as more than the most shown
    internal const decimal PrintsNonZero = 0.005m;       // below this (and above zero) prints as 0.00

    private static readonly string[] BitLabels = ["kbps", "Mbps", "Gbps"];
    private static readonly string[] ByteLabels = ["KB/s", "MB/s", "GB/s"];

    /// <summary>The family an Automatic setting steps through; null for a fixed unit. Matched without regard to case, as the fixed units are.</summary>
    public static RateFamily? FamilyOf(string? unit)
    {
        if (string.Equals(unit, AutoBits, StringComparison.OrdinalIgnoreCase)) { return RateFamily.Bits; }
        if (string.Equals(unit, AutoBytes, StringComparison.OrdinalIgnoreCase)) { return RateFamily.Bytes; }
        return null;
    }

    /// <summary>Whether the setting is one of the two Automatic ones.</summary>
    public static bool IsAutomatic(string? unit) => FamilyOf(unit) is not null;

    /// <summary>Bytes a second in one of the unit: 125 for a kbps, 1,000 for a KB/s, then a thousand times that a level.</summary>
    public static double Divisor(RateFamily family, int level)
    {
        double b = family == RateFamily.Bits ? 125.0 : 1000.0;
        return b * Math.Pow(1000, Math.Clamp(level, 0, TopLevel));
    }

    /// <summary>The label of a level: kbps, Mbps, Gbps or KB/s, MB/s, GB/s.</summary>
    public static string Label(RateFamily family, int level)
        => (family == RateFamily.Bits ? BitLabels : ByteLabels)[Math.Clamp(level, 0, TopLevel)];

    /// <summary>The three labels of a family, smallest first: measure each in the box's own type and size it to the widest.</summary>
    public static IReadOnlyList<string> Labels(RateFamily family) => Array.AsReadOnly(family == RateFamily.Bits ? BitLabels : ByteLabels);

    // The label of a setting that is not Automatic, as Formats.ConvertRate reads it: MB/s, KB/s, or Mbps for
    // anything else (an empty or unknown setting is megabits a second there too). LabelNow is the public form.
    private static string FixedLabel(string? unit)
    {
        if (string.Equals(unit, "MB/s", StringComparison.OrdinalIgnoreCase)) { return "MB/s"; }
        if (string.Equals(unit, "KB/s", StringComparison.OrdinalIgnoreCase)) { return "KB/s"; }
        return "Mbps";
    }

    /// <summary>
    /// The unit beside a figure that has no stepping of its own (an alert level, say): the fixed unit, or the
    /// family's middle one (Mbps or MB/s) in Automatic, which is what <see cref="Formats.ConvertRate"/> converts to.
    /// </summary>
    public static string LabelNow(string? unit)
    {
        RateFamily? f = FamilyOf(unit);
        return f is RateFamily family ? Label(family, 1) : FixedLabel(unit);
    }

    /// <summary>
    /// What a screen reader says for a unit, fixed or automatic ("megabits a second"); an unknown label is said as
    /// it is written. Matched without regard to case, so "Kbps" (Task Manager's spelling) is kilobits too.
    /// </summary>
    public static string Words(string? label) => label?.ToUpperInvariant() switch
    {
        "KBPS" => "kilobits a second",
        "MBPS" => "megabits a second",
        "GBPS" => "gigabits a second",
        "KB/S" => "kilobytes a second",
        "MB/S" => "megabytes a second",
        "GB/S" => "gigabytes a second",
        _ => label ?? string.Empty,
    };

    /// <summary>
    /// A figure in three significant figures: 1.23, 12.3, 123; whole from 1,000, and never more than 9,999, so the
    /// box that holds it never has to grow. Every edge is decided on the 15-digit decimal that is printed, so 9.996
    /// is "10.0" and 999.6 is "1,000". Above zero and under 0.005 it is "0.00": too small to show in its unit.
    /// Zero, a negative and a reading that is not a number are "0"; infinity is the most shown. Digits are the
    /// current culture's, as <see cref="Formats"/> writes them.
    /// </summary>
    public static string FormatFigure(double value)
    {
        if (!(value > 0)) { return "0"; }
        decimal d = Printed(value);
        if (d >= PrintsThousand) { return D(Math.Min(d, (decimal)MostShown), "N0"); }
        if (d >= 99.95m) { return D(d, "N0"); }
        if (d >= 9.995m) { return D(d, "N1"); }
        return D(d, "N2");
    }

    /// <summary>
    /// The widest figure a box must hold in the current culture ("9,999" in en-AU, "9.999" in de-DE): measure the
    /// box once with this and the widest of <see cref="Labels"/>, and it never changes width. This holds in
    /// Automatic only; a fixed unit is written by <see cref="Formats.FormatRateFine"/>, which can be wider.
    /// </summary>
    public static string WidestFigure => N(MostShown, "N0");

    /// <summary>
    /// The level a reading picks outright, with no waiting: the largest unit in which it prints as 1 or more
    /// (0.9995 Mbps prints "1.00", so it is Mbps), and the smallest for anything under that in kbps or KB/s.
    /// </summary>
    public static int PickLevel(double bytesPerSec, RateFamily family)
    {
        for (int lv = TopLevel; lv > 0; lv--)
        {
            if (Printed(bytesPerSec / Divisor(family, lv - 1)) >= PrintsThousand) { return lv; }
        }
        return 0;
    }

    /// <summary>
    /// A graph's ceiling in Automatic: <see cref="Formats.NiceMax"/> a little above the peak, never under 1 of the
    /// smallest unit (so an idle graph does not magnify a few bytes a second), in the family unit that suits it:
    /// 1 to 500 below the top unit (never "1,000 kbps"), and as high as it goes in the top one ("2,000 Gbps").
    /// Chosen from the ceiling alone, so the scale's unit changes only when the scale itself is recomputed, never on its own.
    /// </summary>
    public static RateScale Scale(double peakBytesPerSec, RateFamily family)
    {
        double d0 = Divisor(family, 0);
        double peak = double.IsFinite(peakBytesPerSec) && peakBytesPerSec > 0 ? peakBytesPerSec : 0;
        double nice = Math.Max(1, Formats.NiceMax(peak / d0));
        int lv = nice >= 1e6 ? 2 : nice >= 1000 ? 1 : 0;
        string u = Label(family, lv);
        double value = nice / Math.Pow(1000, lv);
        return new RateScale(nice * d0, value, u, Words(u), Divisor(family, lv), "max " + Formats.FormatScale(value) + " " + u);
    }

    /// <summary>A figure as the 15-digit decimal that is printed; 0 for anything not above zero, and held at 1e15 above it.</summary>
    internal static decimal Printed(double value) => value >= 1e15 ? 1e15m : value > 0 ? FrameworkNumber.ToDecimal(value) : 0m;

    private static string N(double value, string format) => FrameworkNumber.Format(value, format, CultureInfo.CurrentCulture);

    private static string D(decimal value, string format) => value.ToString(format, CultureInfo.CurrentCulture);
}

/// <summary>
/// The stepping of one figure in Automatic (based on Step-RateUnit in Chappaai.ps1; how it differs is in <see cref="RateUnits"/>). Up one unit once the figure has printed
/// 1,000 or more in its unit for <see cref="UpSeconds"/> in a row; down one once it has read below 0.9 (900 of the
/// smaller unit) for <see cref="DownSeconds"/> in a row. The gap between the two (hysteresis) and the longer hold
/// on the way down mean a speed hovering at a boundary keeps one unit, and a short spike or dip moves nothing.
/// A figure that its unit cannot show truly does not wait: one that would print as more than 9,999, or as 0.00
/// while above zero, picks its unit outright (<see cref="RateUnits.PickLevel"/>), so every figure shown is the speed.
/// Time is counted, not readings, so the rule holds at any sample rate; a backlog of readings is stepped one by one.
/// </summary>
public sealed class AutoRateUnit
{
    /// <summary>How long a figure prints 1,000 or more before it steps up.</summary>
    public const double UpSeconds = 3;

    /// <summary>How long a figure reads below <see cref="DownBelow"/> before it steps down.</summary>
    public const double DownSeconds = 10;

    /// <summary>The figure, in its own unit, below which it counts towards a step down.</summary>
    public const double DownBelow = 0.9;

    /// <summary>The figure, as printed in its own unit, from which it counts towards a step up (999.5 prints as 1,000).</summary>
    public const double UpFrom = 1000;

    private const double Slack = 1e-6;   // so ten readings of 0.1 s make 10 s, whatever the sum's last bit says

    private double _up;
    private double _down;
    private double _zeros;   // how long the zeros in a row have lasted

    /// <summary>A figure's stepping in one family, with no unit picked yet.</summary>
    public AutoRateUnit(RateFamily family) => Family = family;

    /// <summary>The family it steps through.</summary>
    public RateFamily Family { get; }

    /// <summary>The level now: 0, 1 or 2; -1 until the first reading above zero picks one.</summary>
    public int Level { get; private set; } = -1;

    /// <summary>Whether any reading has come, zero or not.</summary>
    public bool HasRead { get; private set; }

    /// <summary>
    /// The unit beside the figure now: its level's, and the smallest (kbps or KB/s) until a unit is picked, whether
    /// or not a zero has been read, as an idle figure ends there anyway.
    /// </summary>
    public string Unit => RateUnits.Label(Family, Math.Max(Level, 0));

    /// <summary>Forgets the unit, so the next reading above zero picks one outright (after a unit change, say).</summary>
    public void Reset()
    {
        Level = -1;
        HasRead = false;
        _up = 0;
        _down = 0;
        _zeros = 0;
    }

    /// <summary>
    /// Takes one reading of <paramref name="seconds"/> (the time since the last one) and returns the level it leaves.
    /// The first reading above zero picks the level outright. Until then a zero picks nothing. A zero counts towards
    /// a step down, and keeps the time towards a step up only while the zeros in a row have lasted less than
    /// <see cref="UpSeconds"/> (a dropped sample, not a pause). A reading that is not a finite number, or below zero,
    /// is a zero; time that is not above zero counts for nothing.
    /// </summary>
    public int Read(double bytesPerSec, double seconds = 1.0)
    {
        double bps = double.IsFinite(bytesPerSec) && bytesPerSec > 0 ? bytesPerSec : 0;
        double t = double.IsFinite(seconds) && seconds > 0 ? seconds : 0;
        HasRead = true;
        if (Level < 0)
        {
            return bps > 0 ? Pick(bps) : Level;
        }
        _zeros = bps > 0 ? 0 : _zeros + t;
        decimal v = RateUnits.Printed(bps / RateUnits.Divisor(Family, Level));
        bool pastMost = v >= RateUnits.PrintsPastMost && Level < RateUnits.TopLevel;
        bool tooSmall = bps > 0 && v < RateUnits.PrintsNonZero && Level > 0;
        if (pastMost || tooSmall) { return Pick(bps); }
        if (v >= RateUnits.PrintsThousand)
        {
            _down = 0;
            if (Level < RateUnits.TopLevel)
            {
                _up += t;
                if (_up >= UpSeconds - Slack) { Level++; _up = 0; }
            }
        }
        else if (v < (decimal)DownBelow)
        {
            if (bps > 0 || _zeros >= UpSeconds - Slack) { _up = 0; }
            if (Level > 0)
            {
                _down += t;
                if (_down >= DownSeconds - Slack) { Level--; _down = 0; _up = 0; }
            }
        }
        else
        {
            _up = 0;
            _down = 0;
        }
        return Level;
    }

    private int Pick(double bytesPerSec)
    {
        Level = RateUnits.PickLevel(bytesPerSec, Family);
        _up = 0;
        _down = 0;
        _zeros = 0;
        return Level;
    }
}

/// <summary>
/// One speed figure on screen (download, upload, relay in, relay out: each keeps its own, so a fast download never
/// forces upload into 0.02 Mbps). Gives the text, unit and spoken unit for each reading under any Units setting:
/// a fixed unit as <see cref="Formats.FormatRateFine"/> writes it, Automatic stepped on its own (based on Get-RateShow
/// and Get-FigureUnit in Chappaai.ps1). When the setting moves into Automatic or to the other family, the stepping
/// starts afresh and the next reading above zero picks its unit outright.
/// </summary>
public sealed class RateFigure
{
    private AutoRateUnit? _auto;
    private RateShow? _last;
    private string? _lastKey;

    /// <summary>
    /// The figure for one reading of <paramref name="seconds"/>, under the Units setting <paramref name="unit"/>.
    /// A reading that is not a finite number, or below zero, is a zero, under any setting.
    /// </summary>
    public RateShow Read(double bytesPerSec, string? unit, double seconds = 1.0)
    {
        double bps = double.IsFinite(bytesPerSec) && bytesPerSec > 0 ? bytesPerSec : 0;
        RateShow show;
        if (RateUnits.FamilyOf(unit) is not RateFamily family)
        {
            _auto = null;
            show = Fixed(bps, unit);
        }
        else
        {
            AutoRateUnit a = Stepping(family);
            int lv = a.Read(bps, seconds);
            string label = a.Unit;
            string text = lv < 0 ? "0" : RateUnits.FormatFigure(bps / RateUnits.Divisor(family, lv));
            show = new RateShow(text, label, RateUnits.Words(label));
        }
        _last = show;
        _lastKey = Key(unit);
        return show;
    }

    /// <summary>
    /// Steps through readings that came in a batch (a backlog after a busy moment), oldest first, each
    /// <paramref name="seconds"/> long, and returns the figure for the newest. None: the figure as it last was
    /// under this setting, with nothing stepped (or zero, if it has not been read under it).
    /// </summary>
    public RateShow ReadAll(IReadOnlyList<double> bytesPerSec, string? unit, double seconds = 1.0)
    {
        ArgumentNullException.ThrowIfNull(bytesPerSec);
        if (bytesPerSec.Count == 0)
        {
            if (_last is { } last && _lastKey == Key(unit)) { return last; }
            if (RateUnits.FamilyOf(unit) is null) { return Fixed(0, unit); }
            string u = UnitNow(unit);
            return new RateShow("0", u, RateUnits.Words(u));
        }
        for (int i = 0; i < bytesPerSec.Count - 1; i++) { _ = Read(bytesPerSec[i], unit, seconds); }
        return Read(bytesPerSec[^1], unit, seconds);
    }

    /// <summary>
    /// The unit beside the figure now, before or between readings: in Automatic, the smallest (kbps or KB/s) until
    /// a reading above zero picks one.
    /// </summary>
    public string UnitNow(string? unit)
    {
        if (RateUnits.FamilyOf(unit) is not RateFamily family) { return RateUnits.LabelNow(unit); }
        return _auto is { } a && a.Family == family ? a.Unit : RateUnits.Label(family, 0);
    }

    /// <summary>Forgets the stepping, so the next reading picks its unit outright.</summary>
    public void Reset()
    {
        _auto = null;
        _last = null;
        _lastKey = null;
    }

    private static RateShow Fixed(double bytesPerSec, string? unit)
    {
        string u = RateUnits.LabelNow(unit);
        return new RateShow(Formats.FormatRateFine(bytesPerSec, unit), u, RateUnits.Words(u));
    }

    // Which setting a figure was shown under: the Automatic family, or the fixed unit's label.
    private static string Key(string? unit) => RateUnits.FamilyOf(unit) is RateFamily f ? "auto " + f : RateUnits.LabelNow(unit);

    private AutoRateUnit Stepping(RateFamily family)
    {
        if (_auto is null || _auto.Family != family) { _auto = new AutoRateUnit(family); }
        return _auto;
    }
}
