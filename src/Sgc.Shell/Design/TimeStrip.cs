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
/// The places of <see cref="TrafficChart"/>'s list, each as wide as one bar. Fewer than there is room for stand at the right.
/// </summary>
internal sealed class TimeStrip : Panel
{
    /// <summary>How many there is room for. Set on the list, and inherited here.</summary>
    internal static readonly DependencyProperty RoomProperty = DependencyProperty.RegisterAttached("Room", typeof(int), typeof(TimeStrip),
        new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren) { child.Measure(availableSize); }
        return default;
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        int room = (int)GetValue(RoomProperty), before = room - InternalChildren.Count;
        double slot = finalSize.Width / room;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(new Rect((before + i) * slot, 0, slot, finalSize.Height));
        }
        return finalSize;
    }
}
