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
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// Turns the helper's log into sentences: a troubleshooting record the person can save and give to whoever is helping. The text comes only
/// from the log's closed vocabulary, and the app's name and version are checked against a plain pattern, so the report holds no path,
/// account, computer name, address or port, whatever the log file held.
/// </summary>
public static partial class SupportReport
{
    private const string Utc = " UTC";
    private const string DateFormat = "d MMM yyyy HH:mm";

    /// <summary>Builds the report from the log's entries, or returns null when the log holds no run or refusal.</summary>
    /// <param name="log">The log's bytes (<see cref="SupportLogStore.ReadFrom"/>), or null.</param>
    /// <param name="appName">Letters and spaces only; anything else becomes "this app".</param>
    /// <param name="appVersion">A version such as 0.9.0; anything else becomes "unknown".</param>
    /// <param name="nowUtc">The time the report is made.</param>
    public static string? Build(byte[]? log, string? appName, string? appVersion, DateTime nowUtc)
    {
        List<SupportEntry> entries = SupportLogFormat.Read(log);
        if (!entries.Any(e => e.Kind is SupportEntryKind.Run or SupportEntryKind.Refused)) { return null; }
        string app = appName is not null && AppNamePattern().IsMatch(appName) ? appName : "this app";
        string version = appVersion is not null && VersionPattern().IsMatch(appVersion) ? appVersion : "unknown";
        StringBuilder text = new();
        void Line(string s = "") => text.Append(s).Append("\r\n");
        Line($"Log file from {app}, version {version}");
        Line("Made " + Time(nowUtc));
        Line();
        Line("This lists what the helper that makes changes on this PC did, in order, and how long each part took. It is made only from a "
            + "fixed list of words: it holds no names of files, folders, accounts or computers, and no addresses or ports.");
        Line();
        int runs = entries.Count(e => e.Kind is SupportEntryKind.Run or SupportEntryKind.Refused);
        Line(runs == 1 ? "1 entry, newest last." : $"{runs.ToString(CultureInfo.InvariantCulture)} entries, newest last.");
        int number = 0;
        void Refusal(SupportEntry r)
        {
            Line();
            Line($"Entry {(++number).ToString(CultureInfo.InvariantCulture)}: the helper did nothing, {Time(r.At)}");
            Line("  " + Say(r.Refusal));
        }
        for (int i = 0; i < entries.Count; i++)
        {
            SupportEntry e = entries[i];
            if (e.Kind == SupportEntryKind.Refused)
            {
                Refusal(e);
            }
            else if (e.Kind == SupportEntryKind.Run)
            {
                Line();
                Line($"Entry {(++number).ToString(CultureInfo.InvariantCulture)}: {Say(e.Op)}, {Time(e.At)}");
                List<SupportEntry> during = [];
                i = Run(entries, i + 1, Line, during);
                // another helper refused while this run was under way: told after the run, whole
                foreach (SupportEntry r in during) { Refusal(r); }
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// Writes one run's lines from <paramref name="from"/> and returns the index of its last line. A second helper refused as busy
    /// meanwhile goes in <paramref name="during"/>. Any other refusal ends the run, because a run whose helper was killed never ends.
    /// </summary>
    private static int Run(List<SupportEntry> entries, int from, Action<string> line, List<SupportEntry> during)
    {
        int i = from;
        SupportEntry? open = null;   // a step that began and has not been said to end
        bool ended = false;
        for (; i < entries.Count
            && entries[i].Kind != SupportEntryKind.Run
            && !(entries[i].Kind == SupportEntryKind.Refused && (ended || !SupportLogFormat.IsBusy(entries[i]))); i++)
        {
            SupportEntry e = entries[i];
            switch (e.Kind)
            {
                case SupportEntryKind.Refused:
                    during.Add(e);
                    break;
                case SupportEntryKind.Begin:
                    open = e;
                    break;
                case SupportEntryKind.Step:
                    open = null;
                    line($"  {Capital(StepName(e))}: "
                        + $"{(e.Error == SupportError.None ? "worked" : "did not work, " + Say(e.Error))}, {Took(e.Millis)}");
                    break;
                case SupportEntryKind.Undo:
                    line($"  Putting {StepName(e)} back: "
                        + $"{(e.Error == SupportError.None ? "done" : "did not work, " + Say(e.Error))}, {Took(e.Millis)}");
                    break;
                case SupportEntryKind.End:
                    if (open is { } stuck)
                    {
                        line($"  {Capital(StepName(stuck))}: no result was recorded for it");
                        open = null;
                    }
                    line($"  Ended: {Say(e.Outcome)} (exit code "
                        + $"{e.ExitCode.ToString(CultureInfo.InvariantCulture)}), {Took(e.Millis)} in all");
                    if (e.Outcome == SupportOutcome.Refused) { line("  Why: " + Say(e.Why)); }
                    ended = true;
                    break;
                default:
                    break;
            }
        }
        if (!ended)
        {
            if (open is { } last) { line($"  {Capital(StepName(last))}: was under way when the record stops"); }
            line("  No ending was recorded: it may still be running, or something stopped it.");
        }
        return i - 1;
    }

    /// <summary>"step 3 of 8 (Setting up the proxy)": the step's place, and its fixed sentence when the vocabulary has one.</summary>
    private static string StepName(SupportEntry e)
    {
        string where = $"step {e.Step.ToString(CultureInfo.InvariantCulture)} of {e.Of.ToString(CultureInfo.InvariantCulture)}";
        string sentence = SupportVocabulary.SentenceOf(e.Name);
        return sentence.Length == 0 ? where : $"{where} ({sentence})";
    }

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Time(DateTime at) => at.ToUniversalTime().ToString(DateFormat, CultureInfo.InvariantCulture) + Utc;

    private static string Took(long ms) =>
        ms < 1000 ? $"{ms.ToString(CultureInfo.InvariantCulture)} ms" : $"{(ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)} s";

    /// <summary>What the person reads for an operation.</summary>
    internal static string Say(SupportOp op) => op switch
    {
        SupportOp.SnowflakeSetup => "Starting sharing for the first time",
        SupportOp.SnowflakeRemove => "Removing sharing",
        SupportOp.SnowflakeSettings => $"Changing {AppIdentity.Name}'s settings",
        SupportOp.SnowflakeGeoIp => "Adding or updating the list of countries",
        SupportOp.SnowflakeUpdate => "Updating the sharing program",
        SupportOp.SnowflakeInstall => "Getting sharing ready",
        SupportOp.EnableMetrics => "Turning on the relay's figures",
        SupportOp.EnableControl => $"Opening the relay to {AppIdentity.Name}",
        SupportOp.ApplySettings => "Changing the relay's settings",
        SupportOp.RestoreProtection => "Restoring the protection of the relay's folders",
        SupportOp.RestartRelay => "Restarting the relay",
        SupportOp.RestartPermission => "Changing who may restart the relay",
        SupportOp.RepairRelay => "Repairing how the relay is set up in Windows",
        SupportOp.StatsAccess => "Changing who may read the relay's figures",
        SupportOp.CopyBridgeLine => "Copying the relay's bridge line",
        SupportOp.UpdateTor => "Updating Tor",
        SupportOp.SetUpBridge => "Setting up the bridge",
        SupportOp.RemoveBridge => "Removing the bridge",
        SupportOp.SwitchOffBridge => "Stopping the bridge",
        _ => "Something else",
    };

    /// <summary>What the person reads for a kind of failure.</summary>
    internal static string Say(SupportError error) => error switch
    {
        SupportError.Cancelled => "it was stopped",
        SupportError.TimedOut => "it took too long",
        SupportError.AccessDenied => "Windows refused access",
        SupportError.NotFound => "something it needed was missing",
        SupportError.InputOutput => "a file, folder or connection could not be used",
        SupportError.Unsafe => "a folder or file was not safe to use",
        SupportError.BadValue => "a value was not acceptable",
        SupportError.WrongState => "the PC was not in the state it needed",
        SupportError.NotItsPort => "another program was on the port",
        SupportError.ConnectionNotShown => "Windows did not show which program took the connection",
        SupportError.NoSignInFile => "the file to sign in with could not be used",
        SupportError.NotSignedIn => "it was not let in",
        SupportError.SaidNo => "the program it asked said no",
        _ => "for another reason",
    };

    /// <summary>What the person reads for how a run ended.</summary>
    internal static string Say(SupportOutcome outcome) => outcome switch
    {
        SupportOutcome.Worked => "it worked",
        SupportOutcome.NotUnderstood => "the request was not understood, so nothing was changed",
        SupportOutcome.CouldNotGoAhead => "it could not go ahead, so nothing was changed",
        SupportOutcome.PutBack => "something went wrong, so the changes were undone",
        SupportOutcome.NotAllPutBack => "something went wrong, and not every change could be put back",
        SupportOutcome.Stopped => "it was stopped, so the changes were undone",
        SupportOutcome.StoppedNotAllPutBack => "it was stopped, and not every change could be put back",
        SupportOutcome.CouldNotFinish => "it could not be finished and needs running again",
        SupportOutcome.Refused => "a check refused to go ahead, so nothing was changed",
        SupportOutcome.StoppedInChecks => "it was stopped before anything was changed",
        SupportOutcome.PutBackButRepairs => "it did not finish, and everything but repairs was undone",
        SupportOutcome.StoppedButRepairs => "it was stopped, and everything but repairs was undone",
        SupportOutcome.DidNotClose => "the program it had to stop did not close, so Windows needs a restart",
        _ => "it did not work, for another reason",
    };

    /// <summary>
    /// What the person reads for the reason a check refused for: the reason's name on the closed list and a plain clause; a reason this
    /// version does not know is said so.
    /// </summary>
    internal static string Say(ElevatedWhy why)
    {
        string sentence = Sentence(why);
        // the word in brackets is the table's own, so the two cannot drift
        return ElevatedReasons.All.Contains(why) ? sentence[..^1] + " (" + ElevatedReasons.NameOf(why) + ")." : sentence;
    }

    private static string Sentence(ElevatedWhy why) => why switch
    {
        ElevatedWhy.ProxyExists => "sharing was already on this PC.",
        ElevatedWhy.FolderInTheWay => $"the folder for {AppIdentity.Name}'s files held files it did not recognise.",
        ElevatedWhy.NameInUse => $"something else on this PC already used a name {AppIdentity.Name} needs.",
        ElevatedWhy.SharedFolderBlocks => "the SGC Labs folder was not safe, or could not be checked.",
        ElevatedWhy.FirewallNotRunning => "Windows Firewall was turned off.",
        ElevatedWhy.FirewallServiceStopped => "Windows Firewall was not running.",
        ElevatedWhy.FolderNotSafe => $"the folder for {AppIdentity.Name}'s files was not safe, or could not be checked.",
        ElevatedWhy.ProgramNotAsBuilt => $"a file {AppIdentity.Name} needs was missing or had been changed.",
        ElevatedWhy.TorBridgeNotConfirmed => "Tor was set up on this PC and the warning about it was not confirmed.",
        ElevatedWhy.OtherProxy => "another program on this PC was set up to share in the same way.",
        ElevatedWhy.SpeedLimitInTheWay => AppIdentity.Fill("a Windows speed limit named "
            + AppIdentity.SpeedLimitPlaceholder + " was already there."),
        ElevatedWhy.NotThisProxy => $"the sharing on this PC did not look like {AppIdentity.Name}'s.",
        ElevatedWhy.ProxyBusy => "sharing was starting or stopping.",
        ElevatedWhy.FileInUse => $"a file {AppIdentity.Name} needs was in use.",
        ElevatedWhy.AnotherAccountHasSettings => $"another account on this PC had {AppIdentity.Name}'s settings.",
        ElevatedWhy.RelayOtherTor => "another Tor was on this PC.",
        ElevatedWhy.RelayBridgeAlready => "a bridge was there already.",
        ElevatedWhy.RelayOldBridgeLeft => "part of an older bridge was left.",
        ElevatedWhy.RelayFolderTaken => "something else was in the bridge's folder.",
        ElevatedWhy.RelayNotAnswering => "Tor did not answer in time.",
        ElevatedWhy.NoProxy => "sharing was not on this PC.",
        ElevatedWhy.ListsMissing => "the list of countries that comes with the app was missing or not usable.",
        ElevatedWhy.Busy => $"another change to {AppIdentity.Name} was being made.",
        ElevatedWhy.SettingsNotUsable => $"{AppIdentity.Name}'s saved settings could not be read.",
        ElevatedWhy.CouldNotCheckPc => "some programs on this PC could not be checked for Tor or other sharing.",
        ElevatedWhy.TorBridgeFound => "Tor was found on this PC, set up to give people whose internet is censored a private way into Tor.",
        ElevatedWhy.TorFoundNotChecked => "Tor was found on this PC, and its settings could not be read or fully checked.",
        ElevatedWhy.RelayNotFound => "no Tor relay was found on this PC.",
        ElevatedWhy.RelayNotRecognised => $"the Tor relay on this PC was set up in a way {AppIdentity.Name} does not recognise.",
        ElevatedWhy.RelayNotProtected => "the relay's files could be changed without administrator approval.",
        ElevatedWhy.RelaySettingsNotRead => "the relay's settings file could not be read.",
        ElevatedWhy.RelayBusy => "the relay was starting or stopping.",
        ElevatedWhy.RelayNotRunning => "the relay was not running.",
        ElevatedWhy.RelaySwitchedOff => "the relay was switched off in Windows.",
        ElevatedWhy.RelayPaused => "the relay was taking no connections.",
        ElevatedWhy.RelayNeedsRestart => "the change needed a restart of the relay.",
        ElevatedWhy.RelaySettingsNotAccepted => "Tor did not accept the new settings.",
        ElevatedWhy.RelayPortTaken => "a port asked for could not be used.",
        ElevatedWhy.RelayFoldersNotProtected => "the relay's folders could not be protected.",
        ElevatedWhy.RelayFilesNotOpened => "the relay's files could not be opened, or kept changing.",
        ElevatedWhy.RelayNeedsWindowsRestart => "the PC had to restart first.",
        ElevatedWhy.RelayFirewallManaged => "an organisation controls Windows Firewall.",
        ElevatedWhy.RelayFirewallBlocksAll => "Windows Firewall blocked all incoming connections.",
        ElevatedWhy.RelayFirewallRuleInTheWay => "another rule in Windows Firewall was in the way.",
        ElevatedWhy.RelayNoFiguresYet => "the relay had no figures yet.",
        ElevatedWhy.RelayNoBridgeLineYet => "the relay had no bridge line yet.",
        ElevatedWhy.RelayDownloadNotTaken => "the Tor that was downloaded was not whole, not signed by the Tor Project, or too old.",
        _ => "a reason this version does not know.",
    };

    /// <summary>What the person reads for why the helper did nothing.</summary>
    internal static string Say(SupportRefusal why) => why switch
    {
        SupportRefusal.NoOneListening => "The app was not there to talk to in time.",
        SupportRefusal.NotTheApp => "Something other than the app was at the other end, so the helper did not go on.",
        SupportRefusal.NoRequest => "No request arrived in time.",
        SupportRefusal.RequestNotUnderstood => "The request was not one the helper does, so nothing was changed.",
        SupportRefusal.NotARealAccount => "The helper was started from an account that is not a person's account on this PC.",
        SupportRefusal.RecordsOdd => "Windows' own records were not as the helper needs.",
        SupportRefusal.Busy => $"Another run of the helper was changing {AppIdentity.Name}, so this one did nothing.",
        SupportRefusal.AnotherAccount => "Windows was given permission with another account than the app's.",
        SupportRefusal.FilesInUse => $"A file {AppIdentity.Name} needs was in use, so the helper did nothing.",
        _ => "Something unexpected stopped the helper before it began.",
    };

    [GeneratedRegex("^[A-Za-z][A-Za-z ]{0,38}[A-Za-z]\\z", RegexOptions.CultureInvariant)]
    private static partial Regex AppNamePattern();

    [GeneratedRegex("^[0-9]{1,5}(\\.[0-9]{1,5}){0,3}(-[A-Za-z0-9.]{1,20})?\\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
