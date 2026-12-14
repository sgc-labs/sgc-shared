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
using System.Windows.Media;
using Microsoft.Win32;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Setup.Tests;

/// <summary>
/// What the person may turn off before a job (<see cref="SetupChoice"/>): where it is kept, who it is saved as, and how the window shows it. The registry
/// written here is a key of the test's own, removed afterwards; when it is saved and when not is in Net48RunTests, on the framework the setup ships on.
/// </summary>
[Trait("Screen", "Size")]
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
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(Choice.Key, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ReadKey | RegistryRights.ChangePermissions)!;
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

        (bool saved, string said) = PersonChoice.Save(choice, on, restartRequired: false, own, _ => throw new InvalidOperationException("nothing is to be started"),
            () => throw new InvalidOperationException("nothing is to be read"), TimeSpan.Zero);

        Assert.True(saved);
        Assert.Equal("saved", said);
        Assert.Equal(on, PersonChoice.Read(own, choice));
    }

    // elevated, or run as another account: the setup writes no registry itself, and the installed program saves it as the person. The shell's yes is for
    // the start only, so it is a save once the choice stands as chosen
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
        (bool saved, string said) = PersonChoice.Save(Choice, on: false, restartRequired: false, own: null, _ => new ShellStartResult(outcome, "what happened"),
            () => stands, TimeSpan.FromMilliseconds(250));
        Assert.False(saved);
        Assert.StartsWith("not saved: what happened", said, StringComparison.Ordinal);
    }

    // no answer to the start in time, and it ran all the same
    [Fact]
    public void AStartAnsweredTooLateIsASaveOnceTheChoiceStands()
    {
        (bool saved, _) = PersonChoice.Save(Choice, on: false, restartRequired: false, own: null, _ => new ShellStartResult(ShellStartOutcome.TimedOut, "late"),
            () => false, TimeSpan.FromSeconds(30));
        Assert.True(saved);
    }

    // the start and the wait after it share one limit, since the setup window waits for both: after a start that used it up, the choice is read once
    [Fact]
    public void AStartThatUsedUpTheLimitIsFollowedByOneRead()
    {
        int reads = 0;
        (bool saved, _) = PersonChoice.Save(Choice, on: false, restartRequired: false, own: null, _ =>
        {
            Thread.Sleep(300);
            return new ShellStartResult(ShellStartOutcome.Started, "started as the person");
        }, () => { reads++; return true; }, TimeSpan.FromMilliseconds(100));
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
        (bool saved, string said) = PersonChoice.Save(Choice, on: false, restartRequired: false, own: null, _ => new ShellStartResult(outcome, "what happened"),
            () => throw new InvalidOperationException("nothing is to be read"), TimeSpan.Zero);
        Assert.False(saved);
        Assert.Equal("what happened", said);
    }

    [Fact]
    public void WhenARestartIsStillNeededNoProgramIsStarted()
    {
        (bool saved, string said) = PersonChoice.Save(Choice, on: false, restartRequired: true, own: null, _ => throw new InvalidOperationException("nothing is to be started"),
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

    private static SetupWindow Shown(SetupFacts facts, SetupStep step, SetupJob job, SetupRefusal refusal, bool? offer)
    {
        SetupWindow w = new(facts);
        w.Offer(offer);
        w.Present(SetupScreens.For(step, job, refusal, facts.Words, 1603));
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        return w;
    }

    private static void Close(SetupWindow w)
    {
        w.MayClose = true;
        w.Close();
    }

    [Fact]
    public void TheSwitchIsOnTheReadyPageOfAFirstInstallOnly() => Sta.Run(() =>
    {
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
        {
            SetupWindow w = Shown(SampleSetup.ChoiceFacts, step, job, refusal, offer: true);
            try
            {
                bool expected = step == SetupStep.Ready && job == SetupJob.Install;
                Assert.True(w.AChoice.IsVisible == expected, $"{step} {job} {refusal}: the switch is {(expected ? "missing" : "shown")}");
            }
            finally { Close(w); }
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSwitchStandsAsThePersonChoseAndIsNamedAndSaidWithItsLine(bool on) => Sta.Run(() =>
    {
        SetupWindow w = Shown(SampleSetup.ChoiceFacts, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, on);
        try
        {
            Assert.Equal(on, w.Choice);
            Assert.Equal(on, w.ASwitch.IsChecked);
            Assert.True(w.ASwitch.Focusable && w.ASwitch.IsTabStop);
            Assert.Equal(SampleSetup.Choice.Label, w.AChoiceLabel.Text);
            Assert.Equal(SampleSetup.Choice.Label, UIElementAutomationPeer.CreatePeerForElement(w.ASwitch).GetName());
            Assert.Equal(SampleSetup.Choice.Line, w.AChoiceLine.Text);
            // the last thing on the page, above the buttons, and its two lines start at the same place
            Rect label = w.AChoiceLabel.TransformToAncestor(w).TransformBounds(new Rect(w.AChoiceLabel.RenderSize));
            Rect line = w.AChoiceLine.TransformToAncestor(w).TransformBounds(new Rect(w.AChoiceLine.RenderSize));
            Rect go = w.APrimary.TransformToAncestor(w).TransformBounds(new Rect(w.APrimary.RenderSize));
            Rect more = w.AMore.TransformToAncestor(w).TransformBounds(new Rect(w.AMore.RenderSize));
            Assert.Equal(label.Left, line.Left, 1.0);
            Assert.True(label.Top >= more.Bottom && line.Bottom <= go.Top, $"the switch is not between the page's words {more} and the buttons {go}: {label}, {line}");
            // all in view, so the switch and the buttons are one bar, with one line above it
            Assert.Equal(0, w.AScroll.ScrollableHeight, 1.0);
            Assert.Equal(new Thickness(1, 1, 1, 1).Top, w.AChoice.BorderThickness.Top);
            Assert.Equal(new Thickness(0), w.AFooter.BorderThickness);
            Assert.Equal(SampleSetup.Choice.Line, AutomationProperties.GetHelpText(w.ASwitch));
            // the switch's words are heard with it and not found a second time beside it, and pointing at them finds the switch
            List<string> walked = SetupWindowTests.Walked(UIElementAutomationPeer.CreatePeerForElement(w));
            _ = Assert.Single(walked, n => n == SampleSetup.Choice.Label);
            Assert.DoesNotContain(SampleSetup.Choice.Line, walked);
            Point middle = w.AChoiceLine.PointToScreen(new Point(w.AChoiceLine.ActualWidth / 2, w.AChoiceLine.ActualHeight / 2));
            Assert.Same(UIElementAutomationPeer.CreatePeerForElement(w.ASwitch), UIElementAutomationPeer.CreatePeerForElement(w.AChoiceText).GetPeerFromPoint(middle));
            w.ASwitch.IsChecked = !on;
            Assert.Equal(!on, w.Choice);
        }
        finally { Close(w); }
    });

    [Theory]
    [InlineData(false, true)]   // an app that offers no choice
    [InlineData(true, false)]   // a choice Windows will not tell
    public void NothingIsOfferedWithoutAChoiceToShow(bool appHasOne, bool known) => Sta.Run(() =>
    {
        SetupWindow w = Shown(appHasOne ? SampleSetup.ChoiceFacts : SampleSetup.Facts, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, known ? true : null);
        try
        {
            Assert.False(w.AChoice.IsVisible);
            Assert.Null(w.Choice);
            Assert.Equal(1, w.AFooter.BorderThickness.Top);
        }
        finally { Close(w); }
    });

    // the line for a choice that could not be saved: on the last page only, and heard with its statement
    [Fact]
    public void WhereToSetItIsSaidOnTheLastPageOnlyWhenItCouldNotBeSaved() => Sta.Run(() =>
    {
        SetupWindow w = Shown(SampleSetup.ChoiceFacts, SetupStep.Done, SetupJob.Install, SetupRefusal.None, offer: true);
        try
        {
            Assert.False(w.ANotSaved.IsVisible);
            w.SayNotSaved();
            Looks.Settle(w);
            Assert.True(w.ANotSaved.IsVisible);
            Assert.False(w.AChoice.IsVisible);
            Assert.Equal(SampleSetup.Choice.NotSaved, w.ANotSavedLine.Text);
            Assert.Contains(SampleSetup.Choice.NotSaved, UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetName(), StringComparison.Ordinal);
            // heard there only, and pointing at the line finds the statement
            Assert.DoesNotContain(SampleSetup.Choice.NotSaved, SetupWindowTests.Walked(UIElementAutomationPeer.CreatePeerForElement(w)));
            Point middle = w.ANotSavedLine.PointToScreen(new Point(w.ANotSavedLine.ActualWidth / 2, w.ANotSavedLine.ActualHeight / 2));
            Assert.Same(UIElementAutomationPeer.CreatePeerForElement(w.AHero), UIElementAutomationPeer.CreatePeerForElement(w.ANotSaved).GetPeerFromPoint(middle));

            // and on the page that asks for a restart, the other way the last page can look
            w.Present(SetupScreens.For(SetupStep.Done, SetupJob.Install, SetupRefusal.None, SampleSetup.ChoiceFacts.Words, 3010, restartRequired: true));
            Looks.Settle(w);
            Assert.True(w.ANotSaved.IsVisible);
        }
        finally { Close(w); }
    });

    [Fact]
    public void AtTheLargestTextTheSwitchAndItsLineFitTheWindowsWidthAndTheFooterStaysInView() => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(225);
        SetupWindow w = Shown(SampleSetup.ChoiceFacts, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, offer: true);
        try
        {
            Size client = Looks.ClientSize(w);
            foreach (FrameworkElement e in new FrameworkElement[] { w.ASwitch, w.AChoiceLine })
            {
                Rect box = e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));
                Assert.True(box.Left >= 0 && box.Right <= client.Width, $"{e.Name} is cut off at the side: {box} in {client}");
                Assert.True(e.ActualHeight > 0);
            }
            Rect go = w.APrimary.TransformToAncestor(w).TransformBounds(new Rect(w.APrimary.RenderSize));
            Assert.True(go.Bottom <= client.Height, $"the button is below the window: {go} in {client}");
        }
        finally { Close(w); }
    });

    // a short screen with the largest text: the switch scrolls with the page, so the page keeps its room and the buttons their own line
    [Fact]
    public void OnAShortScreenTheSwitchScrollsWithThePageAndTheButtonsStayInView() => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(225);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, 520));
        SetupWindow w = Shown(SampleSetup.ChoiceFacts, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, offer: true);
        try
        {
            Assert.True(w.AScroll.ScrollableHeight > 1, "nothing to scroll: the screen is not short enough for this test");
            Assert.True(w.AScroll.ViewportHeight >= 120, $"the page has only {w.AScroll.ViewportHeight} to be read in");
            Assert.Equal(1, w.AFooter.BorderThickness.Top);
            // a part of the page here, with no surface of its own to stop short of the scroll bar
            Assert.Same(Brushes.Transparent, w.AChoice.Background);
            Assert.Same(Brushes.Transparent, w.AChoice.BorderBrush);
            Size client = Looks.ClientSize(w);
            Rect go = w.APrimary.TransformToAncestor(w).TransformBounds(new Rect(w.APrimary.RenderSize));
            Assert.True(go.Bottom <= client.Height, $"the button is below the window: {go} in {client}");

            _ = w.ASwitch.Focus();
            w.ASwitch.BringIntoView();
            Looks.Settle(w);
            Rect box = w.ASwitch.TransformToAncestor(w.AScroll).TransformBounds(new Rect(w.ASwitch.RenderSize));
            Assert.True(box.Bottom > 0 && box.Top < w.AScroll.ViewportHeight, $"the switch cannot be scrolled to: {box}");

            // at the very end of the page there is room under the switch for its focus ring, which is drawn outside it
            w.AScroll.ScrollToEnd();
            Looks.Settle(w);
            box = w.ASwitch.TransformToAncestor(w.AScroll).TransformBounds(new Rect(w.ASwitch.RenderSize));
            Assert.True(box.Bottom + RingReach <= w.AScroll.ViewportHeight + 0.5, $"the switch's focus ring is cut off: {box} in {w.AScroll.ViewportHeight}");
        }
        finally { Close(w); }
    });

    private const double RingReach = 4;   // Brand.Style.FocusVisual's margin

    // a switch that is on is found on, not seen switching itself on (section 9.2)
    [Fact]
    public void ASwitchThatIsOnIsDrawnSoAndIsNotSeenSlidingThere() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        List<DependencyObject> moved = [];
        SetupWindow w = Shown(SampleSetup.ChoiceFacts, SetupStep.Checking, SetupJob.Install, SetupRefusal.None, offer: null);
        try
        {
            BrandMotion.Started = (target, _, _) => moved.Add(target);
            w.Offer(true);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, SampleSetup.ChoiceFacts.Words, 0));
            Looks.Settle(w);
            FrameworkElement knob = (FrameworkElement)w.ASwitch.Template.FindName("AKnob", w.ASwitch);
            FrameworkElement track = (FrameworkElement)w.ASwitch.Template.FindName("ATrackOn", w.ASwitch);
            Assert.DoesNotContain(track, moved);
            Assert.DoesNotContain(knob.RenderTransform, moved);
            Assert.Equal(1, track.Opacity);
            Assert.Equal(19, Assert.IsType<TranslateTransform>(knob.RenderTransform).X);

            // and it still moves for the person who switches it
            w.ASwitch.IsChecked = false;
            Assert.Contains(track, moved);
        }
        finally
        {
            BrandMotion.Started = null;
            Close(w);
        }
    });
}
