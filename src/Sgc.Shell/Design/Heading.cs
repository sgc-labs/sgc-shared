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
#if NET
using System.Windows.Automation;
#endif

namespace Sgc.Shell.Design;

/// <summary>
/// A heading for screen readers (issue #60): <c>d:Heading.Level="1"</c> on a text element. On .NET 11 it sets
/// <see cref="System.Windows.Automation.AutomationProperties"/>' heading level, which Narrator uses to move from heading to heading. On .NET Framework 4.8,
/// where a setup window runs, WPF has no heading level (it came in 4.8.1), so it does nothing: the window keeps its look and every other name and role,
/// and only heading navigation is missing there (DESIGN_SYSTEM.md section 13). Every heading in the family's shared windows is set this way, so one XAML
/// builds for both.
/// </summary>
public static class Heading
{
    /// <summary>The heading level: 1 to 9, or 0 for none (the default).</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.RegisterAttached("Level", typeof(int), typeof(Heading), new PropertyMetadata(0, OnLevel), IsLevel);

    /// <summary>The element's heading level, 0 for none.</summary>
    /// <param name="element">The element.</param>
    public static int GetLevel(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (int)element.GetValue(LevelProperty);
    }

    /// <summary>Makes the element a heading of this level (1 to 9), or no heading (0).</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The level.</param>
    public static void SetLevel(DependencyObject element, int value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(LevelProperty, value);
    }

    private static bool IsLevel(object value) => value is int level and >= 0 and <= 9;

    private static void OnLevel(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
#if NET
        // AutomationHeadingLevel numbers its values the same way: None is 0, Level1 to Level9 are 1 to 9.
        AutomationProperties.SetHeadingLevel(d, (AutomationHeadingLevel)(int)e.NewValue);
#else
        _ = (d, e);
#endif
    }
}
