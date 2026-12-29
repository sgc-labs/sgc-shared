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

namespace Sgc.Shell.Design;

/// <summary>
/// A window's picture over its words (<c>DESIGN_SYSTEM.md</c> section 5): the first child and the second. The words have the height they
/// need and the picture the rest, up to <see cref="Most"/>. The picture goes when less than <see cref="Least"/> is left for it, unless it
/// <see cref="Stays"/> and the words scroll under it. Words higher than all the room need a scroll area.
/// </summary>
public sealed class PictureRoom : Panel
{
    public static readonly DependencyProperty MostProperty = Register(nameof(Most), 160.0);

    public static readonly DependencyProperty LeastProperty = Register(nameof(Least), 46.0);

    public static readonly DependencyProperty GivesWayProperty = Register(nameof(GivesWay), false);

    public static readonly DependencyProperty StaysProperty = Register(nameof(Stays), false);

    private static DependencyProperty Register(string name,
        object value) => DependencyProperty.Register(name, value.GetType(), typeof(PictureRoom),
        new FrameworkPropertyMetadata(value,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public double Most
    {
        get => (double)GetValue(MostProperty);
        set => SetValue(MostProperty, value);
    }

    public double Least
    {
        get => (double)GetValue(LeastProperty);
        set => SetValue(LeastProperty, value);
    }

    /// <summary>The picture leaves its room to the words, as while Learn more is open.</summary>
    public bool GivesWay
    {
        get => (bool)GetValue(GivesWayProperty);
        set => SetValue(GivesWayProperty, value);
    }

    /// <summary>The picture stays at its least when the words want more, instead of going.</summary>
    public bool Stays
    {
        get => (bool)GetValue(StaysProperty);
        set => SetValue(StaysProperty, value);
    }

    /// <summary>The picture's height now; 0 while it is gone.</summary>
    internal double Picture { get; private set; }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count != 2) { throw new InvalidOperationException("A picture and the words under it, and nothing else."); }
        UIElement picture = InternalChildren[0], words = InternalChildren[1];
        words.Measure(availableSize);
        // without an end to the room the picture has the most it may
        double left = availableSize.Height - words.DesiredSize.Height;
        Picture = GivesWay || (left < Least && !Stays) ? 0 : Math.Min(Math.Max(left, Least), Most);
        // a scroll area decides here whether it scrolls, so it must know the room it will have
        if (left < Picture) { words.Measure(new Size(availableSize.Width, Math.Max(0, availableSize.Height - Picture))); }
        picture.Measure(new Size(availableSize.Width, Picture));
        double wide = double.IsInfinity(availableSize.Width) ? words.DesiredSize.Width : availableSize.Width;
        return new Size(wide, Picture + words.DesiredSize.Height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        UIElement picture = InternalChildren[0], words = InternalChildren[1];
        picture.Arrange(new Rect(0, 0, finalSize.Width, Picture));
        words.Arrange(new Rect(0, Picture, finalSize.Width, Math.Max(0, finalSize.Height - Picture)));
        return finalSize;
    }
}
