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
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>What was counted on one day. No connections and no data is the same as a day that is not there: nothing counted.</summary>
/// <param name="Day">The day; its time is not looked at.</param>
/// <param name="Connections">How many connections.</param>
/// <param name="Bytes">How much data they used.</param>
public readonly record struct DayCount(DateTime Day, long Connections, double Bytes)
{
    /// <summary>Whether anything was counted.</summary>
    public bool Counted => Connections > 0 || Bytes > 0;
}

/// <summary>
/// The last 30 days, today included, as two rows of bars, connections and data. One day at a time is said in words under them: the one
/// pointed at, else the one chosen, else today. To the keyboard and a screen reader it is one list of days, with one stop.
/// </summary>
public sealed class DayChart : Control
{
    /// <summary>How many days there is room for. Fewer days start from the left, so a bar never changes its width.</summary>
    internal const int Slots = 30;

    private const int Week = 7;
    private static readonly double[] s_steps = [1, 1.5, 2, 3, 4, 5, 6, 8, 10];

    private List<DayCount> _days = [];
    private ListBox? _list;
    private DayBars? _connections;
    private DayBars? _data;
    private FrameworkElement? _focus;
    private int _pointed = -1;
    private Point? _mouse;
    private DateTime? _chosen;   // null: today, also when the day turns
    private bool _filling;

    /// <summary>Creates the part with its own look.</summary>
    public DayChart() => Style = BrandParts.Style("DayChart", "DayChart.xaml");

    /// <summary>The days it shows, the last one today.</summary>
    internal IReadOnlyList<DayCount> Days => _days;

    /// <summary>The day the line of words is about.</summary>
    private int Said => _pointed >= 0 ? _pointed : _list?.SelectedIndex ?? -1;

    /// <summary>
    /// Shows what was counted, in any order; days missing between the first one and <paramref name="today"/> are days nobody counted, and
    /// days more than 29 back are left out. Two counts of one day are added together. A chosen day stays chosen and the keyboard stays
    /// where it is; with no day left it goes on to what comes next.
    /// </summary>
    /// <param name="counted">What was counted on each day.</param>
    /// <param name="today">Today, which is still counting.</param>
    public void Show(IEnumerable<DayCount> counted, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(counted);
        DateTime last = today.Date, from = last.AddDays(1 - Slots);
        Dictionary<DateTime, DayCount> known = [];
        foreach (DayCount day in counted)
        {
            if (day.Counted && day.Day.Date >= from && day.Day.Date <= last)
            {
                DayCount before = known.TryGetValue(day.Day.Date, out DayCount one) ? one : default;
                known[day.Day.Date] = new DayCount(day.Day.Date, before.Connections + day.Connections, before.Bytes + day.Bytes);
            }
        }
        List<DayCount> days = [];
        if (known.Count > 0)
        {
            for (DateTime day = known.Keys.Min(); day <= last; day = day.AddDays(1))
            {
                days.Add(known.TryGetValue(day, out DayCount one) ? one : new DayCount(day, 0, 0));
            }
        }
        _days = days;
        Fill();
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _list = GetTemplateChild("AList") as ListBox;
        _connections = GetTemplateChild("AConnections") as DayBars;
        _data = GetTemplateChild("AData") as DayBars;
        _focus = GetTemplateChild("AFocus") as FrameworkElement;
        if (_list is not null)
        {
            _list.SelectionChanged += (_, _) => Chosen();
            _list.PreviewKeyDown += OnListKey;
            _list.MouseMove += (_, e) => Pointer(e.GetPosition(null), e.GetPosition(_list).X);
            _list.MouseLeave += (_, _) => Pointer(null, -1);
            _list.GotKeyboardFocus += (_, e) => Reached(e.NewFocus);
            _list.IsKeyboardFocusWithinChanged += (_, e) => FocusMoved((bool)e.NewValue);
            _list.RequestBringIntoView += OnBringIntoView;
        }
        Fill();
    }

    /// <summary>The scale's top: a round number no lower than the tallest day.</summary>
    internal static double Top(double most)
    {
        double ten = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(most, 1))));
        foreach (double step in s_steps)
        {
            if (step * ten >= most && step * ten % 1 is 0) { return step * ten; }
        }
        return 10 * ten;
    }

    /// <summary>One day in words: what stands under the chart, and the day's name to a screen reader.</summary>
    internal string Says(int at)
    {
        DayCount day = _days[at];
        string when = at == _days.Count - 1 ? "Today so far" : Date(day.Day);
        return when + ", " + (day.Counted ? $"{Connections(day)}, {Formats.FormatTotal(day.Bytes)} data used" : "nothing counted");
    }

    private static string Connections(DayCount day) =>
        day.Connections.ToString("N0", CultureInfo.CurrentCulture) + (day.Connections == 1 ? " connection" : " connections");

    private static string Date(DateTime day) => day.ToString("d MMM", CultureInfo.CurrentCulture);

    private void Fill()
    {
        if (_list is null || _connections is null || _data is null) { return; }
        bool any = _days.Count > 0, full = _days.Count == Slots;
        DependencyObject scope = FocusManager.GetFocusScope(_list);
        ListBoxItem? holder = FocusManager.GetFocusedElement(scope) is ListBoxItem item && _list.Items.Contains(item) ? item : null;
        if (holder is not null && !any) { BrandParts.PassOn(holder); }
        Shown("ABody", any);
        Shown("ANothing", !any);
        if (any)
        {
            double connections = Top(_days.Max(d => (double)d.Connections)), data = Top(Math.Max(1000, _days.Max(d => d.Bytes)));
            Put("AHeading", full ? "Last 30 days" : "Day by day");
            Put("AConnectionsTop", "0–" + connections.ToString("N0", CultureInfo.CurrentCulture));   // the top alone was read as a total
            Put("ADataTop", "0–" + Formats.FormatTotal(data));
            Put("AFrom", _days.Count == 1 ? "Today" : Date(_days[0].Day));
            Put("ATo", full ? "Today" : string.Empty);
            _connections.Show([.. _days.Select(d => d.Counted ? (double?)d.Connections : null)], connections);
            _data.Show([.. _days.Select(d => d.Counted ? (double?)d.Bytes : null)], data);
            DayCount most = _days.Aggregate((a, b) => b.Connections > a.Connections ? b : a);
            AutomationProperties.SetHelpText(_list,
                most.Connections > 0
                    ? $"Most {(most.Day == _days[_days.Count - 1].Day ? "today" : "on " + Date(most.Day))}, {Connections(most)}."
                    : string.Empty);
        }

        int at = _days.Count - 1;
        if (_chosen is { } chosen)
        {
            int kept = _days.FindIndex(d => d.Day == chosen);
            if (kept >= 0) { at = kept; } else { _chosen = null; }
        }
        _filling = true;
        while (_list.Items.Count > _days.Count) { _list.Items.RemoveAt(_list.Items.Count - 1); }
        while (_list.Items.Count < _days.Count) { _ = _list.Items.Add(new ListBoxItem()); }
        for (int i = 0; i < _days.Count; i++) { AutomationProperties.SetName((ListBoxItem)_list.Items[i], Says(i)); }
        _list.SelectedIndex = at;
        _filling = false;
        if (_pointed >= _days.Count) { _pointed = -1; }
        if (holder is not null && at >= 0)
        {
            _list.UpdateLayout();   // a day just added takes the keyboard only once it stands in the list
            FocusManager.SetFocusedElement(scope, (ListBoxItem)_list.Items[at]);
        }
        Say();
    }

    private void Chosen()
    {
        if (_filling || _list is null) { return; }
        int at = _list.SelectedIndex;
        if (at < 0 && _days.Count > 0)
        {
            // one day is always chosen: Ctrl with a click or the space bar takes the choice away, and the keyboard would have nowhere to
            // stop
            at = _chosen is { } chosen ? _days.FindIndex(d => d.Day == chosen) : _days.Count - 1;
            _filling = true;
            _list.SelectedIndex = at;
            _filling = false;
        }
        _chosen = at >= 0 && at < _days.Count - 1 ? _days[at].Day : null;
        Say();
    }

    /// <summary>
    /// Puts the day in words, marks it in both rows, and makes the chosen one the list's one stop. Today is marked only once somebody
    /// points or comes to it.
    /// </summary>
    private void Say()
    {
        if (_list is null || _connections is null || _data is null) { return; }
        int said = Math.Min(Said, _days.Count - 1);   // the keyboard can leave a day while the days are being changed
        for (int i = 0; i < _list.Items.Count; i++) { ((ListBoxItem)_list.Items[i]).IsTabStop = i == _list.SelectedIndex; }
        if (said >= 0) { Put("ADay", Says(said)); }
        _connections.Marked = _data.Marked = _pointed >= 0 || _chosen is not null || _list.IsKeyboardFocusWithin ? said : -1;
    }

    /// <summary>
    /// The mouse at a place in the window and across the chart. WPF also tells of a mouse that did not move, each time the window is laid
    /// out.
    /// </summary>
    internal void Pointer(Point? inWindow, double x)
    {
        if (inWindow is not null && inWindow == _mouse) { return; }
        _mouse = inWindow;
        Point(x);
    }

    internal void Point(double x)
    {
        int at = x < 0 || _list is null || _list.ActualWidth <= 0 ? -1 : (int)(x / _list.ActualWidth * Slots);
        if (at >= _days.Count) { at = -1; }
        if (at == _pointed) { return; }
        _pointed = at;
        Say();
    }

    private void FocusMoved(bool here)
    {
        // the ring is for the keyboard: a press with the mouse marks the day, and that is enough
        if (_focus is not null)
        {
            _focus.Visibility = here && InputManager.Current.MostRecentInputDevice is not MouseDevice
                ? Visibility.Visible
                : Visibility.Hidden;
        }
        Say();
    }

    // a screen reader can put the keyboard on a day without choosing it
    private void Reached(IInputElement on)
    {
        if (_filling || on is not ListBoxItem item || _list!.Items.IndexOf(item) is not (>= 0 and int at) || at == _list.SelectedIndex)
        {
            return;
        }
        _pointed = -1;
        _list.SelectedIndex = at;
    }

    private void OnListKey(object sender, KeyEventArgs e)
    {
        if (_list is null || _days.Count == 0 || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Windows)) != 0) { return; }
        int now = _list.SelectedIndex, last = _days.Count - 1;
        int to = e.Key switch
        {
            Key.Left => now - 1,
            Key.Right => now + 1,
            Key.PageUp => now - Week,
            Key.PageDown => now + Week,
            Key.Home => 0,
            Key.End => last,
            Key.Up or Key.Down => now,   // days stand side by side: these do nothing, and do not leave the list
            _ => int.MinValue,
        };
        if (to == int.MinValue) { return; }
        e.Handled = true;
        to = Math.Clamp(to, 0, last);
        _pointed = -1;   // the keyboard's day is the one said, wherever the pointer happens to rest
        if (_focus is not null) { _focus.Visibility = Visibility.Visible; }
        _list.SelectedIndex = to;
        _ = ((ListBoxItem)_list.Items[to]).Focus();
        Say();
    }

    /// <summary>A day that asks to be seen shows the whole chart with its words, not only its own strip.</summary>
    private void OnBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (ReferenceEquals(e.TargetObject, this)) { return; }
        e.Handled = true;
        if (InputManager.Current.MostRecentInputDevice is not MouseDevice) { BringIntoView(); }
    }

    private void Put(string name, string words)
    {
        if (GetTemplateChild(name) is TextBlock text) { text.Text = words; }
    }

    private void Shown(string name, bool on)
    {
        if (GetTemplateChild(name) is UIElement element) { element.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
    }
}
