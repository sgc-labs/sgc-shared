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
