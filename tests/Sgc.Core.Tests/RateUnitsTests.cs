// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// The Automatic speed unit (sgc-labs/sgc-shared#13): the stepping with readings hovering either side of each boundary,
/// the figure text at each size and its widest, the spoken units, graph scales and the Units setting changing.
/// The expected text is en-AU, as in <see cref="FormatsTests"/>.
/// </summary>
public sealed class RateUnitsTests : IDisposable
{
    private const double Kbps = 125;            // bytes a second in one kilobit a second
    private const double Mbps = 125_000;
    private const double Gbps = 125_000_000;

    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public RateUnitsTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    // ---- settings, labels, divisors and words ----

    [Theory]
    [InlineData("Auto-bits", RateFamily.Bits)]
    [InlineData("auto-BITS", RateFamily.Bits)]
    [InlineData("Auto-bytes", RateFamily.Bytes)]
    [InlineData("AUTO-bytes", RateFamily.Bytes)]
    public void TheTwoAutomaticSettingsNameTheirFamily(string unit, RateFamily family)
    {
        Assert.Equal(family, RateUnits.FamilyOf(unit));
        Assert.True(RateUnits.IsAutomatic(unit));
    }

    [Theory]
    [InlineData("Mbps")]
    [InlineData("MB/s")]
    [InlineData("KB/s")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Auto")]
    public void TheFixedUnitsAreNotAutomatic(string? unit)
    {
        Assert.Null(RateUnits.FamilyOf(unit));
        Assert.False(RateUnits.IsAutomatic(unit));
    }

    [Theory]
    [InlineData(RateFamily.Bits, 0, "kbps", 125)]
    [InlineData(RateFamily.Bits, 1, "Mbps", 125_000)]
    [InlineData(RateFamily.Bits, 2, "Gbps", 125_000_000)]
    [InlineData(RateFamily.Bytes, 0, "KB/s", 1_000)]
    [InlineData(RateFamily.Bytes, 1, "MB/s", 1_000_000)]
    [InlineData(RateFamily.Bytes, 2, "GB/s", 1_000_000_000)]
    public void EachLevelHasItsLabelAndDivisor(RateFamily family, int level, string label, double divisor)
    {
        Assert.Equal(label, RateUnits.Label(family, level));
        Assert.Equal(divisor, RateUnits.Divisor(family, level));
    }

    [Fact]
    public void ALevelOutOfRangeIsHeldToTheEnds()
    {
        Assert.Equal("kbps", RateUnits.Label(RateFamily.Bits, -1));
        Assert.Equal("GB/s", RateUnits.Label(RateFamily.Bytes, 7));
        Assert.Equal(125, RateUnits.Divisor(RateFamily.Bits, -1));
    }

    [Theory]
    [InlineData("kbps", "kilobits a second")]
    [InlineData("Kbps", "kilobits a second")]       // Task Manager's spelling
    [InlineData("Mbps", "megabits a second")]
    [InlineData("Gbps", "gigabits a second")]
    [InlineData("KB/s", "kilobytes a second")]
    [InlineData("MB/s", "megabytes a second")]
    [InlineData("GB/s", "gigabytes a second")]
    [InlineData("parsecs", "parsecs")]               // unknown: said as written
    [InlineData(null, "")]
    public void EveryUnitIsSpokenInWords(string? label, string words) => Assert.Equal(words, RateUnits.Words(label));

    [Theory]
    [InlineData("Mbps", "Mbps")]
    [InlineData("MB/s", "MB/s")]
    [InlineData("kb/s", "KB/s")]
    [InlineData(null, "Mbps")]                       // ConvertRate reads an empty setting as megabits too
    [InlineData("Auto-bits", "Mbps")]                // a figure with no stepping of its own: the middle unit
    [InlineData("Auto-bytes", "MB/s")]
    public void TheUnitNowForAFigureWithNoSteppingOfItsOwn(string? unit, string label) => Assert.Equal(label, RateUnits.LabelNow(unit));

    [Fact]
    public void ConvertRateWritesAutomaticInTheMiddleUnit()
    {
        Assert.Equal(1, Formats.ConvertRate(1e6, "Auto-bytes"));
        Assert.Equal(8, Formats.ConvertRate(1e6, "Auto-bits"));
        Assert.Equal(Formats.ConvertRate(1e6, "MB/s"), Formats.ConvertRate(1e6, "Auto-bytes"));
    }

    // ---- the figure ----

    [Theory]
    [InlineData(0, "0")]
    [InlineData(-5, "0")]
    [InlineData(double.NaN, "0")]
    [InlineData(double.NegativeInfinity, "0")]
    [InlineData(0.001, "0.00")]
    [InlineData(0.005, "0.01")]                      // halves round away from zero
    [InlineData(1.234, "1.23")]
    [InlineData(9.994, "9.99")]
    [InlineData(9.995, "10.0")]                      // decided on what is printed: never "10.00"
    [InlineData(12.34, "12.3")]
    [InlineData(99.94, "99.9")]
    [InlineData(99.95, "100")]                       // never "100.0"
    [InlineData(123.4, "123")]
    [InlineData(999.4, "999")]
    [InlineData(999.5, "1,000")]
    [InlineData(5432.1, "5,432")]
    [InlineData(9999, "9,999")]
    [InlineData(12345, "9,999")]                     // the most shown, while it waits to step up
    [InlineData(double.PositiveInfinity, "9,999")]
    public void FiguresHaveThreeSignificantFigures(double value, string expected) => Assert.Equal(expected, RateUnits.FormatFigure(value));

    [Fact]
    public void NoFigureIsWiderThanTheWidest()
    {
        // tabular digits are one width each, so the widest figure is the longest text of digits and separators
        foreach (string culture in new[] { "en-AU", "de-DE", "fr-FR" })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            int widest = RateUnits.WidestFigure.Length;
            for (double v = 0.0001; v < 1e9; v *= 1.0137)
            {
                string text = RateUnits.FormatFigure(v);
                Assert.True(text.Length <= widest, $"{culture}: {v} is '{text}', wider than '{RateUnits.WidestFigure}'");
            }
        }
    }

    [Fact]
    public void TheWidestFigureFollowsTheCulture()
    {
        Assert.Equal("9,999", RateUnits.WidestFigure);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal("9.999", RateUnits.WidestFigure);
        Assert.Equal("12,3", RateUnits.FormatFigure(12.34));
        Assert.Equal("1.235", RateUnits.FormatFigure(1234.5));
    }

    [Fact]
    public void TheWidestLabelOfEachFamily()
    {
        Assert.Equal(4, RateUnits.WidestLabel(RateFamily.Bits).Length);
        Assert.Equal(4, RateUnits.WidestLabel(RateFamily.Bytes).Length);
        foreach (RateFamily f in new[] { RateFamily.Bits, RateFamily.Bytes })
        {
            for (int lv = 0; lv <= RateUnits.TopLevel; lv++) { Assert.True(RateUnits.Label(f, lv).Length <= RateUnits.WidestLabel(f).Length); }
        }
    }

    // ---- the first reading picks outright ----

    [Theory]
    [InlineData(500 * Kbps, 0)]
    [InlineData(999.9 * Kbps, 0)]
    [InlineData(1 * Mbps, 1)]
    [InlineData(999 * Mbps, 1)]
    [InlineData(1 * Gbps, 2)]
    [InlineData(1e15, 2)]
    [InlineData(1, 0)]                               // under 1 kbps: the smallest
    public void TheFirstReadingPicksTheUnitOutright(double bytesPerSec, int level)
    {
        var a = new AutoRateUnit(RateFamily.Bits);
        Assert.Equal(level, a.Read(bytesPerSec));
        Assert.Equal(level, RateUnits.PickLevel(bytesPerSec, RateFamily.Bits));
    }

    [Fact]
    public void ALaunchZeroPicksNoUnit()
    {
        var a = new AutoRateUnit(RateFamily.Bits);
        Assert.Equal("Mbps", a.Unit);                // not read at all: the middle unit
        Assert.False(a.HasRead);
        Assert.Equal(-1, a.Read(0));
        Assert.Equal(-1, a.Read(0));
        Assert.True(a.HasRead);
        Assert.Equal("kbps", a.Unit);                // read as zero so far: the smallest
        Assert.Equal(1, a.Read(50 * Mbps));          // the first reading above zero picks outright
        Assert.Equal("Mbps", a.Unit);
    }

    // ---- stepping up ----

    [Fact]
    public void StepsUpAfterThreeSecondsAtOneThousandOrMore()
    {
        var a = Started(500 * Kbps, 0);
        Assert.Equal(0, a.Read(1200 * Kbps));
        Assert.Equal(0, a.Read(1200 * Kbps));
        Assert.Equal(1, a.Read(1200 * Kbps));
        Assert.Equal("Mbps", a.Unit);
    }

    [Fact]
    public void TimeIsCountedNotReadings()
    {
        var a = Started(500 * Kbps, 0);
        for (int i = 0; i < 5; i++) { Assert.Equal(0, a.Read(1200 * Kbps, 0.5)); }
        Assert.Equal(1, a.Read(1200 * Kbps, 0.5));   // six half seconds

        var b = Started(500 * Kbps, 0);
        for (int i = 0; i < 29; i++) { Assert.Equal(0, b.Read(1200 * Kbps, 0.1)); }
        Assert.Equal(1, b.Read(1200 * Kbps, 0.1));   // thirty tenths make 3 s, whatever the sum's last bit says
    }

    [Fact]
    public void AShortSpikeDoesNotStepUp()
    {
        var a = Started(500 * Kbps, 0);
        Assert.Equal(0, a.Read(5000 * Kbps));
        Assert.Equal(0, a.Read(5000 * Kbps));
        Assert.Equal(0, a.Read(950 * Kbps));         // back under 1,000: the count starts again
        Assert.Equal(0, a.Read(5000 * Kbps));
        Assert.Equal(0, a.Read(5000 * Kbps));
        Assert.Equal(1, a.Read(5000 * Kbps));
    }

    [Fact]
    public void ADipBelowTheBandResetsTheUpCountButAZeroDoesNot()
    {
        var a = Started(500 * Kbps, 0);
        a.Read(1200 * Kbps);
        a.Read(1200 * Kbps);
        Assert.Equal(0, a.Read(0.5 * Kbps));         // below 0.9 and above zero: starts again
        a.Read(1200 * Kbps);
        Assert.Equal(0, a.Read(1200 * Kbps));

        var b = Started(500 * Kbps, 0);
        b.Read(1200 * Kbps);
        b.Read(1200 * Kbps);
        Assert.Equal(0, b.Read(0));                  // a zero (a dropped sample) keeps the time
        Assert.Equal(1, b.Read(1200 * Kbps));
    }

    [Fact]
    public void HoveringAtTheUpBoundaryKeepsOneUnit()
    {
        var a = Started(500 * Kbps, 0);
        for (int i = 0; i < 200; i++)
        {
            Assert.Equal(0, a.Read(i % 2 == 0 ? 990 * Kbps : 1010 * Kbps));
        }
    }

    [Fact]
    public void AfterSteppingUpTheFigureStaysInTheNewUnit()
    {
        var a = Started(500 * Kbps, 0);
        for (int i = 0; i < 3; i++) { a.Read(1001 * Kbps); }
        Assert.Equal(1, a.Level);
        for (int i = 0; i < 200; i++)
        {
            Assert.Equal(1, a.Read(i % 2 == 0 ? 995 * Kbps : 1005 * Kbps));   // 0.995 to 1.005 Mbps: no way back
        }
    }

    [Fact]
    public void StepsUpOneUnitAtATime()
    {
        var a = Started(500 * Kbps, 0);
        int[] levels = Enumerable.Range(0, 6).Select(_ => a.Read(2 * Gbps)).ToArray();
        Assert.Equal([0, 0, 1, 1, 1, 2], levels);
    }

    [Fact]
    public void NeverStepsUpPastTheTopUnit()
    {
        var a = Started(5 * Gbps, 2);
        for (int i = 0; i < 100; i++) { Assert.Equal(2, a.Read(5000 * Gbps)); }
        Assert.Equal("Gbps", a.Unit);
    }

    // ---- stepping down ----

    [Fact]
    public void StepsDownAfterTenSecondsBelowNineTenths()
    {
        var a = Started(50 * Mbps, 1);
        for (int i = 0; i < 9; i++) { Assert.Equal(1, a.Read(0.85 * Mbps)); }
        Assert.Equal(0, a.Read(0.85 * Mbps));
        Assert.Equal("kbps", a.Unit);
    }

    [Fact]
    public void AShortDipDoesNotStepDown()
    {
        var a = Started(50 * Mbps, 1);
        for (int i = 0; i < 9; i++) { a.Read(0.5 * Mbps); }
        Assert.Equal(1, a.Read(0.95 * Mbps));        // back in the band: the count starts again
        for (int i = 0; i < 9; i++) { Assert.Equal(1, a.Read(0.5 * Mbps)); }
        Assert.Equal(0, a.Read(0.5 * Mbps));
    }

    [Fact]
    public void HoveringAtTheDownBoundaryKeepsOneUnit()
    {
        var a = Started(50 * Mbps, 1);
        for (int i = 0; i < 200; i++)
        {
            Assert.Equal(1, a.Read(i % 2 == 0 ? 0.89 * Mbps : 0.91 * Mbps));
        }
    }

    [Fact]
    public void AfterSteppingDownTheFigureStaysInTheNewUnit()
    {
        var a = Started(50 * Mbps, 1);
        for (int i = 0; i < 10; i++) { a.Read(0.85 * Mbps); }
        Assert.Equal(0, a.Level);
        for (int i = 0; i < 200; i++)
        {
            Assert.Equal(0, a.Read(i % 2 == 0 ? 850 * Kbps : 950 * Kbps));   // 850 to 950 kbps: no way back
        }
    }

    [Fact]
    public void ZerosStepDownButNeverPastTheSmallestUnit()
    {
        var a = Started(50 * Mbps, 1);
        for (int i = 0; i < 10; i++) { a.Read(0); }
        Assert.Equal(0, a.Level);
        for (int i = 0; i < 100; i++) { Assert.Equal(0, a.Read(0)); }
    }

    [Fact]
    public void InsideTheBandNothingIsCounted()
    {
        var a = Started(50 * Mbps, 1);
        for (int i = 0; i < 1000; i++) { Assert.Equal(1, a.Read((0.9 + (i % 100) * 9.99) * Mbps)); }
    }

    // ---- readings and times that are not ordinary ----

    [Fact]
    public void TimeThatIsNotAboveZeroCountsForNothing()
    {
        var a = Started(500 * Kbps, 0);
        foreach (double t in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity })
        {
            for (int i = 0; i < 10; i++) { Assert.Equal(0, a.Read(1200 * Kbps, t)); }
        }
    }

    [Fact]
    public void AReadingThatIsNotANumberOrBelowZeroIsAZero()
    {
        var a = new AutoRateUnit(RateFamily.Bytes);
        Assert.Equal(-1, a.Read(double.NaN));
        Assert.Equal(-1, a.Read(-500));
        Assert.Equal("KB/s", a.Unit);

        var b = Started(50 * Mbps, 1);
        for (int i = 0; i < 10; i++) { b.Read(i % 2 == 0 ? double.NaN : -1); }
        Assert.Equal(0, b.Level);                    // counted as zeros towards the step down
    }

    [Fact]
    public void ResetForgetsTheUnit()
    {
        var a = Started(50 * Mbps, 1);
        a.Reset();
        Assert.Equal(-1, a.Level);
        Assert.False(a.HasRead);
        Assert.Equal(2, a.Read(3 * Gbps));           // picks outright again
    }

    // ---- one figure on screen ----

    [Fact]
    public void AFixedUnitIsWrittenAsEver()
    {
        var f = new RateFigure();
        RateShow s = f.Read(1e6, "Mbps");
        Assert.Equal(new RateShow("8.0", "Mbps", "megabits a second"), s);
        Assert.Equal("8.0 megabits a second", s.Spoken);
        Assert.Equal(new RateShow("0.004", "MB/s", "megabytes a second"), f.Read(3926, "MB/s"));
        Assert.Equal(new RateShow("3.9", "KB/s", "kilobytes a second"), f.Read(3926, "KB/s"));
        Assert.Equal(Formats.FormatRateFine(3926, "MB/s"), f.Read(3926, "MB/s").Text);
    }

    [Fact]
    public void AutomaticShowsEachFigureInItsOwnUnit()
    {
        var down = new RateFigure();
        var up = new RateFigure();
        Assert.Equal(new RateShow("12.3", "Mbps", "megabits a second"), down.Read(12.3 * Mbps, "Auto-bits"));
        Assert.Equal(new RateShow("20.0", "kbps", "kilobits a second"), up.Read(20 * Kbps, "Auto-bits"));
        Assert.Equal("12.3 megabits a second", down.Read(12.3 * Mbps, "Auto-bits").Spoken);
        Assert.Equal(new RateShow("2.50", "MB/s", "megabytes a second"), new RateFigure().Read(2.5e6, "Auto-bytes"));
    }

    [Fact]
    public void ALaunchZeroShowsZeroInTheSmallestUnit()
    {
        var f = new RateFigure();
        Assert.Equal("Mbps", f.UnitNow("Auto-bits"));
        Assert.Equal(new RateShow("0", "kbps", "kilobits a second"), f.Read(0, "Auto-bits"));
        Assert.Equal("kbps", f.UnitNow("Auto-bits"));
    }

    [Fact]
    public void WhileWaitingToStepUpTheFigureIsWhole()
    {
        var f = new RateFigure();
        f.Read(500 * Kbps, "Auto-bits");
        Assert.Equal("1,234", f.Read(1234 * Kbps, "Auto-bits").Text);
        Assert.Equal("9,999", f.Read(20000 * Kbps, "Auto-bits").Text);
        RateShow stepped = f.Read(20000 * Kbps, "Auto-bits");
        Assert.Equal(new RateShow("20.0", "Mbps", "megabits a second"), stepped);
    }

    [Fact]
    public void ChangingTheFamilyStartsTheSteppingAfresh()
    {
        var f = new RateFigure();
        f.Read(50 * Mbps, "Auto-bits");
        Assert.Equal("MB/s", f.UnitNow("Auto-bytes"));                     // not read in bytes yet: the middle unit
        Assert.Equal(new RateShow("500", "KB/s", "kilobytes a second"), f.Read(500_000, "Auto-bytes"));   // picked outright
        Assert.Equal("Mbps", f.Read(1e6, "Mbps").Unit);
        Assert.Equal(new RateShow("2.00", "GB/s", "gigabytes a second"), f.Read(2e9, "Auto-bytes"));     // fixed and back: picked again
    }

    [Fact]
    public void ABacklogIsSteppedReadingByReading()
    {
        var f = new RateFigure();
        f.Read(500 * Kbps, "Auto-bits");
        RateShow s = f.ReadAll([1200 * Kbps, 1200 * Kbps, 1200 * Kbps], "Auto-bits");
        Assert.Equal(new RateShow("1.20", "Mbps", "megabits a second"), s);

        var g = new RateFigure();
        g.Read(500 * Kbps, "Auto-bits");
        Assert.Equal("kbps", g.ReadAll([1200 * Kbps, 1200 * Kbps], "Auto-bits").Unit);   // two seconds only
        Assert.Equal("0", new RateFigure().ReadAll([], "Auto-bits").Text);
    }

    [Fact]
    public void ResetLetsTheNextReadingPickOutright()
    {
        var f = new RateFigure();
        f.Read(50 * Mbps, "Auto-bits");
        f.Reset();
        Assert.Equal("Mbps", f.UnitNow("Auto-bits"));
        Assert.Equal("kbps", f.Read(300 * Kbps, "Auto-bits").Unit);
    }

    // ---- graph scales ----

    [Fact]
    public void AScaleTakesTheUnitThatSuitsItsCeiling()
    {
        RateScale s = RateUnits.Scale(40 * Mbps, RateFamily.Bits);     // 46,000 kbps with headroom: 50 Mbps
        Assert.Equal(50, s.Value);
        Assert.Equal("Mbps", s.Unit);
        Assert.Equal("megabits a second", s.Words);
        Assert.Equal(Mbps, s.Divisor);
        Assert.Equal(50 * Mbps, s.Max);
        Assert.Equal("max 50 Mbps", s.Label);

        // the ceiling written by FormatScale, as every graph scale is
        Assert.Equal("max 2.0 Mbps", RateUnits.Scale(900 * Kbps, RateFamily.Bits).Label);   // never "max 2,000 kbps"
        Assert.Equal("max 500 kbps", RateUnits.Scale(400 * Kbps, RateFamily.Bits).Label);
        Assert.Equal("max 2.0 GB/s", RateUnits.Scale(1.5e9, RateFamily.Bytes).Label);
    }

    [Fact]
    public void AScaleWithNoPeakIsOneOfTheSmallestUnit()
    {
        foreach (double peak in new[] { 0.0, -5.0, double.NaN, double.PositiveInfinity })
        {
            RateScale s = RateUnits.Scale(peak, RateFamily.Bits);
            Assert.Equal("max 1.0 kbps", s.Label);
            Assert.Equal(Kbps, s.Max);
        }
    }

    /// <summary>A figure's stepping, started on one reading, at the level that reading picks.</summary>
    private static AutoRateUnit Started(double bytesPerSec, int level)
    {
        var a = new AutoRateUnit(RateFamily.Bits);
        Assert.Equal(level, a.Read(bytesPerSec));
        return a;
    }
}
