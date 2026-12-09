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
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Core;

namespace Sgc.Shell;

/// <summary>
/// The 12-month chart in History (issue sgc-labs/MALP#8): twelve bars, oldest first, each the period's use, with the allowance as a dashed line when
/// one is set. Hovering a bar says its total (<see cref="MonthBar.Tip"/>). It is drawn like the 30-day chart: rounded bars on a baseline,
/// a scale at the top, and a label under each bar. A period the history only began part way through, and the one still running, are
/// drawn with a lighter fill and a dashed outline, so that they do not pass for a light month by colour alone. Screen readers are told the
/// summary as the name and every bar as the help text; <see cref="AllText"/> is the same for a Copy as text button.
/// </summary>
public sealed class MonthChartView : FrameworkElement
{
    /// <summary>The text colour; inherited from the window, so the chart follows its theme (see <see cref="HistoryPalette.Resolve"/>).</summary>
    public static readonly DependencyProperty ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner(typeof(MonthChartView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    private const double LabelBand = 20;
    private const double ScaleWidth = 70;

    private MonthChart? _chart;
    private int _hover = -1;

    /// <summary>Makes a chart that shows nothing until <see cref="Show"/> gives it figures.</summary>
    public MonthChartView()
    {
        Height = 150;
        MinWidth = 240;
        Focusable = true;
        SnapsToDevicePixels = true;
        AutomationProperties.SetName(this, "Chart, last 12 months: nothing recorded yet");
        ColourFollower.RedrawWhileLoaded(this, InvalidateVisual);   // a contrast theme's colours are read as the chart is drawn
    }

    /// <summary>The text colour.</summary>
    public Brush? Foreground
    {
        get => (Brush?)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>The chart shown, or null before one is given.</summary>
    public MonthChart? Chart => _chart;

    /// <summary>The bar the pointer is over, 0 for the oldest, or -1 for none.</summary>
    public int HoverIndex => _hover;

    /// <summary>Every bar in words, one a line, as a screen reader gets it and a Copy as text button can give it.</summary>
    public string AllText => _chart is null ? string.Empty : string.Join(Environment.NewLine, _chart.Bars.Select(b => b.Tip));

    /// <summary>Gives the chart its figures, and the screen-reader name and help with them.</summary>
    /// <param name="chart">The chart from <see cref="MonthChart.Build"/>.</param>
    public void Show(MonthChart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        _chart = chart;
        _hover = -1;
        ToolTip = null;
        AutomationProperties.SetName(this, chart.Summary);
        AutomationProperties.SetHelpText(this, AllText);
        InvalidateVisual();
    }

    /// <summary>The bar over a point of the chart (across, from its left edge), or -1 when it is over none.</summary>
    /// <param name="x">Across, from the left edge.</param>
    public int BarAt(double x)
    {
        if (_chart is null) { return -1; }
        (double left, double slot) = Plot(ActualWidth);
        int i = (int)Math.Floor((x - left) / slot);
        return i >= 0 && i < _chart.Bars.Count ? i : -1;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Hover(BarAt(e.GetPosition(this).X));
    }

    /// <inheritdoc />
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Hover(-1);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new ChartPeer(this);

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        base.OnRender(drawingContext);
        MonthChart? chart = _chart;
        double w = ActualWidth, h = ActualHeight;
        if (chart is null || w < 40 || h < 60) { return; }
        HistoryPalette p = HistoryPalette.Resolve(HistoryPalette.ColorOf(Foreground), Contrast.IsHigh);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var text = new SolidColorBrush(p.Text);
        var use = new SolidColorBrush(p.Use);
        var faint = new Pen(new SolidColorBrush(Color.FromArgb(p.High ? (byte)255 : (byte)80, p.Text.R, p.Text.G, p.Text.B)), 1);
        (double left, double slot) = Plot(w);
        double top = 6, baseline = h - LabelBand, span = baseline - top;
        drawingContext.DrawLine(faint, new Point(left, baseline + 0.5), new Point(w, baseline + 0.5));
        drawingContext.DrawText(Label(chart.ScaleText, text, dpi), new Point(2, top - 4));
        double barW = Math.Max(4, slot - 6);
        for (int i = 0; i < chart.Bars.Count; i++)
        {
            MonthBar bar = chart.Bars[i];
            double x = left + i * slot + (slot - barW) / 2;
            double bh = chart.Fraction(bar) * span;
            if (bar.HasData && bh >= 0.5)
            {
                bool unfinished = bar.Partial || !bar.Complete;
                Color fill = unfinished ? HistoryPalette.Blend(p.Surface, p.Use, p.High ? 0.0 : 0.45) : p.Use;
                Pen? pen = unfinished ? new Pen(use, 1.5) { DashStyle = new DashStyle([3, 2], 0) } : null;
                drawingContext.DrawRoundedRectangle(new SolidColorBrush(fill), pen, new Rect(x, baseline - bh, barW, bh), 1.5, 1.5);
            }
            else if (bar.HasData) { drawingContext.DrawRectangle(use, null, new Rect(x, baseline - 1, barW, 1)); }
            if (i == _hover) { drawingContext.DrawRectangle(null, new Pen(text, 1.5), new Rect(left + i * slot + 1, top, slot - 2, span + 1)); }
            // a label under every bar when they fit, else every other one; the running period is always named
            if (slot >= 34 || (chart.Bars.Count - 1 - i) % 2 == 0)
            {
                FormattedText t = Label(bar.Label, text, dpi);
                drawingContext.DrawText(t, new Point(left + i * slot + (slot - t.Width) / 2, baseline + 3));
            }
        }
        if (chart.LimitFraction is double lf)
        {
            double y = baseline - lf * span;
            var limit = new SolidColorBrush(p.Limit);
            drawingContext.DrawLine(new Pen(limit, 2) { DashStyle = new DashStyle([5, 3], 0) }, new Point(left, y), new Point(w, y));
            FormattedText lt = Label("allowance", limit, dpi);
            drawingContext.DrawText(lt, new Point(2, Math.Clamp(y - lt.Height - 1, 0, baseline - lt.Height)));
        }
    }

    private static FormattedText Label(string s, Brush brush, double dpi) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, brush, dpi);

    // where the bars start across and how wide each one's slot is
    private static (double Left, double Slot) Plot(double width)
    {
        double left = Math.Min(ScaleWidth, width / 4);
        return (left, Math.Max(1, (width - left) / MonthChart.Count));
    }

    private void Hover(int i)
    {
        if (i == _hover) { return; }
        _hover = i;
        ToolTip = i >= 0 && _chart is not null ? _chart.Bars[i].Tip : null;
        InvalidateVisual();
    }

    private sealed class ChartPeer(MonthChartView owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(MonthChartView);
    }
}
