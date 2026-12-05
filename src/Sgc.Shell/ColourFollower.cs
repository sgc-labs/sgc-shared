// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Sgc.Shell.Design;

namespace Sgc.Shell;

/// <summary>
/// Keeps a view that draws in Windows' own colours up to date when Windows changes them (issue sgc-labs/Chappaai#290). A drawing holds the colours it was made with. When Windows moves
/// its colours and the view's text colour does not change (a colour set on the view itself, or a theme with the same text colour), no property of the view changes, so
/// nothing would draw it again.
/// </summary>
internal static class ColourFollower
{
    /// <summary>
    /// Calls <paramref name="redraw"/> each time Windows reports a change of theme or contrast while <paramref name="view"/> is part of an open window, and once as it
    /// becomes part of one (the colours may have changed while it was not). Windows' settings are let go of when the view leaves the window, when the window closes, and
    /// when the window's thread ends, so a view is never kept alive by this.
    /// </summary>
    /// <param name="view">The view.</param>
    /// <param name="redraw">Draws the view again in the colours of now.</param>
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
