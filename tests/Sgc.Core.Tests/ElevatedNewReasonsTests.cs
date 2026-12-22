// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>
/// The refusals for Windows Firewall turned off and for its service not running (sgc-labs/PuddleJumper#268), and the firewall button. A name for a program that needs an update was left out (docs/decisions.md):
/// it stays off the list, as the near names below.
/// The helper's protocol: new names at the end, nothing earlier changes its number or name, a name off the list is not believed.
/// </summary>
public sealed class ElevatedNewReasonsTests
{
    /// <summary>Every reason that was on the list before the newest, with its number and the name that goes over the pipe.</summary>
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
    public void TheNewReasonIsAtTheEndWithItsOwnName()
    {
        Assert.Equal(0, (int)ElevatedWhy.None);
        Assert.Equal(ElevatedWhy.FirewallNotRunning + 1, ElevatedWhy.FirewallServiceStopped);
        Assert.Equal(20, (int)ElevatedWhy.FirewallServiceStopped);
        Assert.Equal(ElevatedWhy.FirewallServiceStopped, Enum.GetValues<ElevatedWhy>().Max());   // nothing after it yet: the next one goes after it
        Assert.Equal(Enum.GetValues<ElevatedWhy>().Length - 1, ElevatedReasons.All.Count);   // every value but None has its sentence
        Assert.Equal("firewall-service-stopped", ElevatedReasons.NameOf(ElevatedWhy.FirewallServiceStopped));
    }

    [Fact]
    public void TheNewReasonSaysWhatHappenedAndWhatToDoInPlainWords()
    {
        Assert.Equal("Windows Firewall is turned off, so nothing was changed. Open firewall settings, turn it on, then try\u00A0again.",
            ElevatedReasons.Say(ElevatedWhy.FirewallNotRunning));
        Assert.Equal("Nothing was changed. Turn on Windows Firewall, then try\u00A0again.", ElevatedReasons.OnShow(ElevatedWhy.FirewallNotRunning));
        Assert.Equal("Windows Firewall is not running, so nothing was changed. Restart the PC, then try\u00A0again. If it happens again, ask whoever looks after this PC.",
            ElevatedReasons.Say(ElevatedWhy.FirewallServiceStopped));
        Assert.Equal("Nothing was changed. Restart the PC to start Windows Firewall, then try\u00A0again.", ElevatedReasons.OnShow(ElevatedWhy.FirewallServiceStopped));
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
    public void OnlyTheFirewallRefusalIsFixedByTurningTheFirewallOnAndOnlyItsSentenceNamesThatButton()
    {
        Assert.Equal([ElevatedWhy.FirewallNotRunning], ElevatedReasons.All.Where(ElevatedReasons.FixedByTurningOnFirewall));
        Assert.False(ElevatedReasons.FixedByTurningOnFirewall(ElevatedWhy.None));
        Assert.False(ElevatedReasons.FixedByTurningOnFirewall((ElevatedWhy)999));
        Assert.False(ElevatedReasons.FixedByInstallingAgain(ElevatedWhy.FirewallNotRunning));
        Assert.False(ElevatedReasons.FixedByInstallingAgain(ElevatedWhy.FirewallServiceStopped));
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            Assert.Equal(ElevatedReasons.FixedByTurningOnFirewall(why), ElevatedReasons.Say(why).Contains(ElevatedFix.FirewallSettings.ButtonText, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(ElevatedWhy.FirewallNotRunning)]
    [InlineData(ElevatedWhy.FirewallServiceStopped)]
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
    [InlineData("open-firewall-settings")]
    public void ANameCloseToANewOneIsNotBelievedNorIsANewOneByAnAppThatPredatesIt(string name)
    {
        // An older app's list ends at shared-folder-blocks: these two names read there as any name off the list does here, and the whole result is not believed.
        Assert.False(ElevatedReasons.TryParse(name, out ElevatedWhy why));
        Assert.Equal(ElevatedWhy.None, why);
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"" + name.Replace("\n", "\\n", StringComparison.Ordinal) + "\"}", out ElevatedResult? read));
        Assert.Null(read);
    }

    [Fact]
    public void AFixKindNeverGoesOverThePipe()
    {
        // only the name goes; a key for a button is a key the reader does not know, so the result is not believed
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"firewall-not-running\",\"fix\":\"https://example.test\"}", out ElevatedResult? read));
        Assert.Null(read);
        string line = ElevatedMessage.ToLine(new ElevatedResult(false, ElevatedReasons.Say(ElevatedWhy.FirewallNotRunning), Undone: true, ElevatedWhy.FirewallNotRunning));
        Assert.DoesNotContain("windowsdefender", line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("fix", line, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ANamedRefusalThatSaysSomethingWasLeftChangedIsNeitherSentNorBelieved()
    {
        // every named sentence says nothing was changed, so a name beside "not all put back" contradicts itself: the helper cannot send it and the app does not believe it
        foreach (ElevatedWhy why in ElevatedReasons.All)
        {
            Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(new ElevatedResult(false, ElevatedReasons.Say(why), Undone: false, why)));
            Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":false,\"why\":\"" + ElevatedReasons.NameOf(why) + "\"}", out ElevatedResult? read));
            Assert.Null(read);
            Assert.True(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":true,\"why\":\"" + ElevatedReasons.NameOf(why) + "\"}", out read));
            Assert.Equal((why, true), (read!.Why, read.Undone));
        }
        // without a name, "not all put back" is read as before
        Assert.True(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"undone\":false}", out ElevatedResult? plain));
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
        Assert.Throws<ArgumentOutOfRangeException>(() => new ElevatedFix((ElevatedFixKind)3, "https://example.test/"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ElevatedFix((ElevatedFixKind)(-1), "https://example.test/"));
        Assert.Throws<ArgumentNullException>(() => new ElevatedFix(ElevatedFixKind.GetInstaller, null!));
        // a copy keeps what was checked: neither field can be set in a copy
        ElevatedFix copy = ElevatedFix.FirewallSettings with { };
        Assert.Equal((ElevatedFixKind.OpenFirewallSettings, ElevatedFix.FirewallSettingsAddress), (copy.Kind, copy.Target));
        Assert.Null(typeof(ElevatedFix).GetProperty(nameof(ElevatedFix.Target))!.SetMethod);
        Assert.Null(typeof(ElevatedFix).GetProperty(nameof(ElevatedFix.Kind))!.SetMethod);
    }

    [Fact]
    public void TheInstalledCopyIsNotOpenedByTheShell()
    {
        // the app hands over to its installed copy itself; the shell opens only the web page and the Windows Security page
        Assert.Throws<InvalidOperationException>(() => new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, @"C:\Program Files\App\App.exe").OpenAsThePerson());
    }
}
