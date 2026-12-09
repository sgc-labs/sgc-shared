// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Sgc.TestSupport;

/// <summary>
/// A stand-in for Windows' "High contrast black" theme, for pictures and tests: a real contrast theme cannot be switched on from a test, so the system colour keys
/// the high contrast token set reads are given that theme's colours in a resource dictionary instead. Built for .NET 11 here and linked into the setup window's
/// .NET Framework 4.8 runner (tests/Sgc.Setup.Net48Run), so both draw high contrast alike.
/// </summary>
public static class ContrastStandIn
{
    /// <summary>The colours Windows' "High contrast black" theme gives (what the system colour keys hold there).</summary>
    public static IReadOnlyList<KeyValuePair<object, Color>> HighContrastBlack { get; } =
    [
        new(SystemColors.WindowColorKey, Colors.Black),
        new(SystemColors.WindowTextColorKey, Colors.White),
        new(SystemColors.GrayTextColorKey, Color.FromRgb(0x3F, 0xF2, 0x3F)),
        new(SystemColors.HighlightColorKey, Color.FromRgb(0x1A, 0xEB, 0xFF)),
        new(SystemColors.HighlightTextColorKey, Colors.Black),
        new(SystemColors.HotTrackColorKey, Color.FromRgb(0xFF, 0xFF, 0x00)),
        new(SystemColors.ControlColorKey, Colors.Black),
        new(SystemColors.ControlTextColorKey, Colors.White),
    ];

    /// <summary>Puts the stand-in's colours in <paramref name="resources"/>, or takes them out again.</summary>
    /// <param name="resources">Where the high contrast token set looks them up.</param>
    /// <param name="on">Put them in (true) or take them out (false).</param>
    public static void Set(ResourceDictionary resources, bool on)
    {
        foreach (KeyValuePair<object, Color> entry in HighContrastBlack)
        {
            if (on) { resources[entry.Key] = entry.Value; } else { resources.Remove(entry.Key); }
        }
    }
}
