// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>Outages and connection quality in the CSV and Copy as text.</summary>
public sealed class QualityExportTests : IDisposable
{
    // ten hours ahead of UTC all year, so the local days below do not depend on the test PC
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Test +10",
        TimeSpan.FromHours(10), "Test +10", "Test +10");
    private static readonly DateTime NowUtc = new(2026, 11, 20, 5, 0, 0, DateTimeKind.Utc);    // 3 pm on 20 Nov, local
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public QualityExportTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    private static long Utc(int month, int day, int hour, int minute, int second = 0) =>
        new DateTime(2026, month, day, hour, minute, second, DateTimeKind.Utc).Ticks;

    private static Dictionary<string, double[]> Days() => new()
    {
        ["2026-11-20"] = [10e9, 2e9, 1e9, 0.5e9, 3, 7, 3600, 2300, 100, 104],
        ["2026-11-19"] = [1e9, 0, 0, 0, 0, 0, 0],                               // no probes
        ["2026-11-18"] = [0, 0, 0, 0, 0, 0, 0, 0, 0, 50],                       // nothing answered
        ["2026-09-01"] = [1, 1, 0, 0, 0, 0, 0, 100, 10, 10],                    // older than the outages kept
        ["not a day"] = [1, 1, 1, 1, 1, 1, 1],
    };

    private static List<Outage> Outages() =>
    [
        new(Utc(11, 20, 4, 5), Utc(11, 20, 4, 27), "internet"),                // 14:05 to 14:27 local
        new(Utc(11, 19, 13, 50), Utc(11, 19, 14, 10), "local network"),         // 23:50 to 00:10 local, over midnight
        new(Utc(10, 10, 0, 0), Utc(10, 10, 0, 1, 30), "internet"),              // 41 days ago
    ];

    [Fact]
    public void ADaysLatencyAndLoss()
    {
        Assert.Equal(23, QualityExport.AverageLatency(Days()["2026-11-20"]));
        Assert.Equal(400.0 / 104, QualityExport.LossPercent(Days()["2026-11-20"])!.Value, 9);
        Assert.Null(QualityExport.AverageLatency(Days()["2026-11-18"]));        // none answered
        Assert.Equal(100, QualityExport.LossPercent(Days()["2026-11-18"]));
        Assert.Null(QualityExport.AverageLatency(Days()["2026-11-19"]));        // none sent
        Assert.Null(QualityExport.LossPercent(Days()["2026-11-19"]));
        Assert.Null(QualityExport.LossPercent(null));
    }

    [Fact]
    public void TheCalendarsLastDayIsADayLikeAnyOther()
    {
        var last = new DateTime(9999, 12, 31);
        Assert.Equal((0, 0.0), QualityExport.OutagesOn(Outages(), last, Zone));
        Assert.Equal((1, 60.0),
            QualityExport.OutagesOn([new(last.AddHours(2).Ticks, last.AddHours(2).AddMinutes(1).Ticks, "internet")], last, Zone));
        var days = new Dictionary<string, double[]> { ["9999-12-31"] = [1, 1, 0, 0, 0, 0, 0, 100, 10, 10] };
        Assert.EndsWith("9999-12-31,1,1,10,0,0\r\n",
            QualityExport.DailyCsv(days, Outages(), relayColumns: false, new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc), Zone),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AnOutageOverMidnightIsSplitBetweenItsDays()
    {
        Assert.Equal((2, 32 * 60.0), QualityExport.OutagesOn(Outages(), new DateTime(2026, 11, 20, 9, 0, 0), Zone));
        Assert.Equal((1, 10 * 60.0), QualityExport.OutagesOn(Outages(), new DateTime(2026, 11, 19), Zone));
        Assert.Equal((0, 0.0), QualityExport.OutagesOn(Outages(), new DateTime(2026, 11, 18), Zone));
        // one that ends as the day starts is not in it; one of no length is in the day it happened, once
        List<Outage> edge = [new(Utc(11, 17, 14, 0) - 6_000_000_000, Utc(11, 17, 14, 0), "internet"),
            new(Utc(11, 18, 14, 0), Utc(11, 18, 14, 0), "internet")];
        Assert.Equal((0, 0.0), QualityExport.OutagesOn(edge, new DateTime(2026, 11, 18), Zone));
        Assert.Equal((1, 0.0), QualityExport.OutagesOn(edge, new DateTime(2026, 11, 19), Zone));
        Assert.Equal((0, 0.0), QualityExport.OutagesOn(edge, new DateTime(2026, 11, 20), Zone));
    }

    [Fact]
    public void ChappaaiDailyFileGainsTheQualityColumnsAfterItsOwn()
    {
        string csv = QualityExport.DailyCsv(Days(), Outages(), true, NowUtc, Zone);
        Assert.Equal(
            "date,pc_download_bytes,pc_upload_bytes,tor_in_bytes,tor_out_bytes,most_clients,most_relays,average_latency_ms,"
                + "loss_percent,outage_minutes\r\n" +
            "2026-09-01,1,1,0,0,0,0,10,0,\r\n" +
            "2026-11-18,0,0,0,0,0,0,,100,0\r\n" +
            "2026-11-19,1000000000,0,0,0,0,0,,,\r\n" +
            "2026-11-20,10000000000,2000000000,1000000000,500000000,3,7,23,3.85,32\r\n", csv);
    }

    [Fact]
    public void MalpsDailyFileHasNoRelayColumns()
    {
        string csv = QualityExport.DailyCsv(Days(), Outages(), false, NowUtc, Zone);
        Assert.Equal(
            "date,pc_download_bytes,pc_upload_bytes,average_latency_ms,loss_percent,outage_minutes\r\n" +
            "2026-09-01,1,1,10,0,\r\n" +
            "2026-11-18,0,0,,100,0\r\n" +
            "2026-11-19,1000000000,0,,,\r\n" +
            "2026-11-20,10000000000,2000000000,23,3.85,32\r\n", csv);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");      // a comma for the decimal point changes nothing
        Assert.Equal(csv, QualityExport.DailyCsv(Days(), Outages(), false, NowUtc, Zone));
    }

    [Fact]
    public void TheOutageFileListsEveryOutageKept()
    {
        Assert.Equal(
            "start_utc,start_local,end_utc,end_local,minutes,kind\r\n" +
            "2026-10-10T00:00:00Z,2026-10-10 10:00:00,2026-10-10T00:01:30Z,2026-10-10 10:01:30,1.5,internet\r\n" +
            "2026-11-19T13:50:00Z,2026-11-19 23:50:00,2026-11-19T14:10:00Z,2026-11-20 00:10:00,20,router\r\n" +
            "2026-11-20T04:05:00Z,2026-11-20 14:05:00,2026-11-20T04:27:00Z,2026-11-20 14:27:00,22,internet\r\n",
            QualityExport.OutagesCsv(Outages(), Zone));
        Assert.Equal("start_utc,start_local,end_utc,end_local,minutes,kind\r\n", QualityExport.OutagesCsv([], Zone));
    }

    [Fact]
    public void AnOutageThatGoesOnHasNoEnd()
    {
        string[] rows = QualityExport.OutagesCsv(Outages(), Zone, newestGoesOn: true).Split("\r\n");
        Assert.Equal("2026-11-19T13:50:00Z,2026-11-19 23:50:00,2026-11-19T14:10:00Z,2026-11-20 00:10:00,20,router", rows[2]);
        Assert.Equal("2026-11-20T04:05:00Z,2026-11-20 14:05:00,,,22,internet", rows[3]);
        Assert.EndsWith(",kind\r\n", QualityExport.OutagesCsv([], Zone, newestGoesOn: true), StringComparison.Ordinal);
    }

    [Fact]
    public void NothingInAnOutageCellCanBeReadAsAFormula()
    {
        string row = QualityExport.OutagesCsv([new(Utc(11, 20, 4, 5), Utc(11, 20, 4, 6), "=cmd|' /C calc'!A0,x")], Zone).Split("\r\n")[1];
        Assert.EndsWith(",1,cmd C calcAx", row, StringComparison.Ordinal);       // letters of either case and spaces only
    }

    [Fact]
    public void CapitalsInAKindAreKeptAsThePowerShellKeepsThem()
    {
        string row = QualityExport.OutagesCsv([new(Utc(11, 20, 4, 5), Utc(11, 20, 4, 6), "Internet")], Zone).Split("\r\n")[1];
        Assert.EndsWith(",1,Internet", row, StringComparison.Ordinal);
    }

    [Fact]
    public void ADayKeyThatIsNotARealDateDoesNotStopTheExport()
    {
        var days = new Dictionary<string, double[]>
        {
            ["2026-11-20"] = [1, 2, 0, 0, 0, 0, 0, 100, 10, 10],
            // the form of a day, but no such day: written, as Export-HistoryCsv writes it
            ["2026-02-30"] = [3, 4, 0, 0, 0, 0, 0, 100, 10, 10],
            ["2026-11-19\n"] = [5, 6, 0, 0, 0, 0],                                // a line end after it
            ["٢٠٢٦-١١-١٨"] = [7, 8, 0, 0, 0, 0],   // other digits
        };
        Assert.Equal(
            "date,pc_download_bytes,pc_upload_bytes,average_latency_ms,loss_percent,outage_minutes\r\n" +
            "2026-02-30,3,4,10,0,\r\n" +
            "2026-11-20,1,2,10,0,32\r\n",
            QualityExport.DailyCsv(days, Outages(), false, NowUtc, Zone));
    }

    [Fact]
    public void MalpsFileNeedsOnlyTheSlotsItWrites()
    {
        var days = new Dictionary<string, double[]>
        {
            ["2026-11-19"] = [5e9, 1e9, 0, 0],                                    // four slots, as a network's days are
            ["2026-11-20"] = [1, 2],
            ["2026-11-18"] = [9],                                                 // too short for either
        };
        Assert.Equal(
            "date,pc_download_bytes,pc_upload_bytes,average_latency_ms,loss_percent,outage_minutes\r\n" +
            "2026-11-19,5000000000,1000000000,,,\r\n" +
            "2026-11-20,1,2,,,\r\n",
            QualityExport.DailyCsv(days, Outages(), false, NowUtc, Zone));
        // Chappa'ai's needs the relay's six
        Assert.Equal(QualityExport.ChappaaiDailyHeader + "\r\n", QualityExport.DailyCsv(days, Outages(), true, NowUtc, Zone));
    }

    [Fact]
    public void TheLast30DaysAreOneWindowOfLocalDaysForOutagesAndQualityAlike()
    {
        // now is 3 pm on 20 Nov local; the window starts at local midnight on 22 Oct (14:00 UTC on 21 Oct)
        Assert.Equal(new DateTime(2026, 10, 21, 14, 0, 0, DateTimeKind.Utc), QualityExport.WindowStartUtc(NowUtc, Zone));
        var days = new Dictionary<string, double[]>
        {
            ["2026-10-21"] = [0, 0, 0, 0, 0, 0, 0, 0, 0, 100],                    // outside: not measured in the window
            ["2026-10-22"] = [0, 0, 0, 0, 0, 0, 0, 1000, 100, 100],
        };
        List<Outage> outages =
        [
            // 6 pm on 21 Oct local: inside 720 hours, outside the 30 days
            new(Utc(10, 21, 8, 0), Utc(10, 21, 8, 10), "internet"),
            new(Utc(10, 21, 13, 50), Utc(10, 21, 14, 10), "local network"),        // over the window's start: its 10 minutes inside count
        ];
        Assert.Equal("Connection quality over the last 30 days, measured from this PC: 1 outage, 10 min in all; " +
                     "1 at the router (it did not answer); it lasted 20 min, from 23:50 on Wed 21 Oct. " +
                     "Internet latency averaged 10 ms with 0.0% loss on the 1 day measured.",
            QualityExport.ProviderSummary(days, outages, NowUtc, Zone));
        Assert.Equal(["Wed 21 Oct 23:50 to Thu 22 Oct 00:10 (20 min): the router did not answer"],
            QualityExport.OutageLines(outages, NowUtc, Zone));
    }

    [Theory]
    [InlineData("local network", "router")]
    [InlineData("internet", "internet")]
    [InlineData("not connected", "not connected")]
    [InlineData("other", "other")]
    [InlineData(null, "")]
    public void Kinds(string? stored, string written) => Assert.Equal(written, QualityExport.Kind(stored));

    [Theory]
    [InlineData(59, "under 1 min")]
    [InlineData(60, "1 min")]
    [InlineData(3599, "59 min")]
    [InlineData(3600, "1 h")]
    [InlineData((2 * 3600) + (5 * 60) + 40, "2 h 5 min")]
    [InlineData(1500 * 3600, "1,500 h")]
    public void ALengthInWords(double seconds, string words) => Assert.Equal(words, QualityExport.Length(seconds));

    [Fact]
    public void TimeWithoutANetworkIsInTheOutageListAndInNoTotalAndNoTextForAProvider()
    {
        List<Outage> outages = [.. Outages(), new(Utc(11, 20, 0, 0), Utc(11, 20, 2, 0), QualityExport.NotConnected)];
        var day = new DateTime(2026, 11, 20);
        Assert.Equal(QualityExport.OutagesOn(Outages(), day, Zone), QualityExport.OutagesOn(outages, day, Zone));
        Assert.Equal(QualityExport.DayText(Outages(), day, Zone), QualityExport.DayText(outages, day, Zone));
        Assert.Equal(QualityExport.DailyCsv(Days(), Outages(), false, NowUtc, Zone), QualityExport.DailyCsv(Days(), outages, false, NowUtc, Zone));
        Assert.Equal(QualityExport.OutageLines(Outages(), NowUtc, Zone), QualityExport.OutageLines(outages, NowUtc, Zone));
        Assert.Equal(QualityExport.ProviderSummary(Days(), Outages(), NowUtc, Zone), QualityExport.ProviderSummary(Days(), outages, NowUtc, Zone));
        Assert.Contains(",120,not connected\r\n", QualityExport.OutagesCsv(outages, Zone), StringComparison.Ordinal);
    }

    [Fact]
    public void WithWindowsMarksTheFilesAreTablesWhereACommaIsTheDecimalMark()
    {
        CsvFormat german = new(";", ",");
        Assert.Equal(
            "date;pc_download_bytes;pc_upload_bytes;average_latency_ms;loss_percent;outage_minutes\r\n" +
            "2026-09-01;1;1;10;0;\r\n" +
            "2026-11-18;0;0;;100;0\r\n" +
            "2026-11-19;1000000000;0;;;\r\n" +
            "2026-11-20;10000000000;2000000000;23;3,85;32\r\n", QualityExport.DailyCsv(Days(), Outages(), false, NowUtc, Zone, german));
        string[] rows = QualityExport.OutagesCsv(Outages(), Zone, format: german).Split("\r\n");
        Assert.Equal("start_utc;start_local;end_utc;end_local;minutes;kind", rows[0]);
        Assert.Equal("2026-10-10T00:00:00Z;2026-10-10 10:00:00;2026-10-10T00:01:30Z;2026-10-10 10:01:30;1,5;internet", rows[1]);
    }

    [Theory]
    [InlineData(",", ".", ",")]
    [InlineData(";", ",", ";")]
    [InlineData("; ", ",", ";")]
    [InlineData("\t", ",", "\t")]
    [InlineData(",", ",", ";")]     // both the same: no table at all
    [InlineData("--", ".", ";")]
    [InlineData("", ".", ";")]
    public void WindowsMarksAreTakenAsTheyAreSetIfTheyMakeATable(string list, string mark, string separator)
    {
        var set = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        set.TextInfo.ListSeparator = list;
        set.NumberFormat.NumberDecimalSeparator = mark;
        CultureInfo.CurrentCulture = set;
        Assert.Equal(new CsvFormat(separator, mark), CsvFormat.Windows());
    }

    [Fact]
    public void ADaysRowInCopyAsTextGainsItsOutages()
    {
        Assert.Equal("2 outages, 32 min in all", QualityExport.DayText(Outages(), new DateTime(2026, 11, 20), Zone));
        Assert.Equal("1 outage, 10 min", QualityExport.DayText(Outages(), new DateTime(2026, 11, 19), Zone));
        Assert.Equal("", QualityExport.DayText(Outages(), new DateTime(2026, 11, 18), Zone));
        Assert.Equal("1 outage, under 1 min",
            QualityExport.DayText([new(Utc(11, 20, 4, 5), Utc(11, 20, 4, 5, 59), "internet")], new DateTime(2026, 11, 20), Zone));
        Assert.Equal("1 outage, 2 min",
            QualityExport.DayText([new(Utc(11, 20, 4, 5), Utc(11, 20, 4, 7, 40), "internet")], new DateTime(2026, 11, 20), Zone));
    }

    [Fact]
    public void CopyAsTextListsTheOutagesOfTheLast30Days() =>
        Assert.Equal(
            [
                "Thu 19 Nov 23:50 to Fri 20 Nov 00:10 (20 min): the router did not answer",
                "Fri 20 Nov 14:05 to 14:27 (22 min): the internet did not answer",
            ],
            QualityExport.OutageLines(Outages(), NowUtc, Zone));

    [Fact]
    public void AParagraphForTheProvidersSupportLine() =>
        Assert.Equal(
            "Connection quality over the last 30 days, measured from this PC: 2 outages, 42 min in all; " +
            "1 on the internet side (the internet did not answer), 1 at the router (it did not answer); " +
            "the longest lasted 22 min, from 14:05 on Fri 20 Nov. " +
            "Internet latency averaged 23 ms with 35.1% loss over the 2 days measured; the worst day was Wed 18 Nov, "
                + "with no answer and 100.0% loss.",
            QualityExport.ProviderSummary(Days(), Outages(), NowUtc, Zone));

    [Fact]
    public void TheParagraphWithOneOutageOrNone()
    {
        var days = new Dictionary<string, double[]> { ["2026-11-20"] = [0, 0, 0, 0, 0, 0, 0, 1000, 100, 100] };
        Assert.Equal("Connection quality over the last 30 days, measured from this PC: no outages. Internet latency averaged 10 ms with "
            + "0.0% loss on the 1 day measured.",
            QualityExport.ProviderSummary(days, [], NowUtc, Zone));
        Assert.Equal("Connection quality over the last 30 days, measured from this PC: 1 outage, 22 min in all; " +
                     "1 on the internet side (the internet did not answer); it lasted 22 min, from 14:05 on Fri 20 Nov. " +
                     "Internet latency averaged 10 ms with 0.0% loss on the 1 day measured.",
            QualityExport.ProviderSummary(days, [Outages()[0]], NowUtc, Zone));
    }

    [Fact]
    public void TheParagraphWhenNothingAnswered()
    {
        var days = new Dictionary<string, double[]>
        {
            ["2026-11-20"] = [0, 0, 0, 0, 0, 0, 0, 0, 0, 30],
            ["2026-11-19"] = [0, 0, 0, 0, 0, 0, 0, 0, 0, 30]
        };
        Assert.Equal("Connection quality over the last 30 days, measured from this PC: no outages. No internet probe was answered (100% "
            + "loss) over the 2 days measured.",
            QualityExport.ProviderSummary(days, [], NowUtc, Zone));
    }

    [Fact]
    public void TheParagraphWhenQualityWasNotMeasured()
    {
        Assert.Equal("Connection quality was not measured in the last 30 days.",
            QualityExport.ProviderSummary(new Dictionary<string, double[]>(), [], NowUtc, Zone));
        Assert.Equal("Connection quality was not measured in the last 30 days.",
            QualityExport.ProviderSummary(Days(), [Outages()[2]], new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc), Zone));
    }

    [Fact]
    public void WhereMidnightDoesNotExistTheDayStartsAtTheFirstMomentThatDoes()
    {
        // clocks go forward an hour at midnight on 4 Oct: that day starts at 01:00 local (14:00 UTC the day before)
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 10, 4),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 3, 0, 0), 4, 5));
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test midnight", TimeSpan.FromHours(10), "Test midnight",
            "Test", "Test summer", [rule]);
        List<Outage> o = [new(Utc(10, 3, 13, 30), Utc(10, 3, 14, 30), "internet")];
        Assert.Equal((1, 30 * 60.0), QualityExport.OutagesOn(o, new DateTime(2026, 10, 4), zone));
        Assert.Equal((1, 30 * 60.0), QualityExport.OutagesOn(o, new DateTime(2026, 10, 3), zone));
    }
}
