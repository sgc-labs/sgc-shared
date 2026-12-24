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
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Core;

namespace Sgc.Shell;

/// <summary>
/// The calendar in History: one month at a time, each day shaded by how much the PC used and marked with a small triangle when it had an
/// outage. The shade is also a bar rising from the foot of the day, so the amount never rests on colour alone, and in a high contrast theme
/// only the bar is used.
/// <para>Every day is a button a screen reader names ('3 November, 4.20 gigabytes, 1 outage'). The arrow keys move between days (up and
/// down by a week), Page Up and Page Down by a month, Home and End to the first and last day. Clicking a day, or Enter on it, raises
/// <see cref="DaySelected"/>.</para>
/// </summary>
public sealed class CalendarView : UserControl
{
    private readonly Button _previous = new() { Content = "‹", MinWidth = 32, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _next = new() { Content = "›", MinWidth = 32, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock _title = new()
    {
        FontWeight = FontWeights.SemiBold,
        VerticalAlignment = VerticalAlignment.Center,
        TextAlignment = TextAlignment.Center
    };
    private readonly Grid _grid = new();
    private readonly WrapPanel _legend = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly List<DayCell> _cells = [];
    private CalendarMonth? _month;
    private DateOnly _focusDate;

    /// <summary>Makes a calendar that shows nothing until <see cref="Show"/> is given a month.</summary>
    public CalendarView()
    {
        var head = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_previous, Dock.Left);
        DockPanel.SetDock(_next, Dock.Right);
        head.Children.Add(_previous);
        head.Children.Add(_next);
        head.Children.Add(_title);
        AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level2);
        // the new month is read when a button or a key changes it (Rebuild announces it)
        AutomationProperties.SetLiveSetting(_title, AutomationLiveSetting.Polite);
        _previous.Click += (_, _) => Step(-1);
        _next.Click += (_, _) => Step(1);
        var all = new StackPanel();
        all.Children.Add(head);
        _grid.Margin = new Thickness(0, 8, 0, 0);
        all.Children.Add(_grid);
        all.Children.Add(_legend);
        Content = all;
        AutomationProperties.SetName(this, "Calendar");
        AutomationProperties.SetName(_grid, "Days of the month");
        ColourFollower.RedrawWhileLoaded(this, Recolour);
    }

    /// <summary>Raised when a day is clicked, or Enter or Space is pressed on it.</summary>
    public event EventHandler<DateOnly>? DaySelected;

    /// <summary>Gives the month asked for, from the usage history and the outage log (<see cref="CalendarMonth.Build"/>).</summary>
    public Func<int, int, CalendarMonth>? Source { get; set; }

    /// <summary>The local day today, which the calendar does not go past (nothing is recorded ahead).</summary>
    public DateOnly Today { get; set; } = DateOnly.FromDateTime(DateTime.Now);

    /// <summary>The first day the history holds, or null when it holds none; the calendar does not go before its month.</summary>
    public DateOnly? Earliest { get; set; }

    /// <summary>
    /// Whether a day's hours can be shown (the 24-hour chart holds the last 24 hours only); the tooltip offers the click for those.
    /// </summary>
    public Func<DateOnly, bool>? HoursAvailable { get; set; }

    /// <summary>The month shown, or null before one is given.</summary>
    public CalendarMonth? Month => _month;

    /// <summary>The button for the month before.</summary>
    public Button PreviousButton => _previous;

    /// <summary>The button for the month after.</summary>
    public Button NextButton => _next;

    /// <summary>The month's heading, such as 'November 2026'.</summary>
    public string Title => _title.Text;

    internal TextBlock TitleBlock => _title;

    /// <summary>The legend's words, in order, then 'A small triangle: an outage that day'.</summary>
    public IReadOnlyList<string> LegendText => [.. _legend.Children.OfType<StackPanel>().Select(s => ((TextBlock)s.Children[^1]).Text)];

    /// <summary>The day cells, in date order, as screen readers meet them (the controls are buttons).</summary>
    public IReadOnlyList<Control> Days => _cells;

    /// <summary>The day that has the keyboard, or the one the keyboard goes to when Tab arrives.</summary>
    public DateOnly FocusDate => _focusDate;

    /// <summary>
    /// Shows a month (<c>Source</c> must be set). The keyboard day moves into it: the same day number when it has one, else the last.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month, 1 to 12.</param>
    public void Show(int year, int month)
    {
        if (Source is null) { throw new InvalidOperationException("Set Source first."); }
        _month = Source(year, month);
        int day = _focusDate == default ? Today.Day : _focusDate.Day;
        _focusDate = new DateOnly(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
        Rebuild();
    }

    /// <summary>
    /// Moves the keyboard day by <paramref name="days"/>, into another month when it has to; stops at the first month and today.
    /// </summary>
    /// <param name="days">Days later (earlier when negative).</param>
    /// <returns>True when it moved.</returns>
    public bool MoveDay(int days)
    {
        DateOnly to = _focusDate.AddDays(days);
        return MoveTo(to);
    }

    /// <summary>Whether the month before can be shown (the history reaches back to it).</summary>
    public bool CanGoBack =>
        _month is not null && (Earliest is not { } e || new DateOnly(_month.Year, _month.Month, 1) > new DateOnly(e.Year, e.Month, 1));

    /// <summary>Whether the month after can be shown (it is not past this month).</summary>
    public bool CanGoForward => _month is not null && new DateOnly(_month.Year, _month.Month, 1) < new DateOnly(Today.Year, Today.Month, 1);

    /// <summary>Shows the month before or after, keeping the same day of the month where there is one.</summary>
    /// <param name="by">-1 or 1.</param>
    public void Step(int by)
    {
        if (_month is null || (by < 0 ? !CanGoBack : !CanGoForward)) { return; }
        DateOnly to = new DateOnly(_month.Year, _month.Month, 1).AddMonths(by);
        DateOnly day = new(to.Year, to.Month, Math.Min(_focusDate.Day, DateTime.DaysInMonth(to.Year, to.Month)));
        // never a day not yet come, or before the history began
        _focusDate = day > Today ? Today : Earliest is { } first && day < first ? first : day;
        Show(to.Year, to.Month);
        Focus(_focusDate);
    }

    /// <inheritdoc />
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPreviewKeyDown(e);
        if (e.OriginalSource is not DayCell) { return; }
        bool done = true;
        switch (e.Key)
        {
            case Key.Left:
                _ = MoveDay(-1);
                break;
            case Key.Right:
                _ = MoveDay(1);
                break;
            case Key.Up:
                _ = MoveDay(-7);
                break;
            case Key.Down:
                _ = MoveDay(7);
                break;
            case Key.Home:
                _ = MoveTo(new DateOnly(_focusDate.Year, _focusDate.Month, 1));
                break;
            case Key.End:
                _ = MoveTo(new DateOnly(_focusDate.Year, _focusDate.Month, DateTime.DaysInMonth(_focusDate.Year, _focusDate.Month)));
                break;
            case Key.PageUp:
                Step(-1);
                break;
            case Key.PageDown:
                Step(1);
                break;
            case Key.Enter or Key.Space:
                Select(_focusDate);
                break;
            default:
                done = false;
                break;
        }
        e.Handled = done;
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ForegroundProperty) { Recolour(); }   // the theme changed: the shades are worked out from the text colour
    }

    // The days are not made again, so the one that has the keyboard keeps it.
    private void Recolour()
    {
        HistoryPalette p = Palette();
        foreach (DayCell c in _cells) { c.Recolour(p); }
        foreach (StackPanel item in _legend.Children.OfType<StackPanel>())
        {
            foreach (DayCell swatch in item.Children.OfType<DayCell>()) { swatch.Recolour(p); }
        }
    }

    private HistoryPalette Palette() => HistoryPalette.Resolve(HistoryPalette.ColorOf(Foreground), Contrast.IsHigh);

    private bool MoveTo(DateOnly to)
    {
        if (_month is null) { return false; }
        DateOnly first = Earliest ?? new DateOnly(_month.Year, _month.Month, 1);
        if (to > Today) { to = Today; }
        if (to < first) { to = first; }
        if (to == _focusDate) { return false; }
        if (to.Year != _month.Year || to.Month != _month.Month)
        {
            _focusDate = to;
            Show(to.Year, to.Month);
        }
        else { SetFocusDate(to); }
        Focus(_focusDate);
        return true;
    }

    private void SetFocusDate(DateOnly date)
    {
        _focusDate = date;
        foreach (DayCell c in _cells) { c.IsTabStop = c.Day.Date == date; }
    }

    private void Focus(DateOnly date)
    {
        DayCell? c = _cells.Find(x => x.Day.Date == date);
        _ = c?.Focus();
    }

    private void Select(DateOnly date)
    {
        SetFocusDate(date);
        Focus(date);
        DaySelected?.Invoke(this, date);
    }

    private void Rebuild()
    {
        if (_month is not CalendarMonth m) { return; }
        HistoryPalette p = Palette();
        // WPF raises no live-region change by itself. The first month shown, and the same month shown again, are not announced: the person
        // did not change them.
        bool newMonth = _title.Text.Length > 0 && !string.Equals(_title.Text, m.Title, StringComparison.Ordinal);
        _title.Text = m.Title;
        AutomationProperties.SetName(_title, m.Title);
        if (newMonth) { LiveRegion.Announce(_title); }
        AutomationProperties.SetName(_previous, "Previous month");
        AutomationProperties.SetName(_next, "Next month");
        _previous.IsEnabled = CanGoBack;
        _next.IsEnabled = CanGoForward;
        _grid.Children.Clear();
        _grid.RowDefinitions.Clear();
        _grid.ColumnDefinitions.Clear();
        _cells.Clear();
        for (int c = 0; c < 7; c++) { _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); }
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int c = 0; c < 7; c++)
        {
            var name = new TextBlock
            {
                Text = m.DayNames[c],
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            };
            SecondaryText.SetDim(name, true);
            Grid.SetColumn(name, c);
            _ = _grid.Children.Add(name);
        }
        Func<DateOnly, bool> hours = HoursAvailable ?? (d => d >= Today.AddDays(-1) && d <= Today);
        for (int r = 0; r < m.Weeks.Count; r++)
        {
            _grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 38 });
            for (int c = 0; c < 7; c++)
            {
                if (m.Weeks[r][c] is not CalendarDay day) { continue; }
                var cell = new DayCell(day, p, day.Date == Today)
                {
                    IsTabStop = day.Date == _focusDate,
                    ToolTip = m.Tooltip(day, hours(day.Date)),
                };
                AutomationProperties.SetName(cell, m.SpokenName(day));
                AutomationProperties.SetHelpText(cell, m.Tooltip(day, hours(day.Date)));
                cell.GotKeyboardFocus += (_, _) => SetFocusDate(day.Date);
                cell.MouseLeftButtonUp += (_, _) => Select(day.Date);
                Grid.SetRow(cell, r + 1);
                Grid.SetColumn(cell, c);
                _ = _grid.Children.Add(cell);
                _cells.Add(cell);
            }
        }
        BuildLegend(m, p);
    }

    private void BuildLegend(CalendarMonth m, HistoryPalette p)
    {
        _legend.Children.Clear();
        foreach (CalendarBand b in m.Legend) { AddLegend(Swatch(p, b.Band), b.Text); }
        AddLegend(Swatch(p, -1), "A small triangle: an outage that day");
    }

    private static DayCell Swatch(HistoryPalette p, int band)
    {
        return new DayCell(new CalendarDay(default, true, 0, 0, band < 0 ? 1 : 0, 0, string.Empty, Math.Max(band, 0)), p,
            false) { Width = 18, Height = 18, IsTabStop = false, Focusable = false, IsHitTestVisible = false, Legend = true };
    }

    private void AddLegend(FrameworkElement swatch, string words)
    {
        var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 4) };
        _ = item.Children.Add(swatch);
        _ = item.Children.Add(new TextBlock
        {
            Text = words,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        AutomationProperties.SetName(item, words);
        AutomationProperties.SetName(swatch, words);
        _ = _legend.Children.Add(item);
    }

    /// <summary>One day: a shaded square with its number, a bar rising from the foot for the shade and a triangle for an outage.</summary>
    private sealed class DayCell : Control
    {
        private readonly bool _today;
        private HistoryPalette _p;

        internal DayCell(CalendarDay day, HistoryPalette palette, bool today)
        {
            Day = day;
            _p = palette;
            _today = today;
            Focusable = true;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            MinWidth = 18;
            Margin = new Thickness(1);
        }

        internal CalendarDay Day { get; }

        /// <summary>True for a legend swatch: it shows the shade, the bar and the triangle, but no number.</summary>
        internal bool Legend { get; init; }

        /// <summary>Draws the day again in other colours.</summary>
        /// <param name="palette">The colours.</param>
        internal void Recolour(HistoryPalette palette)
        {
            _p = palette;
            InvalidateVisual();
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new CellPeer(this);

        protected override void OnRender(DrawingContext drawingContext)
        {
            ArgumentNullException.ThrowIfNull(drawingContext);
            base.OnRender(drawingContext);
            double w = ActualWidth, h = ActualHeight;
            if (w < 4 || h < 4) { return; }
            Color back = _p.Shade(Day.Band);
            Color ink = _p.TextOn(back);
            var border = new Pen(new SolidColorBrush(_p.High || _today ? _p.Text : Color.FromArgb(70, _p.Text.R, _p.Text.G, _p.Text.B)),
                _today ? 2 : 1);
            drawingContext.DrawRoundedRectangle(new SolidColorBrush(back), border, new Rect(0.5, 0.5, w - 1, h - 1), 3, 3);
            if (Day.Band > 0)
            {
                double bar = (h - 4) * 0.55 * Day.Band / CalendarMonth.BandCount;
                drawingContext.DrawRectangle(new SolidColorBrush(_p.Use), null, new Rect(3, h - 2 - bar, w - 6, bar));
            }
            if (!Legend)
            {
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                var number = new FormattedText(Day.Date.Day.ToString(CultureInfo.CurrentCulture),
                    CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 12, new SolidColorBrush(_p.TextOn(back)), dpi);
                drawingContext.DrawText(number, new Point(4, 3));
            }
            if (Day.Outages > 0)
            {
                // a small triangle in the top corner: a shape, so that an outage does not rest on colour
                var tri = new StreamGeometry();
                using (StreamGeometryContext g = tri.Open())
                {
                    g.BeginFigure(new Point(w - 11, 4), isFilled: true, isClosed: true);
                    g.LineTo(new Point(w - 4, 4), true, false);
                    g.LineTo(new Point(w - 4, 11), true, false);
                }
                tri.Freeze();
                drawingContext.DrawGeometry(new SolidColorBrush(ink), null, tri);
            }
            if (IsKeyboardFocused)
            {
                drawingContext.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(_p.Text), 2) { DashStyle = DashStyles.Dash },
                    new Rect(2, 2, w - 4, h - 4), 2, 2);
            }
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            InvalidateVisual();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            InvalidateVisual();
        }
    }

    private sealed class CellPeer(DayCell owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => "CalendarDay";

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

        public void Invoke() => owner.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonUpEvent,
        });
    }
}
