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

/// <summary>The chart of data both ways: its bars, its scale and the latency under them, what it says,
/// and how the keyboard, the pointer and a screen reader go through it.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class TrafficChartTests
{
    private const double Wide = 420;
    private static readonly DateTime s_today = new(2026, 12, 24), s_night = new(2026, 12, 23, 10, 45, 0);
    private static readonly string[] s_colours = ["Brand.ChartUse", "Brand.ChartSecond"];
    private static readonly int[] s_slots = [10, 40, 101, 180];

    /// <summary>30 days up to a date: nobody counted 15 Dec, and nothing went up on 16 Dec.</summary>
    private static TrafficSpan Days(int count = 30, DateTime? last = null, double up = 0.1)
    {
        DateTime end = last ?? s_today;
        TrafficTime Day(int back)
        {
            DateTime day = end.AddDays(-back);
            bool none = day is { Month: 12, Day: 15 };
            double down = 1e9 * (1 + (day.Day * 7 % 6));
            return new TrafficTime(day, $"{day:d MMM}, {(none ? "nothing" : $"{down / 1e9:0} GB")}")
            {
                More = none ? "" : "Internet 14 ms",
                Count = none ? null : new TrafficCount(down, day is { Month: 12, Day: 16 } ? 0 : down * up),
            };
        }
        return new TrafficSpan("Data by day", 30, 7, "a day", [.. Enumerable.Range(0, count).Select(i => Day(count - 1 - i))])
        {
            AtRest = "Busiest on 23 Dec", MoreAtRest = "Internet 12 ms",
            Ends = (count == 30 ? "25 Nov" : "Today", count == 30 ? "10 Dec" : "", count == 30 ? "Today" : ""), LastIsCounting = true,
        };
    }

    /// <summary>24 hours of five minutes: the PC was off for the slots 160 to 220, and nothing answered from 100 to 102.</summary>
    private static TrafficSpan Hours(int later = 0, bool measured = true)
    {
        TrafficTime Five(int i)
        {
            DateTime at = s_night.AddMinutes(5.0 * i);
            bool off = i is >= 160 and < 220, silent = i is >= 100 and < 103;
            return new TrafficTime(at, $"{at:HH:mm}, {(off ? "nothing" : "some")}")
            {
                Count = off ? null : new TrafficCount(1e6 * (5 + (i * 13 % 40)), 4e6),
                Latency = off || !measured ? null : new TrafficLatency(silent ? null : 10 + (i % 9), silent ? 100 : i == 40 ? 5 : 0),
                LatencyWords = measured ? $"{at:HH:mm}, {(off ? "not measured" : silent ? "no answer" : "14 ms")}" : "",
            };
        }
        return new TrafficSpan("Data in the last 24 hours", 288, 12, "in 5 min", [.. Enumerable.Range(later, 288).Select(Five)])
        {
            Ends = ("10:45", "22:45", "Now"), AtRest = "Busiest at 21:30", LatencyAtRest = measured ? "13 ms on average" : "", Low = true,
        };
    }

    private static TrafficChart Chart(TrafficSpan span)
    {
        TrafficChart chart = new() { Lead = new ChoiceButton { Label = "Show", Words = "Last 30 days" } };
        chart.Show(span);
        return chart;
    }

    private static TextBlock Text(TrafficChart chart, string name) => (TextBlock)chart.Template.FindName(name, chart);

    private static string Words(TrafficChart chart, string name) => Text(chart, name).Text;

    private static ListBox List(TrafficChart chart) => (ListBox)chart.Template.FindName("AList", chart);

    private static string Said(TrafficChart chart, int at) => AutomationProperties.GetName((ListBoxItem)List(chart).Items[at]);

    private static void InEnglish(Action test) => Sta.Run(() =>
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");
        try { test(); } finally { CultureInfo.CurrentCulture = before; }
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void EverySetAndScaleShowsTheDaysAndTheHours(int text) => InEnglish(() =>
    {
        using IDisposable size = TextScale.Force(text);
        double wide = text >= TextScale.WideFrom ? Wide * 1.5 : Wide;
        foreach (BrandMode mode in PartSheet.Modes)
        {
            foreach ((string name, TrafficSpan span) in new[] { ("days", Days()), ("hours", Hours()) })
            {
                TrafficChart chart = Chart(span);
                using PartSheet sheet = new(chart, mode, wide);
                foreach (double scale in PartSheet.Scales)
                {
                    Looks.Pixels pixels = sheet.Draw($"traffic-{name}-text{text}", scale);
                    Assert.Empty(sheet.WeakWords("Brand.Window"));
                    foreach (string colour in s_colours)
                    {
                        Assert.True(Looks.Ratio(sheet.Colour(colour), sheet.Colour("Brand.PictureSky")) >= 3,
                            $"{mode}: {colour} does not stand out");
                        Assert.True(pixels.Count(sheet.Colour(colour)) > 300 * scale, $"{mode}, {name}, {scale}: {colour} is not there");
                    }
                    TextBlock top = PartSheet.Every(chart).OfType<TextBlock>().Single(static t => t.Name == "ATop");
                    double lead = sheet.Place((FrameworkElement)chart.Lead!).Bottom;
                    Assert.True(sheet.Place(top).Top >= lead + 7.5, $"{text}: the scale is in what stands above");
                    foreach (TextBlock words in PartSheet.Every(chart).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0))
                    {
                        Rect at = sheet.Place(words);
                        Assert.True(at.Left >= 27.5 && at.Right <= wide - 27.5,
                            $"{mode}, {text}, {scale}: '{words.Text}' leaves its place ({at})");
                    }
                }
            }
        }
    });

    [Fact]
    public void BothWaysHaveOneScaleAndTheGroundStandsLowUnlessMuchGoesUp() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Days());
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        TrafficBars bars = PartSheet.Inside<TrafficBars>(chart);
        Assert.Equal((84.0 / 104, 6e9, 104), (bars.Above, bars.Top, bars.ActualHeight));
        Assert.Equal("6 GB", Words(chart, "ATop"));
        TextBlock top = PartSheet.Every(chart).OfType<TextBlock>().Single(static t => t.Name == "ATop");
        Assert.Equal("Scale up to 6 GB a day", AutomationProperties.GetName(top));
        Assert.Equal(sheet.Place(bars).Top, sheet.Place(top).Bottom, 0.5);   // on the line it is the figure of

        chart.Show(Days(up: 0.25));
        Assert.Equal((0.5, 6e9), (bars.Above, bars.Top));
        chart.Show(Days(up: 3));   // the longest bar goes up, and fits
        Assert.Equal((0.5, 20e9), (bars.Above, bars.Top));
        chart.Show(Hours());
        Looks.Settle(sheet.Window);
        Assert.Equal((60.0 / 74, 74), (bars.Above, bars.ActualHeight));
    });

    /// <summary>The bars keep the words' sides, and the sky and the ground reach the window's.</summary>
    [Fact]
    public void TheGroundRunsFromEdgeToEdge() => InEnglish(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            TrafficChart chart = Chart(Days());
            using PartSheet sheet = new(chart, mode, Wide);
            Looks.Pixels pixels = sheet.Draw("traffic-ground", 1);
            Rect at = sheet.Place(PartSheet.Inside<TrafficBars>(chart));
            Assert.Equal((28, Wide - 28), (at.Left, at.Right));
            Color ground = sheet.Colour("Brand.BorderControl"), sky = sheet.Colour("Brand.PictureSky");
            foreach (int x in (int[])[1, (int)Wide - 2])
            {
                Assert.Equal([sky, ground, sky], ((int[])[78, 84, 88]).Select(y => pixels.At(x, (int)at.Top + y)));
            }
        }
    });

    [Fact]
    public void EachWayAGapAndWhatIsStillCountingLookDifferent() => InEnglish(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            TrafficTime[] four =
            [
                new(s_today.AddDays(-3), "a") { Count = new(8e9, 2e9) }, new(s_today.AddDays(-2), "b"),
                new(s_today.AddDays(-1), "c") { Count = new(0, 0) }, new(s_today, "d") { Count = new(8e9, 2e9) },
            ];
            TrafficChart chart = Chart(new TrafficSpan("Data by day", 30, 7, "a day", four) { LastIsCounting = true });
            using PartSheet sheet = new(chart, mode, 656);   // 20 to a day
            TrafficBars bars = PartSheet.Inside<TrafficBars>(chart);
            bool high = mode == BrandMode.HighContrast;
            using IDisposable contrast = Contrast.Force(high);   // the sheet draws each set as itself
            bars.InvalidateVisual();
            Looks.Pixels pixels = sheet.Draw("traffic-kinds", 1);
            Rect at = sheet.Place(bars);
            double ground = at.Top + 52;   // as much goes up as would not fit below
            Color down = sheet.Colour("Brand.ChartUse"), up = sheet.Colour("Brand.ChartSecond");
            Color Dot(int day, double fromGround) => pixels.At((int)(at.Left + ((26 + day) * 20.0) + 10), (int)(ground + fromGround));
            Color Side(int day, double fromGround) => pixels.At((int)(at.Left + ((26 + day) * 20.0) + 4), (int)(ground + fromGround));
            Assert.Equal((down, up), (Dot(0, -20), Side(0, 6)));
            Assert.Equal(high, up != Dot(0, 6));   // upload's is an outline there, for one who sees no colours
            Assert.NotEqual(down, Dot(1, -1));   // nobody counted
            Assert.NotEqual(up, Dot(1, 1));
            Assert.Equal((down, up), (Dot(2, -1), Dot(2, 1)));   // counted, nothing went: thin lines
            Assert.NotEqual(down, Dot(2, -4));
            Color sky = sheet.Colour("Brand.PictureSky");
            Color[] above = [.. Enumerable.Range(18, 4).Select(from => Dot(3, -from))];
            Color[] below = [.. Enumerable.Range(4, 4).Select(from => Dot(3, from))];
            if (high)   // still counting: striped, where a hollow one means something else
            {
                Assert.Equal((2, 2), (above.Count(at => at == down), above.Count(at => at == sky)));
                Assert.Equal((2, 2), (below.Count(at => at == up), below.Count(at => at == sky)));
            }
            else
            {
                Assert.All(above, at => Assert.True(at != down && at != sky));   // paler, and not empty
                Assert.All(below, at => Assert.True(at != up && at != sky));
            }
            Assert.Equal((down, up), (Side(3, -20), Side(3, 6)));
        }
    });

    [Fact]
    public void WhereNothingAnsweredTheLatencyHasAMarkAndNoLine() => InEnglish(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            TrafficChart chart = Chart(Hours());
            using PartSheet sheet = new(chart, mode, (288 * 4) + 56);   // 4 to a slot
            Looks.Pixels pixels = sheet.Draw("traffic-latency", 1);
            LatencyLine line = PartSheet.Inside<LatencyLine>(chart);
            Rect at = sheet.Place(line);
            Assert.Equal(20, line.Top);
            Assert.Equal("max 20 ms", Words(chart, "ALatencyTop"));
            Color behind = sheet.Colour("Brand.Window"), lost = sheet.Colour("Brand.Problem");
            // its edges are soft
            bool Line(int slot) =>
                Enumerable.Range((int)at.Top + 9, 25).Any(y => Looks.Ratio(pixels.At((int)at.Left + (slot * 4) + 2, y), behind) >= 3);
            bool Mark(int slot) => pixels.At((int)at.Left + (slot * 4) + 1, (int)at.Top) == lost;
            Assert.Equal([(true, false), (true, true), (false, true), (false, false)], s_slots.Select(s => (Line(s), Mark(s))));
        }
    });

    /// <summary>With fewer times than there is room for, the line stands at the right, under its bars.</summary>
    [Fact]
    public void ALatencyOfFewTimesStandsUnderItsBars() => Sta.Run(() =>
    {
        TrafficTime[] times = [.. Enumerable.Range(0, 3).Select(static i => new TrafficTime(s_night.AddMinutes(5 * i), "")
        {
            Latency = new TrafficLatency(10, i == 0 ? 5 : 0),
        })];
        LatencyLine line = new() { Width = 120, Stroke = Brushes.Black, Lost = Brushes.Red };
        line.Show(times, 12);
        line.Measure(new Size(120, 100));
        line.Arrange(new Rect(line.DesiredSize));
        Rect drawn = VisualTreeHelper.GetDrawing(line).Bounds;
        Assert.InRange(drawn.Left, 89, 90);
        Assert.InRange(drawn.Right, 120, 121);
    });

    [Fact]
    public void AtRestItSaysTheBusiestAndPointedAtOneItSaysThatOneInTheSamePlace() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Hours());
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        TrafficBars bars = PartSheet.Inside<TrafficBars>(chart);
        LatencyLine line = PartSheet.Inside<LatencyLine>(chart);
        double slot = List(chart).ActualWidth / 288, tall = chart.ActualHeight;
        Assert.Equal(("Busiest at 21:30", "13 ms on average", -1), (Words(chart, "ASays"), Words(chart, "ALatencySays"), bars.Marked));
        chart.Point(slot * 40.5);
        Assert.Equal(("14:05, some", "14:05, 14 ms"), (Words(chart, "ASays"), Words(chart, "ALatencySays")));
        Assert.Equal((40, 40), (bars.Marked, line.Marked));
        _ = sheet.Draw("traffic-hours-pointed", 1);
        Assert.Equal(tall, chart.ActualHeight, 0.01);
        chart.Point(-1);
        Assert.Equal(("Busiest at 21:30", "13 ms on average", -1), (Words(chart, "ASays"), Words(chart, "ALatencySays"), bars.Marked));

        chart.Show(Days());
        Looks.Settle(sheet.Window);
        Assert.Equal(("Busiest on 23 Dec", "Internet 12 ms"), (Words(chart, "ASays"), Words(chart, "AMore")));
        tall = chart.ActualHeight;
        chart.Point(List(chart).ActualWidth / 30 * 20.5);   // 15 Dec, with no second line
        Looks.Settle(sheet.Window);
        Assert.Equal(("15 Dec, nothing", ""), (Words(chart, "ASays"), Words(chart, "AMore")));
        Assert.Equal(tall, chart.ActualHeight, 0.01);
    });

    [Theory]
    [InlineData(100)]
    [InlineData(140)]
    [InlineData(225)]
    public void NothingUnderTheWordsMovesWhenTheyTakeFewerLines(int text) => InEnglish(() =>
    {
        using IDisposable size = TextScale.Force(text);
        TrafficChart chart = Chart(Hours() with { AtRest = "Busiest at 21:30, 1.23 GB down, 123 MB up" });
        using PartSheet sheet = new(chart, BrandMode.Light, text >= TextScale.WideFrom ? Wide * 1.5 : Wide);
        LatencyLine line = PartSheet.Inside<LatencyLine>(chart);
        (Rect at, double tall, double words) = (sheet.Place(line), chart.ActualHeight, Text(chart, "ASays").ActualHeight);
        chart.Point(List(chart).ActualWidth / 288 * 40.5);
        Looks.Settle(sheet.Window);
        Assert.Equal(text > 100, Text(chart, "ASays").ActualHeight < words);
        Assert.Equal((at, tall), (sheet.Place(line), chart.ActualHeight));

        chart.Show(Days() with { Times = [.. Days().Times.Select((t,
            i) => i == 5 ? t with { More = "Internet 14 ms, 0.5% lost; 2 outages, 1 h 22 min in all, on this one day" } : t)] });
        Looks.Settle(sheet.Window);
        tall = chart.ActualHeight;
        chart.Point(List(chart).ActualWidth / 30 * 5.5);
        Looks.Settle(sheet.Window);
        Assert.Equal(tall, chart.ActualHeight);
    });

    [Fact]
    public void TheOneTheKeyboardIsPutOnIsChosen() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Hours());
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        ListBox list = List(chart);
        _ = ((ListBoxItem)list.Items[200]).Focus();
        ListBoxItem at = (ListBoxItem)list.Items[40];
        _ = at.Focus();   // as a screen reader does
        Assert.Equal((40, "14:05, some"), (list.SelectedIndex, Words(chart, "ASays")));
        chart.Show(Hours(later: 1));
        Assert.Same(at, Looks.Focused(sheet.Window));
        Assert.Equal(39, list.SelectedIndex);
    });

    [Fact]
    public void ThePointerIsFollowedOverTheBarsAndOverTheLatency() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Hours());
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        foreach (FrameworkElement area in new FrameworkElement[] { List(chart), PartSheet.Inside<LatencyLine>(chart) })
        {
            Assert.NotNull(area.InputHitTest(new Point(area.ActualWidth / 2, 2)));
            chart.Pointer(new Point(1, 1), area.ActualWidth / 2);
            Assert.StartsWith("22:45, ", Words(chart, "ASays"), StringComparison.Ordinal);
            area.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
            Assert.Equal("Busiest at 21:30", Words(chart, "ASays"));
            Assert.Null(chart.Mouse);
            // wherever the real one is
            area.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseMoveEvent });
            Assert.NotNull(chart.Mouse);
            chart.Pointer(null, -1);
        }
    });

    [Fact]
    public void AReaderFindsOneListAndEachTimeNamedByAllItsWords() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Hours());
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        List<AutomationPeer> heard = Looks.ControlView(sheet.Window);
        AutomationPeer list = Assert.Single(heard, p => p.GetAutomationControlType() == AutomationControlType.List);
        Assert.Equal(("Data in the last 24 hours", "Busiest at 21:30"), (list.GetName(), list.GetHelpText()));
        List<string> names = [.. heard.Where(p => p.GetAutomationControlType() == AutomationControlType.ListItem).Select(p => p.GetName())];
        Assert.Equal(288, names.Count);
        Assert.Equal("14:05, some, 14:05, 14 ms", names[40]);
        Assert.Contains(heard, p => p.GetName() == "Internet latency");
        Assert.Contains(heard, p => p.GetName() == "13 ms on average");

        chart.Show(Days());
        Looks.Settle(sheet.Window);
        heard = Looks.ControlView(sheet.Window);
        Assert.Equal("Data by day", Assert.Single(heard, p => p.GetAutomationControlType() == AutomationControlType.List).GetName());
        names = [.. heard.Where(p => p.GetAutomationControlType() == AutomationControlType.ListItem).Select(p => p.GetName())];
        Assert.Equal((30, "24 Dec, 1 GB, Internet 14 ms", "15 Dec, nothing"), (names.Count, names[29], names[20]));
        Assert.DoesNotContain(heard, p => p.GetName() == "Internet latency");
    });

    [Fact]
    public void TheKeyboardStopsOnceAndGoesByOneAndByPage() => InEnglish(() =>
    {
        foreach ((TrafficSpan span, int page) in new[] { (Days(), 7), (Hours(), 12) })
        {
            TrafficChart chart = Chart(span);
            using PartSheet sheet = new(chart, BrandMode.Light, Wide);
            ListBox list = List(chart);
            int last = span.Times.Count - 1;
            Assert.Equal([PartSheet.Every((DependencyObject)chart.Lead!).OfType<Button>().FirstOrDefault() ?? (IInputElement)chart.Lead!,
                (IInputElement)list.Items[last]], Looks.TabStops(sheet.Window));
            _ = ((ListBoxItem)list.Items[last]).Focus();
            void Goes(Key key, int to)
            {
                Assert.True(Looks.Press(sheet.Window, key), $"{key} was left to the window");
                Assert.Equal(to, list.SelectedIndex);
                Assert.Same(list.Items[to], Looks.Focused(sheet.Window));
                Assert.Equal(span.Times[to].Words, Words(chart, "ASays"));
                Assert.Equal(1, list.Items.Cast<ListBoxItem>().Count(i => i.IsTabStop));
            }
            Goes(Key.Right, last);
            Goes(Key.Left, last - 1);
            Goes(Key.PageUp, last - 1 - page);
            Goes(Key.Up, last - 1 - page);
            Goes(Key.Down, last - 1 - page);
            Goes(Key.PageDown, last - 1);
            Goes(Key.PageDown, last);
            Goes(Key.Home, 0);
            Goes(Key.PageUp, 0);
            Goes(Key.End, last);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)chart.Template.FindName("AFocus", chart)).Visibility);
            _ = sheet.Draw("traffic-keyboard-" + span.Times.Count.ToString(CultureInfo.InvariantCulture), 1);
        }
    });

    /// <summary>A screen reader says a new name of the one it is on, and says where the keyboard goes:
    /// neither may happen because the chart came up to date.</summary>
    [Fact]
    public void ComingUpToDateSaysNothingAndMovesNothingUnderTheKeyboard() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Hours());
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        ListBox list = List(chart);
        ListBoxItem at = (ListBoxItem)list.Items[200];
        _ = at.Focus();
        list.SelectedIndex = 200;
        int moves = 0;
        list.AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, _) => moves++), true);
        TrafficSpan next = Hours(later: 3);
        chart.Show(next with { Times = [.. next.Times.Select(t => t with { Words = t.Words + " and more" })] });
        Looks.Settle(sheet.Window);
        Assert.Same(at, Looks.Focused(sheet.Window));
        Assert.Equal((197, 0), (list.SelectedIndex, moves));
        Assert.Equal("03:25, nothing, 03:25, not measured", AutomationProperties.GetName(at));   // as it was said
        Assert.Equal("03:25, nothing and more", Words(chart, "ASays"));   // and as it is
        Assert.Equal("03:30, nothing and more, 03:30, not measured", Said(chart, 198));
        Assert.True(Looks.Press(sheet.Window, Key.Right));
        Assert.Equal("03:25, nothing and more, 03:25, not measured", AutomationProperties.GetName(at));
    });

    [Fact]
    public void OnTheLastOneTheKeyboardStaysWhereItIsWhenAnotherComes() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Hours());
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        ListBox list = List(chart);
        ListBoxItem last = (ListBoxItem)list.Items[287];
        _ = last.Focus();
        chart.Show(Hours(later: 1));
        Assert.Same(last, Looks.Focused(sheet.Window));
        Assert.Equal((286, 288), (list.SelectedIndex, list.Items.Count));
    });

    [Fact]
    public void AfterTheKeyboardWasOnTheLastOneItRestsAgain() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Hours());
        Button after = new() { Content = "Close" };
        using PartSheet sheet = new(new StackPanel { Children = { chart, after } }, BrandMode.Light, Wide);
        _ = ((ListBoxItem)List(chart).Items[287]).Focus();
        chart.Show(Hours());
        _ = after.Focus();
        Assert.Equal("Busiest at 21:30", Words(chart, "ASays"));

        _ = ((ListBoxItem)List(chart).Items[200]).Focus();   // and after any other
        List(chart).SelectedIndex = 200;
        _ = after.Focus();
        // the keyboard comes back to where it was
        Assert.Equal(("Busiest at 21:30", 200), (Words(chart, "ASays"), List(chart).SelectedIndex));
    });

    [Fact]
    public void AChosenOneStaysChosenUntilItIsGoneAndAnotherListStartsAnew() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Days());
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        ListBox list = List(chart);
        list.SelectedIndex = 21;
        chart.Show(Days(last: s_today.AddDays(2)));
        Assert.Equal((19, "Busiest on 23 Dec"), (list.SelectedIndex, Words(chart, "ASays")));
        chart.Show(Days(last: s_today.AddDays(40)));
        Assert.Equal(29, list.SelectedIndex);
        list.SelectedIndex = 5;
        chart.Show(Hours());
        Assert.Equal((287, "Busiest at 21:30"), (list.SelectedIndex, Words(chart, "ASays")));
        chart.Show(Days());
        Assert.Equal(29, list.SelectedIndex);
        list.SelectedIndex = -1;   // what Ctrl with a click or the space bar does
        Assert.Equal(29, list.SelectedIndex);
    });

    [Fact]
    public void FewDaysStandAtTheRightAndEachIsUnderItsBar() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Days(3));
        using PartSheet sheet = new(chart, BrandMode.Light, Wide);
        ListBox list = List(chart);
        double slot = list.ActualWidth / 30;
        for (int i = 0; i < 3; i++)
        {
            ListBoxItem day = (ListBoxItem)list.Items[i];
            Rect at = day.TransformToAncestor(list).TransformBounds(new Rect(day.RenderSize));
            Assert.Equal((27 + i) * slot, at.Left, 3);
            Assert.Equal(slot, at.Width, 3);
        }
        chart.Point(slot * 12.5);   // where there is no day yet
        Assert.Equal("Busiest on 23 Dec", Words(chart, "ASays"));
        chart.Point(slot * 28.5);
        Assert.StartsWith("23 Dec, ", Words(chart, "ASays"), StringComparison.Ordinal);
        _ = sheet.Draw("traffic-days-few", 1);
    });

    [Fact]
    public void WithNothingItSaysSoAndTheKeyboardGoesOn() => InEnglish(() =>
    {
        TrafficChart chart = Chart(Days());
        UIElement lead = (UIElement)chart.Lead!;
        lead.Visibility = Visibility.Collapsed;   // nothing at all to choose between
        Button after = new() { Content = "Close" };
        using PartSheet sheet = new(new StackPanel { Children = { chart, after } }, BrandMode.Light, Wide);
        _ = ((ListBoxItem)List(chart).Items[29]).Focus();
        chart.Show(Days() with { Times = [] });
        Looks.Settle(sheet.Window);
        Assert.Same(after, Looks.Focused(sheet.Window));
        // a button and its words
        Assert.Equal(["Nothing counted yet.", "Close"],
            Looks.ControlView(sheet.Window).Select(p => p.GetName()).Where(n => n.Length > 0).Distinct());
        Assert.Equal([after], Looks.TabStops(sheet.Window));

        lead.Visibility = Visibility.Visible;   // nothing in this choice, and the way back to the other
        chart.Show(Hours() with { Times = [], Nothing = "Nothing counted in the last 24 hours." });
        Looks.Settle(sheet.Window);
        Assert.Contains("Nothing counted in the last 24 hours.", Looks.ControlView(sheet.Window).Select(p => p.GetName()));
        Assert.Equal(2, Looks.TabStops(sheet.Window).Count);
        _ = after.Focus();
        Assert.Equal((Visibility.Collapsed, true), (Text(chart, "ATop").Visibility, lead.IsVisible));
        _ = sheet.Draw("traffic-nothing", 1);

        chart.Show(Days());
        Assert.Same(after, Looks.Focused(sheet.Window));
        Assert.Equal(30, List(chart).Items.Count);
    });

    [Fact]
    public void MoreThanThereIsRoomForIsRefused() =>
        InEnglish(() => Assert.Throws<ArgumentException>(() => Chart(Days() with { Room = 29 })));

    [Fact]
    public void AVeryNarrowChartIsStillDrawn() => InEnglish(() =>
    {
        foreach (TrafficSpan span in new[] { Days(), Hours() })
        {
            for (double width = 40; width <= 130; width += 15)
            {
                TrafficChart chart = Chart(span);
                chart.Lead = null;
                using PartSheet sheet = new(chart, BrandMode.Light, width);
                _ = sheet.Draw("traffic-narrow", 1.5);
            }
        }
    });

    [Fact]
    public void TheKeyboardBringsTheWholeChartIntoViewAtTheLargestText() => InEnglish(() =>
    {
        using IDisposable size = TextScale.Force(225);
        TrafficChart chart = Chart(Days());
        ScrollViewer viewer = new()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Height = 480,
            Content = new StackPanel { Children = { new Border { Height = 700 }, chart, new Border { Height = 700 } } }
        };
        using PartSheet sheet = new(viewer, BrandMode.Light, Wide * 1.5);
        ((ListBoxItem)List(chart).Items[29]).BringIntoView();
        Looks.Settle(sheet.Window);
        Rect seen = Looks.Viewport(viewer), at = Looks.Placed(chart, viewer);
        Assert.True(at.Top >= seen.Top - 0.5 && at.Bottom <= seen.Bottom + 0.5, $"{at} in {seen}");
    });
}
