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
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Setup.Tests;

/// <summary>
/// What the person may turn off or add before a first install (<see cref="SetupOptions"/>): where it is kept, who it is saved as, and how
/// the window shows it. The registry written here is a key of the test's own, removed afterwards; when it is saved and when not is in
/// Net48RunTests, on the framework the setup ships on.
/// </summary>
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SetupChoiceTests : IDisposable
{
    // a key of this test's own, with the shape of an app's: <root>\Family\App
    private readonly string _root = @"Software\SGC Labs Tests\" + Guid.NewGuid().ToString("N");

    private SetupChoice Choice => SampleSetup.Choice with { Key = _root + @"\Family\App" };

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);

    private static bool There(string path)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(path);
        return key is not null;
    }

    [Fact]
    public void WithNothingSavedTheChoiceIsOn() => Assert.True(PersonChoice.Read(Registry.CurrentUser, Choice));

    [Fact]
    public void OffIsAZeroAndOnLeavesNothingBehind()
    {
        PersonChoice.Write(Registry.CurrentUser, Choice, on: false);
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Choice.Key)!)
        {
            Assert.Equal(0, key.GetValue(Choice.Value));
            Assert.Equal(RegistryValueKind.DWord, key.GetValueKind(Choice.Value));
        }
        Assert.False(PersonChoice.Read(Registry.CurrentUser, Choice));

        PersonChoice.Write(Registry.CurrentUser, Choice, on: true);
        Assert.True(PersonChoice.Read(Registry.CurrentUser, Choice));
        Assert.False(There(Choice.Key));
        Assert.False(There(_root + @"\Family"));
    }

    [Fact]
    public void OnKeepsWhatElseIsInTheKey()
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Choice.Key)) { key.SetValue("Window", "1"); }
        PersonChoice.Write(Registry.CurrentUser, Choice, on: false);
        PersonChoice.Write(Registry.CurrentUser, Choice, on: true);
        using RegistryKey left = Registry.CurrentUser.OpenSubKey(Choice.Key)!;
        Assert.Equal(["Window"], left.GetValueNames());
    }

    // the value is what is saved: an empty key this account may not remove does not make it a choice that was not saved
    [Fact]
    public void AnEmptyKeyThatCannotBeRemovedDoesNotUndoASave()
    {
        PersonChoice.Write(Registry.CurrentUser, Choice, on: false);
        using WindowsIdentity runsAs = WindowsIdentity.GetCurrent();
        RegistryAccessRule deny = new(runsAs.User!, RegistryRights.Delete, AccessControlType.Deny);
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(Choice.Key, RegistryKeyPermissionCheck.ReadWriteSubTree,
            RegistryRights.ReadKey | RegistryRights.ChangePermissions)!;
        RegistrySecurity security = key.GetAccessControl(AccessControlSections.Access);
        security.AddAccessRule(deny);
        key.SetAccessControl(security);
        try
        {
            PersonChoice.Write(Registry.CurrentUser, Choice, on: true);
            Assert.True(PersonChoice.Read(Registry.CurrentUser, Choice));
            Assert.True(There(Choice.Key));
        }
        finally
        {
            _ = security.RemoveAccessRule(deny);
            key.SetAccessControl(security);
        }
    }

    [Fact]
    public void OnWithNothingSavedMakesNothing()
    {
        PersonChoice.Write(Registry.CurrentUser, Choice, on: true);
        Assert.False(There(_root));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASetupThatMayWriteItAsThePersonWritesItAndStartsNothing(bool on)
    {
        using RegistryKey own = Registry.CurrentUser.CreateSubKey(_root);
        SetupChoice choice = SampleSetup.Choice with { Key = @"Family\App" };
        PersonChoice.Write(own, choice, !on);

        (bool saved,
            string said) = PersonChoice.Save(choice, on, restartRequired: false, own,
                _ => throw new InvalidOperationException("nothing is to be started"),
            () => throw new InvalidOperationException("nothing is to be read"), TimeSpan.Zero);

        Assert.True(saved);
        Assert.Equal("saved", said);
        Assert.Equal(on, PersonChoice.Read(own, choice));
    }

    // elevated, or run as another account: the setup writes no registry itself, and the installed program saves it as the person. The
    // shell's yes is for the start only, so it is a save once the choice stands as chosen
    [Theory]
    [InlineData(true, "--news=on")]
    [InlineData(false, "--news=off")]
    public void AnyOtherSetupHasTheProgramSaveItAsThePersonAndWaitsForIt(bool on, string arguments)
    {
        List<string> started = [];
        int reads = 0;
        (bool saved, string said) = PersonChoice.Save(Choice, on, restartRequired: false, own: null, a =>
        {
            started.Add(a);
            return new ShellStartResult(ShellStartOutcome.Started, "started as the person");
        }, () => ++reads < 3 ? !on : on, TimeSpan.FromSeconds(30));
        Assert.Equal([arguments], started);
        Assert.Equal(3, reads);
        Assert.True(saved);
        Assert.StartsWith("started as the person", said, StringComparison.Ordinal);
        Assert.False(There(_root));
    }

    // a program that started and saved nothing, or a choice that can no longer be read: the last page then says where to set it
    [Theory]
    [InlineData(ShellStartOutcome.Started, true)]
    [InlineData(ShellStartOutcome.Started, null)]
    [InlineData(ShellStartOutcome.TimedOut, true)]
    public void AProgramThatDoesNotSaveItIsNotASave(ShellStartOutcome outcome, bool? stands)
    {
        (bool saved,
            string said) = PersonChoice.Save(Choice, on: false, restartRequired: false, own: null,
                _ => new ShellStartResult(outcome, "what happened"),
            () => stands, TimeSpan.FromMilliseconds(250));
        Assert.False(saved);
        Assert.StartsWith("not saved: what happened", said, StringComparison.Ordinal);
    }

    // no answer to the start in time, and it ran all the same
    [Fact]
    public void AStartAnsweredTooLateIsASaveOnceTheChoiceStands()
    {
        (bool saved,
            _) = PersonChoice.Save(Choice, on: false, restartRequired: false, own: null,
                _ => new ShellStartResult(ShellStartOutcome.TimedOut, "late"),
            () => false, TimeSpan.FromSeconds(30));
        Assert.True(saved);
    }

    // the start and the wait after it share one limit, since the setup window waits for both:
    // after a start that used it up, the choice is read once
    [Fact]
    public void AStartThatUsedUpTheLimitIsFollowedByOneRead()
    {
        int reads = 0;
        (bool saved, _) = PersonChoice.Save(Choice, on: false, restartRequired: false, own: null, _ =>
        {
            Thread.Sleep(300);
            return new ShellStartResult(ShellStartOutcome.Started, "started as the person");
        }, () =>
        {
            reads++;
            return true;
        }, TimeSpan.FromMilliseconds(100));
        Assert.False(saved);
        Assert.Equal(1, reads);
    }

    // a start that was refused, or never handed over, will not run: nothing is waited for
    [Theory]
    [InlineData(ShellStartOutcome.NoDesktopShell)]
    [InlineData(ShellStartOutcome.Refused)]
    [InlineData(ShellStartOutcome.NoAnswer)]
    public void AStartThatDidNotHappenIsNotASave(ShellStartOutcome outcome)
    {
        (bool saved,
            string said) = PersonChoice.Save(Choice, on: false, restartRequired: false, own: null,
                _ => new ShellStartResult(outcome, "what happened"),
            () => throw new InvalidOperationException("nothing is to be read"), TimeSpan.Zero);
        Assert.False(saved);
        Assert.Equal("what happened", said);
    }

    [Fact]
    public void WhenARestartIsStillNeededNoProgramIsStarted()
    {
        (bool saved,
            string said) = PersonChoice.Save(Choice, on: false, restartRequired: true, own: null,
                _ => throw new InvalidOperationException("nothing is to be started"),
            () => throw new InvalidOperationException("nothing is to be read"), TimeSpan.Zero);
        Assert.False(saved);
        Assert.StartsWith("not saved", said, StringComparison.Ordinal);
        Assert.False(There(_root));
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"Software\\App")]
    [InlineData(@"\Software\App")]
    [InlineData(@"Software\App\")]
    [InlineData("Software")]   // a key directly under HKEY_CURRENT_USER would be removed, empty, as the choice is saved
    [InlineData(@"Software\ \App")]
    public void AKeyThatIsNoPathIsRefusedAsTheSetupStarts(string key) =>
        Assert.Throws<InvalidOperationException>(() => (SampleSetup.Choice with { Key = key }).Check());

    // the same words for on and off would save the wrong one, silently
    [Fact]
    public void TheSameArgumentsForOnAndOffAreRefusedAsTheSetupStarts() =>
        Assert.Throws<InvalidOperationException>(() => (SampleSetup.Choice with { OffArguments = SampleSetup.Choice.OnArguments }).Check());

    // "on" for a choice the program carries out is never written by setup itself, nor anything by a setup that may not write as the person:
    // the program is started as them, and waited for until it says so
    [Theory]
    [InlineData(true, true, "--start=on")]
    [InlineData(true, false, "--start=on")]
    [InlineData(false, false, "--start=off")]
    public void AChoiceTheProgramCarriesOutIsSavedByTheProgram(bool on, bool mayWrite, string arguments)
    {
        SetupChoice choice = SampleSetup.StartChoice with { Key = _root + @"\Family\App" };
        using RegistryKey made0 = Registry.CurrentUser.CreateSubKey(_root);
        RegistryKey? own = mayWrite ? Registry.CurrentUser : null;
        Assert.Null(PersonChoice.Stands(Registry.CurrentUser, choice));   // nothing is saved until the program says so
        Assert.True(PersonChoice.Read(Registry.CurrentUser, choice));   // and it is offered ticked
        List<string> started = [];
        (bool saved, _) = PersonChoice.Save(choice, on, restartRequired: false, own, a =>
        {
            started.Add(a);
            using RegistryKey made = Registry.CurrentUser.CreateSubKey(choice.Key);
            made.SetValue(choice.Value, on ? 1 : 0, RegistryValueKind.DWord);
            return new ShellStartResult(ShellStartOutcome.Started, "started as the person");
        }, () => PersonChoice.Stands(Registry.CurrentUser, choice), TimeSpan.FromSeconds(30));
        Assert.True(saved);
        Assert.Equal([arguments], started);
        Assert.Equal(on, PersonChoice.Stands(Registry.CurrentUser, choice));
        Assert.Equal(on, PersonChoice.Read(Registry.CurrentUser, choice));
    }

    // "off" is kept by a setup that runs as the person, so that it holds whatever becomes of the program:
    // not started, not there yet, or the PC to restart first
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OffIsKeptByASetupThatMayWriteItAndNothingIsStarted(bool restartRequired)
    {
        using RegistryKey user = Registry.CurrentUser.CreateSubKey(_root);
        SetupChoice choice = SampleSetup.StartChoice with { RunValue = "SampleApp" };

        (bool saved,
            _) = PersonChoice.Save(choice, on: false, restartRequired, user,
                _ => throw new InvalidOperationException("nothing is to be started"),
            () => PersonChoice.Stands(user, choice), TimeSpan.Zero);

        Assert.True(saved);
        Assert.False(PersonChoice.Read(user, choice));
    }

    // a Run value left from before is the program's to take away: "off" is kept at once, and not reported saved until the value is gone
    [Fact]
    public void OffWithARunValueLeftIsKeptAndStillAsksTheProgram()
    {
        using RegistryKey user = Registry.CurrentUser.CreateSubKey(_root);
        SetupChoice choice = SampleSetup.StartChoice with { RunValue = "SampleApp" };
        using (RegistryKey run = user.CreateSubKey(PersonChoice.RunKey)) { run.SetValue("SampleApp", "app.exe --tray"); }
        List<string> started = [];

        (bool saved, _) = PersonChoice.Save(choice, on: false, restartRequired: false, user, a =>
        {
            started.Add(a);
            return new ShellStartResult(ShellStartOutcome.Refused, "what happened");
        }, () => PersonChoice.Stands(user, choice), TimeSpan.Zero);

        Assert.False(saved);
        Assert.Equal([choice.OffArguments], started);
        Assert.False(PersonChoice.Read(user, choice));
    }

    // a reinstall can find the choice's own "on" left from before, with no Run value: that is not the program's answer
    [Fact]
    public void ALeftoverOnIsNotTakenAsDoneUntilTheRunValueIsThere()
    {
        // a hive of the test's own: nothing is written to the account's real Run key
        using RegistryKey user = Registry.CurrentUser.CreateSubKey(_root);
        SetupChoice choice = SampleSetup.StartChoice with { RunValue = "SampleApp" };
        choice.Check();
        using (RegistryKey saved = user.CreateSubKey(choice.Key)) { saved.SetValue(choice.Value, 1, RegistryValueKind.DWord); }
        Assert.Null(PersonChoice.Stands(user, choice));
        Assert.True(PersonChoice.Read(user, choice));
        using (RegistryKey run = user.CreateSubKey(PersonChoice.RunKey)) { run.SetValue("SampleApp", "app.exe --tray"); }
        Assert.True(PersonChoice.Stands(user, choice));
    }

    // the person turned the program off in Windows' own Startup apps: the tick would promise a start that Windows does not make
    [Theory]
    [InlineData(new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, false)]
    [InlineData(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[0], true)]
    public void AProgramTurnedOffInWindowsStartupAppsIsNotOfferedAsOnNorTakenAsOn(byte[] flags, bool on)
    {
        using RegistryKey user = Registry.CurrentUser.CreateSubKey(_root);
        SetupChoice choice = SampleSetup.StartChoice with { RunValue = "SampleApp" };
        using (RegistryKey saved = user.CreateSubKey(choice.Key)) { saved.SetValue(choice.Value, 1, RegistryValueKind.DWord); }
        using (RegistryKey run = user.CreateSubKey(PersonChoice.RunKey)) { run.SetValue("SampleApp", "app.exe --tray"); }
        using (RegistryKey approved = user.CreateSubKey(PersonChoice.ApprovedKey))
        {
            approved.SetValue("SampleApp", flags, RegistryValueKind.Binary);
        }
        Assert.Equal(on, PersonChoice.Read(user, choice));
        Assert.Equal(on ? true : null, PersonChoice.Stands(user, choice));
        // a choice that opens nothing at sign-in has no switch there
        Assert.True(PersonChoice.Read(user, choice with { RunValue = null }));
    }

    [Fact]
    public void WindowsSwitchLeftOverDoesNotKeepOffFromBeingSaved()
    {
        using RegistryKey user = Registry.CurrentUser.CreateSubKey(_root);
        SetupChoice choice = SampleSetup.StartChoice with { RunValue = "SampleApp" };
        using (RegistryKey saved = user.CreateSubKey(choice.Key)) { saved.SetValue(choice.Value, 0, RegistryValueKind.DWord); }
        using (RegistryKey approved = user.CreateSubKey(PersonChoice.ApprovedKey))
        {
            approved.SetValue("SampleApp", new byte[] { 3, 0, 0, 0 }, RegistryValueKind.Binary);
        }
        Assert.False(PersonChoice.Stands(user, choice));
    }

    [Fact]
    public void WindowsSwitchIsReadWhereTheAppReadsIt() => Assert.Equal(StartWithWindows.ApprovedKeyPath, PersonChoice.ApprovedKey);

    [Fact]
    public void OffStandsOnlyOnceTheRunValueIsGone()
    {
        using RegistryKey user = Registry.CurrentUser.CreateSubKey(_root);
        SetupChoice choice = SampleSetup.StartChoice with { RunValue = "SampleApp" };
        using (RegistryKey saved = user.CreateSubKey(choice.Key)) { saved.SetValue(choice.Value, 0, RegistryValueKind.DWord); }
        using (RegistryKey run = user.CreateSubKey(PersonChoice.RunKey)) { run.SetValue("SampleApp", "app.exe --tray"); }
        Assert.Null(PersonChoice.Stands(user, choice));
        using (RegistryKey run = user.CreateSubKey(PersonChoice.RunKey)) { run.DeleteValue("SampleApp"); }
        Assert.False(PersonChoice.Stands(user, choice));
    }

    [Fact]
    public void ARunValueThatIsBlankOrNotTheProgramsIsRefusedAsTheSetupStarts()
    {
        Assert.Throws<InvalidOperationException>(() => (SampleSetup.StartChoice with { RunValue = " " }).Check());
        Assert.Throws<InvalidOperationException>(() => (SampleSetup.Choice with { RunValue = "SampleApp" }).Check());
    }

    [Fact]
    public void OptionsThatCannotBeShownAreRefusedAsTheSetupStarts()
    {
        SetupOptions good = SampleSetup.Options;
        good.Check();
        SetupOptions[] bad =
        [
            good with { Button = " " },
            good with { HideButton = "" },
            good with { Saving = "" },
            good with { Choices = [], Additions = [] },
            good with { Choices = [SampleSetup.Choice with { Label = "" }] },
            good with { Additions = [SampleSetup.Shortcut with { Variable = "" }] },
        ];
        Assert.All(bad, options => Assert.Throws<InvalidOperationException>(options.Check));
    }

    [Fact]
    public void WhoIsSignedInIsTheAccountOfTheSessionOrUnknown()
    {
        // a build server may run this in a session nobody is signed in to, where Windows names no one
        using WindowsIdentity runsAs = WindowsIdentity.GetCurrent();
        if (PersonChoice.SignedIn() is { } person) { Assert.Equal(runsAs.User, person); }
    }

    // with another administrator's password, the person's number is read from the sign-in Windows holds; here, this account's own
    [Fact]
    public void TheAccountOfASignInIsReadFromWindowsWithNoNameLookedUp()
    {
        using WindowsIdentity runsAs = WindowsIdentity.GetCurrent();
        string[] name = runsAs.Name.Split('\\');
        using Process own = Process.GetCurrentProcess();
        Assert.Equal(runsAs.User, PersonChoice.FromSignIns(name[1], name[0], own.SessionId));
        Assert.Null(PersonChoice.FromSignIns("nobody-" + Guid.NewGuid().ToString("N"), name[0], own.SessionId));
        Assert.Null(PersonChoice.FromSignIns(name[1], name[0], own.SessionId + 4000));
    }

    // ---- the window ----

    private static SetupWindow Shown(SetupFacts facts, SetupStep step, SetupJob job, SetupRefusal refusal, bool[]? offer, bool open = false)
    {
        SetupWindow w = new(facts);
        w.Offer(offer);
        w.Present(SetupScreens.For(step, job, refusal, facts.Words, 1603));
        Looks.ShowOutOfSight(w);
        w.AOptions.IsOpen = open;
        Looks.Settle(w);
        return w;
    }

    private static SetupWindow Open(params bool[] offer) =>
        Shown(SampleSetup.OptionsFacts, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, offer, open: true);

    private static void Close(SetupWindow w)
    {
        w.MayClose = true;
        w.Close();
    }

    private static CheckBox[] Boxes(SetupWindow w) => [.. w.ATicks.Children.OfType<CheckBox>()];

    private static Rect On(SetupWindow w, FrameworkElement e) => e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));

    [Fact]
    public void OptionsAreOnTheReadyPageOfAFirstInstallOnly() => Sta.Run(() =>
    {
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
        {
            SetupWindow w = Shown(SampleSetup.OptionsFacts, step, job, refusal, [true, true]);
            try
            {
                bool expected = step == SetupStep.Ready && job == SetupJob.Install;
                Assert.True(w.AOptions.IsVisible == expected, $"{step} {job} {refusal}: Options is {(expected ? "missing" : "shown")}");
            }
            finally { Close(w); }
        }
    });

    [Fact]
    public void OptionsIsAClosedLinkAndOpeningItPutsTheTickBoxesUnderTheFacts() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        SetupWindow w = Shown(SampleSetup.OptionsFacts, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, [true, true]);
        try
        {
            Assert.False(w.AOptions.IsOpen);
            Assert.Equal(SampleSetup.Options.Button, w.AOptions.Content);
            Assert.All(Boxes(w), box => Assert.False(box.IsVisible));
            Assert.True(w.AFacts.IsVisible);
            string heard = UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName();

            w.AOptions.IsOpen = true;
            Looks.Settle(w);
            Assert.All(Boxes(w), box => Assert.True(box.IsVisible && box.Focusable && box.IsTabStop));
            Assert.True(w.AFacts.IsVisible);   // what is agreed to stays on show
            // the same statement: nothing to say again
            Assert.Equal(heard, UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName());
            // lined up on their left, one under another, under Options and above the buttons
            Rect[] at = [.. Boxes(w).Select(box => On(w, box))];
            Assert.All(at, r => Assert.Equal(at[0].Left, r.Left, 1.0));
            Assert.All(at.Zip(at.Skip(1)),
                pair => Assert.True(pair.First.Bottom <= pair.Second.Top + 0.5, $"{pair.First} is not above {pair.Second}"));
            Assert.True(at[0].Top >= On(w, w.AOptions).Bottom);
            Assert.True(at[0].Bottom <= On(w, w.AFooter).Top, "at normal text no tick box is in view");

            w.AOptions.IsOpen = false;
            Looks.Settle(w);
            Assert.True(w.AFacts.IsVisible && !w.ATicks.IsVisible);
        }
        finally { Close(w); }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachTickBoxStandsAsGivenAndIsNamedAndSaidWithItsLine(bool on) => Sta.Run(() =>
    {
        SetupWindow w = Open(on, !on);
        try
        {
            CheckBox[] boxes = Boxes(w);
            // the choices as they stand, then the addition, which is never ticked for the person
            Assert.Equal([on, !on, false], boxes.Select(box => box.IsChecked == true));
            Assert.Equal([on, !on], w.Picks!.Choices);
            Assert.Equal([false], w.Picks.Additions);
            (string Label, string Line)[] words = [(SampleSetup.Choice.Label, SampleSetup.Choice.Line), (SampleSetup.StartChoice.Label, ""),
                (SampleSetup.Shortcut.Label, "")];
            List<string> walked = SetupWindows.Walked(UIElementAutomationPeer.CreatePeerForElement(w));
            foreach ((CheckBox box, (string label, string line)) in boxes.Zip(words))
            {
                AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(box);
                Assert.Equal(label, peer.GetName());
                Assert.Equal(line, AutomationProperties.GetHelpText(box));
                // the words are heard with the box and not found a second time beside it, and pointing at them finds the box
                _ = Assert.Single(walked, n => n == label);
                if (line.Length > 0) { Assert.DoesNotContain(line, walked); }
                SaidByStatement heard = Assert.IsType<SaidByStatement>(box.Content);
                box.BringIntoView();   // the boxes stand under the facts, and the page may scroll
                Looks.Settle(w);
                Point middle = heard.PointToScreen(new Point(heard.ActualWidth / 2, heard.ActualHeight / 2));
                Assert.Same(peer, UIElementAutomationPeer.CreatePeerForElement(heard).GetPeerFromPoint(middle));
            }
            boxes[0].IsChecked = !on;
            boxes[2].IsChecked = true;
            Assert.Equal([!on, !on], w.Picks.Choices);
            Assert.Equal([true], w.Picks.Additions);
        }
        finally { Close(w); }
    });

    [Theory]
    [InlineData(false, true)]   // an app that offers nothing
    [InlineData(true, false)]   // a choice Windows will not tell
    public void NothingIsOfferedWithoutAChoiceToShow(bool appHasOne, bool known) => Sta.Run(() =>
    {
        SetupWindow w = Shown(appHasOne ? SampleSetup.OptionsFacts : SampleSetup.Facts, SetupStep.Ready, SetupJob.Install,
            SetupRefusal.None, known ? [true, true] : null);
        try
        {
            Assert.False(w.AOptions.IsVisible);
            Assert.Null(w.Picks);
        }
        finally { Close(w); }
    });

    [Fact]
    public void OneChoiceStandsOnThePageAndNeedsNoLink() => Sta.Run(() =>
    {
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
        {
            SetupWindow w = Shown(SampleSetup.OneChoiceFacts, step, job, refusal, []);
            try
            {
                bool expected = step == SetupStep.Ready && job == SetupJob.Install;
                CheckBox box = Assert.IsType<CheckBox>(Assert.Single(w.AOne.Children));
                Assert.True(box.IsVisible == expected, $"{step} {job} {refusal}: the box is {(expected ? "missing" : "shown")}");
                Assert.False(w.AOptions.IsVisible);
                if (!expected) { continue; }
                Assert.False(box.IsChecked);
                Assert.True(w.AFacts.IsVisible);
                Rect at = On(w, box);
                Assert.Equal(Looks.ClientSize(w).Width / 2, at.Left + (at.Width / 2), 1.0);
                Assert.True(at.Bottom <= On(w, w.ALinks).Top);
                box.IsChecked = true;
                Assert.Equal([true], w.Picks!.Additions);
            }
            finally { Close(w); }
        }
    });

    // the lines for choices that could not be saved: on the last page only, and heard with its statement
    [Fact]
    public void WhereToSetItIsSaidOnTheLastPageOnlyWhenItCouldNotBeSaved() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SampleSetup.OptionsFacts, SetupStep.Done, SetupJob.Install, SetupRefusal.None, [true, true]);
        try
        {
            Assert.False(w.ANotSaved.IsVisible);
            w.SayNotSaved([SampleSetup.Choice.NotSaved, SampleSetup.StartChoice.NotSaved]);
            Looks.Settle(w);
            Assert.True(w.ANotSaved.IsVisible);
            Assert.False(w.AOptions.IsVisible);
            Assert.Equal(SampleSetup.Choice.NotSaved + Environment.NewLine + SampleSetup.StartChoice.NotSaved, w.ANotSavedLine.Text);
            // the page says first that something was not saved, so it cannot be read as a complete success
            Assert.Equal("Some choices were not saved.", w.ANotSavedHeading.Text);
            // several lines are read from the left, as the facts are
            Assert.Equal((TextAlignment.Left, TextAlignment.Left), (w.ANotSavedHeading.TextAlignment, w.ANotSavedLine.TextAlignment));
            string heard = UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName();
            Assert.Contains(w.ANotSavedHeading.Text, heard, StringComparison.Ordinal);
            Assert.True(heard.IndexOf(w.ANotSavedHeading.Text,
                StringComparison.Ordinal) < heard.IndexOf(SampleSetup.Choice.NotSaved, StringComparison.Ordinal));
            Assert.Contains(SampleSetup.Choice.NotSaved, heard, StringComparison.Ordinal);
            Assert.Contains(SampleSetup.StartChoice.NotSaved, heard, StringComparison.Ordinal);
            // heard there only, and pointing at the lines finds the statement
            Assert.DoesNotContain(w.ANotSavedLine.Text, SetupWindows.Walked(UIElementAutomationPeer.CreatePeerForElement(w)));
            Point middle = w.ANotSavedLine.PointToScreen(new Point(w.ANotSavedLine.ActualWidth / 2, w.ANotSavedLine.ActualHeight / 2));
            Assert.Same(UIElementAutomationPeer.CreatePeerForElement(w.AHero),
                UIElementAutomationPeer.CreatePeerForElement(w.ANotSaved).GetPeerFromPoint(middle));

            // and on the page that asks for a restart, the other way the last page can look
            w.Present(SetupScreens.For(SetupStep.Done, SetupJob.Install, SetupRefusal.None, SampleSetup.OptionsFacts.Words,
                3010, restartRequired: true));
            Looks.Settle(w);
            Assert.True(w.ANotSaved.IsVisible);
        }
        finally { Close(w); }
    });

    // the largest text, on a screen with room and on a short one: nothing is cut off at the side, the buttons stay in view, and each thing
    // under Options can be scrolled to with room for its focus ring
    [Theory]
    [InlineData(2000)]
    [InlineData(520)]
    public void AtTheLargestTextEveryOptionCanBeReachedAndTheButtonsStayInView(int height) => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        using IDisposable text = TextScale.Force(225);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, height));
        SetupWindow w = Open(true, true);
        try
        {
            if (height < 1000)
            {
                Assert.True(w.AScroll.ViewportHeight >= 120, $"the page has only {w.AScroll.ViewportHeight} to be read in");
            }
            Size client = Looks.ClientSize(w);
            Rect go = On(w, w.APrimary);
            Assert.True(go.Bottom <= client.Height, $"the button is below the window: {go} in {client}");
            foreach (FrameworkElement e in Boxes(w).Append<FrameworkElement>(w.AOptions))
            {
                _ = e.Focus();
                e.BringIntoView();
                Looks.Settle(w);
                Rect box = e.TransformToAncestor(w.AScroll).TransformBounds(new Rect(e.RenderSize));
                Assert.True(box.Left >= 0 && box.Right <= client.Width, $"cut off at the side: {box} in {client}");
                Assert.True(box.Bottom > 0 && box.Top < w.AScroll.ViewportHeight, $"cannot be scrolled to: {box}");
            }
            w.AScroll.ScrollToEnd();
            Looks.Settle(w);
            CheckBox end = Boxes(w)[^1];
            Rect last = end.TransformToAncestor(w.AScroll).TransformBounds(new Rect(end.RenderSize));
            Assert.True(last.Bottom + RingReach <= w.AScroll.ViewportHeight + 0.5,
                $"the last focus ring is cut off: {last} in {w.AScroll.ViewportHeight}");
        }
        finally { Close(w); }
    });

    private const double RingReach = 4;   // Brand.Style.FocusVisual's margin

    // at the largest text the row wraps, and the links stay apart
    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void TheLinksStandApartAtEveryTextSizeAndNoneIsCutOff(int size) => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        using IDisposable text = TextScale.Force(size);
        SetupWindow w = Shown(SampleSetup.OptionsFacts, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, [true, true]);
        try
        {
            Button[] links = [w.AMore, w.AOptions, w.ALicence, w.APrivacy];
            Rect[] at = [.. links.Select(link => On(w, link))];
            Assert.All(links,
                link => Assert.True(link.IsVisible && link.ActualWidth + 0.5 >= link.DesiredSize.Width,
                    $"at {size}%: {link.Content} is cut off"));
            Assert.All(at,
                r => Assert.True(r.Left >= 28 - 0.5 && r.Right <= Looks.ClientSize(w).Width - 28 + 0.5,
                    $"at {size}%: a link at {r} is outside the page"));
            if (size == 100) { Assert.All(at, r => Assert.Equal(at[0].Top, r.Top, 0.5)); }   // one row
            double pixel = 1 / VisualTreeHelper.GetDpi(w).DpiScaleX;   // each link is rounded to whole pixels by itself
            foreach ((Rect first, Rect second) in at.Zip(at.Skip(1)))
            {
                Assert.True(second.Left - first.Right >= 24 - pixel - 0.01 || second.Top >= first.Bottom - 0.5,
                    $"at {size}%: {first} and {second} are not apart, or not in order");
            }
        }
        finally { Close(w); }
    });

    // a box that is ticked is found ticked, not seen ticking itself (section 9.2)
    [Fact]
    public void ABoxThatIsTickedIsDrawnSoAndIsNotSeenFillingThere() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        List<DependencyObject> moved = [];
        SetupWindow w = Shown(SampleSetup.OptionsFacts, SetupStep.Checking, SetupJob.Install, SetupRefusal.None, offer: null);
        try
        {
            BrandMotion.Started = (target, _, _) => moved.Add(target);
            w.Offer([true, true]);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, SampleSetup.OptionsFacts.Words, 0));
            Looks.Settle(w);
            w.AOptions.IsOpen = true;
            Looks.Settle(w);
            CheckBox box = Boxes(w)[0];
            FrameworkElement filled = (FrameworkElement)box.Template.FindName("ABoxOn", box);
            Assert.DoesNotContain(filled, moved);
            Assert.Equal(1, filled.Opacity);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)box.Template.FindName("ATick", box)).Visibility);

            // and it still changes in view for the person who unticks it
            box.IsChecked = false;
            Assert.Contains(filled, moved);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)box.Template.FindName("ATick", box)).Visibility);
        }
        finally
        {
            BrandMotion.Started = null;
            Close(w);
        }
    });
}
