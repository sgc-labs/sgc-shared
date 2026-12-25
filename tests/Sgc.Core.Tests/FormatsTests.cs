// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// Rates, amounts, counts and times in words and figures, as an Australian PC writes them. FormatCount groups thousands, and
/// FormatTotal shows three significant figures with no trailing zero.
/// </summary>
public sealed class FormatsTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public FormatsTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    [Fact]
    public void FormatCountUnknownIsAQuestionMark() => Assert.Equal("? clients", Formats.FormatCount(-1, "client", "clients"));

    [Fact]
    public void FormatCountSingular() => Assert.Equal("1 client", Formats.FormatCount(1, "client", "clients"));

    [Theory]
    [InlineData(0, "0 clients")]
    [InlineData(2, "2 clients")]
    [InlineData(999, "999 clients")]
    [InlineData(1000, "1,000 clients")]
    [InlineData(1234567, "1,234,567 clients")]
    public void FormatCountPluralGroupsThousands(int n, string expected) =>
        Assert.Equal(expected, Formats.FormatCount(n, "client", "clients"));

    [Fact]
    public void ConvertRateOneMegabyteASecondIs8Mbps() => Assert.Equal(8, Formats.ConvertRate(1e6, "Mbps"));

    [Fact]
    public void ConvertRateOneMegabyteASecondIs1MBS() => Assert.Equal(1, Formats.ConvertRate(1e6, "MB/s"));

    [Theory]
    [InlineData("KB/s", 1000)]
    [InlineData("kb/s", 1000)]       // PowerShell's -eq takes no notice of case
    [InlineData("mb/S", 1)]
    [InlineData("", 8)]
    [InlineData(null, 8)]
    [InlineData("anything else", 8)]
    public void ConvertRateUnits(string? unit, double expected) => Assert.Equal(expected, Formats.ConvertRate(1e6, unit));

    [Theory]
    [InlineData(3926, "0.004")]      // not 0.0
    [InlineData(1536, "0.002")]
    [InlineData(100, "<0.001")]
    [InlineData(0, "0.0")]
    [InlineData(2.5e6, "2.5")]
    [InlineData(-5000, "0.0")]       // not above zero: no minus sign on a zero
    [InlineData(1e5, "0.1")]
    public void FormatRateFineInMBS(double bytesPerSec, string expected) =>
        Assert.Equal(expected, Formats.FormatRateFine(bytesPerSec, "MB/s"));

    [Theory]
    [InlineData(1e6, "Mbps", "8.0")]
    [InlineData(12.5e6, "Mbps", "100")]
    [InlineData(0, "Mbps", "0.0")]
    [InlineData(1234.5e6, "MB/s", "1,235")]      // halves round away from zero
    [InlineData(0.25e6, "MB/s", "0.3")]
    [InlineData(99.95e6, "MB/s", "100.0")]       // under 100, so one decimal, which then rounds up
    [InlineData(2500, "KB/s", "2.5")]
    public void FormatRateNoDecimalsFrom100Up(double bytesPerSec, string unit, string expected) =>
        Assert.Equal(expected, Formats.FormatRate(bytesPerSec, unit));

    [Theory]
    [InlineData(1.5e9, "1.5 GB")]
    [InlineData(1e9, "1 GB")]
    [InlineData(12.9e9, "12.9 GB")]
    [InlineData(1.009e9, "1 GB")]                // digits that do not show are dropped
    [InlineData(0.3e9, "300 MB")]                // 15 significant digits first, so no 299
    [InlineData(1234.5e9, "1,234 GB")]
    [InlineData(940e6, "940 MB")]
    [InlineData(2.5e6, "2.5 MB")]
    [InlineData(999999999, "999 MB")]            // never "1,000 MB"
    [InlineData(1234567, "1.23 MB")]
    [InlineData(999, "0.99 KB")]
    [InlineData(500, "0.5 KB")]
    [InlineData(0, "0 KB")]
    [InlineData(double.NaN, "0 KB")]
    public void FormatTotalThreeFiguresNoTrailingZero(double bytes, string expected) => Assert.Equal(expected, Formats.FormatTotal(bytes));

    [Theory]
    [InlineData("st", 1, 21, 31)]
    [InlineData("nd", 2, 22)]
    [InlineData("rd", 3, 23)]
    [InlineData("th", 4, 10, 11, 12, 13, 14, 20, 24, 30)]
    public void ADayOfTheMonthHasItsEnding(string ending, params int[] days) =>
        Assert.All(days, d => Assert.Equal(d.ToString(CultureInfo.InvariantCulture) + ending, Formats.DayOfMonth(d)));

    [Theory]
    [InlineData(3600, "1 h")]
    [InlineData(7200, "2 h")]
    [InlineData(5400, "90 min")]
    [InlineData(60, "1 min")]
    [InlineData(90, "2 min")]                    // rounded up
    [InlineData(1, "1 min")]
    [InlineData(0, "0 min")]
    [InlineData(-30, "0 min")]
    [InlineData(3601, "61 min")]
    public void FormatMinutesWholeHoursOrMinutesRoundedUp(long seconds, string expected) =>
        Assert.Equal(expected, Formats.FormatMinutes(seconds));

    [Fact]
    public void NumbersFollowTheCurrentCulture()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal("2,5", Formats.FormatRate(2.5e6, "MB/s"));
        Assert.Equal("0,004", Formats.FormatRateFine(3926, "MB/s"));
        Assert.Equal("1.234 GB", Formats.FormatTotal(1234.5e9));
        Assert.Equal("4,62 MB", Formats.FormatTotal(4.62e6));
        Assert.Equal("<0.001", Formats.FormatRateFine(100, "MB/s"));     // fixed text in the PowerShell too
    }

    // a test gap the port review found: a negative that rounds to zero has no minus sign, as in PowerShell 5.1
    [Fact]
    public void ANegativeThatRoundsToZeroHasNoMinusSign()
    {
        Assert.Equal("0.0", Formats.FormatRate(-1, "KB/s"));
        Assert.Equal("0 KB", Formats.FormatTotal(-1));
    }
}
