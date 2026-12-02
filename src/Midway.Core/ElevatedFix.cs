// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Midway.Core;

/// <summary>What a button beside a refusal does.</summary>
public enum ElevatedFixKind
{
    /// <summary>Opens the copy of the app that is installed on this PC, in place of this one.</summary>
    OpenInstalledCopy,

    /// <summary>Opens the web page the installer is downloaded from.</summary>
    GetInstaller,
}

/// <summary>
/// A button that goes with a refusal the person can fix: what it says, what a screen reader is told it does, and what it acts on.
/// </summary>
/// <param name="Kind">What it does.</param>
/// <param name="Target">The installed copy's program (a full path) for <see cref="ElevatedFixKind.OpenInstalledCopy"/>, or the web page's address for <see cref="ElevatedFixKind.GetInstaller"/>.</param>
public sealed record ElevatedFix(ElevatedFixKind Kind, string Target)
{
    /// <summary>The words on the button.</summary>
    public string ButtonText => Kind == ElevatedFixKind.OpenInstalledCopy ? "Open the installed copy" : "Open the download page";

    /// <summary>What a screen reader says the button does.</summary>
    public string HelpText => Kind == ElevatedFixKind.OpenInstalledCopy
        ? "Closes this copy and opens the copy that is installed on this PC."
        : "Opens the web page where you can download the installer, in your browser.";
}
