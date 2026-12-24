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
using System;

namespace Sgc.Core;

/// <summary>
/// How an app starts the setup of its own newer version. Compiled into the shared setup too, which looks for the same switch.
/// </summary>
internal static class SetupStart
{
    /// <summary>
    /// Says that the app started the setup and the person has already chosen to install. Every published app gives it to every later setup,
    /// so its spelling and its meaning never change.
    /// </summary>
    internal const string ByTheApp = "/startedbyapp";

    /// <summary>True when the setup's own command line has the switch, as a word of its own.</summary>
    internal static bool IsByTheApp(string? commandLine) =>
        commandLine is not null
        && Array.Exists(commandLine.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries),
            a => string.Equals(a, ByTheApp, StringComparison.OrdinalIgnoreCase));
}
