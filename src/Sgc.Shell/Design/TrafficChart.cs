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
using System.Windows.Media;
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>What went each way in one stretch of time.</summary>
/// <param name="Down">Bytes that came in.</param>
/// <param name="Up">Bytes that went out.</param>
public readonly record struct TrafficCount(double Down, double Up);

/// <summary>How the internet answered in one stretch of time.</summary>
/// <param name="Milliseconds">How long an answer took on average; null when none came.</param>
/// <param name="Lost">How much was lost, in percent.</param>
public readonly record struct TrafficLatency(double? Milliseconds, double Lost);

/// <summary>One stretch of time in a <see cref="TrafficChart"/>: a day, or five minutes.</summary>
/// <param name="At">When it began. The same stretch has the same time whenever the chart is shown anew.</param>
/// <param name="Words">What stands under the bars while it is pointed at or chosen.</param>
public sealed record TrafficTime(DateTime At, string Words)
{
    /// <summary>A second line under the first, or ''.</summary>
    public string More { get; init; } = string.Empty;

    /// <summary>What went each way; null when nobody counted.</summary>
    public TrafficCount? Count { get; init; }

    /// <summary>How the internet answered; null when it was not measured.</summary>
    public TrafficLatency? Latency { get; init; }

    /// <summary>What stands under the latency while this is pointed at or chosen, or ''.</summary>
    public string LatencyWords { get; init; } = string.Empty;
}

/// <summary>What a <see cref="TrafficChart"/> shows.</summary>
/// <param name="Name">The list's name to a screen reader, such as "Data by day".</param>
/// <param name="Room">How many stretches there is room for. Fewer start from the left, so a bar never changes its width.</param>
/// <param name="Page">How many Page Up and Page Down go.</param>
/// <param name="Each">How long one is, for the scale: "a day", "in 5 min".</param>
/// <param name="Times">The stretches, oldest first, with none missing between them.</param>
public sealed record TrafficSpan(string Name, int Room, int Page, string Each, IReadOnlyList<TrafficTime> Times)
{
    /// <summary>The words under the bars: at the left, in the middle, at the right.</summary>
    public (string From, string Middle, string To) Ends { get; init; } = (string.Empty, string.Empty, string.Empty);

    /// <summary>What stands under the bars while nothing is pointed at or chosen. With '' no words stand there at all.</summary>
    public string AtRest { get; init; } = string.Empty;

    /// <summary>A second line under <see cref="AtRest"/>, or ''.</summary>
    public string MoreAtRest { get; init; } = string.Empty;

    /// <summary>What stands in place of the chart when there are no times.</summary>
    public string Nothing { get; init; } = "Nothing counted yet.";

    /// <summary>What stands under the latency while nothing is pointed at or chosen. With '' there is no latency.</summary>
    public string LatencyAtRest { get; init; } = string.Empty;

    /// <summary>Whether the last one is still counting: its bars are paler where they are wide enough for it.</summary>
    public bool LastIsCounting { get; init; }

    /// <summary>Whether the bars take about half the height, to leave room for the latency.</summary>
    public bool Low { get; init; }
}

/// <summary>
/// Data over time as bars both ways from one line, and under them, when it was measured, how fast the internet answered.
/// <para>One stretch at a time is said in words: the one pointed at, else the one the keyboard is on, else <see cref="TrafficSpan.AtRest"/>
/// or the one chosen last. To the keyboard and a screen reader it is one list.</para>
/// </summary>
public sealed class TrafficChart : Control
{
    /// <summary>What stands above the bars at the left, beside the scale: the choice of what is shown.</summary>
    public static readonly DependencyProperty LeadProperty = DependencyProperty.Register(nameof(Lead), typeof(object),
        typeof(TrafficChart), new PropertyMetadata(null));

    private readonly List<DateTime> _listed = [];   // the times of the list's items
    private TrafficSpan? _span;
    private ListBox? _list;
    private TrafficBars? _bars;
    private LatencyLine? _latency;
    private FrameworkElement? _focus;
    private int _pointed = -1;
    private Point? _mouse;
    private DateTime? _chosen;   // null: the last one, also when another comes
    private bool _filling;

    /// <summary>Creates the part with its own look.</summary>
    public TrafficChart() => Style = BrandParts.Style("TrafficChart", "TrafficParts.xaml");

    /// <summary>What stands above the bars at the left, beside the scale: the choice of what is shown.</summary>
    public object? Lead { get => GetValue(LeadProperty); set => SetValue(LeadProperty, value); }

    private IReadOnlyList<TrafficTime> Times => _span?.Times ?? [];

    /// <summary>
    /// Shows these times. The choice and the keyboard stay where they are as long as that time is still shown, and a screen reader says
    /// nothing of it. Another <see cref="TrafficSpan.Name"/> is another list, with nothing chosen.
    /// </summary>
    public void Show(TrafficSpan span)
    {
        ArgumentNullException.ThrowIfNull(span);
        if (span.Times.Count > span.Room)
        {
            throw new ArgumentException($"{span.Times.Count} times do not fit in {span.Room}", nameof(span));
        }
        bool other = _span?.Name != span.Name;
        if (other) { (_chosen, _pointed) = (null, -1); }
        _span = span;
        Fill(other);
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _listed.Clear();
        _list = GetTemplateChild("AList") as ListBox;
        _bars = GetTemplateChild("ABars") as TrafficBars;
        _latency = GetTemplateChild("ALatency") as LatencyLine;
        _focus = GetTemplateChild("AFocus") as FrameworkElement;
        if (_list is not null)
        {
            _list.SelectionChanged += (_, _) => Chosen();
            _list.PreviewKeyDown += OnListKey;
            _list.GotKeyboardFocus += (_, e) => Reached(e.NewFocus);
            _list.IsKeyboardFocusWithinChanged += (_, e) => FocusMoved((bool)e.NewValue);
            _list.RequestBringIntoView += OnBringIntoView;
            Follow(_list);
        }
        if (_latency is not null) { Follow(_latency); }
        Fill(true);
    }

    /// <summary>For the tests: where the mouse was last heard of, or null.</summary>
    internal Point? Mouse => _mouse;

    /// <summary>WPF tells of a mouse that did not move each time the window is laid out: that says nothing new.</summary>
    internal void Pointer(Point? inWindow, double x)
    {
        if (inWindow is not null && inWindow == _mouse) { return; }
        _mouse = inWindow;
        Point(x);
    }

    internal void Point(double x)
    {
        int at = -1;
        if (x >= 0 && _span is { } span && _list is { ActualWidth: > 0 } list)
        {
            at = (int)(x / list.ActualWidth * span.Room) - (span.Room - Times.Count);
        }
        if (at < 0 || at >= Times.Count) { at = -1; }
        if (at == _pointed) { return; }
        _pointed = at;
        Say();
    }

    /// <summary>One of them to a screen reader: all that is said of it under the chart.</summary>
    internal static string Spoken(TrafficTime time) =>
        string.Join(", ", new[] { time.Words, time.More, time.LatencyWords }.Where(static t => t.Length > 0));

    private void Follow(FrameworkElement area)
    {
        area.MouseMove += (_, e) => Pointer(e.GetPosition(null), e.GetPosition(area).X);
        area.MouseLeave += (_, _) => Pointer(null, -1);
    }

    private void Fill(bool other)
    {
        if (_list is null || _bars is null || _latency is null) { return; }
        _filling = true;   // the keyboard can leave the list on the way, while its items and the times are not the same
        IReadOnlyList<TrafficTime> times = Times;
        bool any = times.Count > 0;
        DependencyObject scope = FocusManager.GetFocusScope(_list);
        ListBoxItem? holder = FocusManager.GetFocusedElement(scope) is ListBoxItem item && _list.Items.Contains(item) ? item : null;
        if (holder is not null && !any) { BrandParts.PassOn(holder); }
        // the keyboard stays on its time when a new last one comes: going along would be said each time
        if (holder is not null && any && !other) { _chosen ??= _listed[_list.Items.IndexOf(holder)]; }
        bool lead = Lead is UIElement { Visibility: Visibility.Visible };   // another choice may have something to show
        Shown("AHead", any || lead);
        Shown("ATop", any);
        Shown("AWords", any && _span is { AtRest.Length: > 0 });
        Shown("AList", any);
        Shown("AEnds", any);
        Shown("ANothing", !any);
        Shown("ALatencyPart", any && _span is { LatencyAtRest.Length: > 0 });
        if (_span is not null && GetTemplateChild("ANothing") is SaidText nothing) { nothing.Text = _span.Nothing; }
        if (any && _span is { } span)
        {
            _bars.Show(times, span);
            string top = Formats.FormatTotal(_bars.Top);
            Put("ATop", top);
            if (GetTemplateChild("ATop") is TextBlock scale) { AutomationProperties.SetName(scale, $"Scale up to {top} {span.Each}"); }
            Put("AFrom", span.Ends.From);
            Put("AMiddle", span.Ends.Middle);
            Put("ATo", span.Ends.To);
            Room("ASays", times.Select(static t => t.Words).Append(span.AtRest));
            Room("AMore", times.Select(static t => t.More).Append(span.MoreAtRest));
            Room("ALatencySays", times.Select(static t => t.LatencyWords).Append(span.LatencyAtRest));
            Shown("AMorePart", times.Any(static t => t.More.Length > 0));
            AutomationProperties.SetName(_list, span.Name);
            AutomationProperties.SetHelpText(_list, span.AtRest);
            _list.SetValue(TimeStrip.RoomProperty, span.Room);
        }
        else { _bars.ShowNone(low: lead); }
        if (any && _span is { LatencyAtRest.Length: > 0 } measured)
        {
            _latency.Show(times, measured.Room);
            Put("ALatencyTop", $"max {Quality.FormatMs(_latency.Top)}");
        }

        int at = times.Count - 1;
        if (_chosen is { } chosen)
        {
            int kept = Index(times, chosen);
            if (kept >= 0) { at = kept; }
            if (at == times.Count - 1) { _chosen = null; }
        }
        List(_list.Items, times, other);
        _list.SelectedIndex = at;
        if (_pointed >= times.Count) { _pointed = -1; }
        if (holder is not null && at >= 0 && !ReferenceEquals(_list.Items[at], holder))
        {
            _list.UpdateLayout();   // one just added takes the keyboard only once it stands in the list
            FocusManager.SetFocusedElement(scope, (ListBoxItem)_list.Items[at]);
        }
        _filling = false;
        Names(quiet: true);
        Say();
    }

    /// <summary>An item for each time. One that is still shown keeps its item, so the keyboard on it does not move.</summary>
    private void List(ItemCollection items, IReadOnlyList<TrafficTime> times, bool other)
    {
        if (other)
        {
            items.Clear();
            _listed.Clear();
        }
        for (int i = _listed.Count - 1; i >= 0; i--)
        {
            if (Index(times, _listed[i]) < 0)
            {
                items.RemoveAt(i);
                _listed.RemoveAt(i);
            }
        }
        for (int i = 0; i < times.Count; i++)
        {
            if (i < _listed.Count && _listed[i] == times[i].At) { continue; }
            items.Insert(i, new ListBoxItem());
            _listed.Insert(i, times[i].At);
        }
    }

    private static int Index(IReadOnlyList<TrafficTime> times, DateTime at)
    {
        for (int i = 0; i < times.Count; i++) { if (times[i].At == at) { return i; } }
        return -1;
    }

    /// <summary>
    /// A screen reader says a new name of the item it is on, so that one keeps its name until the keyboard goes there again.
    /// </summary>
    private void Names(bool quiet)
    {
        for (int i = 0; _list is not null && i < _listed.Count; i++)
        {
            ListBoxItem item = (ListBoxItem)_list.Items[i];
            string name = Spoken(Times[i]);
            if (AutomationProperties.GetName(item) == name
                || (quiet && item.IsKeyboardFocused && AutomationProperties.GetName(item).Length > 0))
            {
                continue;
            }
            AutomationProperties.SetName(item, name);
        }
    }

    private void Chosen()
    {
        if (_filling || _list is null) { return; }
        int at = _list.SelectedIndex, last = Times.Count - 1;
        if (at < 0 && last >= 0)
        {
            // one is always chosen: Ctrl with a click or the space bar takes the choice away, and the keyboard would have nowhere to stop
            at = _chosen is { } chosen ? Index(Times, chosen) : last;
            _filling = true;
            _list.SelectedIndex = at;
            _filling = false;
        }
        _chosen = at >= 0 && at < last ? Times[at].At : null;
        Say();
    }

    /// <summary>Puts one in words, marks it in both charts, and makes the chosen one the list's one stop.</summary>
    private void Say()
    {
        if (_list is null || _bars is null || _latency is null || _span is null) { return; }
        for (int i = 0; i < _list.Items.Count; i++) { ((ListBoxItem)_list.Items[i]).IsTabStop = i == _list.SelectedIndex; }
        int said = _pointed >= 0 ? _pointed
            : _list.IsKeyboardFocusWithin ? _list.SelectedIndex
            : -1;
        (_bars.Marked, _latency.Marked) = (said, said);
        TrafficTime? one = said >= 0 ? Times[said] : null;
        Put("ASays", one?.Words ?? _span.AtRest);
        Put("AMore", one?.More ?? _span.MoreAtRest);
        Put("ALatencySays", said >= 0 && one!.LatencyWords.Length > 0 ? one.LatencyWords : _span.LatencyAtRest);
    }

    private void FocusMoved(bool here)
    {
        // the ring is for the keyboard: a press with the mouse marks the time, and that is enough
        if (_focus is not null)
        {
            _focus.Visibility = here && InputManager.Current.MostRecentInputDevice is not MouseDevice
                ? Visibility.Visible
                : Visibility.Hidden;
        }
        if (_filling) { return; }
        if (!here) { Names(quiet: false); }
        Say();
    }

    // a screen reader can put the keyboard on one without choosing it
    private void Reached(IInputElement on)
    {
        if (!_filling && on is ListBoxItem item && _list!.Items.IndexOf(item) is >= 0 and int at) { _list.SelectedIndex = at; }
    }

    private void OnListKey(object sender, KeyEventArgs e)
    {
        if (_list is null || _span is null || Times.Count == 0 || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Windows)) != 0)
        {
            return;
        }
        int now = _list.SelectedIndex, last = Times.Count - 1;
        int to = e.Key switch
        {
            Key.Left => now - 1,
            Key.Right => now + 1,
            Key.PageUp => now - _span.Page,
            Key.PageDown => now + _span.Page,
            Key.Home => 0,
            Key.End => last,
            Key.Up or Key.Down => now,   // they stand side by side: these do nothing, and do not leave the list
            _ => int.MinValue,
        };
        if (to == int.MinValue) { return; }
        e.Handled = true;
        to = Math.Clamp(to, 0, last);
        _pointed = -1;   // the keyboard's is the one said, wherever the pointer happens to rest
        if (_focus is not null) { _focus.Visibility = Visibility.Visible; }
        _list.SelectedIndex = to;
        _ = ((ListBoxItem)_list.Items[to]).Focus();
        Names(quiet: true);   // the one just left has a name to catch up with
        Say();
    }

    /// <summary>A time that asks to be seen shows the whole chart with its words, not only its own strip.</summary>
    private void OnBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (ReferenceEquals(e.TargetObject, this)) { return; }
        e.Handled = true;
        if (InputManager.Current.MostRecentInputDevice is not MouseDevice) { BringIntoView(); }
    }

    /// <summary>Keeps room for the longest of these, so that nothing under the words moves away from the pointer.</summary>
    private void Room(string name, IEnumerable<string> all)
    {
        if (GetTemplateChild(name) is not TextBlock shown) { return; }
        string[] each = [.. all.Distinct()];
        int most = each.Max(static words => words.Length);
        Typeface face = new(shown.FontFamily, shown.FontStyle, shown.FontWeight, shown.FontStretch);
        // about as many letters can be wider
        Put(name + "Room", each.Where(words => words.Length > most - 4).MaxBy(Wide) ?? string.Empty);

        double Wide(string words) =>
            new FormattedText(words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, shown.FontSize, Brushes.Black, 1).Width;
    }

    private void Put(string name, string words)
    {
        if (GetTemplateChild(name) is TextBlock text && text.Text != words) { text.Text = words; }
    }

    private void Shown(string name, bool on)
    {
        if (GetTemplateChild(name) is UIElement element) { element.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
    }
}
