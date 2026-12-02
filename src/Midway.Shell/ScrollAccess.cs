// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Midway.Shell;

/// <summary>
/// Makes a window's text reachable from the keyboard and fit for the screen. A scroll viewer that nobody can focus can only be moved
/// with a mouse wheel, so a person on a small screen, or with long sentences, who uses only the keyboard could not read the rest.
/// </summary>
public static class ScrollAccess
{
    /// <summary>
    /// Lets the keyboard reach a scroll viewer exactly while there is something to scroll to (Tab to it, then the arrow, Page and
    /// Home/End keys move it), and gives it a name for a screen reader. While everything fits it is not a stop, so Tab skips it.
    /// </summary>
    /// <param name="viewer">The scroll viewer.</param>
    /// <param name="name">What a screen reader calls it, such as "About Puddle Jumper, scrolling text".</param>
    public static void KeyboardReachable(ScrollViewer viewer, string name)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        AutomationProperties.SetName(viewer, name);
        Update(viewer);
        viewer.ScrollChanged += (_, _) => Update(viewer);
        viewer.SizeChanged += (_, _) => Update(viewer);
    }

    /// <summary>Keeps a window from being taller than the screen's usable area (a window that is, has its lower part, and its buttons, off the screen).</summary>
    /// <param name="window">The window.</param>
    public static void FitToScreen(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.MaxHeight = Math.Max(window.MinHeight, SystemParameters.WorkArea.Height);
    }

    private static void Update(ScrollViewer viewer)
    {
        bool scrolls = viewer.ScrollableHeight > 0;
        viewer.Focusable = scrolls;
        viewer.IsTabStop = scrolls;
    }
}
