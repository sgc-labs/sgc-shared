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
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;
using static Sgc.Setup.Tests.SetupWindows;

namespace Sgc.Setup.Tests;

/// <summary>The setup window's last page: a job that finished, failed or was stopped.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SetupWindowEndTests
{
    [Theory]
    [InlineData(SetupJob.Install, false, 1603)]
    [InlineData(SetupJob.Remove, false, 1603)]
    [InlineData(SetupJob.Update, true, 1603)]   // stopped part way: its own page, with the error among its facts
    [InlineData(SetupJob.Install, false, SetupFlow.PermissionBlocked)]   // Windows did not give the permission
    [InlineData(SetupJob.Update, true, SetupFlow.PolicyForbidden)]   // Windows Installer refused it by policy
    [InlineData(SetupJob.Install, true, SetupFlow.InstallerBusy)]   // Windows Installer was busy with another installation
    public void AFailedJobsErrorIsQuieterThanItsLineAsAFinishedJobsFactsAre(SetupJob job, bool begun, int code) => Sta.Run(() =>
    {
        // the error number among the page's facts, as an app's pages have it (the sample keeps it behind Learn more)
        static IReadOnlyDictionary<SetupJob, SetupPage> WithError(IReadOnlyDictionary<SetupJob, SetupPage> pages) =>
            pages.ToDictionary(page => page.Key, page => page.Value with { Facts = ["Windows stopped it (error {code})."] });
        SetupWords words = Words with { Failed = WithError(Words.Failed), FailedMidJob = WithError(Words.FailedMidJob),
            Blocked = WithError(Words.Blocked), Busy = WithError(Words.Busy) };
        SetupWindow failed = new(Facts);
        failed.Present(SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, words, code, begun: begun, programThere: true));
        Looks.ShowOutOfSight(failed);
        Looks.Settle(failed);
        try
        {
            TextBlock[] facts = [.. Tree.Descendants<TextBlock>(failed.AFacts)];
            Assert.NotEmpty(facts);   // the error number
            Assert.Contains(facts,
                f => f.Text.Contains(code.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
            // not darker than the line above it
            Assert.All(facts, f => Assert.Same(failed.FindResource("Brand.Style.Text.Secondary"), f.Style));
        }
        finally
        {
            failed.MayClose = true;
            failed.Close();
        }
    });

    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    public void AFinishedJobsFactsAreQuieterThanItsLineAndAnInstallsConsentFactsAreNot(SetupJob job) => Sta.Run(() =>
    {
        SetupWindow done = ShownWithFacts(SetupStep.Done, job);
        Style secondary = (Style)done.FindResource("Brand.Style.Text.Secondary");
        try
        {
            TextBlock[] facts = [.. Tree.Descendants<TextBlock>(done.AFacts)];
            Assert.NotEmpty(facts);
            Assert.All(facts, f => Assert.Same(secondary, f.Style));
        }
        finally
        {
            done.MayClose = true;
            done.Close();
        }
        if (job != SetupJob.Install) { return; }
        SetupWindow ready = Shown(SetupStep.Ready, job, SetupRefusal.None);
        Style body = (Style)ready.FindResource("Brand.Style.Text.Body");   // each window has the family's styles of its own
        try
        {
            TextBlock[] facts = [.. Tree.Descendants<TextBlock>(ready.AFacts)];
            Assert.NotEmpty(facts);
            Assert.All(facts, f => Assert.Same(body, f.Style));
        }
        finally
        {
            ready.MayClose = true;
            ready.Close();
        }
    });

    /// <summary>An update or a repair cancelled or failed once Windows began changing the PC,
    /// with the app's program there to open and without it.</summary>
    public static TheoryData<SetupStep, SetupJob, bool> BegunScreens()
    {
        TheoryData<SetupStep, SetupJob, bool> all = [];
        foreach ((SetupStep step, SetupJob job, bool there) in SampleSetup.BegunScreens) { all.Add(step, job, there); }
        return all;
    }

    [Theory]
    [MemberData(nameof(BegunScreens))]
    public void OnceWindowsBeganChangingThePcTheStoppedPageOffersToOpenTheAppWhenItIsThere(SetupStep step, SetupJob job,
        bool programThere) => Sta.Run(() =>
    {
        SetupWindow w = ShownBegun(step, job, programThere);
        try
        {
            Assert.Equal((step == SetupStep.Failed ? Words.FailedMidJob : Words.CancelledMidJob)[job].Headline, w.AHero.Headline);
            Assert.Equal(step == SetupStep.Failed ? SummaryLevel.Problem : SummaryLevel.Warning, w.AHero.Level);
            Assert.Equal(Visibility.Visible, w.APrimary.Visibility);
            Assert.Equal(Visibility.Collapsed, w.ADanger.Visibility);
            _ = Assert.Single(WindowRules.MainButtons(w));
            if (programThere)
            {
                // Open is the primary button, rightmost, named for a screen reader by its words; Close beside it
                Assert.Equal("Open Sample App", w.APrimary.Content);
                Assert.Equal("Open Sample App", AutomationProperties.GetName(w.APrimary));
                Assert.Equal(Visibility.Visible, w.ASecondary.Visibility);
                Assert.Equal(Words.CloseButton, w.ASecondary.Content);
                Assert.True(Box(w, w.APrimary).Left > Box(w, w.ASecondary).Right, $"{step} {job}: Open is not to the right of Close");
            }
            else
            {
                // nothing to open: the job can be run again, with Close beside it
                Assert.Equal(Words.TryAgainButton, w.APrimary.Content);
                Assert.Equal(Visibility.Visible, w.ASecondary.Visibility);
                Assert.Equal(Words.CloseButton, w.ASecondary.Content);
            }
            Size client = Looks.ClientSize(w);
            foreach (Button b in new[] { w.ASecondary, w.APrimary }.Where(b => b.Visibility == Visibility.Visible))
            {
                Rect box = Box(w, b);
                Assert.True(box.Left >= 0 && box.Right <= client.Width + 0.5 && box.Bottom <= client.Height + 0.5,
                    $"{step} {job}: \"{b.Content}\" is not inside the window");
            }
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(SetupStep.Cancelled)]
    [InlineData(SetupStep.Failed)]
    public void AStoppedOrFailedRemovalOffersToOpenTheAppBesideClose(SetupStep step) => Sta.Run(() =>
    {
        SetupWindow w = ShownBegun(step, SetupJob.Remove, programThere: true);
        try
        {
            Assert.Equal("Open Sample App", w.APrimary.Content);
            Assert.Equal(Visibility.Visible, w.ASecondary.Visibility);
            Assert.Equal(Words.CloseButton, w.ASecondary.Content);
            Assert.True(Box(w, w.APrimary).Left > Box(w, w.ASecondary).Right, $"{step}: Open is not to the right of Close");
            Assert.True(Box(w, w.APrimary).Right <= Looks.ClientSize(w).Width + 0.5, $"{step}: Open is not inside the window");
            Assert.Equal(step == SetupStep.Failed ? Visibility.Visible : Visibility.Collapsed, w.ADanger.Visibility);
            if (step == SetupStep.Failed)
            {
                Assert.Equal(Words.TryAgainButton, w.ADanger.Content);   // on the quiet removal button, at the left
                Assert.True(Box(w, w.ADanger).Right < Box(w, w.ASecondary).Left, "Try again is not to the left of Close");
            }
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Remove)]
    public void AtTheLargestTextTheStoppedPageWithOpenKeepsItsButtonsInView(SetupJob job) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            SetupWindow w = ShownBegun(SetupStep.Failed, job, programThere: true);
            try
            {
                w.AMore.IsOpen = true;
                Looks.Settle(w);
                Size client = Looks.ClientSize(w);
                Assert.Equal(job == SetupJob.Remove, w.ADanger.IsVisible);
                foreach (Button b in new[] { w.ADanger, w.ASecondary, w.APrimary }.Where(b => b.IsVisible))
                {
                    Rect box = Box(w, b);
                    Assert.True(box.Left >= 0 && box.Right <= client.Width + 0.5 && box.Bottom <= client.Height + 0.5,
                        $"at 225%: \"{b.Content}\" is out of the window ({box}, client {client})");
                    Assert.True(b.ActualWidth + b.Margin.Left + b.Margin.Right + 0.5 >= b.DesiredSize.Width,
                        $"at 225%: \"{b.Content}\" is cut off");
                }
            }
            finally
            {
                w.MayClose = true;
                w.Close();
            }
        }
    });
}
