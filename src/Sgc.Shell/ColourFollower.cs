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
using Sgc.Shell.Design;

namespace Sgc.Shell;

/// <summary>
/// Redraws views that draw in Windows' own colours when Windows changes them. A drawing keeps the colours
/// it was made with. If the view's text colour stays the same (a colour set on the view, or a theme with
/// the same text colour), no property changes, so nothing would redraw it.
/// </summary>
internal static class ColourFollower
{
    /// <summary>
    /// Calls <paramref name="redraw"/> on each Windows theme or contrast change while <paramref name="view"/> is in an open
    /// window, and once when it joins one, since the colours may have changed meanwhile. Stops listening when the view leaves
    /// the window, the window closes or its thread ends, so this never keeps the view alive.
    /// </summary>
    internal static void RedrawWhileLoaded(FrameworkElement view, Action redraw)
    {
        IDisposable? following = null;
        view.Loaded += (_, _) =>
        {
            LetGo();   // WPF can say Loaded twice in a row
            following = BrandTheme.FollowWhile(null, _ => redraw());
            view.Dispatcher.ShutdownStarted += OnThreadEnds;
            redraw();
        };
        view.Unloaded += (_, _) => LetGo();

        void LetGo()
        {
            following?.Dispose();
            following = null;
            view.Dispatcher.ShutdownStarted -= OnThreadEnds;
        }

        void OnThreadEnds(object? sender, EventArgs e) => LetGo();   // Unloaded is said later, by a thread that will not be there to say it
    }
}
