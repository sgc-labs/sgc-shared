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
using System.Windows.Media.Animation;

namespace Sgc.Shell.Design;

// How something walks through an app's picture (DESIGN_SYSTEM.md sections 9.1 and 9.3).
public static partial class BrandMotion
{
    private static readonly KeySpline s_evenly = Frozen(new KeySpline(0, 0, 1, 1));

    /// <summary>How far a walk has come: an even speed with a soft stop.</summary>
    /// <param name="time">How much of its time has passed, 0 to 1.</param>
    /// <param name="stop">How much of the way the soft stop takes, more than 0 and at most 1.</param>
    /// <returns>How much of the way is done, 0 to 1.</returns>
    public static double EvenThenStop(double time, double stop)
    {
        double evenly = 1 - stop;
        double walked = Within(time) * (1 + stop);
        if (walked <= evenly) { return walked; }
        double left = 1 - ((walked - evenly) / (2 * stop));
        return evenly + (stop * (1 - (left * left)));
    }

    /// <summary>How far something has come that starts softly and goes on at an even speed.</summary>
    /// <param name="elapsed">The time since it started.</param>
    /// <param name="start">How long the soft start lasts, more than nothing.</param>
    /// <returns>The time an even speed alone would have needed to come as far.</returns>
    public static TimeSpan StartThenEven(TimeSpan elapsed, TimeSpan start)
    {
        if (elapsed <= TimeSpan.Zero) { return TimeSpan.Zero; }
        double behind = 1 - Math.Exp(-elapsed.TotalSeconds / start.TotalSeconds);
        return elapsed - TimeSpan.FromSeconds(start.TotalSeconds * behind);
    }

    /// <summary>
    /// Runs <paramref name="progress"/> evenly from 0 to 1 once, for a movement an app draws itself. It is at 1 at once when
    /// <paramref name="element"/> should not move. No clock is left when it ends.
    /// </summary>
    /// <param name="element">What moves; it owns the property.</param>
    /// <param name="progress">A property of the element's, of type <see cref="double"/>.</param>
    /// <param name="duration">One of the times here, or less.</param>
    /// <param name="done">Called at the end, unless <see cref="Rest"/> or another run came first.</param>
    public static void Run(FrameworkElement element, DependencyProperty progress, TimeSpan duration, Action done)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(done);
        Rest(element, progress, 0);
        Go(element, element, progress, 1, duration, s_evenly, 0, () =>
        {
            Rest(element, progress, 1);
            done();
        });
    }

    /// <summary>Ends a <see cref="Run"/> where it is, without calling its end, and leaves the property at <paramref name="at"/>.</summary>
    /// <param name="element">What moves.</param>
    /// <param name="progress">The property that ran.</param>
    /// <param name="at">Where it stays.</param>
    public static void Rest(FrameworkElement element, DependencyProperty progress, double at)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(progress);
        _ = NextTurn(element, progress);
        element.BeginAnimation(progress, null);
        element.SetValue(progress, at);   // not SetCurrentValue, which an animation that begins forgets
    }

    private static double Within(double share) => Math.Max(0, Math.Min(1, share));
}
