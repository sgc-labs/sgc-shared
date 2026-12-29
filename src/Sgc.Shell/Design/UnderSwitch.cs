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
using System.Windows.Data;

namespace Sgc.Shell.Design;

/// <summary>
/// Holds what stands under a switch, a note or a nested option, so that it starts where the switch's words start, at every text size. It
/// is shown while what it holds is.
/// </summary>
public sealed class UnderSwitch : DockPanel
{
    private bool _nested;

    /// <summary>Makes one, one step in.</summary>
    public UnderSwitch() => StepIn();

    /// <summary>Whether the switch is itself a nested option, one step further in.</summary>
    public bool Nested
    {
        get => _nested;
        set
        {
            if (_nested == value) { return; }
            _nested = value;
            if (value) { StepIn(); }
            else { Children.RemoveAt(0); }
        }
    }

    // a switch's track and the gap to its words
    private void StepIn()
    {
        Step step = new() { Width = 44, Height = 1, Margin = new Thickness(0, 0, 12, 0) };
        TextScale.SetZoom(step, true);
        SetDock(step, Dock.Left);
        Children.Insert(0, step);
    }

    /// <inheritdoc />
    protected override void OnVisualChildrenChanged(DependencyObject visualAdded, DependencyObject visualRemoved)
    {
        base.OnVisualChildrenChanged(visualAdded, visualRemoved);
        if (visualAdded is null or Step) { return; }
        _ = SetBinding(VisibilityProperty, new Binding(nameof(Visibility)) { Source = visualAdded });
    }

    private sealed class Step : Border;
}
