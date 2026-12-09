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
using System.Windows.Media;

namespace Sgc.Shell;

/// <summary>When a moving mark should stand still, and what tells an app that has changed.</summary>
public static class MotionPreference
{
    /// <summary>
    /// True when Windows' animation effects are off, over Remote Desktop, or without hardware drawing: a mark then does not
    /// move (every frame would be sent over the wire, or drawn in software, for nothing anyone asked for).
    /// </summary>
    public static bool PrefersStill() =>
        s_forced ?? (s_held || !SystemParameters.ClientAreaAnimation || SystemParameters.IsRemoteSession || (RenderCapability.Tier >> 16) == 0);

    [ThreadStatic]
    private static bool? s_forced;

    private static volatile bool s_held;

    /// <summary>
    /// For a test run, called once before any test: everything stands still in this process (every change lands at once in its final state, which is what a test of a window
    /// checks), whatever the PC's own animation setting, unless a test asks for motion on its thread with <see cref="Force"/>.
    /// </summary>
    internal static void HoldStill() => s_held = true;

    /// <summary>For the tests: answers as if Windows asked for stillness (or for motion), on this thread, until the result is disposed, so a test gives the same answer on every PC.</summary>
    /// <param name="still">True for stillness.</param>
    internal static IDisposable Force(bool still)
    {
        bool? before = s_forced;
        s_forced = still;
        return new Undo(() => s_forced = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>True for the <see cref="SystemParameters"/> properties that <see cref="PrefersStill"/> reads.</summary>
    public static bool IsMotionSetting(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.PropertyName is nameof(SystemParameters.ClientAreaAnimation) or nameof(SystemParameters.IsRemoteSession);
    }
}
