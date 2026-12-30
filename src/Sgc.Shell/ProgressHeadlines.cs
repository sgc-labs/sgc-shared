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
using Sgc.Core;

namespace Sgc.Shell;

/// <summary>
/// The two statements a <see cref="ProgressWindow"/> can end with, such as "Sharing has started" and "Sharing did not start". Each is also
/// the window's title after the app's name, so a screen reader names the job too.
/// </summary>
public sealed record ProgressHeadlines
{
    /// <summary>A few words each, with no full stop.</summary>
    public ProgressHeadlines(string done, string failed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(done);
        ArgumentException.ThrowIfNullOrWhiteSpace(failed);
        Done = done;
        Failed = failed;
    }

    public string Done { get; }

    public string Failed { get; }

    /// <summary>Another shape than the good one where what is done stops something.</summary>
    public SummaryLevel DoneLevel { get; init; } = SummaryLevel.Good;

    /// <summary>One line under <see cref="Done"/>; '' for none. A run's note takes its place.</summary>
    public string DoneLine { get; init; } = string.Empty;

    /// <summary>For a run that names no job.</summary>
    public static ProgressHeadlines Plain { get; } = new(ProgressWindow.DoneTitle, ProgressWindow.FailedTitle);
}
