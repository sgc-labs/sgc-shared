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
/// <param name="Value">The ceiling in <paramref name="Unit"/>: a round 1, 2 or 5 times a power of ten, 1 to 500.</param>
/// <param name="Unit">The unit of the scale ("Mbps").</param>
/// <param name="Words">The unit in words.</param>
/// <param name="Divisor">Bytes a second in one of <paramref name="Unit"/>, to draw the graph's own labels in it.</param>
/// <param name="Label">The scale's label, its ceiling written by <see cref="Formats.FormatScale"/>: "max 50 Mbps", "max 2.0 Mbps".</param>
public sealed record RateScale(double Max, double Value, string Unit, string Words, double Divisor, string Label);

/// <summary>
/// The Automatic speed unit (sgc-labs/sgc-shared#13), ported from Chappaai.ps1 (Get-UnitFamily, Get-UnitDivisor,
/// Get-AutoLabel, Get-UnitWords, Get-UnitLabelNow, Format-Figure and Get-AutoScale) so the C# apps share one copy.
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

    /// <summary>The most a figure shows: a figure that reads more waits at this for its step up (or is at the top unit).</summary>
    public const double MostShown = 9999;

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

    /// <summary>
    /// The label of a fixed setting, as <see cref="Formats.ConvertRate"/> reads it: MB/s, KB/s, or Mbps for anything
    /// else (an empty or unknown setting is megabits a second there too).
    /// </summary>
    public static string FixedLabel(string? unit)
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
    /// A figure in three significant figures: 1.23, 12.3, 123; whole from 1,000, and never more than 9,999 (the
    /// figure waits there to step up), so the box that holds it never has to grow. Rounding is decided on what
    /// will be printed, so 9.996 is "10.0" and 999.6 is "1,000". Zero, a negative and a reading that is not a
    /// number are "0"; infinity is the most shown. Digits are the current culture's, as <see cref="Formats"/> writes them.
    /// </summary>
    public static string FormatFigure(double value)
    {
        if (double.IsNaN(value) || value <= 0) { return "0"; }
        if (value >= 999.5) { return N(Math.Min(value, MostShown), "N0"); }
        if (value >= 99.95) { return N(value, "N0"); }
        if (value >= 9.995) { return N(value, "N1"); }
        return N(value, "N2");
    }

    /// <summary>
    /// The widest figure a box must hold in the current culture ("9,999" in en-AU, "9.999" in de-DE): measure the
    /// box once with this and the family's longest label, and it never changes width.
    /// </summary>
    public static string WidestFigure => N(MostShown, "N0");

    /// <summary>The family's longest label, for sizing the unit's box once.</summary>
    public static string WidestLabel(RateFamily family)
        => (family == RateFamily.Bits ? BitLabels : ByteLabels).MaxBy(l => l.Length)!;

    /// <summary>
    /// The level a reading picks outright, with no waiting: the largest unit in which it reads 1 or more
    /// (the smallest for anything under 1 kbps or 1 KB/s).
    /// </summary>
    public static int PickLevel(double bytesPerSec, RateFamily family)
    {
        double k = bytesPerSec / Divisor(family, 0);
        return k >= 1e6 ? 2 : k >= 1000 ? 1 : 0;
    }

    /// <summary>
    /// A graph's ceiling in Automatic: <see cref="Formats.NiceMax"/> a little above the peak, in the family unit that
    /// suits it (1 to 500, never "1,000 kbps"). Chosen from the ceiling alone, so the scale's unit changes only when
    /// the scale itself is recomputed, never on its own.
    /// </summary>
    public static RateScale Scale(double peakBytesPerSec, RateFamily family)
    {
        double d0 = Divisor(family, 0);
        double peak = double.IsFinite(peakBytesPerSec) && peakBytesPerSec > 0 ? peakBytesPerSec : 0;
        double nice = Formats.NiceMax(peak / d0);
        int lv = nice >= 1e6 ? 2 : nice >= 1000 ? 1 : 0;
        string u = Label(family, lv);
        double value = nice / Math.Pow(1000, lv);
        return new RateScale(nice * d0, value, u, Words(u), Divisor(family, lv), "max " + Formats.FormatScale(value) + " " + u);
    }

    private static string N(double value, string format) => FrameworkNumber.Format(value, format, CultureInfo.CurrentCulture);
}

/// <summary>
/// The stepping of one figure in Automatic (Step-RateUnit in Chappaai.ps1). Up one unit once the figure has read
/// 1,000 or more in its unit for <see cref="UpSeconds"/> in a row; down one once it has read below 0.9 (900 of the
/// smaller unit) for <see cref="DownSeconds"/> in a row. The gap between the two (hysteresis) and the longer hold
/// on the way down mean a speed hovering at a boundary keeps one unit, and a short spike or dip moves nothing.
/// Time is counted, not readings, so the rule holds at any sample rate; a backlog of readings is stepped one by one.
/// </summary>
public sealed class AutoRateUnit
{
    /// <summary>How long a figure reads 1,000 or more before it steps up.</summary>
    public const double UpSeconds = 3;

    /// <summary>How long a figure reads below <see cref="DownBelow"/> before it steps down.</summary>
    public const double DownSeconds = 10;

    /// <summary>The figure, in its own unit, below which it counts towards a step down.</summary>
    public const double DownBelow = 0.9;

    /// <summary>The figure, in its own unit, from which it counts towards a step up.</summary>
    public const double UpFrom = 1000;

    private const double Slack = 1e-6;   // so ten readings of 0.1 s make 10 s, whatever the sum's last bit says

    private double _up;
    private double _down;

    /// <summary>A figure's stepping in one family, with no unit picked yet.</summary>
    public AutoRateUnit(RateFamily family) => Family = family;

    /// <summary>The family it steps through.</summary>
    public RateFamily Family { get; }

    /// <summary>The level now: 0, 1 or 2; -1 until the first reading above zero picks one.</summary>
    public int Level { get; private set; } = -1;

    /// <summary>Whether any reading has come, zero or not.</summary>
    public bool HasRead { get; private set; }

    /// <summary>
    /// The unit beside the figure now: its level's, the smallest when it has read only zeros, and the middle one
    /// (Mbps or MB/s) before any reading at all.
    /// </summary>
    public string Unit => RateUnits.Label(Family, Level >= 0 ? Level : HasRead ? 0 : 1);

    /// <summary>Forgets the unit, so the next reading above zero picks one outright (after a unit change, say).</summary>
    public void Reset()
    {
        Level = -1;
        HasRead = false;
        _up = 0;
        _down = 0;
    }

    /// <summary>
    /// Takes one reading of <paramref name="seconds"/> (the time since the last one) and returns the level it leaves.
    /// The first reading above zero picks the level outright. Until then a zero picks nothing. A zero counts towards
    /// a step down but never resets the time towards a step up. A reading that is not a number, or below zero, is a zero;
    /// time that is not above zero counts for nothing.
    /// </summary>
    public int Read(double bytesPerSec, double seconds = 1.0)
    {
        double bps = double.IsNaN(bytesPerSec) || bytesPerSec < 0 ? 0 : bytesPerSec;
        double t = double.IsFinite(seconds) && seconds > 0 ? seconds : 0;
        HasRead = true;
        if (Level < 0)
        {
            if (bps <= 0) { return Level; }
            Level = RateUnits.PickLevel(bps, Family);
            _up = 0;
            _down = 0;
            return Level;
        }
        double v = bps / RateUnits.Divisor(Family, Level);
        if (v >= UpFrom)
        {
            _down = 0;
            if (Level < RateUnits.TopLevel)
            {
                _up += t;
                if (_up >= UpSeconds - Slack) { Level++; _up = 0; }
            }
        }
        else if (v < DownBelow)
        {
            if (v > 0) { _up = 0; }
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
}

/// <summary>
/// One speed figure on screen (download, upload, relay in, relay out: each keeps its own, so a fast download never
/// forces upload into 0.02 Mbps). Gives the text, unit and spoken unit for each reading under any Units setting:
/// a fixed unit as <see cref="Formats.FormatRateFine"/> writes it, Automatic stepped on its own (Get-RateShow and
/// Get-FigureUnit in Chappaai.ps1). When the setting moves into Automatic or to the other family, the stepping
/// starts afresh and the next reading above zero picks its unit outright.
/// </summary>
public sealed class RateFigure
{
    private AutoRateUnit? _auto;

    /// <summary>The figure for one reading of <paramref name="seconds"/>, under the Units setting <paramref name="unit"/>.</summary>
    public RateShow Read(double bytesPerSec, string? unit, double seconds = 1.0)
    {
        if (RateUnits.FamilyOf(unit) is not RateFamily family)
        {
            _auto = null;
            string u = RateUnits.FixedLabel(unit);
            return new RateShow(Formats.FormatRateFine(bytesPerSec, unit), u, RateUnits.Words(u));
        }
        AutoRateUnit a = Stepping(family);
        int lv = a.Read(bytesPerSec, seconds);
        string label = a.Unit;
        string text = lv < 0 ? "0" : RateUnits.FormatFigure(bytesPerSec / RateUnits.Divisor(family, lv));
        return new RateShow(text, label, RateUnits.Words(label));
    }

    /// <summary>
    /// Steps through readings that came in a batch (a backlog after a busy moment), oldest first, each
    /// <paramref name="seconds"/> long, and returns the figure for the newest. None: the figure for zero, taking no time.
    /// </summary>
    public RateShow ReadAll(IReadOnlyList<double> bytesPerSec, string? unit, double seconds = 1.0)
    {
        ArgumentNullException.ThrowIfNull(bytesPerSec);
        if (bytesPerSec.Count == 0) { return Read(0, unit, 0); }
        for (int i = 0; i < bytesPerSec.Count - 1; i++) { _ = Read(bytesPerSec[i], unit, seconds); }
        return Read(bytesPerSec[^1], unit, seconds);
    }

    /// <summary>The unit beside the figure now, before or between readings.</summary>
    public string UnitNow(string? unit)
    {
        if (RateUnits.FamilyOf(unit) is not RateFamily family) { return RateUnits.FixedLabel(unit); }
        return _auto is { } a && a.Family == family ? a.Unit : RateUnits.Label(family, 1);
    }

    /// <summary>Forgets the stepping, so the next reading picks its unit outright.</summary>
    public void Reset() => _auto = null;

    private AutoRateUnit Stepping(RateFamily family)
    {
        if (_auto is null || _auto.Family != family) { _auto = new AutoRateUnit(family); }
        return _auto;
    }
}
