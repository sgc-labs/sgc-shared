// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The chart by day: what each day looks like, says and is called, how the keyboard and the pointer go through the days,
/// and what it shows with nothing counted.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class DayChartTests
{
    private static readonly DateTime s_today = new(2026, 12, 23, 9, 30, 0);

    /// <summary>A month with every kind of day: the most on 14 Dec, nobody counted 15 Dec,
    /// a day of data without connections on 16 Dec.</summary>
    private static List<DayCount> Month()
    {
        List<DayCount> days = [];
        for (int back = 29; back >= 0; back--)
        {
            DateTime day = s_today.Date.AddDays(-back);
            if (day.Day == 15 && day.Month == 12) { continue; }
            long connections = day is { Day: 14, Month: 12 } ? 120
                : day is { Day: 16, Month: 12 } ? 0
                : back == 0 ? 8
                : 20 + (back * 37 % 70);
            days.Add(new DayCount(day.AddHours(7), connections, back == 0 ? 1.2e9 : 3.52e8 + (connections * 2e7)));
        }
        return days;
    }

    private static DayChart Chart(IEnumerable<DayCount> days)
    {
        DayChart chart = new();
        chart.Show(days, s_today);
        return chart;
    }

    private static string Words(DayChart chart, string name) => ((TextBlock)chart.Template.FindName(name, chart)).Text;

    private static ListBox List(DayChart chart) => (ListBox)chart.Template.FindName("AList", chart);

    private static void InEnglish(Action test) => Sta.Run(() =>
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");
        try { test(); } finally { CultureInfo.CurrentCulture = before; }
    });

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(7, 8)]
    [InlineData(11, 15)]
    [InlineData(15, 15)]
    [InlineData(16, 20)]
    [InlineData(61, 80)]
    [InlineData(90, 100)]
    [InlineData(100, 100)]
    [InlineData(101, 150)]
    [InlineData(1284, 1500)]
    public void TheScaleEndsOnTheNextRoundNumber(double most, double top) => Assert.Equal(top, DayChart.Top(most));

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void EverySetAndScaleShowsTheMonth(int text) => InEnglish(() =>
    {
        using IDisposable size = TextScale.Force(text);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            DayChart chart = Chart(Month());
            chart.Margin = new Thickness(28);
            using PartSheet sheet = new(chart, mode, 560);
            foreach (double scale in PartSheet.Scales)
            {
                Looks.Pixels pixels = sheet.Draw($"days-text{text}", scale);
                Assert.Empty(sheet.WeakWords("Brand.Window"));
                Assert.True(Looks.Ratio(sheet.Colour("Brand.ChartUse"), sheet.Colour("Brand.Window")) >= 3,
                    $"{mode}: the bars do not stand out");
                Assert.True(pixels.Count(sheet.Colour("Brand.ChartUse")) > 4000 * scale, $"{mode}, {scale}: the bars are not there");
                foreach (TextBlock words in PartSheet.Every(chart).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0))
                {
                    Rect at = sheet.Place(words);
                    Assert.True(at.Left >= 27.5 && at.Right <= 532.5, $"{mode}, {scale}: '{words.Text}' leaves its place ({at})");
                }
            }
        }
    });

    [Fact]
    public void TheWordsAroundTheBarsSayTheMonth() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        Assert.Equal("Last 30 days", Words(chart, "AHeading"));
        Assert.Same(chart.FindResource("Brand.Style.Text.Section"), Assert.IsType<SaidText>(chart.Template.FindName("AHeading", chart)).Style);
        Assert.Equal("0–150", Words(chart, "AConnectionsTop"));
        Assert.DoesNotContain("0–150", Looks.ControlView(sheet.Window).Select(p => p.GetName()));   // a screen reader has each day in words
        Assert.Equal("0–3 GB", Words(chart, "ADataTop"));
        Assert.Equal("24 Nov", Words(chart, "AFrom"));
        Assert.Equal("Today", Words(chart, "ATo"));
        Assert.Equal("Today so far, 8 connections, 1.2 GB data used", Words(chart, "ADay"));
        Assert.Equal("15 Dec, nothing counted", chart.Says(21));
        Assert.Equal("14 Dec, 120 connections, 2.75 GB data used", chart.Says(20));

        chart.Show([new DayCount(s_today, 1, 5e6)], s_today);
        Assert.Equal("Day by day", Words(chart, "AHeading"));
        Assert.Equal("Today", Words(chart, "AFrom"));
        Assert.Equal(string.Empty, Words(chart, "ATo"));
        Assert.StartsWith("Today so far, 1 connection, ", Words(chart, "ADay"), StringComparison.Ordinal);
    });

    [Fact]
    public void AReaderFindsOneListOfDaysEachNamedByItsWords() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        List<AutomationPeer> heard = Looks.ControlView(sheet.Window);
        AutomationPeer list = Assert.Single(heard, p => p.GetAutomationControlType() == AutomationControlType.List);
        Assert.Equal("Connections by day", list.GetName());
        Assert.Equal("Most on 14 Dec, 120 connections.", list.GetHelpText());
        List<AutomationPeer> days = [.. heard.Where(p => p.GetAutomationControlType() == AutomationControlType.ListItem)];
        Assert.Equal(Enumerable.Range(0, 30).Select(chart.Says), days.Select(p => p.GetName()));
        Assert.Equal(AutomationHeadingLevel.Level2, Assert.Single(heard, p => p.GetName() == "Last 30 days").GetHeadingLevel());

        chart.Show([new DayCount(s_today.AddDays(-1), 3, 10), new DayCount(s_today, 9, 10)], s_today);
        Assert.Equal("Most today, 9 connections.", list.GetHelpText());
    });

    [Fact]
    public void TheKeyboardStopsOnceAndGoesThroughTheDays() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        ListBox list = List(chart);
        Assert.Equal([(IInputElement)list.Items[29]], Looks.TabStops(sheet.Window));
        FrameworkElement ring = (FrameworkElement)chart.Template.FindName("AFocus", chart);

        void Goes(Key key, int to)
        {
            Assert.True(Looks.Press(sheet.Window, key), $"{key} was left to the window");
            Assert.Equal(to, list.SelectedIndex);
            Assert.Same(list.Items[to], Looks.Focused(sheet.Window));
            Assert.Equal(chart.Says(to), Words(chart, "ADay"));
            Assert.Equal(1, list.Items.Cast<ListBoxItem>().Count(i => i.IsTabStop));
            Assert.True(((ListBoxItem)list.Items[to]).IsTabStop);
        }

        Goes(Key.Right, 29);
        Goes(Key.Left, 28);
        Goes(Key.PageUp, 21);
        Goes(Key.Up, 21);
        Goes(Key.Down, 21);
        Goes(Key.PageDown, 28);
        Goes(Key.PageDown, 29);
        Goes(Key.Home, 0);
        Goes(Key.Left, 0);
        Goes(Key.PageUp, 0);
        Goes(Key.Right, 1);
        Goes(Key.End, 29);
        Assert.Equal(Visibility.Visible, ring.Visibility);
        Goes(Key.PageUp, 22);
        _ = sheet.Draw("days-keyboard", 1);
    });

    [Fact]
    public void AChosenDayStaysChosenWhenTheCountsChangeAndTodayFollowsTheDate() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        ListBox list = List(chart);
        list.SelectedIndex = 20;
        chart.Show(Month(), s_today.AddDays(1));
        Assert.Equal(19, list.SelectedIndex);   // the same date, one place further back
        Assert.StartsWith("14 Dec, ", Words(chart, "ADay"), StringComparison.Ordinal);

        list.SelectedIndex = 29;
        chart.Show([.. Month(), new DayCount(s_today.AddDays(2), 5, 1e6)], s_today.AddDays(2));
        Assert.Equal(29, list.SelectedIndex);
        Assert.StartsWith("Today so far, 5 connections", Words(chart, "ADay"), StringComparison.Ordinal);

        list.SelectedIndex = 0;
        chart.Show(Month(), s_today.AddDays(9));   // that day has left the chart
        Assert.Equal(29, list.SelectedIndex);
    });

    [Fact]
    public void ThePointerSaysItsDayAndLeavingGivesTheChosenOneBack() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        DayBars bars = PartSheet.Inside<DayBars>(chart, "AConnections"), data = PartSheet.Inside<DayBars>(chart, "AData");
        double slot = List(chart).ActualWidth / DayChart.Slots;
        Assert.Equal(-1, bars.Marked);
        chart.Point(slot * 20.5);
        Assert.Equal(chart.Says(20), Words(chart, "ADay"));
        Assert.Equal((20, 20), (bars.Marked, data.Marked));
        _ = sheet.Draw("days-pointed", 1);
        chart.Point(-1);
        Assert.Equal(chart.Says(29), Words(chart, "ADay"));
        Assert.Equal(-1, bars.Marked);

        chart.Show([new DayCount(s_today.AddDays(-1), 3, 10), new DayCount(s_today, 9, 10)], s_today);
        chart.Point(slot * 12.5);   // where there is no day yet
        Assert.Equal(chart.Says(1), Words(chart, "ADay"));
    });

    [Fact]
    public void ADayTheKeyboardIsPutOnIsTheOneSaid() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        ListBox list = List(chart);
        double slot = list.ActualWidth / DayChart.Slots;
        chart.Pointer(new Point(slot * 20.5, 40), slot * 20.5);
        Assert.True(((ListBoxItem)list.Items[12]).Focus());   // as a screen reader does
        Assert.Equal(12, list.SelectedIndex);
        Assert.Equal(chart.Says(12), Words(chart, "ADay"));
        Assert.Equal([(IInputElement)list.Items[12]], Looks.TabStops(sheet.Window));
        Assert.True(Looks.Press(sheet.Window, Key.Right));
        Assert.Equal(chart.Says(13), Words(chart, "ADay"));
    });

    /// <summary>WPF tells of the mouse again each time the window is laid out, also when it lies still.</summary>
    [Fact]
    public void AMouseLyingStillDoesNotTakeTheDayFromTheKeyboard() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        double slot = List(chart).ActualWidth / DayChart.Slots;
        Point rest = new(slot * 20.5, 40);
        chart.Pointer(rest, rest.X);
        Assert.Equal(chart.Says(20), Words(chart, "ADay"));
        _ = ((ListBoxItem)List(chart).Items[29]).Focus();
        Assert.True(Looks.Press(sheet.Window, Key.Left));
        chart.Pointer(rest, rest.X);
        Assert.Equal(chart.Says(28), Words(chart, "ADay"));
        chart.Pointer(new Point(slot * 21.5, 40), slot * 21.5);
        Assert.Equal(chart.Says(21), Words(chart, "ADay"));
        chart.Pointer(null, -1);
        chart.Pointer(new Point(slot * 21.5, 40), slot * 21.5);   // back in the same place after leaving
        Assert.Equal(chart.Says(21), Words(chart, "ADay"));
    });

    [Fact]
    public void ADayIsAlwaysChosenSoTheKeyboardHasAPlaceToStop() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        ListBox list = List(chart);
        list.SelectedIndex = -1;   // what Ctrl with a click or the space bar does
        Assert.Equal(29, list.SelectedIndex);
        list.SelectedIndex = 20;
        list.SelectedIndex = -1;
        Assert.Equal(20, list.SelectedIndex);
        Assert.Equal(chart.Says(20), Words(chart, "ADay"));
        Assert.Equal([(IInputElement)list.Items[20]], Looks.TabStops(sheet.Window));
    });

    [Fact]
    public void TheKeyboardStaysInTheChartWhenANewDayComes() => InEnglish(() =>
    {
        DayChart chart = Chart([new DayCount(s_today, 9, 10)]);
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        ListBox list = List(chart);
        _ = ((ListBoxItem)list.Items[0]).Focus();
        chart.Show([new DayCount(s_today, 9, 10), new DayCount(s_today.AddDays(1), 2, 10)], s_today.AddDays(1));
        Assert.Equal(2, list.Items.Count);
        Assert.Same(list.Items[1], Looks.Focused(sheet.Window));   // on today, as before
    });

    [Fact]
    public void TheKeyboardGoesOnWhenNoDayIsLeft() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        Button after = new() { Content = "Close" };
        using PartSheet sheet = new(new StackPanel { Children = { chart, after } }, BrandMode.Light, 560);
        _ = ((ListBoxItem)List(chart).Items[29]).Focus();
        chart.Show([], s_today);
        Assert.Same(after, Looks.Focused(sheet.Window));
        chart.Show(Month(), s_today);
        Assert.Same(after, Looks.Focused(sheet.Window));   // days that come take nothing
    });

    [Fact]
    public void AVeryNarrowChartIsStillDrawn() => InEnglish(() =>
    {
        foreach (double scale in PartSheet.Scales)
        {
            for (double width = 40; width <= 130; width += 5)
            {
                DayChart chart = Chart(Month());
                using PartSheet sheet = new(chart, BrandMode.Light, width);
                _ = sheet.Draw("chart-narrow", scale);
            }
        }
    });

    [Fact]
    public void TheListTellsTheChartWhereTheMouseIs() => InEnglish(() =>
    {
        DayChart chart = Chart(Month());
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        ListBox list = List(chart);
        double slot = list.ActualWidth / DayChart.Slots;
        chart.Pointer(new Point(slot * 20.5, 40), slot * 20.5);
        Assert.Equal(chart.Says(20), Words(chart, "ADay"));
        list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
        Assert.Equal(chart.Says(29), Words(chart, "ADay"));
        MouseEventArgs move = new(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseMoveEvent };
        double x = move.GetPosition(list).X;   // wherever the real mouse is: the chart must hear of that place
        int at = x < 0 ? -1 : (int)(x / list.ActualWidth * DayChart.Slots);
        list.RaiseEvent(move);
        Assert.Equal(chart.Says(at is >= 0 and < 30 ? at : 29), Words(chart, "ADay"));
    });

    [Fact]
    public void TwoCountsOfOneDayAreAddedTogether() => InEnglish(() =>
    {
        DayChart chart = Chart([new DayCount(s_today.Date.AddHours(2), 3, 1e9), new DayCount(s_today, 5, 2e9)]);
        Assert.Equal(new DayCount(s_today.Date, 8, 3e9), Assert.Single(chart.Days));
    });

    [Fact]
    public void AFullDayANothingDayAnUncountedDayAndTodayLookDifferent() => InEnglish(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            DayChart chart = Chart([new DayCount(s_today.AddDays(-3), 100, 1e9), new DayCount(s_today.AddDays(-1), 0, 1e9),
                new DayCount(s_today, 100, 1e9)]);
            using PartSheet sheet = new(chart, mode, 600);   // 20 to a day
            Looks.Pixels pixels = sheet.Draw("days-kinds", 1);
            Rect at = sheet.Place(PartSheet.Inside<DayBars>(chart, "AConnections"));
            Color bar = sheet.Colour("Brand.ChartUse");
            Color Dot(int day, double fromFoot) => pixels.At((int)(at.Left + (day * 20.0) + 10), (int)(at.Bottom - fromFoot));
            Assert.Equal(bar, Dot(0, 20));
            Assert.NotEqual(bar, Dot(1, 20));
            Assert.NotEqual(bar, Dot(1, 2.5));   // nobody counted: a gap
            Assert.NotEqual(bar, Dot(2, 20));
            Assert.Equal(bar, Dot(2, 2.5));   // counted, none: a thin line
            Assert.NotEqual(bar, Dot(3, 20));   // still counting: only an outline
            int outline = Enumerable.Range((int)at.Left + 60, 20)
                .Count(x => Looks.Ratio(pixels.At(x, (int)at.Bottom - 20), sheet.Colour("Brand.Window")) > 1.5);
            Assert.InRange(outline, 2, 6);
        }
    });

    [Fact]
    public void WithNothingCountedItSaysSoAndNothingCanBeReached() => InEnglish(() =>
    {
        DayChart chart = Chart([new DayCount(s_today, 0, 0), new DayCount(s_today.AddDays(-30), 9, 9),
            new DayCount(s_today.AddDays(1), 9, 9)]);
        using PartSheet sheet = new(chart, BrandMode.Light, 560);
        _ = sheet.Draw("days-nothing", 1);
        Assert.Empty(chart.Days);
        Assert.Equal("Nothing counted yet.", Assert.Single(Looks.ControlView(sheet.Window), p => p.GetName().Length > 0).GetName());
        Assert.Empty(Looks.TabStops(sheet.Window).OfType<ListBoxItem>());
        chart.Show([new DayCount(s_today, 2, 1e6)], s_today);
        Looks.Settle(sheet.Window);
        Assert.DoesNotContain(Looks.ControlView(sheet.Window), p => p.GetName() == "Nothing counted yet.");
    });

    [Fact]
    public void TheKeyboardBringsTheWholeChartIntoViewAtTheLargestText() => InEnglish(() =>
    {
        using IDisposable size = TextScale.Force(225);
        DayChart chart = Chart(Month());
        ScrollViewer viewer = new()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Height = 480,
            Content = new StackPanel { Children = { new Border { Height = 700 }, chart, new Border { Height = 700 } } }
        };
        using PartSheet sheet = new(viewer, BrandMode.Light, 560);
        Assert.True(chart.ActualHeight <= 480, $"the chart is {chart.ActualHeight} high");
        ((ListBoxItem)List(chart).Items[29]).BringIntoView();
        Looks.Settle(sheet.Window);
        Rect seen = Looks.Viewport(viewer), at = Looks.Placed(chart, viewer);
        Assert.True(at.Top >= seen.Top - 0.5 && at.Bottom <= seen.Bottom + 0.5, $"{at} in {seen}");
    });
}
