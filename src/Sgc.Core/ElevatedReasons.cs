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

    /// <summary>
    /// Tor is set up on this PC (as a bridge, or with settings that could not be read or fully checked, such as a torrc that includes others) and the app did not pass on that the person saw the warning about it and chose to go ahead.
    /// Kept, with its sentences, for helpers from before <see cref="TorBridgeFound"/> and <see cref="TorFoundNotChecked"/>, which say which of the two was found (sgc-labs/sgc-shared#37).
    /// </summary>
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

    /// <summary>The settings saved for the proxy could not be read, so the program that comes with this app cannot be put in place with them.</summary>
    SettingsNotUsable,

    /// <summary>One of the services set up on this PC could not be read (Windows refused, or the read failed), so the look for Tor and for another sharing program could not be finished (new at the end: the numbers of the others never change, and a name is what goes over the pipe).</summary>
    CouldNotCheckPc,

    /// <summary>
    /// Tor is set up on this PC as a bridge, and the app did not pass on that the person saw the warning about it and chose to go ahead: the kind of <see cref="TorBridgeNotConfirmed"/> that says what was found,
    /// so the app can ask again with the warning for a bridge (sgc-labs/sgc-shared#37). New at the end, like <see cref="CouldNotCheckPc"/>; an older app does not know the name and does not believe the result, as for any name off its list.
    /// </summary>
    TorBridgeFound,

    /// <summary>
    /// Tor is set up on this PC with settings that could not be read or fully checked (such as a torrc that includes others), and the app did not pass on that the person saw the warning about it and chose to go ahead:
    /// the other kind of <see cref="TorBridgeNotConfirmed"/> (sgc-labs/sgc-shared#37). New at the end.
    /// </summary>
    TorFoundNotChecked,

    /// <summary>At set-up, the folder above the proxy's is there with things in it and other accounts can change it: an administrator deleting it clears the way.</summary>
    SharedFolderBlocks,
}

/// <summary>
/// The plain sentences for <see cref="ElevatedWhy"/>, the short lines the progress window shows for them, and the names that go over the pipe. The app shows its own sentence for a name it knows,
/// whatever text came with it, so the helper cannot make the app say something else. Every sentence says what happened to the PC (nothing)
/// and, where the person can do something, what.
/// </summary>
public static class ElevatedReasons
{
    private static readonly (ElevatedWhy Why, string Name, string Sentence, string OnShow)[] Table =
    [
        (ElevatedWhy.ProxyExists, "proxy-exists", "{app} is already set up on this PC, so nothing was changed.",
            "Nothing was changed. {app} is already set up."),
        (ElevatedWhy.FolderInTheWay, "folder-in-the-way", "Part of an earlier set-up is still on this PC, so nothing was changed. Uninstall {app} in Windows Settings, then install it again.",
            "Nothing was changed. Uninstall {app}, then install it again."),
        (ElevatedWhy.NameInUse, "name-in-use", "Something else on this PC already uses the name {app} needs, so nothing was changed.",
            "Nothing was changed. Something else uses the name {app} needs."),
        (ElevatedWhy.FolderNotSafe, "folder-not-safe", "The folder {app} keeps its files in can be changed by other people or programs on this PC, so nothing was changed. Ask whoever looks after this PC to check it.",
            "Nothing was changed. Ask whoever looks after this PC to check the folder."),
        (ElevatedWhy.ProgramNotAsBuilt, "program-not-as-built", "A file {app} needs is missing or has been changed, so nothing was changed. Open the download page and install {app} again.",
            "Nothing was changed. Install {app} again."),
        (ElevatedWhy.TorBridgeNotConfirmed, "tor-bridge-not-confirmed", "Tor is set up on this PC and {app}'s warning about it was not shown, so nothing was changed. Press Set up again to see it.",
            "Nothing was changed. Press Set up again to see the warning."),
        (ElevatedWhy.OtherProxy, "other-proxy", "Another program on this PC is already sharing its internet connection in the same way, so nothing was changed.",
            "Nothing was changed. Another program already shares this way."),
        (ElevatedWhy.SpeedLimitInTheWay, "speed-limit-in-the-way", "A Windows speed limit named {limit} is already there, so nothing was changed.",
            "Nothing was changed. A speed limit named {limit} is in the way."),
        (ElevatedWhy.NotThisProxy, "not-this-proxy", "{app} did not recognise the sharing on this PC, so nothing was changed.",
            "Nothing was changed. {app} did not recognise the sharing here."),
        (ElevatedWhy.ProxyBusy, "proxy-busy", "{app} is starting or stopping, so nothing was changed. Wait a minute, then try again.",
            "Nothing was changed. Wait a minute, then try again."),
        (ElevatedWhy.NoProxy, "no-proxy", "{app} is not set up on this PC, so nothing was changed.",
            "Nothing was changed. {app} is not set up."),
        (ElevatedWhy.ListsMissing, "lists-missing", "The list of countries that comes with {app} is missing or cannot be used, so nothing was changed. Open the download page and install {app} again.",
            "Nothing was changed. Install {app} again."),
        (ElevatedWhy.Busy, "busy", "Another change to {app} is being made right now, so nothing was changed. Wait for it to finish, then try again.",
            "Nothing was changed. Wait for the other change, then try again."),
        (ElevatedWhy.SettingsNotUsable, "settings-not-usable", "{app}'s saved settings could not be read, so nothing was changed. Remove sharing, then set it up again.",
            "Nothing was changed. Remove sharing, then set it up again."),
        (ElevatedWhy.CouldNotCheckPc, "could-not-check-pc", "Some programs on this PC could not be checked for Tor or other sharing, so nothing was changed. Restart the PC; if it happens again, save a record for troubleshooting from About.",
            "Nothing was changed. Restart the PC, then try again."),
        // sgc-labs/sgc-shared#37: what happened, and no "Press Set up again": an app that asks again says so itself, and one that does not says what to do in its own words
        (ElevatedWhy.TorBridgeFound, "tor-bridge-found", "Tor was found on this PC after all, set up to give people whose internet is censored a private way into Tor, so nothing was changed.",
            "Nothing was changed. Tor was found on this PC after all."),
        (ElevatedWhy.TorFoundNotChecked, "tor-found-not-checked", "Tor was found on this PC after all, and its settings could not be read or fully checked, so nothing was changed.",
            "Nothing was changed. Tor was found on this PC after all."),
        (ElevatedWhy.SharedFolderBlocks, "shared-folder-blocks", "Other people or programs on this PC can change the SGC Labs folder in ProgramData, so nothing was changed. An administrator can delete that folder.",
            "Nothing was changed. An administrator can delete the SGC Labs folder."),
    ];

    /// <summary>Every reason that has a sentence (all but <see cref="ElevatedWhy.None"/>).</summary>
    public static IReadOnlyList<ElevatedWhy> All { get; } = [.. Table.Select(t => t.Why)];

    /// <summary>
    /// The refusals that only installing the app again can fix (a file that comes with it is missing or changed). Their sentences name the button that goes with them,
    /// "Open the download page", which <see cref="ElevatedLauncher"/> offers when the app gives it one (issue sgc-labs/Chappaai#250). In an app that has one the list refusal comes only from the
    /// country-list button, which is shown only when lists could be had a moment before; the one case installing again does not mend is a Tor relay's lists going
    /// away in between on a build that carries no lists of its own.
    /// </summary>
    public static bool FixedByInstallingAgain(ElevatedWhy why) => why is ElevatedWhy.ProgramNotAsBuilt or ElevatedWhy.ListsMissing;

    /// <summary>
    /// The refusals for Tor found on this PC that the person was not shown a warning about and did not say yes to: the old one, which does not say what was found (<see cref="ElevatedWhy.TorBridgeNotConfirmed"/>, from older helpers),
    /// and its two kinds (<see cref="ElevatedWhy.TorBridgeFound"/>, <see cref="ElevatedWhy.TorFoundNotChecked"/>). An app that asks again picks its warning by the kind, and for the old one looks again itself (sgc-labs/sgc-shared#37).
    /// </summary>
    public static bool FoundTor(ElevatedWhy why) => why is ElevatedWhy.TorBridgeNotConfirmed or ElevatedWhy.TorBridgeFound or ElevatedWhy.TorFoundNotChecked;

    /// <summary>The plain sentence for a reason; empty for <see cref="ElevatedWhy.None"/> and for a value that is not a member of the list.</summary>
    public static string Say(ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, _, string sentence, _) in Table) { if (w == why) { return AppIdentity.Fill(sentence); } }
        return string.Empty;
    }

    /// <summary>
    /// The line the progress window shows for a reason too long to be on show whole (<see cref="ElevatedProgressModel.MostWordsOnShow"/>), with the whole sentence behind Learn more:
    /// that nothing was changed and, where the sentence gives one, what to do next (issue sgc-labs/PuddleJumper#17). Empty for <see cref="ElevatedWhy.None"/> and for a value that is not on the list.
    /// </summary>
    public static string OnShow(ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, _, _, string onShow) in Table) { if (w == why) { return AppIdentity.Fill(onShow); } }
        return string.Empty;
    }

    /// <summary>The name that goes over the pipe for a reason; empty for <see cref="ElevatedWhy.None"/>.</summary>
    public static string NameOf(ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, string name, _, _) in Table) { if (w == why) { return name; } }
        return string.Empty;
    }

    /// <summary>The reason a name stands for; false for anything that is not exactly one of the names.</summary>
    public static bool TryParse(string? name, out ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, string n, _, _) in Table)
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
