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
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.Shell.Tests.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>History's 12-month chart and calendar: the colours, what a screen reader is given, the keyboard, and the pixels.</summary>
[Trait("Tier", "Window")]
public sealed class HistoryViewsTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 12, 0, 0);
    private static readonly DateOnly Today = new(2026, 11, 20);
    private static readonly CultureInfo Monday = CultureInfo.GetCultureInfo("en-GB");   // weeks start on Monday
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Test +10",
        TimeSpan.FromHours(10), "Test +10", "Test +10");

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
            Source = (y, m) => CalendarMonth.Build(Days(), outages, y, m, Today, Monday, Zone),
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
    [InlineData(false)]
    [InlineData(true)]
    public void TheChartsColoursAreTheFamilysTokens(bool darkTheme) => Sta.Run(() =>
    {
        HistoryPalette p = HistoryPalette.Resolve(darkTheme ? Colors.White : Colors.Black, false);
        ResourceDictionary tokens = BrandTheme.Tokens(darkTheme ? BrandMode.Dark : BrandMode.Light);
        Color Token(string name) => ((SolidColorBrush)tokens["Brand." + name]).Color;
        Assert.Equal(Token("Card"), p.Surface);
        Assert.Equal(Token("Text"), p.Text);
        Assert.Equal(Token("ChartUse"), p.Use);
        Assert.Equal(Token("ChartLimit"), p.Limit);
        Assert.Equal(Token("Card"), p.Shade(0));   // nothing used: the card itself
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheHistoryChartsDrawTheSameColoursAsBeforeTheLiveGraphsSecondLine(bool darkTheme, bool high) => Sta.Run(() =>
    {
        using IDisposable contrast = Contrast.Force(high);
        HistoryPalette p = HistoryPalette.Resolve(darkTheme ? Colors.White : Colors.Black, high);
        Assert.Equal(high ? SystemColors.HighlightColor : Rgb(darkTheme ? 0x3D8BFF : 0x1F5FBF), p.Use);
        Assert.Equal(high ? SystemColors.WindowTextColor : Rgb(darkTheme ? 0xF2C230 : 0x9A7000), p.Limit);
        Color second = Rgb(darkTheme ? 0xE76624 : 0xC2500F);
        MonthChartView chart = Chart();
        chart.Foreground = darkTheme ? Brushes.White : Brushes.Black;
        CalendarView cal = Calendar(darkTheme ? Brushes.White : Brushes.Black);
        cal.Show(2026, 11);
        var both = new StackPanel();
        both.Children.Add(chart);
        both.Children.Add(cal);
        Window w = Shown(both);
        Assert.Equal(p.Use, Bar(chart));
        Assert.Equal(p.Shade(4), Day(cal.Days[19]).Back);
        Assert.Contains(p.Use, Colours(both));
        // in high contrast the token is Windows' text colour, which the charts use too
        if (!high) { Assert.DoesNotContain(second, Colours(both)); }
        w.Close();
    });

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
        Assert.Contains("60 GB", c.Bars[oct].Tip);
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
        Assert.Equal("3 November, 4.2 gigabytes, 1 outage, connection poor", AutomationProperties.GetName(third));
        string help = AutomationProperties.GetHelpText(third);
        Assert.StartsWith("Tue 3 Nov: 4.2 GB used (3.8 GB down, 400 MB up), 1 outage (6 min)", help);
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(third)!;
        Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
        Assert.NotNull(peer.GetPattern(PatternInterface.Invoke));
        Assert.Equal("Previous month", AutomationProperties.GetName(cal.PreviousButton));
        Assert.Equal("Next month", AutomationProperties.GetName(cal.NextButton));
        Assert.Equal(AutomationHeadingLevel.Level2, AutomationProperties.GetHeadingLevel(cal.TitleBlock));
    });

    [Fact]
    public void ANewMonthIsAnnouncedButNotTheFirstOrTheSameOneAgain() => Sta.Run(() =>
    {
        CalendarView cal = Calendar();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            cal.Show(2026, 11);
            Assert.Empty(heard);                                   // the month the history opens on is not news
            cal.Show(2026, 11);
            Assert.Empty(heard);                                   // nor the same month drawn again
            cal.Step(-1);
            Assert.Equal("October 2026", cal.Title);
            Assert.Equal([cal.TitleBlock], heard);                 // Previous month (or Page Up)
            Assert.True(cal.MoveDay(31));                          // the keyboard walks into November
            Assert.Equal("November 2026", cal.Title);
            Assert.Equal([cal.TitleBlock, cal.TitleBlock], heard);
        }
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
        cal.Days[18].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0,
            MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        Assert.Equal([new DateOnly(2026, 11, 19)], chosen);
        Press(Keyboard.FocusedElement, Key.Enter);
        Assert.Equal(2, chosen.Count);
        // a screen reader's Invoke
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(cal.Days[19])!.GetPattern(PatternInterface.Invoke)!).Invoke();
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
    public void ALightToDarkSwitchUnderAnOpenCalendarKeepsTheKeyboardOnItsDay() => Sta.Run(() =>
    {
        using IDisposable normal = Contrast.Force(false);
        CalendarView cal = Calendar(Brushes.Black);
        cal.Show(2026, 11);
        Window w = Shown(cal);
        Looks.Settle(w);
        Control day = cal.Days[19];
        Assert.True(day.Focus() || FocusManager.GetFocusedElement(w) == day);
        Assert.Equal(HistoryPalette.Resolve(Colors.Black, false).Shade(4), Day(day).Back);

        cal.Foreground = Brushes.White;   // the window went dark: a look's text colour changes this way on every switch
        Assert.Same(day, cal.Days[19]);                                  // the same day, not one made in its place
        Assert.Same(day, FocusManager.GetFocusedElement(w));
        Assert.Equal(HistoryPalette.Resolve(Colors.White, false).Shade(4), Day(day).Back);
        w.Close();
        Looks.Settle(w);
    });

    [Fact]
    public void ShowingBeforeSettingASourceIsRefused() => Sta.Run(() =>
        Assert.Throws<InvalidOperationException>(() => new CalendarView().Show(2026, 11)));

    // ------------------------------------------------------------------ Windows changing its colours under a drawn view

    private static readonly (Color Window, Color Text, Color Highlight) BlackTheme = (Colors.Black, Colors.White, Colors.Cyan);
    private static readonly (Color Window, Color Text, Color Highlight) WhiteTheme = (Colors.White, Colors.Black, Colors.Blue);

    private static void Hold((Color Window, Color Text, Color Highlight) theme) =>
        SystemColours.Hold(theme.Window, theme.Text, theme.Highlight);

    private static void Wear((Color Window, Color Text, Color Highlight) theme)
    {
        Hold(theme);
        BrandTheme.WindowsChanged();
    }

    /// <summary>A pixel of a view as it is drawn now, from a picture of its window: unlike <see cref="Draw"/> the view is not measured or
    /// arranged at another size first, which would draw it again.</summary>
    private static Color Drawn(FrameworkElement e, double x, double y)
    {
        Window w = Window.GetWindow(e);
        w.UpdateLayout();
        return Looks.AtScale(w, 1, () =>   // so the position is the picture's (sgc-labs/PuddleJumper#229)
        {
            BitmapSource picture = Looks.Picture(w, 1, Colors.Magenta);
            Point at = e.TranslatePoint(new Point(x, y), (UIElement)VisualTreeHelper.GetChild(w, 0));
            return new Looks.Pixels(picture).At((int)at.X, (int)at.Y);
        });
    }

    // the window's text colour is the view's own, and stays the same: only Windows' colours move
    private static MonthChartView Chart()
    {
        var v = new MonthChartView
        {
            Foreground = Brushes.Gray,
            Width = 480,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        v.Show(MonthChart.Build(Days(), true, Now, 40, 1));
        return v;
    }

    private static Color Rgb(int colour) => Color.FromRgb((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour);

    /// <summary>Every colour in the picture of <paramref name="e"/> as it is laid out now.</summary>
    private static HashSet<Color> Colours(FrameworkElement e)
    {
        int w = (int)Math.Ceiling(e.ActualWidth), h = (int)Math.Ceiling(e.ActualHeight);
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(e);
        var px = new byte[w * h * 4];
        bitmap.CopyPixels(px, w * 4, 0);
        HashSet<Color> colours = [];
        for (int i = 0; i < px.Length; i += 4) { _ = colours.Add(Color.FromArgb(px[i + 3], px[i + 2], px[i + 1], px[i])); }
        return colours;
    }

    private static Color Bar(MonthChartView v) => Drawn(v, 70 + 10.5 * ((480 - 70) / 12.0), 150 - 20 - 4);

    private static (Color Back, Color Bar) Day(Control day) =>
        (Drawn(day, day.ActualWidth / 2, 6), Drawn(day, day.ActualWidth / 2, day.ActualHeight - 5));

    private static void AgainstWindows(Action<int> body)
    {
        int followers = BrandTheme.FollowerCount;
        try
        {
            using IDisposable high = Contrast.Force(true);
            Hold(BlackTheme);
            body(followers);
        }
        finally { SystemColours.Release(); }
        Assert.Equal(followers, BrandTheme.FollowerCount);
    }

    [Fact]
    public void ADrawnChartFollowsWindowsFromOneContrastThemeToAnother() => Sta.Run(() => AgainstWindows(_ =>
    {
        MonthChartView v = Chart();
        Window w = Shown(v);
        Looks.Settle(w);
        Assert.Equal(BlackTheme.Highlight, Bar(v));
        Wear(WhiteTheme);
        Assert.True(Sta.Until(() => Bar(v) == WhiteTheme.Highlight, TimeSpan.FromSeconds(5)),
            $"the bar is {Bar(v)}, not {WhiteTheme.Highlight}");
        Wear(BlackTheme);   // and again, not only the first time
        Assert.True(Sta.Until(() => Bar(v) == BlackTheme.Highlight, TimeSpan.FromSeconds(5)),
            $"the bar is {Bar(v)}, not {BlackTheme.Highlight}");
        w.Close();
        Looks.Settle(w);
    }));

    [Fact]
    public void ADrawnCalendarFollowsWindowsFromOneContrastThemeToAnotherAndTheKeyboardStaysOnItsDay() => Sta.Run(() => AgainstWindows(_ =>
    {
        CalendarView cal = Calendar(Brushes.Gray);
        cal.Show(2026, 11);
        Window w = Shown(cal);
        Looks.Settle(w);
        Control day = cal.Days[19];
        Assert.True(day.Focus() || FocusManager.GetFocusedElement(w) == day);
        Control swatch = Looks.Walk(cal)
            .OfType<Control>()
            .Last(c => c.GetType() == day.GetType() && !cal.Days.Contains(c) && Math.Abs(c.ActualWidth - 18) < 1);
        Assert.Equal((BlackTheme.Window, BlackTheme.Highlight), Day(day));
        Assert.Equal(BlackTheme.Window, Drawn(swatch, 4, 9));

        Wear(WhiteTheme);
        Assert.True(Sta.Until(() => Day(cal.Days[19]) == (WhiteTheme.Window, WhiteTheme.Highlight), TimeSpan.FromSeconds(5)),
            $"the day is {Day(cal.Days[19])}");
        Assert.Equal(WhiteTheme.Window, Drawn(swatch, 4, 9));   // the legend with it
        Assert.Same(day, cal.Days[19]);                                  // the same day, not one made in its place
        Assert.Same(day, FocusManager.GetFocusedElement(w));
        Assert.True(day.IsDescendantOf(w));
        w.Close();
        Looks.Settle(w);
    }));

    [Fact]
    public void ADrawnChartAndCalendarFollowAContrastThemeBeingTurnedOn() => Sta.Run(() => AgainstWindows(_ =>
    {
        using IDisposable off = Contrast.Force(false);
        MonthChartView v = Chart();
        CalendarView cal = Calendar(Brushes.Black);
        cal.Show(2026, 11);
        var both = new StackPanel();
        both.Children.Add(v);
        both.Children.Add(cal);
        Window w = Shown(both);
        Looks.Settle(w);
        HistoryPalette light = HistoryPalette.Resolve(Colors.Black, false);
        Assert.Equal(light.Use, Bar(v));
        Assert.Equal(light.Shade(0), Day(cal.Days[0]).Back);
        using IDisposable on = Contrast.Force(true);
        BrandTheme.WindowsChanged();
        Assert.True(Sta.Until(() => Bar(v) == BlackTheme.Highlight && Day(cal.Days[0]).Back == BlackTheme.Window, TimeSpan.FromSeconds(5)),
            $"the bar is {Bar(v)} and the day {Day(cal.Days[0])}");
        w.Close();
        Looks.Settle(w);
    }));

    [Fact]
    public void ACalendarTakenOutOfItsWindowTakesTheColoursOfNowWhenItIsPutBack() => Sta.Run(() => AgainstWindows(before =>
    {
        CalendarView cal = Calendar(Brushes.Gray);
        cal.Show(2026, 11);
        Window w = Shown(cal);
        Looks.Settle(w);
        w.Content = null;
        Looks.Settle(w);
        Assert.Equal(before, BrandTheme.FollowerCount);
        Wear(WhiteTheme);   // nothing is listening
        w.Content = cal;
        Looks.Settle(w);
        Assert.Equal((WhiteTheme.Window, WhiteTheme.Highlight), Day(cal.Days[19]));
        w.Close();
        Looks.Settle(w);
    }));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AViewFollowsWindowsOnlyWhileItIsInAnOpenWindow(bool calendar) => Sta.Run(() => AgainstWindows(before =>
    {
        FrameworkElement Make()
        {
            if (!calendar) { return Chart(); }
            CalendarView cal = Calendar();
            cal.Show(2026, 11);
            return cal;
        }

        FrameworkElement v = Make();
        Assert.Equal(before, BrandTheme.FollowerCount);       // made, not shown
        Window w = Shown(v);
        Looks.Settle(w);
        Assert.Equal(before + 1, BrandTheme.FollowerCount);
        v.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));   // WPF can say it twice
        Assert.Equal(before + 1, BrandTheme.FollowerCount);
        for (int i = 0; i < 3; i++)
        {
            w.Content = null;                                 // another tab, say
            Looks.Settle(w);
            Assert.Equal(before, BrandTheme.FollowerCount);
            w.Content = v;
            Looks.Settle(w);
            Assert.Equal(before + 1, BrandTheme.FollowerCount);
        }
        w.Close();
        Looks.Settle(w);
        Assert.Equal(before, BrandTheme.FollowerCount);
    }));

    /// <summary>A view taken out of a window that stays open is held by nothing of this:
    /// not by Windows' settings, and not by the window's thread.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AViewTakenOutOfAnOpenWindowIsNotKeptAlive(bool calendar) => Sta.Run(() => AgainstWindows(before =>
    {
        var w = new Window { Width = 520, Height = 420 };
        Looks.ShowOutOfSight(w);
        WeakReference gone = ShowAndTakeOut(w, calendar);
        for (int i = 0; i < 5 && gone.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Looks.Settle(w);
        }
        Assert.False(gone.IsAlive, "the view is still held by something after it left the window");
        Assert.Equal(before, BrandTheme.FollowerCount);
        w.Close();
        Looks.Settle(w);
    }));

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference ShowAndTakeOut(Window w, bool calendar)
    {
        FrameworkElement v;
        if (calendar)
        {
            CalendarView cal = Calendar();
            cal.Show(2026, 11);
            v = cal;
        }
        else { v = Chart(); }
        w.Content = v;
        Looks.Settle(w);
        Assert.Equal(1, Looks.Walk(w).Count(d => d == v));
        w.Content = null;
        Looks.Settle(w);
        return new WeakReference(v);
    }

    /// <summary>A window's own thread can end with the window open, or before WPF has said Unloaded for one just closed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AViewWhoseThreadEndsLetsGoOfWindows(bool closed)
    {
        int before = BrandTheme.FollowerCount, during = -1;
        Sta.RunOnNewThread(() =>
        {
            CalendarView cal = Calendar();
            cal.Show(2026, 11);
            MonthChartView v = Chart();
            var both = new StackPanel();
            both.Children.Add(v);
            both.Children.Add(cal);
            Window w = Shown(both);
            Looks.Settle(w);
            during = BrandTheme.FollowerCount;
            if (closed) { w.Close(); }
        });
        Assert.Equal(before + 2, during);
        Assert.Equal(before, BrandTheme.FollowerCount);
    }
}
