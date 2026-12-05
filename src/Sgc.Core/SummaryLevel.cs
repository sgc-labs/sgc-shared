// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core;

/// <summary>How much attention an app's one-sentence state asks for; picks the tray icon's health dot and the colour. Plain values, so the shared tray painter names no app's own summary type (issue sgc-labs/Chappaai#208).</summary>
public enum SummaryLevel
{
    /// <summary>Working, or doing nothing it should not.</summary>
    Good,

    /// <summary>Not helping right now, on purpose or for a reason that clears by itself.</summary>
    Paused,

    /// <summary>Working, but something may keep people from being sent to it.</summary>
    Warning,

    /// <summary>Not working, and the person can do something about it.</summary>
    Problem,
}
