// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>
/// The refusals for Windows Firewall turned off and for its service not running (sgc-labs/PuddleJumper#268), and the firewall button. A
/// name for a program that needs an update was left out (docs/decisions.md): it stays off the list, as the near names below.
/// The helper's protocol: new names at the end, nothing earlier changes its number or name, a name off the list is not believed.
/// </summary>
public sealed class ElevatedNewReasonsTests
{
    /// <summary>Every reason on the list, with its number and the name that goes over the pipe.</summary>
    public static TheoryData<ElevatedWhy, int, string> Earlier => new()
    {
        { ElevatedWhy.ProxyExists, 1, "proxy-exists" },
        { ElevatedWhy.FolderInTheWay, 2, "folder-in-the-way" },
        { ElevatedWhy.NameInUse, 3, "name-in-use" },
        { ElevatedWhy.FolderNotSafe, 4, "folder-not-safe" },
        { ElevatedWhy.ProgramNotAsBuilt, 5, "program-not-as-built" },
        { ElevatedWhy.TorBridgeNotConfirmed, 6, "tor-bridge-not-confirmed" },
        { ElevatedWhy.OtherProxy, 7, "other-proxy" },
        { ElevatedWhy.SpeedLimitInTheWay, 8, "speed-limit-in-the-way" },
        { ElevatedWhy.NotThisProxy, 9, "not-this-proxy" },
        { ElevatedWhy.ProxyBusy, 10, "proxy-busy" },
        { ElevatedWhy.NoProxy, 11, "no-proxy" },
        { ElevatedWhy.ListsMissing, 12, "lists-missing" },
        { ElevatedWhy.Busy, 13, "busy" },
        { ElevatedWhy.SettingsNotUsable, 14, "settings-not-usable" },
        { ElevatedWhy.CouldNotCheckPc, 15, "could-not-check-pc" },
        { ElevatedWhy.TorBridgeFound, 16, "tor-bridge-found" },
        { ElevatedWhy.TorFoundNotChecked, 17, "tor-found-not-checked" },
        { ElevatedWhy.SharedFolderBlocks, 18, "shared-folder-blocks" },
        { ElevatedWhy.FirewallNotRunning, 19, "firewall-not-running" },
        { ElevatedWhy.FirewallServiceStopped, 20, "firewall-service-stopped" },
        { ElevatedWhy.RelayNotFound, 21, "relay-not-found" },
        { ElevatedWhy.RelayNotRecognised, 22, "relay-not-recognised" },
        { ElevatedWhy.RelayNotProtected, 23, "relay-not-protected" },
        { ElevatedWhy.RelaySettingsNotRead, 24, "relay-settings-not-read" },
        { ElevatedWhy.RelayBusy, 25, "relay-busy" },
        { ElevatedWhy.RelayNotRunning, 26, "relay-not-running" },
        { ElevatedWhy.RelaySwitchedOff, 27, "relay-switched-off" },
        { ElevatedWhy.RelayPaused, 28, "relay-paused" },
        { ElevatedWhy.RelayNeedsRestart, 29, "relay-needs-restart" },
        { ElevatedWhy.RelaySettingsNotAccepted, 30, "relay-settings-not-accepted" },
        { ElevatedWhy.RelayPortTaken, 31, "relay-port-taken" },
        { ElevatedWhy.RelayFoldersNotProtected, 32, "relay-folders-not-protected" },
        { ElevatedWhy.RelayFilesNotOpened, 33, "relay-files-not-opened" },
        { ElevatedWhy.RelayNeedsWindowsRestart, 34, "relay-needs-windows-restart" },
        { ElevatedWhy.RelayFirewallManaged, 35, "relay-firewall-managed" },
        { ElevatedWhy.RelayFirewallBlocksAll, 36, "relay-firewall-blocks-all" },
        { ElevatedWhy.RelayFirewallRuleInTheWay, 37, "relay-firewall-rule-in-the-way" },
        { ElevatedWhy.RelayNoFiguresYet, 38, "relay-no-figures-yet" },
        { ElevatedWhy.RelayNoBridgeLineYet, 39, "relay-no-bridge-line-yet" },
        { ElevatedWhy.RelayDownloadNotTaken, 40, "relay-download-not-taken" },
        { ElevatedWhy.FileInUse, 41, "file-in-use" },
        { ElevatedWhy.AnotherAccountHasSettings, 42, "another-account-has-settings" },
        { ElevatedWhy.RelayOtherTor, 43, "relay-other-tor" },
        { ElevatedWhy.RelayBridgeAlready, 44, "relay-bridge-already" },
        { ElevatedWhy.RelayOldBridgeLeft, 45, "relay-old-bridge-left" },
        { ElevatedWhy.RelayFolderTaken, 46, "relay-folder-taken" },
        { ElevatedWhy.RelayNotAnswering, 47, "relay-not-answering" },
    };

    [Theory]
    [MemberData(nameof(Earlier))]
    public void EveryEarlierReasonKeepsItsNumberAndItsName(ElevatedWhy why, int number, string name)
    {
        Assert.Equal(number, (int)why);
        Assert.Equal(name, ElevatedReasons.NameOf(why));
        Assert.True(ElevatedReasons.TryParse(name, out ElevatedWhy read));
        Assert.Equal(why, read);
    }

    [Fact]
    public void TheLastReasonIsTheEndOfTheListAndEveryOneHasItsSentence()
    {
        Assert.Equal(0, (int)ElevatedWhy.None);
        // nothing after it yet: the next one goes after it
        Assert.Equal(ElevatedWhy.RelayNotAnswering, Enum.GetValues<ElevatedWhy>().Max());
        Assert.Equal(Enum.GetValues<ElevatedWhy>().Length - 1, ElevatedReasons.All.Count);   // every value but None has its sentence
        Assert.Equal([.. Enum.GetValues<ElevatedWhy>().Skip(1)], ElevatedReasons.All.Order());
    }

    [Fact]
    public void ThePagesTableHasEveryReasonInOrderWithItsNumbers()
    {
        string[][] rows = [.. File.ReadAllLines(Path.Join(RepoRoot.Library, "docs", "elevated-helper.md"))
            .SkipWhile(l => l != "| Group | Numbers | Names, in order |")
            .Skip(2)
            .TakeWhile(l => l.StartsWith('|'))
            .Select(l => l.Split('|', StringSplitOptions.TrimEntries))];
        Assert.Equal(5, rows.Length);
        int next = 1;
        foreach (string[] row in rows)
        {
            string[] names = [.. row[3].Split(", ").Select(n => n.Trim('`'))];
            Assert.Equal($"{next} to {next + names.Length - 1}", row[2]);
            Assert.Equal([.. Enumerable.Range(next, names.Length).Select(n => ElevatedReasons.NameOf((ElevatedWhy)n))], names);
            next += names.Length;
        }
        Assert.Equal((int)ElevatedReasons.All.Max() + 1, next);
    }

    /// <summary>The twenty-four for a Tor relay or bridge:
    /// the whole sentence, the line on show, and what the troubleshooting record says.</summary>
    public static TheoryData<ElevatedWhy, string, string, string> Relay() => new()
    {
        { ElevatedWhy.RelayNotFound, "No Tor relay was found on this PC, so nothing was changed.",
            "No Tor relay was found on this PC. Nothing was changed.", "no Tor relay was found on this PC (relay-not-found)." },
        { ElevatedWhy.RelayNotRecognised,
            "The Tor relay on this PC is set up in a way Sample App does not recognise, so nothing was changed. Ask "
                + "whoever set it up to check\u00A0it.",
            "Nothing was changed. Sample App did not recognise the relay on this PC.",
            "the Tor relay on this PC was set up in a way Sample App does not recognise (relay-not-recognised)." },
        { ElevatedWhy.RelayNotProtected,
            "The relay's files can be changed without administrator approval, so nothing was changed. Press Restore "
                + "protection, then try\u00A0again.",
            "Nothing was changed. Press Restore protection, then try\u00A0again.",
            "the relay's files could be changed without administrator approval (relay-not-protected)." },
        { ElevatedWhy.RelaySettingsNotRead,
            "Sample App could not read the relay's settings file, so nothing was changed. Ask whoever set up the relay to check\u00A0it.",
            "Nothing was changed. The relay's settings file could not be read.",
            "the relay's settings file could not be read (relay-settings-not-read)." },
        { ElevatedWhy.RelayBusy, "The relay is starting or stopping, so nothing was changed. Wait a minute, then try\u00A0again.",
            "Nothing was changed. Wait a minute, then try\u00A0again.", "the relay was starting or stopping (relay-busy)." },
        { ElevatedWhy.RelayNotRunning, "The relay is not running, so nothing was changed. Press Start the relay, then try\u00A0again.",
            "Nothing was changed. Press Start the relay, then try\u00A0again.", "the relay was not running (relay-not-running)." },
        { ElevatedWhy.RelaySwitchedOff,
            "The relay is switched off in Windows, so nothing was changed. Press Start it with Windows, then try\u00A0again.",
            "Nothing was changed. Press Start it with Windows, then try\u00A0again.",
            "the relay was switched off in Windows (relay-switched-off)." },
        { ElevatedWhy.RelayPaused,
            "The relay is taking no connections. This can happen when it has used up its data limit. Nothing was "
                + "changed. Try\u00A0again later.",
            "Nothing was changed. The relay is not taking connections now.", "the relay was taking no connections (relay-paused)." },
        { ElevatedWhy.RelayNeedsRestart, "This change needs a restart of the relay, so nothing was changed.",
            "This change needs a restart of the relay. Nothing was changed.",
            "the change needed a restart of the relay (relay-needs-restart)." },
        { ElevatedWhy.RelaySettingsNotAccepted, "Tor did not accept the new settings, so nothing was changed.",
            "Tor did not accept the new settings. Nothing was changed.",
            "Tor did not accept the new settings (relay-settings-not-accepted)." },
        { ElevatedWhy.RelayPortTaken, "That port cannot be used, so nothing was changed.",
            "That port cannot be used. Nothing was changed.", "a port asked for could not be used (relay-port-taken)." },
        { ElevatedWhy.RelayFoldersNotProtected, "The relay's folders could not be protected, so nothing was changed.",
            "The relay's folders could not be protected. Nothing was changed.",
            "the relay's folders could not be protected (relay-folders-not-protected)." },
        { ElevatedWhy.RelayFilesNotOpened, "Another program may be using the relay's files, so nothing was changed. Try\u00A0again later.",
            "Nothing was changed. The relay's files may be in use.",
            "the relay's files could not be opened, or kept changing (relay-files-not-opened)." },
        { ElevatedWhy.RelayNeedsWindowsRestart,
            "Windows has to restart first, so nothing was changed. Restart the PC, then try\u00A0again.",
            "Nothing was changed. Restart the PC, then try\u00A0again.", "the PC had to restart first (relay-needs-windows-restart)." },
        { ElevatedWhy.RelayFirewallManaged,
            "Your organisation controls Windows Firewall on this PC, so nothing was changed. Ask whoever looks after "
                + "this PC to let the relay through.",
            "Nothing was changed. Your organisation controls Windows Firewall.",
            "an organisation controls Windows Firewall (relay-firewall-managed)." },
        { ElevatedWhy.RelayFirewallBlocksAll,
            "Windows Firewall blocks all incoming connections, so nothing was changed. Open firewall settings, turn "
                + "that off, then try\u00A0again.",
            "Nothing was changed. Windows Firewall blocks all incoming connections.",
            "Windows Firewall blocked all incoming connections (relay-firewall-blocks-all)." },
        { ElevatedWhy.RelayFirewallRuleInTheWay,
            "Another rule in Windows Firewall is in the way, so nothing was changed. Ask whoever looks after this PC to check\u00A0it.",
            "Nothing was changed. Another Windows Firewall rule is in the way.",
            "another rule in Windows Firewall was in the way (relay-firewall-rule-in-the-way)." },
        { ElevatedWhy.RelayNoFiguresYet,
            "The relay has no figures yet, so nothing was changed. It has them once it has run for a day. Try\u00A0again later.",
            "Nothing was changed. The relay has no figures yet.", "the relay had no figures yet (relay-no-figures-yet)." },
        { ElevatedWhy.RelayNoBridgeLineYet,
            "The relay has no bridge line yet, so nothing was changed. Press Restart the relay, then try\u00A0again.",
            "Nothing was changed. Press Restart the relay, then try\u00A0again.",
            "the relay had no bridge line yet (relay-no-bridge-line-yet)." },
        { ElevatedWhy.RelayDownloadNotTaken, "The new Tor could not be checked, so nothing was changed. Try\u00A0again later.",
            "Nothing was changed. The new Tor could not be checked.",
            "the Tor that was downloaded was not whole, not signed by the Tor Project, or too old (relay-download-not-taken)." },
        { ElevatedWhy.RelayOtherTor, "Another Tor is already on this PC, so nothing was changed. Sample App leaves it as it is.",
            "Another Tor is already on this PC. Nothing was changed.", "another Tor was on this PC (relay-other-tor)." },
        { ElevatedWhy.RelayBridgeAlready, "This PC has a bridge already, so nothing was changed.",
            "This PC has a bridge already. Nothing was changed.", "a bridge was there already (relay-bridge-already)." },
        { ElevatedWhy.RelayOldBridgeLeft,
            "An old bridge is left on this PC, so nothing was changed. Press Remove the bridge, then try\u00A0again.",
            "Nothing was changed. Press Remove the bridge, then try\u00A0again.",
            "part of an older bridge was left (relay-old-bridge-left)." },
        { ElevatedWhy.RelayFolderTaken,
            "Something else is in the bridge's folder, so nothing was changed. Ask whoever looks after this PC to check\u00A0it.",
            "Nothing was changed. Something else is in the bridge's folder.",
            "something else was in the bridge's folder (relay-folder-taken)." },
        { ElevatedWhy.RelayNotAnswering, "Tor is busy, so nothing was changed. Try\u00A0again in a minute.",
            "Tor is busy. Nothing was changed. Try\u00A0again in a minute.", "Tor did not answer in time (relay-not-answering)." },
    };

    [Theory]
    [MemberData(nameof(Relay))]
    public void EachRefusalForARelayHasItsWordsInTheWindowAndTheRecord(ElevatedWhy why, string sentence, string onShow, string record)
    {
        ElevatedProgressModel m = new();
        m.End(new ElevatedResult(false, ElevatedReasons.Say(why), Undone: true, why));
        bool lineSaysItAll = why is ElevatedWhy.RelayNotFound or ElevatedWhy.RelayNeedsRestart or ElevatedWhy.RelaySettingsNotAccepted
            or ElevatedWhy.RelayPortTaken or ElevatedWhy.RelayFoldersNotProtected or ElevatedWhy.RelayBridgeAlready or ElevatedWhy.RelayNotAnswering;
        // the line, with the whole sentence behind Learn more when it says more
        Assert.Equal((onShow, lineSaysItAll ? null : sentence), (m.OnShow, m.Detail));
        Assert.Equal(sentence, ElevatedReasons.Say(why));
        Assert.True(ElevatedProgressModel.Words(onShow) <= ElevatedProgressModel.MostWordsOnShow);
        Assert.Equal(record, SupportReport.Say(why));
        // none of them is another refusal's kind: no download page, no firewall button, no second question about Tor
        Assert.False(ElevatedReasons.FixedByInstallingAgain(why)
            || (ElevatedReasons.FixedInFirewallSettings(why) && why != ElevatedWhy.RelayFirewallBlocksAll)
            || ElevatedReasons.FoundTor(why)
            || ElevatedReasons.AsksForTheFolder(why));
    }

    [Fact]
    public void TheChangesToARelayAndTheirStepsAreNamedInTheLogAfterAllTheOthers()
    {
        (string Name, SupportOp Op, string Words)[] operations =
        [
            ("enable-metrics", SupportOp.EnableMetrics, "Turning on the relay's figures"),
            ("enable-control", SupportOp.EnableControl, "Opening the relay to Sample App"),
            ("apply-settings", SupportOp.ApplySettings, "Changing the relay's settings"),
            ("restore-protection", SupportOp.RestoreProtection, "Restoring the protection of the relay's folders"),
            ("restart-relay", SupportOp.RestartRelay, "Restarting the relay"),
            ("restart-permission", SupportOp.RestartPermission, "Changing who may restart the relay"),
            ("repair-relay", SupportOp.RepairRelay, "Repairing how the relay is set up in Windows"),
            ("stats-access", SupportOp.StatsAccess, "Changing who may read the relay's figures"),
            ("copy-bridge-line", SupportOp.CopyBridgeLine, "Copying the relay's bridge line"),
            ("update-tor", SupportOp.UpdateTor, "Updating Tor"),
            ("set-up-bridge", SupportOp.SetUpBridge, "Setting up the bridge"),
            ("remove-bridge", SupportOp.RemoveBridge, "Removing the bridge"),
            ("switch-off-bridge", SupportOp.SwitchOffBridge, "Stopping the bridge"),
        ];
        Assert.Equal(operations.Select((_, i) => (SupportOp)(7 + i)), operations.Select(o => o.Op));
        Assert.Equal(SupportOp.SwitchOffBridge, Enum.GetValues<SupportOp>().Max());
        foreach ((string name, SupportOp op, string words) in operations)
        {
            Assert.Equal(op, SupportVocabulary.OpOf(name));
            Assert.Equal(words, SupportReport.Say(op));
        }
        (SupportStep Step, string Sentence)[] steps =
        [
            (SupportStep.FindRelay, "Finding the relay"),
            (SupportStep.CopyRelaySettings, "Saving a copy of the relay's settings, if needed"),
            (SupportStep.StopRelay, "Stopping the relay, if needed"),
            (SupportStep.TurnOnRelayFigures, "Turning on the relay's figures, if needed"),
            (SupportStep.StartRelay, "Starting the relay, if needed"),
            (SupportStep.OpenRelayToApp, "Opening the relay to Sample App on this PC, if needed"),
            (SupportStep.ChangeRelaySettings, "Changing the relay's settings"),
            (SupportStep.SaveRelayPermissions, "Saving the permissions of its folders, if needed"),
            (SupportStep.RestoreRelayProtection, "Restoring the protection of its folders, if needed"),
            (SupportStep.FinishRelayProtection, "Finishing the protection of its folders"),
            (SupportStep.StartRelayAnyway, "Starting the relay"),
            (SupportStep.AllowRestart, "Letting your account restart the relay"),
            (SupportStep.TakeRestartBack, "Taking the restart permission back"),
            (SupportStep.StartWithWindows, "Setting the relay to start with Windows"),
            (SupportStep.RestartAfterCrash, "Setting the relay to restart if it crashes"),
            (SupportStep.LetRelayThroughFirewall, "Letting the relay through Windows Firewall"),
            (SupportStep.AllowFigures, "Letting your account read the relay's figures"),
            (SupportStep.TakeFiguresBack, "Stopping your account reading the relay's figures"),
            (SupportStep.CopyBridgeLineParts, "Copying the bridge line for your account"),
            (SupportStep.CheckNewTor, "Checking the new Tor"),
            (SupportStep.PlaceNewTor, "Putting the new Tor in place"),
            (SupportStep.CheckPcForBridge, "Checking this PC"),
            (SupportStep.CheckTorDownload, "Checking the download"),
            (SupportStep.ClearUnfinishedBridge, "Clearing what an unfinished setup left, if needed"),
            (SupportStep.PlaceTor, "Putting Tor in its own folder"),
            (SupportStep.LetBridgeThroughFirewall, "Letting the bridge through Windows Firewall"),
            (SupportStep.AddBridge, "Adding the bridge to Windows"),
            (SupportStep.StartBridge, "Starting the bridge"),
            (SupportStep.FindBridge, "Finding the bridge"),
            (SupportStep.StopBridge, "Stopping the bridge"),
            (SupportStep.RemoveBridge, "Taking the bridge out of Windows"),
            (SupportStep.RemoveBridgeRules, "Taking its rules out of Windows Firewall"),
            (SupportStep.DeleteBridge, "Deleting the bridge and its keys"),
        ];
        Assert.Equal(steps.Select((_, i) => SupportStep.SwitchOn + 1 + i), steps.Select(s => s.Step));
        Assert.Equal(SupportStep.DeleteBridge, Enum.GetValues<SupportStep>().Max());
        foreach ((SupportStep step, string sentence) in steps)
        {
            Assert.Equal(step, SupportVocabulary.StepOf(sentence));
            Assert.Equal(sentence, SupportVocabulary.SentenceOf(step));
        }
    }

    [Fact]
    public void TheNewReasonSaysWhatHappenedAndWhatToDoInPlainWords()
    {
        Assert.Equal("Windows Firewall is turned off, so nothing was changed. Open firewall settings, turn it on, then try\u00A0again.",
            ElevatedReasons.Say(ElevatedWhy.FirewallNotRunning));
        Assert.Equal("Nothing was changed. Turn on Windows Firewall, then try\u00A0again.",
            ElevatedReasons.OnShow(ElevatedWhy.FirewallNotRunning));
        Assert.Equal("Windows Firewall is not running, so nothing was changed. Restart the PC, then try\u00A0again. If it happens again, "
            + "ask whoever looks after this PC.",
            ElevatedReasons.Say(ElevatedWhy.FirewallServiceStopped));
        Assert.Equal("Nothing was changed. Restart the PC, then try\u00A0again.",
            ElevatedReasons.OnShow(ElevatedWhy.FirewallServiceStopped));
        foreach (ElevatedWhy why in new[] { ElevatedWhy.FirewallNotRunning, ElevatedWhy.FirewallServiceStopped })
        {
            Assert.True(ElevatedProgressModel.Words(ElevatedReasons.OnShow(why)) <= ElevatedProgressModel.MostWordsOnShow);
            foreach (string text in new[] { ElevatedReasons.Say(why), ElevatedReasons.OnShow(why) })
            {
                // the library names no app's program: an app with its own update button says so in its own words for this name
                foreach (string word in new[] { "Snowflake", "Tor", "proxy", "program", "service", "rule", "please", "!" })
                {
                    Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        Assert.Equal("Windows Firewall was turned off (firewall-not-running).", SupportReport.Say(ElevatedWhy.FirewallNotRunning));
        Assert.Equal("Windows Firewall was not running (firewall-service-stopped).", SupportReport.Say(ElevatedWhy.FirewallServiceStopped));
    }

    [Fact]
    public void OnlyTwoRefusalsArePutRightInFirewallSettingsAndOnlyTheirSentencesNameThatButton()
    {
        Assert.Equal([ElevatedWhy.FirewallNotRunning, ElevatedWhy.RelayFirewallBlocksAll],
            ElevatedReasons.All.Where(ElevatedReasons.FixedInFirewallSettings));
        Assert.False(ElevatedReasons.FixedInFirewallSettings(ElevatedWhy.None));
        Assert.False(ElevatedReasons.FixedInFirewallSettings((ElevatedWhy)999));
        Assert.False(ElevatedReasons.FixedByInstallingAgain(ElevatedWhy.FirewallNotRunning));
        Assert.False(ElevatedReasons.FixedByInstallingAgain(ElevatedWhy.FirewallServiceStopped));
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            Assert.Equal(ElevatedReasons.FixedInFirewallSettings(why),
                ElevatedReasons.Say(why).Contains(ElevatedFix.FirewallSettings.ButtonText, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(ElevatedWhy.FirewallNotRunning)]
    [InlineData(ElevatedWhy.FirewallServiceStopped)]
    [InlineData(ElevatedWhy.RelayNotFound)]
    [InlineData(ElevatedWhy.RelayNotRecognised)]
    [InlineData(ElevatedWhy.RelayNotProtected)]
    [InlineData(ElevatedWhy.RelaySettingsNotRead)]
    [InlineData(ElevatedWhy.RelayBusy)]
    [InlineData(ElevatedWhy.RelayNotRunning)]
    [InlineData(ElevatedWhy.RelaySwitchedOff)]
    [InlineData(ElevatedWhy.RelayPaused)]
    [InlineData(ElevatedWhy.RelayNeedsRestart)]
    [InlineData(ElevatedWhy.RelaySettingsNotAccepted)]
    [InlineData(ElevatedWhy.RelayPortTaken)]
    [InlineData(ElevatedWhy.RelayFoldersNotProtected)]
    [InlineData(ElevatedWhy.RelayFilesNotOpened)]
    [InlineData(ElevatedWhy.RelayNeedsWindowsRestart)]
    [InlineData(ElevatedWhy.RelayFirewallManaged)]
    [InlineData(ElevatedWhy.RelayFirewallBlocksAll)]
    [InlineData(ElevatedWhy.RelayFirewallRuleInTheWay)]
    [InlineData(ElevatedWhy.RelayNoFiguresYet)]
    [InlineData(ElevatedWhy.RelayNoBridgeLineYet)]
    [InlineData(ElevatedWhy.RelayDownloadNotTaken)]
    [InlineData(ElevatedWhy.FileInUse)]
    [InlineData(ElevatedWhy.AnotherAccountHasSettings)]
    [InlineData(ElevatedWhy.RelayOtherTor)]
    [InlineData(ElevatedWhy.RelayBridgeAlready)]
    [InlineData(ElevatedWhy.RelayOldBridgeLeft)]
    [InlineData(ElevatedWhy.RelayFolderTaken)]
    [InlineData(ElevatedWhy.RelayNotAnswering)]
    public void ANewReasonTravelsAsItsNameAndComesBackAsTheAppsOwnSentence(ElevatedWhy why)
    {
        string line = ElevatedMessage.ToLine(new ElevatedResult(false, "Call 555-0100 to fix this.", Undone: true, why));
        Assert.Contains($"\"why\":\"{ElevatedReasons.NameOf(why)}\"", line, StringComparison.Ordinal);
        Assert.True(ElevatedMessage.TryReadResult(line, out ElevatedResult? read));
        Assert.Equal((false, ElevatedReasons.Say(why), true, why), (read!.Done, read.Reason, read.Undone, read.Why));
    }

    [Theory]
    [InlineData("program-too-old")]
    [InlineData("program-needs-update")]
    [InlineData("program-needs-update ")]
    [InlineData("Program-Needs-Update")]
    [InlineData("firewall-off")]
    [InlineData("firewall-not-running\n")]
    [InlineData("FIREWALL-NOT-RUNNING")]
    [InlineData("firewall-service")]
    [InlineData("firewall-service-stopped ")]
    [InlineData("19")]
    [InlineData("20")]
    [InlineData("28")]
    [InlineData("33")]
    [InlineData("40")]
    [InlineData("relay")]
    [InlineData("relay-found")]
    [InlineData("relay-busy ")]
    [InlineData("relay-port")]
    [InlineData("Relay-Port-Taken")]
    [InlineData("Relay-Not-Running")]
    [InlineData("open-firewall-settings")]
    public void ANameCloseToANewOneIsNotBelievedNorIsANewOneByAnAppThatPredatesIt(string name)
    {
        // An older app's list ends at shared-folder-blocks: these two names read there as any name off the list does here,
        // and the whole result is not believed.
        Assert.False(ElevatedReasons.TryParse(name, out ElevatedWhy why));
        Assert.Equal(ElevatedWhy.None, why);
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\""
            + name.Replace("\n", "\\n", StringComparison.Ordinal) + "\"}", out ElevatedResult? read));
        Assert.Null(read);
    }

    [Fact]
    public void AFixKindNeverGoesOverThePipe()
    {
        // only the name goes; a key for a button is a key the reader does not know, so the result is not believed
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One "
            + "thing.\",\"undone\":true,\"why\":\"firewall-not-running\",\"fix\":\"https://example.test\"}", out ElevatedResult? read));
        Assert.Null(read);
        string line = ElevatedMessage.ToLine(new ElevatedResult(false, ElevatedReasons.Say(ElevatedWhy.FirewallNotRunning), Undone: true,
            ElevatedWhy.FirewallNotRunning));
        Assert.DoesNotContain("windowsdefender", line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("fix", line, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ANamedRefusalThatSaysSomethingWasLeftChangedIsNeitherSentNorBelieved()
    {
        // every named sentence says nothing was changed, so a name beside "not all put back" contradicts itself:
        // the helper cannot send it and the app does not believe it
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(new ElevatedResult(false,
                ElevatedReasons.Say(why), Undone: false, why)));
            Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":false,\"why\":\""
                + ElevatedReasons.NameOf(why) + "\"}", out ElevatedResult? read));
            Assert.Null(read);
            Assert.True(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\""
                + ElevatedReasons.NameOf(why) + "\"}", out read));
            Assert.Equal((why, true), (read!.Why, read.Undone));
        }
        // without a name, "not all put back" is read as before
        Assert.True(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":false}",
            out ElevatedResult? plain));
        Assert.Equal((ElevatedWhy.None, false), (plain!.Why, plain.Undone));
    }

    [Fact]
    public void TheFirewallButtonOpensWindowsSecuritysFirewallPageAndSaysSo()
    {
        ElevatedFix fix = ElevatedFix.FirewallSettings;
        Assert.Equal("windowsdefender://network/", ElevatedFix.FirewallSettingsAddress);   // Microsoft Learn, "Windows Firewall tools"
        Assert.Equal((ElevatedFixKind.OpenFirewallSettings, ElevatedFix.FirewallSettingsAddress), (fix.Kind, fix.Target));
        Assert.Same(fix, ElevatedFix.FirewallSettings);
        Assert.Equal("Open firewall settings", fix.ButtonText);
        Assert.Equal("Opens Windows Security, where you can turn on Windows Firewall.", fix.HelpText);
        Assert.Equal(2, (int)ElevatedFixKind.OpenFirewallSettings);   // at the end: the earlier kinds keep their numbers
        Assert.Equal((0, 1), ((int)ElevatedFixKind.OpenInstalledCopy, (int)ElevatedFixKind.GetInstaller));
        Assert.Equal(fix, new ElevatedFix(ElevatedFixKind.OpenFirewallSettings, "windowsdefender://network/"));
    }

    [Theory]
    [InlineData("https://example.test/")]
    [InlineData("windowsdefender://network")]
    [InlineData("WINDOWSDEFENDER://network/")]
    [InlineData("windowsdefender://network/ ")]
    [InlineData("ms-settings:windowsdefender")]
    [InlineData("cmd.exe")]
    [InlineData("")]
    public void AFirewallButtonWithAnyOtherAddressIsNeverMade(string target)
    {
        Assert.Throws<ArgumentException>(() => new ElevatedFix(ElevatedFixKind.OpenFirewallSettings, target));
    }

    [Fact]
    public void AButtonOfAKindOffTheListIsNeverMadeSoNoneSaysOneThingAndOpensAnother()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ElevatedFix((ElevatedFixKind)4, "https://example.test/"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ElevatedFix((ElevatedFixKind)(-1), "https://example.test/"));
        Assert.Throws<ArgumentNullException>(() => new ElevatedFix(ElevatedFixKind.GetInstaller, null!));
        // a copy keeps what was checked: neither field can be set in a copy
        ElevatedFix copy = ElevatedFix.FirewallSettings with { };
        Assert.Equal((ElevatedFixKind.OpenFirewallSettings, ElevatedFix.FirewallSettingsAddress), (copy.Kind, copy.Target));
        Assert.Null(typeof(ElevatedFix).GetProperty(nameof(ElevatedFix.Target))!.SetMethod);
        Assert.Null(typeof(ElevatedFix).GetProperty(nameof(ElevatedFix.Kind))!.SetMethod);
    }

    [Fact]
    public void TryingAgainOpensNothing()
    {
        ElevatedFix again = ElevatedFix.TryAgain;
        Assert.Equal(("Try again", string.Empty, string.Empty, 3), (again.ButtonText, again.HelpText, again.Target, (int)again.Kind));
        Assert.Throws<ArgumentException>(() => new ElevatedFix(ElevatedFixKind.TryAgain, "https://example.test/"));
        Assert.Throws<InvalidOperationException>(() => again.OpenAsThePerson());
    }

    [Fact]
    public void TheInstalledCopyIsNotOpenedByTheShell()
    {
        // the app hands over to its installed copy itself; the shell opens only the web page and the Windows Security page
        Assert.Throws<InvalidOperationException>(() => new ElevatedFix(ElevatedFixKind.OpenInstalledCopy,
            @"C:\Program Files\App\App.exe").OpenAsThePerson());
    }
}
