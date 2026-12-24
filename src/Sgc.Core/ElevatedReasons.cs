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

    /// <summary>The proxy's folder (or one above it) is not one only administrators can change, or that could not be checked: a wrong owner, a link, or permissions Windows would not show.</summary>
    FolderNotSafe,

    /// <summary>The proxy's program that comes with the app is missing, unreadable, or not the one this version was built with.</summary>
    ProgramNotAsBuilt,

    /// <summary>
    /// Tor is set up as a bridge, or with settings that could not be read or fully checked (such as a torrc that includes others), and the app did not
    /// confirm the person saw the warning and chose to go ahead. Kept, with its sentences, for helpers older than <see cref="TorBridgeFound"/> and <see cref="TorFoundNotChecked"/>.
    /// </summary>
    TorBridgeNotConfirmed,

    /// <summary>Another Snowflake proxy is already on this PC.</summary>
    OtherProxy,

    /// <summary>A speed limit of this proxy's name is already in Windows.</summary>
    SpeedLimitInTheWay,

    /// <summary>What is on this PC is not the proxy this app sets up, so it is left alone.</summary>
    NotThisProxy,

    /// <summary>The proxy is starting or stopping. Never for a file that is held: that is <see cref="FileInUse"/>.</summary>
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
    /// Tor is set up as a bridge and the app did not confirm the person saw the warning and chose to go ahead: the specific kind of <see cref="TorBridgeNotConfirmed"/>,
    /// so the app can ask again with the bridge warning. Added at the end; an older app does not know the name and does not trust the result, as for any unknown name.
    /// </summary>
    TorBridgeFound,

    /// <summary>
    /// Tor is set up on this PC with settings that could not be read or fully checked (such as a torrc that includes others), and the app did not pass on that the person saw the warning about it and chose to go ahead:
    /// the other kind of <see cref="TorBridgeNotConfirmed"/>. New at the end.
    /// </summary>
    TorFoundNotChecked,

    /// <summary>When sharing is set up, the folder above the proxy's is there with things in it, and it alone fails the check of <see cref="FolderNotSafe"/>.</summary>
    SharedFolderBlocks,

    /// <summary>
    /// Windows Firewall is turned off for the network the PC is on, so a change that needs its rules cannot be made. "Off" is the firewall's own on or off setting for
    /// that kind of network (domain, private or public; <c>INetFwPolicy2.FirewallEnabled</c>), which Windows Security's firewall page turns on; never the firewall's
    /// service stopped (<see cref="FirewallServiceStopped"/>), which Microsoft Learn says is not a supported way to turn it off and which that page cannot start ("Windows Firewall", Microsoft Learn).
    /// <see cref="ElevatedLauncher.RunAsync"/> gives it the button that opens that page (<see cref="ElevatedFix.FirewallSettings"/>). New at the end.
    /// </summary>
    FirewallNotRunning,

    /// <summary>
    /// The service behind Windows Firewall (MpsSvc) is not running, so its rules cannot be read or made. Windows starts it when the PC starts, unless it was disabled.
    /// Not the firewall's own on or off setting (<see cref="FirewallNotRunning"/>). New at the end.
    /// </summary>
    FirewallServiceStopped,

    /// <summary>There is no Tor relay on this PC to change. The first of twenty that only an app that looks after a relay gives.</summary>
    RelayNotFound,

    /// <summary>The Tor relay on this PC is not set up in a way the app knows, so it is not touched.</summary>
    RelayNotRecognised,

    /// <summary>The relay's files can be changed without administrator approval, so nothing in them is trusted. The app's "Restore folder protection" puts that right.</summary>
    RelayNotProtected,

    /// <summary>The relay's settings file could not be read.</summary>
    RelaySettingsNotRead,

    /// <summary>The relay is starting or stopping, so it cannot be changed until that is over.</summary>
    RelayBusy,

    /// <summary>The relay is stopped and the change needs it running. The app's "Start the relay" starts it.</summary>
    RelayNotRunning,

    /// <summary>The relay's service is switched off (disabled) in Windows, so it cannot be started again after a change.</summary>
    RelaySwitchedOff,

    /// <summary>The relay runs and takes no connections for now, as it does once it has used up its data limit.</summary>
    RelayPaused,

    /// <summary>The change can only be made by restarting the relay, and the request did not allow that.</summary>
    RelayNeedsRestart,

    /// <summary>Tor was given the new settings and did not take them. The relay keeps the ones it had.</summary>
    RelaySettingsNotAccepted,

    /// <summary>A port asked for is used by another program or by the relay for something else, is kept by Windows, or was asked for twice.</summary>
    RelayPortTaken,

    /// <summary>The relay's folders are not only its own, or hold something the app cannot protect.</summary>
    RelayFoldersNotProtected,

    /// <summary>A file or folder of the relay was held open by another program, or changed each time it was looked at.</summary>
    RelayFilesNotOpened,

    /// <summary>The relay's folders were open to others until lately, so a program that has run since then may still be able to change what is in them; or Windows has something to finish at its next start.</summary>
    RelayNeedsWindowsRestart,

    /// <summary>An organisation's policy sets Windows Firewall, so a rule made here may do nothing.</summary>
    RelayFirewallManaged,

    /// <summary>Windows Firewall is set to block every connection in, whatever its rules allow. It gets the button that opens the firewall's page, where that is set.</summary>
    RelayFirewallBlocksAll,

    /// <summary>Another rule in Windows Firewall blocks what is to be let in, or has the name of one of the app's.</summary>
    RelayFirewallRuleInTheWay,

    /// <summary>Tor has not written its figures yet: it does so once it has run for a day.</summary>
    RelayNoFiguresYet,

    /// <summary>The relay's parts of its bridge line are not written yet: Tor and its transport write them when they start.</summary>
    RelayNoBridgeLineYet,

    /// <summary>The Tor that was downloaded is not whole, not signed by the Tor Project, or older than one this PC had.</summary>
    RelayDownloadNotTaken,

    /// <summary>A file the app needs was held open, by another program or by the app's own. New at the end.</summary>
    FileInUse,

    /// <summary>The numbers and settings are open to another account on this PC, and one account at a time has them. New at the end.</summary>
    AnotherAccountHasSettings,

    /// <summary>A Tor that the app did not set up is on this PC, running or not, so no bridge is set up beside it. New at the end, with the three after it, for setting up and removing a bridge.</summary>
    RelayOtherTor,

    /// <summary>A bridge is already set up on this PC.</summary>
    RelayBridgeAlready,

    /// <summary>Part of a bridge the app set up earlier is still on this PC. The app's "Remove the bridge" takes it away.</summary>
    RelayOldBridgeLeft,

    /// <summary>The folder the bridge would have holds something the app did not put there.</summary>
    RelayFolderTaken,
}

/// <summary>
/// Sentences, progress-window lines and pipe names for <see cref="ElevatedWhy"/>. The app shows its own sentence for a known name, whatever text came
/// with it, so the helper cannot make the app say something else. Each sentence says the PC was not changed and, where possible, what the person can do.
/// </summary>
public static class ElevatedReasons
{
    /// <summary>What a sentence ends in where the line on show has <see cref="NothingChanged"/>.</summary>
    private const string SoNothingChanged = ", so nothing was changed.";

    /// <summary>What a line on show for a refusal with no next step ends in, after the reason.</summary>
    private const string NothingChanged = ". Nothing was changed.";

    private static readonly (ElevatedWhy Why, string Name, string Sentence, string OnShow)[] Table =
    [
        (ElevatedWhy.ProxyExists, "proxy-exists", "Sharing is already on this PC, so nothing was changed.",
            "Sharing is already on this PC. Nothing was changed."),
        // Only for files the app cannot show are its own: it clears its own leftovers itself, and uninstalling leaves files it does not recognise, so it is not advised
        (ElevatedWhy.FolderInTheWay, "folder-in-the-way", "{app}'s folder holds files it did not recognise, so nothing was changed. Ask whoever looks after this PC to check\u00A0it.",
            "Nothing was changed. Ask whoever looks after this PC to check the SGC Labs folder."),
        (ElevatedWhy.NameInUse, "name-in-use", "Something else on this PC already uses the name {app} needs, so nothing was changed. Ask whoever looks after this PC to check\u00A0it.",
            "Nothing was changed. Something else uses the name {app} needs."),
        (ElevatedWhy.FolderNotSafe, "folder-not-safe", "{app} could not make sure its folder is safe, so nothing was changed. Ask whoever looks after this PC to check\u00A0it.",
            "Nothing was changed. Ask whoever looks after this PC to check the SGC Labs folder."),
        (ElevatedWhy.ProgramNotAsBuilt, "program-not-as-built", "A file {app} needs is missing or has been changed, so nothing was changed. Open the download page and install {app} again.",
            "Nothing was changed. Install {app} again."),
        (ElevatedWhy.TorBridgeNotConfirmed, "tor-bridge-not-confirmed", "{app}'s warning about Tor on this PC was not shown, so nothing was changed. Press Start sharing again to see it.",
            "Nothing was changed. Press Start sharing again to see the warning."),
        (ElevatedWhy.OtherProxy, "other-proxy", "Another program on this PC is set up to share its internet connection this way, so nothing was changed. Ask whoever looks after this PC to check\u00A0it.",
            "Nothing was changed. Another program is set up to share this way."),
        (ElevatedWhy.SpeedLimitInTheWay, "speed-limit-in-the-way", "A speed limit named {limit} is in the way, so nothing was changed.",
            "A speed limit named {limit} is in the way. Nothing was changed."),
        (ElevatedWhy.NotThisProxy, "not-this-proxy", "{app} did not recognise the sharing on this PC, so nothing was changed.",
            "{app} did not recognise the sharing on this PC. Nothing was changed."),
        (ElevatedWhy.ProxyBusy, "proxy-busy", "Sharing is starting or stopping, so nothing was changed. Wait a minute, then try\u00A0again.",
            "Nothing was changed. Wait a minute, then try\u00A0again."),
        (ElevatedWhy.NoProxy, "no-proxy", "Sharing is not on this PC, so nothing was changed.",
            "Sharing is not on this PC. Nothing was changed."),
        (ElevatedWhy.ListsMissing, "lists-missing", "{app}'s list of countries is missing or cannot be used, so nothing was changed. Open the download page and install {app} again.",
            "Nothing was changed. Install {app} again."),
        (ElevatedWhy.Busy, "busy", "Another change to {app} is being made right now, so nothing was changed. Wait for it to finish, then try\u00A0again.",
            "Nothing was changed. Wait for the other change, then try\u00A0again."),
        // Start sharing is what writes damaged settings again. Met there and on a press of Settings, with sharing on or off: hence "if it is on"
        (ElevatedWhy.SettingsNotUsable, "settings-not-usable", "{app}'s saved settings could not be read, so nothing was changed. Stop sharing if it is on, then press Start sharing.",
            "Nothing was changed. Stop sharing if it is on, then start it."),
        (ElevatedWhy.CouldNotCheckPc, "could-not-check-pc", "Some programs could not be checked for Tor or other sharing, so nothing was changed. Restart the PC; if it happens again, save a log file from About.",
            "Nothing was changed. Restart the PC, then try\u00A0again."),
        // What happened, and no "Press Start sharing again": an app that asks again says so itself, and one that does not says what to do in its own words
        (ElevatedWhy.TorBridgeFound, "tor-bridge-found", "Tor was found on this PC, set up to give people whose internet is censored a private way into Tor, so nothing was changed.",
            "Tor is on this PC. Nothing was changed."),
        (ElevatedWhy.TorFoundNotChecked, "tor-found-not-checked", "Tor is on this PC and could not be fully checked, so nothing was changed.",
            "Tor is on this PC. Nothing was changed."),
        (ElevatedWhy.SharedFolderBlocks, "shared-folder-blocks", "{app} could not make sure the SGC Labs folder is safe, so nothing was changed. Ask whoever looks after this PC to check it. Once they have renamed it, in ProgramData, try\u00A0again.",   // renamed, never deleted: it can hold another account's files
            "Nothing was changed. Ask whoever looks after this PC to check the SGC Labs folder."),
        // The sentence names the button the launcher always gives it (ElevatedFix.FirewallSettings), as the install-again ones do
        (ElevatedWhy.FirewallNotRunning, "firewall-not-running", "Windows Firewall is turned off, so nothing was changed. Open firewall settings, turn it on, then try\u00A0again.",
            "Nothing was changed. Turn on Windows Firewall, then try\u00A0again."),
        // No button: a restart starts the service, and one that was disabled is for whoever looks after the PC
        (ElevatedWhy.FirewallServiceStopped, "firewall-service-stopped", "Windows Firewall is not running, so nothing was changed. Restart the PC, then try\u00A0again. If it happens again, ask whoever looks after this PC.",
            "Nothing was changed. Restart the PC, then try\u00A0again."),
        // The twenty for a Tor relay. "Restore folder protection", "Start the relay", "Restart the relay" and "Switch the relay on" are the app's own buttons
        (ElevatedWhy.RelayNotFound, "relay-not-found", "No Tor relay was found on this PC, so nothing was changed.",
            "No Tor relay was found on this PC. Nothing was changed."),
        // This one, relay-settings-not-read, relay-paused, relay-files-not-opened, the three of the firewall, relay-no-figures-yet and relay-download-not-taken keep the reason on show; who to ask, or to wait, is behind Learn more
        (ElevatedWhy.RelayNotRecognised, "relay-not-recognised", "The Tor relay on this PC is set up in a way {app} does not recognise, so nothing was changed. Ask whoever set it up to check\u00A0it.",
            "Nothing was changed. {app} did not recognise the relay on this PC."),
        (ElevatedWhy.RelayNotProtected, "relay-not-protected", "The relay's files can be changed without administrator approval, so nothing was changed. Press Restore folder protection, then try\u00A0again.",
            "Nothing was changed. Press Restore folder protection, then try\u00A0again."),
        (ElevatedWhy.RelaySettingsNotRead, "relay-settings-not-read", "{app} could not read the relay's settings file, so nothing was changed. Ask whoever set up the relay to check\u00A0it.",
            "Nothing was changed. The relay's settings file could not be read."),
        (ElevatedWhy.RelayBusy, "relay-busy", "The relay is starting or stopping, so nothing was changed. Wait a minute, then try\u00A0again.",
            "Nothing was changed. Wait a minute, then try\u00A0again."),
        (ElevatedWhy.RelayNotRunning, "relay-not-running", "The relay is not running, so nothing was changed. Press Start the relay, then try\u00A0again.",
            "Nothing was changed. Press Start the relay, then try\u00A0again."),
        (ElevatedWhy.RelaySwitchedOff, "relay-switched-off", "The relay is switched off in Windows, so nothing was changed. Press Switch the relay on, then try\u00A0again.",
            "Nothing was changed. Press Switch the relay on, then try\u00A0again."),
        (ElevatedWhy.RelayPaused, "relay-paused", "The relay is taking no connections. This can happen when it has used up its data limit. Nothing was changed. Try\u00A0again later.",
            "Nothing was changed. The relay is not taking connections now."),
        // These four have no next step of their own: the line is the whole sentence, so there is no Learn more
        (ElevatedWhy.RelayNeedsRestart, "relay-needs-restart", "This change needs a restart of the relay, so nothing was changed.",
            "This change needs a restart of the relay. Nothing was changed."),
        (ElevatedWhy.RelaySettingsNotAccepted, "relay-settings-not-accepted", "Tor did not accept the new settings, so nothing was changed.",
            "Tor did not accept the new settings. Nothing was changed."),
        (ElevatedWhy.RelayPortTaken, "relay-port-taken", "That port cannot be used, so nothing was changed.",
            "That port cannot be used. Nothing was changed."),
        (ElevatedWhy.RelayFoldersNotProtected, "relay-folders-not-protected", "The relay's folders could not be protected, so nothing was changed.",
            "The relay's folders could not be protected. Nothing was changed."),
        (ElevatedWhy.RelayFilesNotOpened, "relay-files-not-opened", "Another program may be using the relay's files, so nothing was changed. Try\u00A0again later.",
            "Nothing was changed. The relay's files may be in use."),
        (ElevatedWhy.RelayNeedsWindowsRestart, "relay-needs-windows-restart", "Windows has to restart first, so nothing was changed. Restart the PC, then try\u00A0again.",
            "Nothing was changed. Restart the PC, then try\u00A0again."),
        (ElevatedWhy.RelayFirewallManaged, "relay-firewall-managed", "Your organisation controls Windows Firewall on this PC, so nothing was changed. Ask whoever looks after this PC to let the relay through.",
            "Nothing was changed. Your organisation controls Windows Firewall."),
        (ElevatedWhy.RelayFirewallBlocksAll, "relay-firewall-blocks-all", "Windows Firewall blocks all incoming connections, so nothing was changed. Open firewall settings, turn that off, then try\u00A0again.",
            "Nothing was changed. Windows Firewall blocks all incoming connections."),
        (ElevatedWhy.RelayFirewallRuleInTheWay, "relay-firewall-rule-in-the-way", "Another rule in Windows Firewall is in the way, so nothing was changed. Ask whoever looks after this PC to check\u00A0it.",
            "Nothing was changed. Another Windows Firewall rule is in the way."),
        (ElevatedWhy.RelayNoFiguresYet, "relay-no-figures-yet", "The relay has no figures yet, so nothing was changed. It has them once it has run for a day. Try\u00A0again later.",
            "Nothing was changed. The relay has no figures yet."),
        (ElevatedWhy.RelayNoBridgeLineYet, "relay-no-bridge-line-yet", "The relay has no bridge line yet, so nothing was changed. Press Restart the relay, then try\u00A0again.",
            "Nothing was changed. Press Restart the relay, then try\u00A0again."),
        (ElevatedWhy.RelayDownloadNotTaken, "relay-download-not-taken", "The new Tor could not be checked, so nothing was changed. Try\u00A0again later.",
            "Nothing was changed. The new Tor could not be checked."),
        // "may": Windows says that the file is held, not by whom
        (ElevatedWhy.FileInUse, "file-in-use", "Another program may be using a file {app} needs, so nothing was changed. Wait a minute, then try\u00A0again.",
            "Nothing was changed. Wait a minute, then try\u00A0again."),
        (ElevatedWhy.AnotherAccountHasSettings, "another-account-has-settings", "Another Windows account has {app}'s settings, so nothing was changed. Sign in to that account to open them.",
            "Nothing was changed. Sign in to the account that has the settings."),
        // Setting up and removing a bridge. No path can be named: a sentence with a backslash is refused (ElevatedMessage.IsSentence). "Remove the bridge" is the app's own button
        (ElevatedWhy.RelayOtherTor, "relay-other-tor", "Another Tor is already on this PC, so nothing was changed. {app} leaves it as it is.",
            "Another Tor is already on this PC. Nothing was changed."),
        (ElevatedWhy.RelayBridgeAlready, "relay-bridge-already", "This PC has a bridge already, so nothing was changed.",
            "This PC has a bridge already. Nothing was changed."),
        (ElevatedWhy.RelayOldBridgeLeft, "relay-old-bridge-left", "An old bridge is left on this PC, so nothing was changed. Press Remove the bridge, then try\u00A0again.",
            "Nothing was changed. Press Remove the bridge, then try\u00A0again."),
        (ElevatedWhy.RelayFolderTaken, "relay-folder-taken", "Something else is in the bridge's folder, so nothing was changed. Ask whoever looks after this PC to check\u00A0it.",
            "Nothing was changed. Something else is in the bridge's folder."),
    ];

    /// <summary>Every reason that has a sentence (all but <see cref="ElevatedWhy.None"/>).</summary>
    public static IReadOnlyList<ElevatedWhy> All { get; } = [.. Table.Select(t => t.Why)];

    /// <summary>
    /// Refusals that only reinstalling fixes (a file shipped with the app is missing or changed). Their sentences name the
    /// "Open the download page" button, which <see cref="ElevatedLauncher"/> offers when the app gives it one. In an app with that button,
    /// the list refusal comes only from the country-list button, shown only when lists were available a moment before. The one case
    /// reinstalling does not fix is a Tor relay's lists going away in between, on a build that ships no lists of its own.
    /// </summary>
    public static bool FixedByInstallingAgain(ElevatedWhy why) => why is ElevatedWhy.ProgramNotAsBuilt or ElevatedWhy.ListsMissing;

    /// <summary>
    /// The refusals the person can put right on Windows Firewall's own page: it is turned off (<see cref="ElevatedWhy.FirewallNotRunning"/>), or blocks every connection in
    /// (<see cref="ElevatedWhy.RelayFirewallBlocksAll"/>). Their sentences name the "Open firewall settings" button, which <see cref="ElevatedLauncher"/> always gives them (<see cref="ElevatedFix.FirewallSettings"/>).
    /// </summary>
    public static bool FixedInFirewallSettings(ElevatedWhy why) => why is ElevatedWhy.FirewallNotRunning or ElevatedWhy.RelayFirewallBlocksAll;

    /// <summary>
    /// The refusals for Tor found on this PC that the person was not shown a warning about and did not say yes to: the old one, which does not say what was found (<see cref="ElevatedWhy.TorBridgeNotConfirmed"/>, from older helpers),
    /// and its two kinds (<see cref="ElevatedWhy.TorBridgeFound"/>, <see cref="ElevatedWhy.TorFoundNotChecked"/>). An app that asks again picks its warning by the kind, and for the old one looks again itself.
    /// </summary>
    public static bool FoundTor(ElevatedWhy why) => why is ElevatedWhy.TorBridgeNotConfirmed or ElevatedWhy.TorBridgeFound or ElevatedWhy.TorFoundNotChecked;

    /// <summary>
    /// The refusals whose line asks for the SGC Labs folder to be checked (<see cref="ElevatedWhy.FolderInTheWay"/>, <see cref="ElevatedWhy.FolderNotSafe"/>,
    /// <see cref="ElevatedWhy.SharedFolderBlocks"/>). Their line may use <see cref="MostWordsAskingForTheFolder"/> words.
    /// </summary>
    public static bool AsksForTheFolder(ElevatedWhy why) => why is ElevatedWhy.FolderInTheWay or ElevatedWhy.FolderNotSafe or ElevatedWhy.SharedFolderBlocks;

    /// <summary>
    /// The most words of the line on show for a refusal that <see cref="AsksForTheFolder"/>: two past <see cref="ElevatedProgressModel.MostWordsOnShow"/>, for these three lines only.
    /// "Check the folder" did not say which folder, and the person who is asked has to find it, so being clear matters more than being short here.
    /// The line wraps to a second line in the progress window; every other line keeps the window's budget.
    /// </summary>
    public const int MostWordsAskingForTheFolder = 15;

    /// <summary>The plain sentence for a reason; empty for <see cref="ElevatedWhy.None"/> and for a value that is not a member of the list.</summary>
    public static string Say(ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, _, string sentence, _) in Table) { if (w == why) { return AppIdentity.Fill(sentence); } }
        return string.Empty;
    }

    /// <summary>
    /// The line on show for a refusal, short or long (<see cref="ElevatedProgressModel.End"/>), with the whole sentence behind Learn more when it says more. It says that nothing
    /// was changed, and the next step or the reason. A place with room for fewer words may show
    /// "Nothing was changed." alone (<see cref="ElevatedProgressModel.FailureLine"/>). Empty for <see cref="ElevatedWhy.None"/> and for a value that is not on the list.
    /// </summary>
    public static string OnShow(ElevatedWhy why)
    {
        foreach ((ElevatedWhy w, _, _, string onShow) in Table) { if (w == why) { return AppIdentity.Fill(onShow); } }
        return string.Empty;
    }

    /// <summary>
    /// Whether the whole sentence for a reason (<see cref="Say"/>) says more than its line on show (<see cref="OnShow"/>). When the two differ only in how they join
    /// "nothing was changed" on, Learn more would open on what is already read, so there is none.
    /// </summary>
    public static bool SaysMoreThanItsLine(ElevatedWhy why) =>
        !string.Equals(Say(why).Replace(SoNothingChanged, NothingChanged, StringComparison.Ordinal), OnShow(why), StringComparison.Ordinal);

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
/// A check refused to go ahead for a reason on the closed list. Thrown by the look-only steps (<see cref="ElevatedStep.Checks"/>); the runner passes on only the reason.
/// </summary>
public sealed class ElevatedRefusal(ElevatedWhy why) : InvalidOperationException("A check refused to go ahead.")
{
    /// <summary>The reason.</summary>
    public ElevatedWhy Why { get; } = why;
}
