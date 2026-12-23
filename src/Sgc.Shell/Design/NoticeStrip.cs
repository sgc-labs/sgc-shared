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
using System.Windows.Media;
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>
/// The strip under the title bar of a main window (<c>DESIGN_SYSTEM.md</c> section 5): a <see cref="NoticeLine"/> on the card colour with a line below it, and along its foot
/// how far a download has come. It comes out from under the title bar and goes back there; the window gives it room from its picture. No room while there is nothing to say.
/// </summary>
public sealed class NoticeStrip : Decorator
{
    /// <summary>How much of the strip is out, 0 to 1: what the transition moves.</summary>
    internal static readonly DependencyProperty OutProperty = DependencyProperty.Register(
        "Out", typeof(double), typeof(NoticeStrip), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    private readonly NoticeLine _line = new();
    private readonly Image _last = new() { Stretch = Stretch.Fill, Visibility = Visibility.Collapsed };   // the words as they were, while the strip goes back
    private readonly Border _progress = new() { Height = 2, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed };
    private INotice? _notice;

    /// <summary>An empty strip, which takes no room; <see cref="Follow"/> gives it something to say.</summary>
    public NoticeStrip()
    {
        ClipToBounds = true;
        Visibility = Visibility.Collapsed;
        foreach (Button link in new[] { _line.First, _line.Second }) { link.FocusVisualStyle = BrandParts.Style("Link.Focus"); }   // a ring that stays inside the strip
        Grid words = new();
        _ = words.Children.Add(_line);
        _ = words.Children.Add(_last);
        Border card = new() { Child = words, Padding = new Thickness(28, 4, 28, 4), BorderThickness = new Thickness(0, 0, 0, 1) };
        card.SetResourceReference(Border.BackgroundProperty, "Brand.Card");
        card.SetResourceReference(Border.BorderBrushProperty, "Brand.Border");
        _progress.SetResourceReference(Border.BackgroundProperty, "Brand.Accent");
        Grid all = new();
        _ = all.Children.Add(card);
        _ = all.Children.Add(_progress);
        Child = all;
    }

    /// <summary>Raised when the link that had the keyboard is gone and there is no other: the window gives the keyboard a place (<see cref="NoticeLine.KeyboardLeft"/>).</summary>
    public event EventHandler? KeyboardLeft
    {
        add => _line.KeyboardLeft += value;
        remove => _line.KeyboardLeft -= value;
    }

    /// <summary>The sentence and its links.</summary>
    internal NoticeLine Line => _line;

    /// <summary>The line along the foot.</summary>
    internal FrameworkElement Progress => _progress;

    /// <summary>The picture of the last words.</summary>
    internal Image Last => _last;

    /// <summary>Shows a notice from now on, in place of the one before.</summary>
    /// <param name="notice">The notice; null for none, as when the window closes.</param>
    public void Follow(INotice? notice)
    {
        if (ReferenceEquals(notice, _notice)) { return; }
        if (_notice is not null)
        {
            _notice.Changed -= BeforeTheLine;
            _notice.Changed -= AfterTheLine;
        }
        _notice = notice;
        Ready();
        if (notice is not null) { notice.Changed += BeforeTheLine; }   // the line is told between the two
        _line.Follow(notice);
        if (notice is not null) { notice.Changed += AfterTheLine; }
        Show();
    }

    private void BeforeTheLine(object? sender, EventArgs e) => Ready();

    private void AfterTheLine(object? sender, EventArgs e) => Show();

    /// <summary>Before the line changes: words that come are said by the line at once, so the strip has its place by then; words about to go leave their picture.</summary>
    private void Ready()
    {
        if (_notice?.Words is not null)
        {
            Visibility = Visibility.Visible;
            return;
        }
        if (_line.Visibility != Visibility.Visible) { return; }
        _last.Width = _line.ActualWidth;
        _last.Height = _line.ActualHeight;
        _last.Source = BrandMotion.PictureOf(_line);
    }

    private void Show()
    {
        NoticeWords? now = _notice?.Words;
        if (now is not null)
        {
            Clear();
            Visibility = Visibility.Visible;
            _progress.Visibility = now.Progress is null ? Visibility.Collapsed : Visibility.Visible;
            BrandMotion.SetReach(_progress, now.Progress ?? 0);
            BrandMotion.Go(this, this, OutProperty, 1, BrandMotion.Normal, BrandMotion.EaseMove);
            return;
        }
        if (Visibility != Visibility.Visible) { return; }
        _last.Visibility = _last.Source is null ? Visibility.Collapsed : Visibility.Visible;
        BrandMotion.Go(this, this, OutProperty, 0, BrandMotion.Normal, BrandMotion.EaseMove, done: () =>
        {
            Visibility = Visibility.Collapsed;
            _progress.Visibility = Visibility.Collapsed;
            BrandMotion.SetReach(_progress, 0);
            Clear();
        });
    }

    private void Clear()
    {
        _last.Visibility = Visibility.Collapsed;
        _last.Source = null;
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        Child.Measure(new Size(constraint.Width, double.PositiveInfinity));
        return new Size(Child.DesiredSize.Width, Child.DesiredSize.Height * (double)GetValue(OutProperty));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        double whole = Child.DesiredSize.Height;
        Child.Arrange(new Rect(0, arrangeSize.Height - whole, arrangeSize.Width, whole));   // its foot leads
        return arrangeSize;
    }
}
