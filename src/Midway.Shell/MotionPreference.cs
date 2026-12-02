// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace Midway.Shell;

/// <summary>When a moving mark should stand still, and what tells an app that has changed.</summary>
public static class MotionPreference
{
    /// <summary>
    /// True when Windows' animation effects are off, over Remote Desktop, or without hardware drawing: a mark then does not
    /// move (every frame would be sent over the wire, or drawn in software, for nothing anyone asked for).
    /// </summary>
    public static bool PrefersStill() =>
        !SystemParameters.ClientAreaAnimation || SystemParameters.IsRemoteSession || (RenderCapability.Tier >> 16) == 0;

    /// <summary>True for the <see cref="SystemParameters"/> properties that <see cref="PrefersStill"/> reads.</summary>
    public static bool IsMotionSetting(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.PropertyName is nameof(SystemParameters.ClientAreaAnimation) or nameof(SystemParameters.IsRemoteSession);
    }
}
