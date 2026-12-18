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

using System;

/// <summary>
/// The family's one rule for a line about what is happening now, as Windows writes progress text: it ends in an ellipsis
/// ("Installing files…", "Checking this PC…"), and an outcome sentence ends in a full stop.
/// </summary>
public static class ProgressLine
{
    /// <summary>The ellipsis a line about what is happening now ends in.</summary>
    public const string Ellipsis = "…";

    /// <summary>The words as a line about what is happening now: with one ellipsis at the end, whether or not they came with one.</summary>
    /// <param name="words">What is happening, as "Installing files".</param>
    public static string Ongoing(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        string said = words.TrimEnd();
        if (said.Length == 0) { return said; }
        if (said.EndsWith(Ellipsis, StringComparison.Ordinal)) { return said; }
        return said.TrimEnd('.') + Ellipsis;   // "Installing files..." is given the one character, not a fourth stop
    }
}
