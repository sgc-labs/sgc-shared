// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core;

/// <summary>What the app tells the helper about its support log on the command line (issue sgc-labs/Chappaai#202): the two words the launcher adds and the host accepts.</summary>
public static class SupportLogOption
{
    /// <summary>The argument on the helper's command line that turns its support log off for a run: <c>--support-log off</c>. Nothing else follows it, and it names no path.</summary>
    public const string Name = "--support-log";

    /// <summary>The one value the option takes.</summary>
    public const string Off = "off";
}
