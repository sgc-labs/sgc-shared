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
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Sgc.Shell.Design;

/// <summary>
/// One or two buttons over the whole width (<c>DESIGN_SYSTEM.md</c> section 5): two have half each, or the last has all that the other
/// leaves (<see cref="LastLeads"/>). Where they do not fit side by side, as with large text, they stand under each other, each over the
/// whole width.
/// </summary>
public sealed class ButtonPair : Panel
{
    private const double Gap = 8;

    /// <summary>
    /// Whether the last button is the one the window is about: it has all the width the other leaves and, under each other, stands first,
    /// for the Tab key too.
    /// </summary>
    public static readonly DependencyProperty LastLeadsProperty = DependencyProperty.Register(nameof(LastLeads),
        typeof(bool), typeof(ButtonPair),
        new FrameworkPropertyMetadata(false,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    private bool _stacked;

    /// <summary>No buttons yet.</summary>
    public ButtonPair() => BrandParts.PressOnce(this);

    /// <summary>
    /// Whether the last button is the one the window is about: it has all the width the other leaves and, under each other, stands first,
    /// for the Tab key too.
    /// </summary>
    public bool LastLeads
    {
        get => (bool)GetValue(LastLeadsProperty);
        set => SetValue(LastLeadsProperty, value);
    }

    private bool LastFirst => _stacked && LastLeads;

    /// <summary>The buttons in the order they stand in, which the Tab key and a screen reader go by.</summary>
    protected override Visual GetVisualChild(int index) => base.GetVisualChild(LastFirst ? VisualChildrenCount - 1 - index : index);

    /// <inheritdoc />
    protected override void OnVisualChildrenChanged(DependencyObject visualAdded, DependencyObject visualRemoved)
    {
        base.OnVisualChildrenChanged(visualAdded, visualRemoved);
        if (visualRemoved is UIElement gone) { gone.IsVisibleChanged -= PassOn; }
        if (visualAdded is UIElement come) { come.IsVisibleChanged += PassOn; }
    }

    /// <summary>
    /// A button that goes while it has the keyboard gives it to the one that stays, or to the one that comes in its place.
    /// </summary>
    private void PassOn(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (InternalChildren.Cast<UIElement>().FirstOrDefault(c => c.IsFocused && c.Visibility != Visibility.Visible) is not { } gone)
        {
            return;
        }
        BrandParts.Give(gone, () => Seen().Find(c => c is { Visibility: Visibility.Visible, Focusable: true, IsEnabled: true }));
    }

    private List<UIElement> Seen()
    {
        List<UIElement> seen = [.. InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed)];
        if (LastFirst) { seen.Reverse(); }
        return seen;
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        _stacked = false;
        foreach (UIElement child in InternalChildren) { child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); }
        List<UIElement> seen = Seen();
        if (seen.Count == 0) { return new Size(0, 0); }
        double widest = seen.Max(c => c.DesiredSize.Width);
        double side = (LastLeads ? seen.Sum(c => c.DesiredSize.Width) : widest * seen.Count) + (Gap * (seen.Count - 1));
        if (side <= availableSize.Width + 0.1) { return new Size(side, seen.Max(c => c.DesiredSize.Height)); }
        _stacked = seen.Count > 1;
        // a label longer than the window wraps
        foreach (UIElement child in seen) { child.Measure(new Size(availableSize.Width, double.PositiveInfinity)); }
        return new Size(Math.Min(widest, availableSize.Width), seen.Sum(c => c.DesiredSize.Height) + (Gap * (seen.Count - 1)));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        List<UIElement> seen = Seen();
        double along = 0, pixel = 1 / VisualTreeHelper.GetDpi(this).DpiScaleX;
        // a whole number of the screen's points
        double half = Math.Floor(((finalSize.Width - (Gap * (seen.Count - 1))) / Math.Max(1, seen.Count) / pixel) + 0.001) * pixel;
        for (int i = 0; i < seen.Count; i++)
        {
            // the last has all that is left, so the pair ends where the window's other lines end
            double width = _stacked ? finalSize.Width
                : i == seen.Count - 1 ? Math.Max(0, finalSize.Width - along)
                : LastLeads ? seen[i].DesiredSize.Width
                : Math.Max(0, half);
            double height = _stacked ? seen[i].DesiredSize.Height : finalSize.Height;
            seen[i].Arrange(_stacked ? new Rect(0, along, width, height) : new Rect(along, 0, width, height));
            along += (_stacked ? height : width) + Gap;
        }
        foreach (UIElement child in InternalChildren) { if (child.Visibility == Visibility.Collapsed) { child.Arrange(default); } }
        return finalSize;
    }
}
