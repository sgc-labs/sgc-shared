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

/// <summary>One figure as shown: "12.3", "Mbps", and "megabits a second" for a screen reader.</summary>
public sealed record RateShow(string Text, string Unit, string Words)
{
    public string Spoken => Text + " " + Words;
}

/// <summary>A graph's ceiling in Automatic, in the unit that suits the ceiling itself.</summary>
/// <param name="Max">In bytes a second.</param>
/// <param name="Value">In <paramref name="Unit"/>: 1, 2 or 5 times a power of ten.</param>
/// <param name="Divisor">Bytes a second in one <paramref name="Unit"/>.</param>
public sealed record RateScale(double Max, double Value, string Unit, string Words, double Divisor, string Label);

/// <summary>
/// The units of a speed. The Units setting is a fixed one (Mbps, MB/s, KB/s) or Automatic in bits or bytes, where each figure steps on its
/// own (<see cref="RateFigure"/>). Levels 0 to 2 are kilo, mega and giga: decimal, as in Task Manager.
/// </summary>
public static class RateUnits
{
    public const string AutoBits = "Auto-bits";

    public const string AutoBytes = "Auto-bytes";

    public const int TopLevel = 2;

    /// <summary>The most a figure shows. Only the top unit reaches it: below that, a larger reading picks its unit outright.</summary>
    public const double MostShown = 9999;

    // The edges of what a figure prints, compared on the 15-digit decimal that is printed (FrameworkNumber.ToDecimal):
    internal const decimal PrintsThousand = 999.5m;      // prints as 1,000 or more
    internal const decimal PrintsPastMost = 9999.5m;     // prints as more than the most shown
    internal const decimal PrintsNonZero = 0.005m;       // below this (and above zero) prints as 0.00

    private static readonly string[] BitLabels = ["kbps", "Mbps", "Gbps"];
    private static readonly string[] ByteLabels = ["KB/s", "MB/s", "GB/s"];

    /// <summary>Null for a fixed unit.</summary>
    public static RateFamily? FamilyOf(string? unit)
    {
        if (string.Equals(unit, AutoBits, StringComparison.OrdinalIgnoreCase)) { return RateFamily.Bits; }
        if (string.Equals(unit, AutoBytes, StringComparison.OrdinalIgnoreCase)) { return RateFamily.Bytes; }
        return null;
    }

    public static bool IsAutomatic(string? unit) => FamilyOf(unit) is not null;

    /// <summary>Bytes a second in one of the unit.</summary>
    public static double Divisor(RateFamily family, int level)
    {
        double b = family == RateFamily.Bits ? 125.0 : 1000.0;
        return b * Math.Pow(1000, Math.Clamp(level, 0, TopLevel));
    }

    public static string Label(RateFamily family, int level)
        => (family == RateFamily.Bits ? BitLabels : ByteLabels)[Math.Clamp(level, 0, TopLevel)];

    /// <summary>Smallest first. Size the unit's box to the widest, in the box's own type.</summary>
    public static IReadOnlyList<string> Labels(RateFamily family) => Array.AsReadOnly(family == RateFamily.Bits ? BitLabels : ByteLabels);

    // As Formats.ConvertRate reads it: anything unknown is Mbps.
    private static string FixedLabel(string? unit)
    {
        if (string.Equals(unit, "MB/s", StringComparison.OrdinalIgnoreCase)) { return "MB/s"; }
        if (string.Equals(unit, "KB/s", StringComparison.OrdinalIgnoreCase)) { return "KB/s"; }
        return "Mbps";
    }

    /// <summary>The unit of a figure that does not step, such as an alert level: Mbps or MB/s in Automatic.</summary>
    public static string LabelNow(string? unit)
    {
        RateFamily? f = FamilyOf(unit);
        return f is RateFamily family ? Label(family, 1) : FixedLabel(unit);
    }

    /// <summary>The unit as a screen reader says it; an unknown label is returned as written.</summary>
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
    /// Three significant figures (1.23, 12.3, 123), whole from 1,000 and at most 9,999, so that its box never grows. Judged on the printed
    /// decimal: 9.996 is "10.0" and 999.6 is "1,000". Zero, negatives and NaN are "0".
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

    /// <summary>The widest figure in Automatic. A fixed unit's (<see cref="Formats.FormatRateFine"/>) can be wider.</summary>
    public static string WidestFigure => N(MostShown, "N0");

    /// <summary>The largest unit in which a reading prints as 1 or more (0.9995 Mbps prints "1.00"), else the smallest.</summary>
    public static int PickLevel(double bytesPerSec, RateFamily family)
    {
        for (int lv = TopLevel; lv > 0; lv--)
        {
            if (Printed(bytesPerSec / Divisor(family, lv - 1)) >= PrintsThousand) { return lv; }
        }
        return 0;
    }

    /// <summary>
    /// A graph's ceiling: a little above the peak, and at least 1 of the smallest unit, so an idle graph magnifies nothing.
    /// </summary>
    public static RateScale Scale(double peakBytesPerSec, RateFamily family)
    {
        double d0 = Divisor(family, 0);
        double peak = double.IsFinite(peakBytesPerSec) && peakBytesPerSec > 0 ? peakBytesPerSec : 0;
        double nice = Math.Max(1, Formats.NiceMax(peak / d0));
        int lv = nice >= 1e6 ? 2 : nice >= 1000 ? 1 : 0;
        string u = Label(family, lv);
        double value = nice / Math.Pow(1000, lv);
        return new RateScale(nice * d0, value, u, Words(u), Divisor(family, lv), Formats.FormatScale(value) + " " + u);
    }

    /// <summary>The 15-digit decimal that is printed; 0 for anything not above zero, and held at 1e15.</summary>
    internal static decimal Printed(double value) => value >= 1e15 ? 1e15m : value > 0 ? FrameworkNumber.ToDecimal(value) : 0m;

    private static string N(double value, string format) => FrameworkNumber.Format(value, format, CultureInfo.CurrentCulture);

    private static string D(decimal value, string format) => value.ToString(format, CultureInfo.CurrentCulture);
}

/// <summary>
/// Steps one figure's unit in Automatic. The gap between the two edges and the longer hold down keep a speed at a boundary in one unit. A
/// figure that would print past 9,999, or as 0.00 above zero, picks its unit outright. Time is counted, not readings, so the rule holds at
/// any sample rate.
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

    public AutoRateUnit(RateFamily family) => Family = family;

    public RateFamily Family { get; }

    /// <summary>The level now: 0, 1 or 2; -1 until the first reading above zero picks one.</summary>
    public int Level { get; private set; } = -1;

    /// <summary>Whether any reading has come, zero or not.</summary>
    public bool HasRead { get; private set; }

    /// <summary>The smallest until a unit is picked, as an idle figure ends there anyway.</summary>
    public string Unit => RateUnits.Label(Family, Math.Max(Level, 0));

    /// <summary>The next reading above zero picks its unit outright.</summary>
    public void Reset()
    {
        Level = -1;
        HasRead = false;
        _up = 0;
        _down = 0;
        _zeros = 0;
    }

    /// <summary>
    /// Takes one reading, <paramref name="seconds"/> after the last, and returns the level. Zeros end the time towards a step up only once
    /// they have lasted <see cref="UpSeconds"/>: a pause, not a dropped sample. Anything below zero or not finite is a zero.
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
                if (_up >= UpSeconds - Slack)
                {
                    Level++;
                    _up = 0;
                }
            }
        }
        else if (v < (decimal)DownBelow)
        {
            if (bps > 0 || _zeros >= UpSeconds - Slack) { _up = 0; }
            if (Level > 0)
            {
                _down += t;
                if (_down >= DownSeconds - Slack)
                {
                    Level--;
                    _down = 0;
                    _up = 0;
                }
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

/// <summary>One speed figure on screen. Each steps on its own, so a fast download never forces upload into 0.02 Mbps.</summary>
public sealed class RateFigure
{
    private AutoRateUnit? _auto;
    private RateShow? _last;
    private string? _lastKey;

    /// <summary>The figure for one reading under a Units setting. Anything below zero or not finite is a zero.</summary>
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

    /// <summary>Steps through readings, oldest first, to the newest figure. With none it is the last under this setting, or zero.</summary>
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

    /// <summary>In Automatic, the smallest until a reading above zero picks one.</summary>
    public string UnitNow(string? unit)
    {
        if (RateUnits.FamilyOf(unit) is not RateFamily family) { return RateUnits.LabelNow(unit); }
        return _auto is { } a && a.Family == family ? a.Unit : RateUnits.Label(family, 0);
    }

    /// <summary>The next reading picks its unit outright.</summary>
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

    // Which setting a figure was shown under.
    private static string Key(string? unit) => RateUnits.FamilyOf(unit) is RateFamily f ? "auto " + f : RateUnits.LabelNow(unit);

    private AutoRateUnit Stepping(RateFamily family)
    {
        if (_auto is null || _auto.Family != family) { _auto = new AutoRateUnit(family); }
        return _auto;
    }
}
