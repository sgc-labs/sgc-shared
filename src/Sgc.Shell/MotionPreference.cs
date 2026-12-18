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
    /// True when Windows animation effects are off, over Remote Desktop, or without hardware rendering.
    /// Motion would then be sent over the wire or drawn in software for nothing.
    /// </summary>
    public static bool PrefersStill() =>
        s_forced ?? (s_held || !SystemParameters.ClientAreaAnimation || SystemParameters.IsRemoteSession || (RenderCapability.Tier >> 16) == 0);

    [ThreadStatic]
    private static bool? s_forced;

    private static volatile bool s_held;

    /// <summary>
    /// Call once before any test: everything in this process stands still, whatever the PC's animation setting,
    /// so each change lands in its final state. A test can still ask for motion on its thread with <see cref="Force"/>.
    /// </summary>
    internal static void HoldStill() => s_held = true;

    /// <summary>For tests: on this thread, answers as if Windows asked for stillness (or motion) until disposed, so results match on every PC.</summary>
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
