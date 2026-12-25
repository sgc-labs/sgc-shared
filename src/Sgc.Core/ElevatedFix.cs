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
using System.Diagnostics;

namespace Sgc.Core;

/// <summary>
/// What a button beside a refusal does. Kept in the app: a kind never goes over the helper's pipe. New kinds go at the end.
/// </summary>
public enum ElevatedFixKind
{
    /// <summary>Opens the copy of the app that is installed on this PC, in place of this one.</summary>
    OpenInstalledCopy,

    /// <summary>Opens the web page the installer is downloaded from.</summary>
    GetInstaller,

    /// <summary>
    /// Opens Windows Security's "Firewall and network protection" page, where Windows Firewall is turned on. Its address is fixed
    /// (<see cref="ElevatedFix.FirewallSettingsAddress"/>), so no app and no helper can point the button anywhere else.
    /// </summary>
    OpenFirewallSettings,

    /// <summary>Does the same job once more. The app does it itself, so there is nothing to open.</summary>
    TryAgain,
}

/// <summary>A button shown with a refusal the person can fix: its label, screen reader text and target.</summary>
/// <remarks>
/// A kind that is not on the list throws, and so does the firewall button with any address but its own. The other two targets are the app's
/// own and are not checked here. No positional deconstruction and no init setters, so every button goes through that check.
/// </remarks>
public sealed record ElevatedFix
{
    /// <summary>
    /// The address of Windows Security's "Firewall and network protection" page, from Microsoft Learn's "Windows Firewall tools". Learn's
    /// list of <c>ms-settings:</c> addresses has only <c>ms-settings:windowsdefender</c>, which is not the firewall page.
    /// </summary>
    public const string FirewallSettingsAddress = "windowsdefender://network/";

    /// <summary>The button for <see cref="ElevatedWhy.FirewallNotRunning"/>: opens Windows Security's firewall page.</summary>
    public static ElevatedFix FirewallSettings { get; } = new(ElevatedFixKind.OpenFirewallSettings, FirewallSettingsAddress);

    /// <summary>The button for a job that did not finish and may on a second try.</summary>
    public static ElevatedFix TryAgain { get; } = new(ElevatedFixKind.TryAgain, string.Empty);

    /// <summary>A button of this kind with this target.</summary>
    /// <param name="kind">What it does; a value that is not on the list throws.</param>
    /// <param name="target">Full path of the installed copy's program for <see cref="ElevatedFixKind.OpenInstalledCopy"/>, the web page
    /// address for <see cref="ElevatedFixKind.GetInstaller"/>, exactly <see cref="FirewallSettingsAddress"/> for
    /// <see cref="ElevatedFixKind.OpenFirewallSettings"/>, and empty for <see cref="ElevatedFixKind.TryAgain"/>.</param>
    public ElevatedFix(ElevatedFixKind kind, string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!Enum.IsDefined(kind)) { throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a kind of button on the list."); }
        if (kind == ElevatedFixKind.OpenFirewallSettings && !string.Equals(target, FirewallSettingsAddress, StringComparison.Ordinal))
        {
            throw new ArgumentException("The firewall button opens only Windows Security's firewall page.", nameof(target));
        }
        if (kind == ElevatedFixKind.TryAgain && target.Length > 0)
        {
            throw new ArgumentException("Trying again opens nothing.", nameof(target));
        }
        Kind = kind;
        Target = target;
    }

    /// <summary>What the button does.</summary>
    public ElevatedFixKind Kind { get; }

    /// <summary>What it opens (see the constructor).</summary>
    public string Target { get; }

    /// <summary>The words on the button.</summary>
    public string ButtonText => Kind switch
    {
        ElevatedFixKind.OpenInstalledCopy => "Open the installed copy",
        ElevatedFixKind.GetInstaller => "Open the download page",
        ElevatedFixKind.OpenFirewallSettings => "Open firewall settings",
        ElevatedFixKind.TryAgain => "Try again",
        _ => throw new UnreachableException(),   // the constructor refuses any value off the list, and a new kind gets its own words here
    };

    /// <summary>What a screen reader says after the button's name; empty where the name says it all.</summary>
    public string HelpText => Kind switch
    {
        ElevatedFixKind.OpenInstalledCopy or ElevatedFixKind.TryAgain => string.Empty,
        ElevatedFixKind.GetInstaller => "Opens in your browser.",
        ElevatedFixKind.OpenFirewallSettings => "Opens Windows Security, where you can turn on Windows Firewall.",
        _ => throw new UnreachableException(),
    };

    /// <summary>
    /// Opens the web page or Windows Security page the button leads to as the person signed in, even from an elevated process
    /// (<see cref="UnelevatedShell.Open"/>). Not for <see cref="ElevatedFixKind.OpenInstalledCopy"/>, which the app hands over to itself,
    /// nor for <see cref="ElevatedFixKind.TryAgain"/>. It can wait for Explorer for up to <see cref="UnelevatedShell.Wait"/>, so call it
    /// off the window's thread.
    /// </summary>
    /// <returns>What became of the start; <see cref="ShellStartResult.Started"/> is false when nothing was opened.</returns>
    public ShellStartResult OpenAsThePerson() => Kind switch
    {
        ElevatedFixKind.GetInstaller or ElevatedFixKind.OpenFirewallSettings => UnelevatedShell.Open(Target),
        ElevatedFixKind.OpenInstalledCopy =>
            throw new InvalidOperationException("The installed copy is opened by handing over to it, not by the shell."),
        ElevatedFixKind.TryAgain => throw new InvalidOperationException("The app does its job again itself."),
        _ => throw new UnreachableException(),
    };
}
