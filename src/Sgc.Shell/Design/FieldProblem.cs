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
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>
/// What is wrong with a number box, said under it: the problem mark, then the sentence it holds, in <c>Brand.Style.Text.FieldError</c>. In
/// the box's grid it spans the columns up to the box's, so it ends at the box's right edge. The box has <see cref="InputError"/>.
/// </summary>
public sealed class FieldProblem : DockPanel
{
    /// <summary>Makes one with its mark.</summary>
    public FieldProblem()
    {
        HorizontalAlignment = HorizontalAlignment.Right;
        StateMark mark = new()
        {
            Level = SummaryLevel.Problem,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        mark.SetResourceReference(StyleProperty, "Brand.Style.StateMark");
        SetDock(mark, Dock.Left);
        _ = Children.Add(mark);
    }
}
