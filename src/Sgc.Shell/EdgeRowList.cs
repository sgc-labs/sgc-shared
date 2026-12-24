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

namespace Sgc.Shell;

/// <summary>
/// A list of <see cref="EdgeRow"/>s that read alike: when one row does not fit on a line, every row takes two, each value under its name.
/// </summary>
public sealed class EdgeRowList : StackPanel
{
    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        EdgeRow[] rows = [.. InternalChildren.OfType<EdgeRow>()];
        bool stack = false;
        foreach (EdgeRow row in rows)
        {
            row.SetValue(EdgeRow.StackedProperty, false);
            row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));   // what it would take on one line
            // words alone wrap in place and move nothing below
            bool hasButtons = row.Children.OfType<UIElement>().Count(c => c.Visibility != Visibility.Collapsed) > 1;
            stack |= hasButtons && row.DesiredSize.Width > constraint.Width + 0.01;
        }
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].SetValue(EdgeRow.StackedProperty, stack);
            rows[i].SetValue(EdgeRow.FollowedProperty, i < rows.Length - 1);
        }
        return base.MeasureOverride(constraint);
    }
}
