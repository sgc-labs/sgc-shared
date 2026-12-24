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

/// <summary>
/// What the app tells the helper about its support log on the command line: the two words the launcher adds and the host accepts.
/// </summary>
public static class SupportLogOption
{
    /// <summary>
    /// The argument on the helper's command line that turns its support log off for a run: <c>--support-log off</c>. Nothing else follows
    /// it, and it names no path.
    /// </summary>
    public const string Name = "--support-log";

    /// <summary>The one value the option takes.</summary>
    public const string Off = "off";
}
