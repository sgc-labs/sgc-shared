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
using System.ComponentModel;
using System.Windows;

namespace Sgc.Shell;

/// <summary>Whether Windows is in a high contrast theme, as one question every window asks the same way.</summary>
public static class Contrast
{
    [ThreadStatic]
    private static bool? s_forced;

    /// <summary>True while a high contrast theme is on: colours are then Windows' own and nothing is dimmed or tinted.</summary>
    public static bool IsHigh => s_forced ?? SystemParameters.HighContrast;

    /// <summary>
    /// Windows' text colour in high contrast, for what is drawn once and not from the window's own resources. A test that stands in for a
    /// dark theme gets a light one.
    /// </summary>
    public static System.Windows.Media.Color Text =>
        s_forced is true && !SystemParameters.HighContrast ? SystemColors.WindowColor : SystemColors.WindowTextColor;

    /// <summary>True for the <see cref="SystemParameters"/> property that <see cref="IsHigh"/> reads.</summary>
    /// <param name="e">The change Windows reported.</param>
    public static bool IsHighContrastSetting(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.PropertyName == nameof(SystemParameters.HighContrast);
    }

    /// <summary>
    /// For the tests: answers as if high contrast were <paramref name="on"/>, on this thread, until the result is disposed.
    /// </summary>
    internal static IDisposable Force(bool on)
    {
        bool? before = s_forced;
        s_forced = on;
        return new Undo(() => s_forced = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
