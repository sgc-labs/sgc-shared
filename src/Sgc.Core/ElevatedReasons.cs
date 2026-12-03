// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core;

/// <summary>
/// Why the elevated helper's checks refused to go ahead, as a closed list (docs/elevated-helper.md, "Reasons"). The helper sends one of these
/// names, never a sentence made from an exception, a path or a name; the app has its own plain sentence for each (<see cref="ElevatedReasons"/>).
/// </summary>
public enum ElevatedWhy
{
    /// <summary>No reason given: the generic sentence is shown.</summary>
    None = 0,

    /// <summary>A proxy of this name is already set up.</summary>
    ProxyExists,

    /// <summary>The proxy's folder is already there, from an earlier try.</summary>
    FolderInTheWay,

    /// <summary>Something else on this PC already uses the name the proxy's record of what happens needs.</summary>
    NameInUse,

    /// <summary>The proxy's folder (or one above it) is not one only administrators can change.</summary>
    FolderNotSafe,

    /// <summary>The proxy's program that comes with the app is missing, unreadable, or not the one this version was built with.</summary>
    ProgramNotAsBuilt,

    /// <summary>A Tor bridge is on this PC and the person has not accepted the notice about it.</summary>
    TorBridgeNotConfirmed,

    /// <summary>Another Snowflake proxy is already on this PC.</summary>
    OtherProxy,

    /// <summary>A speed limit of this proxy's name is already in Windows.</summary>
    SpeedLimitInTheWay,

    /// <summary>What is on this PC is not the proxy this app sets up, so it is left alone.</summary>
    NotThisProxy,

    /// <summary>The proxy is starting or stopping.</summary>
    ProxyBusy,

    /// <summary>No proxy is set up on this PC.</summary>
    NoProxy,

    /// <summary>The list of countries that comes with the app is missing or not usable.</summary>
    ListsMissing,

    /// <summary>Another run of the helper is changing the proxy right now.</summary>
    Busy,

    /// <summary>The settings saved for the proxy are not ones the sharing program that comes with this app can use.</summary>
    SettingsNotUsable,
}

/// <summary>
/// The plain sentences for <see cref="ElevatedWhy"/>, and the names that go over the pipe. The app shows its own sentence for a name it knows,
/// whatever text came with it, so the helper cannot make the app say something else. Every sentence says what happened to the PC (nothing)
/// and, where the person can do something, what.
/// </summary>
public static class ElevatedReasons
{
    private static readonly (ElevatedWhy Why, string Name, string Sentence)[] Table =
    [
        (ElevatedWhy.ProxyExists, "proxy-exists", "Puddle Jumper is already set up on this PC, so nothing was changed."),
        (ElevatedWhy.FolderInTheWay, "folder-in-the-way", "Part of an earlier set-up is still on this PC, so it could not go ahead. Nothing was changed."),
        (ElevatedWhy.NameInUse, "name-in-use", "Something else on this PC already uses the name Puddle Jumper needs, so nothing was changed."),
        (ElevatedWhy.FolderNotSafe, "folder-not-safe", "The folder Puddle Jumper keeps its files in can be changed by other people or programs on this PC, so nothing was changed. Ask whoever looks after this PC to check it."),
        (ElevatedWhy.ProgramNotAsBuilt, "program-not-as-built", "The sharing program that comes with this app is missing or has been changed, so nothing was changed. Reinstall the app and try again."),
        (ElevatedWhy.TorBridgeNotConfirmed, "tor-bridge-not-confirmed", "A Tor bridge is on this PC and the notice about it was not accepted, so nothing was changed. Try again and read the notice."),
        (ElevatedWhy.OtherProxy, "other-proxy", "Another program on this PC is already sharing its internet connection in the same way, so nothing was changed."),
        (ElevatedWhy.SpeedLimitInTheWay, "speed-limit-in-the-way", "A speed limit with the name Puddle Jumper needs is already in Windows, so nothing was changed."),
        (ElevatedWhy.NotThisProxy, "not-this-proxy", "This does not look like the Puddle Jumper this app sets up, so it was left alone and nothing was changed."),
        (ElevatedWhy.ProxyBusy, "proxy-busy", "Puddle Jumper is starting or stopping, so nothing was changed. Wait a minute, then try again."),
        (ElevatedWhy.NoProxy, "no-proxy", "Puddle Jumper is not set up on this PC, so nothing was changed."),
        (ElevatedWhy.ListsMissing, "lists-missing", "The list of countries that comes with this app is missing or cannot be used, so nothing was changed. Reinstall the app and try again."),
        (ElevatedWhy.Busy, "busy", "Another change to Puddle Jumper is being made right now, so nothing was changed. Wait for it to finish, then try again."),
        (ElevatedWhy.SettingsNotUsable, "settings-not-usable", "Puddle Jumper's saved settings are not ones the newer sharing program can use, so nothing was changed. Remove sharing and set it up again to get the newer program."),
    ];

    /// <summary>Every reason that has a sentence (all but <see cref="ElevatedWhy.None"/>).</summary>
    public static IReadOnlyList<ElevatedWhy> All { get; } = [.. Table.Select(t => t.Why)];

    /// <summary>The plain sentence for a reason; empty for <see cref="ElevatedWhy.None"/> and for a value that is not a member of the list.</summary>
    public static string Say(ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, _, string sentence) in Table) { if (w == why) { return sentence; } }
        return string.Empty;
    }

    /// <summary>The name that goes over the pipe for a reason; empty for <see cref="ElevatedWhy.None"/>.</summary>
    public static string NameOf(ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, string name, _) in Table) { if (w == why) { return name; } }
        return string.Empty;
    }

    /// <summary>The reason a name stands for; false for anything that is not exactly one of the names.</summary>
    public static bool TryParse(string? name, out ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, string n, _) in Table)
        {
            if (string.Equals(n, name, StringComparison.Ordinal))
            {
                why = w;
                return true;
            }
        }
        why = ElevatedWhy.None;
        return false;
    }
}

/// <summary>
/// A check refused to go ahead, for one of the reasons on the closed list. Thrown by the steps that only look (<see cref="ElevatedStep.Checks"/>);
/// the runner passes the reason on and nothing else of the exception.
/// </summary>
/// <param name="why">The reason.</param>
public sealed class ElevatedRefusal(ElevatedWhy why) : InvalidOperationException("A check refused to go ahead.")
{
    /// <summary>The reason.</summary>
    public ElevatedWhy Why { get; } = why;
}
