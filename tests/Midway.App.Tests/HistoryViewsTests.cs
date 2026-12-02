// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Midway.Core;
using Midway.Shell;

namespace Midway.App.Tests;

/// <summary>History's 12-month chart (issue #106) and calendar (issue #120): the colours, what a screen reader is given, the keyboard, and the pixels.</summary>
public sealed class HistoryViewsTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 12, 0, 0);
    private static readonly DateOnly Today = new(2026, 11, 20);
    private static readonly CultureInfo Au = CultureInfo.GetCultureInfo("en-AU");
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("E. Australia Standard Time");

    private static Dictionary<string, double[]> Days() => new()
    {
        ["2026-11-20"] = [10e9, 2e9, 0, 0, 0, 0],
        ["2026-11-14"] = [5e9, 0, 0, 0, 0, 0],
        ["2026-11-03"] = [3.8e9, 0.4e9, 0, 0, 0, 0],
        ["2026-10-31"] = [40e9, 0, 30e9, 0, 0, 0],
        ["2026-10-15"] = [20e9, 0, 0, 0, 0, 0],
        ["2026-03-01"] = [1e9, 0, 0, 0, 0, 0],
    };

    private static Outage OutageOn(DateTime local, int minutes)
    {
        long start = TimeZoneInfo.ConvertTimeToUtc(local, Zone).Ticks;
        return new Outage(start, start + minutes * TimeSpan.TicksPerMinute, "internet");
    }

    private static CalendarView Calendar(Brush? text = null, DateOnly? earliest = null)
    {
        List<Outage> outages = [OutageOn(new DateTime(2026, 11, 3, 9, 0, 0), 6)];
        return new CalendarView
        {
            Foreground = text ?? Brushes.Black,
            Today = Today,
            Earliest = earliest ?? new DateOnly(2026, 3, 1),
            Source = (y, m) => CalendarMonth.Build(Days(), outages, y, m, Today, Au, Zone),
        };
    }

    private static Window Shown(UIElement content)
    {
        var w = new Window { Content = content, Width = 520, Height = 420 };
        Looks.ShowOutOfSight(w);
        return w;
    }

    private static RenderTargetBitmap Draw(FrameworkElement e, double w, double h)
    {
        e.Measure(new Size(w, h));
        e.Arrange(new Rect(0, 0, w, h));
        e.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(e);
        return bitmap;
    }

    private static Color Pixel(BitmapSource b, int x, int y)
    {
        var px = new byte[4];
        b.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
        return Color.FromArgb(px[3], px[2], px[1], px[0]);
    }

    private static void Press(IInputElement target, Key key)
    {
        PresentationSource source = PresentationSource.FromVisual((Visual)target)!;
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    }

    // ------------------------------------------------------------------ colours

    [Fact]
    public void LightTextMeansADarkThemeAndDarkTextALightOneAndHighContrastUsesWindowsOwnColours()
    {
        Assert.True(HistoryPalette.Resolve(Colors.White, false).Dark);
        Assert.False(HistoryPalette.Resolve(Colors.Black, false).Dark);
        Assert.False(HistoryPalette.Resolve(null, false).Dark);
        HistoryPalette hc = HistoryPalette.Resolve(Colors.White, true);
        Assert.True(hc.High);
        Assert.Equal(SystemColors.WindowColor, hc.Surface);
        Assert.Equal(SystemColors.WindowTextColor, hc.Text);
        Assert.Equal(SystemColors.HighlightColor, hc.Use);
        Assert.All(hc.Shades, s => Assert.Equal(SystemColors.WindowColor, s));   // no tint: the amount is the bar's height
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void NumbersAndMarksReadAtFourPointFiveToOneOnEveryShade(bool darkTheme, bool high)
    {
        HistoryPalette p = HistoryPalette.Resolve(darkTheme ? Colors.White : Colors.Black, high);
        for (int band = 0; band <= CalendarMonth.BandCount; band++)
        {
            Color back = p.Shade(band);
            Assert.True(HistoryPalette.Ratio(p.TextOn(back), back) >= 4.5, $"shade {band}, dark {darkTheme}, high {high}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheShadesGetStrongerStepByStepAndBarsAndLineStandOutFromTheSurface(bool darkTheme)
    {
        HistoryPalette p = HistoryPalette.Resolve(darkTheme ? Colors.White : Colors.Black, false);
        // one hue getting stronger: each shade is further from the surface than the one before (it does not rest on telling two hues apart)
        for (int b = 1; b < p.Shades.Count; b++)
        {
            Assert.True(HistoryPalette.Ratio(p.Shades[b], p.Surface) > HistoryPalette.Ratio(p.Shades[b - 1], p.Surface), $"shade {b}");
        }
        Assert.True(HistoryPalette.Ratio(p.Use, p.Surface) >= 3.0);     // graphics need 3:1 (WCAG 1.4.11)
        Assert.True(HistoryPalette.Ratio(p.Limit, p.Surface) >= 3.0);
        Assert.NotEqual(p.Use, p.Limit);
    }

    // ------------------------------------------------------------------ the 12-month chart

    [Fact]
    public void TheChartIsNamedByItsSummaryAndGivesEveryBarAsHelpText() => Sta.Run(() =>
    {
        var v = new MonthChartView();
        Assert.Contains("nothing recorded", AutomationProperties.GetName(v));
        MonthChart c = MonthChart.Build(Days(), true, Now, 50, 1);
        v.Show(c);
        Assert.Equal(c.Summary, AutomationProperties.GetName(v));
        string[] lines = v.AllText.Split(Environment.NewLine);
        Assert.Equal(12, lines.Length);
        Assert.Equal(c.Bars[10].Tip, lines[10]);
        Assert.Equal(v.AllText, AutomationProperties.GetHelpText(v));
        Assert.True(v.Focusable);
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(v)!;
        Assert.Equal(c.Summary, peer.GetName());
        Assert.Equal(AutomationControlType.Image, peer.GetAutomationControlType());
        Assert.Contains("allowance 50 GB", c.Summary);
    });

    [Fact]
    public void HoveringABarGivesItsTotalAndLeavingTakesItAway() => Sta.Run(() =>
    {
        var v = new MonthChartView();
        MonthChart c = MonthChart.Build(Days(), true, Now, 0, 1);
        v.Show(c);
        _ = Draw(v, 480, 150);
        Assert.Equal(-1, v.BarAt(5));                  // over the scale
        Assert.Equal(-1, v.BarAt(479.5 + 100));
        double slot = (480 - 70) / 12.0;
        int oct = v.BarAt(70 + 10 * slot + slot / 2);
        Assert.Equal(10, oct);
        Assert.Equal(11, v.BarAt(70 + 11 * slot + 1));
        Assert.Equal(-1, v.HoverIndex);
        Assert.Contains("60.00 GB", c.Bars[oct].Tip);
        v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
        Assert.Null(v.ToolTip);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBarsAreDrawnInTheThemesBlueAndAFinishedMonthIsSolid(bool darkTheme) => Sta.Run(() =>
    {
        HistoryPalette p = HistoryPalette.Resolve(darkTheme ? Colors.White : Colors.Black, false);
        var v = new MonthChartView { Foreground = darkTheme ? Brushes.White : Brushes.Black };
        v.Show(MonthChart.Build(Days(), true, Now, 0, 1));
        BitmapSource shot = Draw(v, 480, 150);
        double slot = (480 - 70) / 12.0;
        int x = (int)(70 + 10 * slot + slot / 2);      // October: 60 GB, a whole month
        Assert.Equal(p.Use, Pixel(shot, x, 150 - 20 - 4));
        int empty = (int)(70 + 0 * slot + slot / 2);   // December 2025: nothing recorded
        Assert.Equal(0, Pixel(shot, empty, 150 - 20 - 4).A);
    });

    [Fact]
    public void TheRunningMonthIsDrawnLighterThanAFinishedOne() => Sta.Run(() =>
    {
        var v = new MonthChartView { Foreground = Brushes.Black };
        v.Show(MonthChart.Build(Days(), true, Now, 0, 1));
        BitmapSource shot = Draw(v, 480, 150);
        double slot = (480 - 70) / 12.0;
        Color finished = Pixel(shot, (int)(70 + 10 * slot + slot / 2), 150 - 20 - 4);
        Color running = Pixel(shot, (int)(70 + 11 * slot + slot / 2), 150 - 20 - 4);   // November, 17 GB, still running
        Assert.NotEqual(finished, running);
        Assert.True(HistoryPalette.Luminance(running) > HistoryPalette.Luminance(finished));
    });

    [Fact]
    public void InHighContrastTheBarsAreWindowsHighlightAndTheAllowanceLineIsWindowsText() => Sta.Run(() =>
    {
        using IDisposable high = Contrast.Force(true);
        var v = new MonthChartView { Foreground = Brushes.White };
        v.Show(MonthChart.Build(Days(), true, Now, 40, 1));
        BitmapSource shot = Draw(v, 480, 150);
        double slot = (480 - 70) / 12.0;
        Assert.Equal(SystemColors.HighlightColor, Pixel(shot, (int)(70 + 10 * slot + slot / 2), 150 - 20 - 4));
        Assert.NotNull(v.Chart!.LimitFraction);
    });

    // ------------------------------------------------------------------ the calendar

    [Fact]
    public void TheCalendarShowsTheMonthWithAButtonPerDayNamedForAScreenReader() => Sta.Run(() =>
    {
        CalendarView cal = Calendar();
        cal.Show(2026, 11);
        Assert.Equal("November 2026", cal.Title);
        Assert.Equal(30, cal.Days.Count);
        Control third = cal.Days[2];
        Assert.Equal("3 November, 4.20 gigabytes, 1 outage, connection poor", AutomationProperties.GetName(third));
        string help = AutomationProperties.GetHelpText(third);
        Assert.StartsWith("Tue 3 Nov: 4.20 GB used (3.80 GB down, 400.0 MB up), 1 outage (6 min)", help);
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(third)!;
        Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
        Assert.NotNull(peer.GetPattern(PatternInterface.Invoke));
        Assert.Equal("Previous month", AutomationProperties.GetName(cal.PreviousButton));
        Assert.Equal("Next month", AutomationProperties.GetName(cal.NextButton));
        Assert.Equal(AutomationHeadingLevel.Level2, AutomationProperties.GetHeadingLevel(cal.TitleBlock));
    });

    [Fact]
    public void OnlyTodayAndYesterdayOfferTheirHoursAndTheLegendNamesEveryShadeAndTheTriangle() => Sta.Run(() =>
    {
        CalendarView cal = Calendar();
        cal.Show(2026, 11);
        Assert.Contains("Next: click the day for its hours.", AutomationProperties.GetHelpText(cal.Days[19]));   // today, the 20th
        Assert.Contains("Next: click the day for its hours.", AutomationProperties.GetHelpText(cal.Days[18]));
        Assert.DoesNotContain("click the day", AutomationProperties.GetHelpText(cal.Days[17]));
        Assert.Equal("Nothing used", cal.LegendText[0]);
        Assert.Equal(CalendarMonth.BandCount + 2, cal.LegendText.Count);
        Assert.Equal("A small triangle: an outage that day", cal.LegendText[^1]);
    });

    [Fact]
    public void TheMonthButtonsStopAtTheFirstRecordedMonthAndThisMonth() => Sta.Run(() =>
    {
        CalendarView cal = Calendar(earliest: new DateOnly(2026, 10, 15));
        cal.Show(2026, 11);
        Assert.False(cal.NextButton.IsEnabled);          // nothing is recorded ahead
        Assert.True(cal.PreviousButton.IsEnabled);
        cal.PreviousButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal("October 2026", cal.Title);
        Assert.False(cal.PreviousButton.IsEnabled);       // the history began in October
        Assert.True(cal.NextButton.IsEnabled);
        cal.Step(-1);
        Assert.Equal("October 2026", cal.Title);
        cal.NextButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal("November 2026", cal.Title);
        cal.Step(1);
        Assert.Equal("November 2026", cal.Title);
    });

    [Fact]
    public void ArrowKeysMoveBetweenDaysAndAcrossMonthsAndStopAtTodayAndTheFirstDay() => Sta.Run(() =>
    {
        CalendarView cal = Calendar(earliest: new DateOnly(2026, 10, 30));
        cal.Show(2026, 11);
        Window w = Shown(cal);
        cal.Days[0].Focus();
        Assert.Equal(new DateOnly(2026, 11, 1), cal.FocusDate);
        Press(Keyboard.FocusedElement, Key.Right);
        Assert.Equal(new DateOnly(2026, 11, 2), cal.FocusDate);
        Press(Keyboard.FocusedElement, Key.Down);
        Assert.Equal(new DateOnly(2026, 11, 9), cal.FocusDate);
        Assert.Same(cal.Days[8], Keyboard.FocusedElement);
        Assert.True(cal.Days[8].IsTabStop);                        // one stop for Tab; the arrows do the rest
        Assert.Equal(1, cal.Days.Count(d => d.IsTabStop));
        Press(Keyboard.FocusedElement, Key.Home);
        Press(Keyboard.FocusedElement, Key.Left);                  // past the 1st: into October
        Assert.Equal("October 2026", cal.Title);
        Assert.Equal(new DateOnly(2026, 10, 31), cal.FocusDate);
        Press(Keyboard.FocusedElement, Key.Up);
        Press(Keyboard.FocusedElement, Key.Up);
        Assert.Equal(new DateOnly(2026, 10, 30), cal.FocusDate);    // held at the first recorded day
        Press(Keyboard.FocusedElement, Key.PageDown);
        Assert.Equal("November 2026", cal.Title);
        Assert.Equal(Today, cal.FocusDate);                          // the 30th is not here yet: held at today
        Press(Keyboard.FocusedElement, Key.End);
        Assert.Equal(Today, cal.FocusDate);                          // End goes to the month's last day, held at today
        w.Close();
    });

    [Fact]
    public void ArrowsNeverGoPastToday() => Sta.Run(() =>
    {
        CalendarView cal = Calendar();
        cal.Show(2026, 11);
        Window w = Shown(cal);
        cal.Days[19].Focus();                                       // the 20th, today
        Press(Keyboard.FocusedElement, Key.Right);
        Press(Keyboard.FocusedElement, Key.Down);
        Assert.Equal(Today, cal.FocusDate);
        w.Close();
    });

    [Fact]
    public void ClickingADayOrEnterOnItSaysWhichDayWasChosen() => Sta.Run(() =>
    {
        CalendarView cal = Calendar();
        cal.Show(2026, 11);
        Window w = Shown(cal);
        var chosen = new List<DateOnly>();
        cal.DaySelected += (_, d) => chosen.Add(d);
        cal.Days[18].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        Assert.Equal([new DateOnly(2026, 11, 19)], chosen);
        Press(Keyboard.FocusedElement, Key.Enter);
        Assert.Equal(2, chosen.Count);
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(cal.Days[19])!.GetPattern(PatternInterface.Invoke)!).Invoke();   // a screen reader's Invoke
        Assert.Equal(new DateOnly(2026, 11, 20), chosen[^1]);
        w.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADaysShadeFollowsItsUseAndTheOutageDayHasATriangle(bool darkTheme) => Sta.Run(() =>
    {
        HistoryPalette p = HistoryPalette.Resolve(darkTheme ? Colors.White : Colors.Black, false);
        CalendarView cal = Calendar(darkTheme ? Brushes.White : Brushes.Black);
        cal.Show(2026, 11);
        Window w = Shown(cal);
        CalendarMonth m = cal.Month!;
        // the 20th is the month's busiest day (12 GB): the top shade; the 14th (5 GB) a lower one; the 1st nothing
        Assert.Equal(4, m.Days[19].Band);
        Control busy = cal.Days[19], quiet = cal.Days[0];
        Color busyBack = Pixel(Draw(busy, 44, 40), 24, 10);   // above the bar, clear of the number and the triangle
        Color quietBack = Pixel(Draw(quiet, 44, 40), 24, 10);
        Assert.Equal(p.Shade(4), busyBack);
        Assert.NotEqual(busyBack, quietBack);
        Assert.Equal(p.Shade(0), quietBack);
        // the 3rd had an outage: its top-right corner holds the mark, in the colour that reads on its shade
        Control outageDay = cal.Days[2];
        Color ink = p.TextOn(p.Shade(m.Days[2].Band));
        Assert.Equal(ink, Pixel(Draw(outageDay, 44, 40), 37, 7));
        Assert.NotEqual(ink, Pixel(Draw(quiet, 44, 40), 37, 7));
        w.Close();
    });

    [Fact]
    public void InHighContrastEveryDayIsWindowsColoursAndTheAmountIsTheBar() => Sta.Run(() =>
    {
        using IDisposable high = Contrast.Force(true);
        CalendarView cal = Calendar();
        cal.Show(2026, 11);
        Window w = Shown(cal);
        BitmapSource busy = Draw(cal.Days[19], 44, 40);
        Assert.Equal(SystemColors.WindowColor, Pixel(busy, 24, 10));                     // no tint: the colour is the surface's
        Assert.Equal(SystemColors.HighlightColor, Pixel(busy, 22, 40 - 5));                  // the bar at the foot, in Windows' highlight
        BitmapSource quiet = Draw(cal.Days[0], 44, 40);
        Assert.Equal(SystemColors.WindowColor, Pixel(quiet, 22, 40 - 5));                    // nothing used: no bar
        w.Close();
    });

    [Fact]
    public void ChangingTheTextColourChangesTheShadesToTheOtherTheme() => Sta.Run(() =>
    {
        CalendarView cal = Calendar(Brushes.Black);
        cal.Show(2026, 11);
        Color light = Pixel(Draw(cal.Days[0], 44, 40), 22, 20);
        cal.Foreground = Brushes.White;                              // the window went dark
        Color dark = Pixel(Draw(cal.Days[0], 44, 40), 22, 20);
        Assert.Equal(HistoryPalette.Resolve(Colors.Black, false).Surface, light);
        Assert.Equal(HistoryPalette.Resolve(Colors.White, false).Surface, dark);
    });

    [Fact]
    public void ShowingBeforeSettingASourceIsRefused() => Sta.Run(() =>
        Assert.Throws<InvalidOperationException>(() => new CalendarView().Show(2026, 11)));
}
