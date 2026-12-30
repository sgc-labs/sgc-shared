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
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using static Sgc.Setup.Tests.SetupWindows;

namespace Sgc.Setup.Tests;

/// <summary>
/// The pictures of every page. With <c>SGC_LOOKS_DIR</c> set to a folder each is written there as <c>setup-{step}-{job}-{set}.png</c> and
/// <c>…-150.png</c>, in the light, dark and high contrast sets; otherwise nothing is written.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SetupWindowPictureTests
{
    private static readonly int[] TextSizes = [100, 225];

    [Fact]
    public void ThePicturesOfEveryScreenInEverySetAt100And150() => Sta.Run(() =>
    {
        string? folder = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } f ? f : null;
        Func<BrandMode> was = BrandTheme.Reader;
        try
        {
            foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast })
            {
                BrandTheme.Reader = () => mode;
                bool high = mode == BrandMode.HighContrast;
                using IDisposable contrast = Contrast.Force(high);   // as if Windows were in high contrast, for what asks (the mark's edge)
                foreach (object[] row in Screens())
                {
                    (SetupStep step, SetupJob job, SetupRefusal refusal) = ((SetupStep)row[0], (SetupJob)row[1], (SetupRefusal)row[2]);
                    SetupWindow w = Shown(step, job, refusal);
                    try
                    {
                        if (high)
                        {
                            // a real contrast theme cannot be switched on from a test:
                            // the stand-in gives the system colour keys "High contrast black"'s colours
                            ContrastStandIn.Set(w.Resources, on: true);
                            Looks.Settle(w);
                            Assert.Equal(Colors.Black, Assert.IsType<SolidColorBrush>(w.TryFindResource("Brand.Window")).Color);
                        }
                        BitmapSource at100 = Looks.Picture(w, 1, Colors.Magenta);
                        Looks.Pixels pixels = new(at100);
                        Assert.Equal(0, pixels.Count(Colors.Magenta));   // the window paints all of itself, in every set
                        if (folder is null) { continue; }
                        string name = string.Create(CultureInfo.InvariantCulture,
                            $"setup-{step}-{(refusal == SetupRefusal.None ? job.ToString() : refusal.ToString())}-{Slug(mode)}")
                                .ToLowerInvariant();
                        Save(at100, System.IO.Path.Join(folder, name + ".png"));
                        BitmapSource at150 = Looks.Picture(w, 1.5, Colors.Magenta);
                        Assert.True(at150.PixelWidth >= at100.PixelWidth * 1.45, $"{name}: the 150% picture is not drawn larger");
                        Save(at150, System.IO.Path.Join(folder, name + "-150.png"));
                    }
                    finally
                    {
                        w.MayClose = true;
                        w.Close();
                    }
                }
                foreach ((SetupStep step, SetupJob job, bool there) in SampleSetup.BegunScreens.Concat(SampleSetup.RemovalScreens))
                {
                    SetupWindow w = ShownBegun(step, job, there);
                    try
                    {
                        if (high)
                        {
                            ContrastStandIn.Set(w.Resources, on: true);
                            Looks.Settle(w);
                            Assert.Equal(Colors.Black, Assert.IsType<SolidColorBrush>(w.TryFindResource("Brand.Window")).Color);
                        }
                        BitmapSource at100 = Looks.Picture(w, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = SampleSetup.BegunName(step, job, there) + "-" + Slug(mode).ToLowerInvariant();
                        Save(at100, System.IO.Path.Join(folder, name + ".png"));
                        BitmapSource at150 = Looks.Picture(w, 1.5, Colors.Magenta);
                        Assert.True(at150.PixelWidth >= at100.PixelWidth * 1.45, $"{name}: the 150% picture is not drawn larger");
                        Save(at150, System.IO.Path.Join(folder, name + "-150.png"));
                    }
                    finally
                    {
                        w.MayClose = true;
                        w.Close();
                    }
                }
                // a job Windows refused its permission: its own page, a problem with only Close
                foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
                {
                    SetupWindow blocked = new(Facts);
                    try
                    {
                        blocked.Present(SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, Words, SetupFlow.PermissionBlocked));
                        Looks.ShowOutOfSight(blocked);
                        if (high) { ContrastStandIn.Set(blocked.Resources, on: true); }
                        Looks.Settle(blocked);
                        Assert.Equal(Words.Blocked[job].Headline, blocked.AHero.Headline);
                        Assert.Equal(Words.CloseButton, blocked.APrimary.Content);
                        BitmapSource at100 = Looks.Picture(blocked, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = "setup-failed-" + job.ToString().ToLowerInvariant() + "-"
                            + Slug(mode).ToLowerInvariant() + "-blocked";
                        Save(at100, System.IO.Path.Join(folder, name + ".png"));
                        Save(Looks.Picture(blocked, 1.5, Colors.Magenta), System.IO.Path.Join(folder, name + "-150.png"));
                    }
                    finally
                    {
                        blocked.MayClose = true;
                        blocked.Close();
                    }
                }
                // a job that needs a restart to finish: its own page, with only Close
                foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
                {
                    SetupWindow restart = new(Facts);
                    try
                    {
                        restart.Present(SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, Words,
                            SetupFlow.RestartRequired, restartRequired: true));
                        Looks.ShowOutOfSight(restart);
                        if (high) { ContrastStandIn.Set(restart.Resources, on: true); }
                        Looks.Settle(restart);
                        Assert.Equal(Words.RestartNeeded[job].Headline, restart.AHero.Headline);
                        Assert.Equal(SummaryLevel.Warning, restart.AHero.Level);
                        Assert.Equal(Words.CloseButton, restart.APrimary.Content);
                        Assert.Equal(Visibility.Collapsed, restart.ASecondary.Visibility);
                        BitmapSource at100 = Looks.Picture(restart, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = "setup-done-" + job.ToString().ToLowerInvariant() + "-" + Slug(mode).ToLowerInvariant() + "-restart";
                        Save(at100, System.IO.Path.Join(folder, name + ".png"));
                        Save(Looks.Picture(restart, 1.5, Colors.Magenta), System.IO.Path.Join(folder, name + "-150.png"));
                    }
                    finally
                    {
                        restart.MayClose = true;
                        restart.Close();
                    }
                }
                // every page at the largest text, and Learn more open: only looked at, when there is a folder for them
                if (folder is not null)
                {
                    using IDisposable largest = TextScale.Force(225);
                    foreach (object[] row in Screens())
                    {
                        (SetupStep step, SetupJob job, SetupRefusal refusal) = ((SetupStep)row[0], (SetupJob)row[1], (SetupRefusal)row[2]);
                        SetupWindow w = Shown(step, job, refusal);
                        try
                        {
                            if (high) { ContrastStandIn.Set(w.Resources, on: true); }
                            Looks.Settle(w);
                            Save(Looks.Picture(w, 1, Colors.Magenta), System.IO.Path.Join(folder,
                                ($"setup-{step}-{(refusal == SetupRefusal.None ? job.ToString() : refusal.ToString())}-"
                                    + $"{Slug(mode)}-text225.png").ToLowerInvariant()));
                        }
                        finally
                        {
                            w.MayClose = true;
                            w.Close();
                        }
                    }
                }
                if (folder is not null)
                {
                    SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
                    try
                    {
                        if (high) { ContrastStandIn.Set(w.Resources, on: true); }
                        w.AMore.IsOpen = true;
                        Looks.Settle(w);
                        Save(Looks.Picture(w, 1, Colors.Magenta),
                            System.IO.Path.Join(folder, "setup-ready-install-" + Slug(mode) + "-learn-more.png"));
                    }
                    finally
                    {
                        w.MayClose = true;
                        w.Close();
                    }
                }
                // a page that did not open, at the largest text too
                foreach (int size in TextSizes)
                {
                    using IDisposable text = TextScale.Force(size);
                    SetupWindow w = new(Facts with { PrivacyPage = "https://github.com/sgc-labs/sample-app/blob/main/docs/PRIVACY.md" });
                    try
                    {
                        w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));
                        Looks.ShowOutOfSight(w);
                        if (high) { ContrastStandIn.Set(w.Resources, on: true); }
                        w.ShowAddress(SetupLink.Privacy);
                        Looks.Settle(w);
                        Assert.True(w.AAddress.ExtentHeight <= w.AAddress.ActualHeight + 0.5, "the address is cut off");
                        if (folder is null) { continue; }
                        Save(Looks.Picture(w, 1, Colors.Magenta), System.IO.Path.Join(folder,
                            "setup-ready-install-" + Slug(mode) + "-address" + (size == 100 ? "" : "-text225") + ".png"));
                    }
                    finally
                    {
                        w.MayClose = true;
                        w.Close();
                    }
                }
                // SetupFacts.Options: the page before a first install with them open, at the largest text too,
                // and the last page when a choice could not be saved
                foreach ((SetupStep step, int size) in new[] { (SetupStep.Ready, 100), (SetupStep.Ready, 225), (SetupStep.Done, 100) })
                {
                    using IDisposable text = TextScale.Force(size);
                    SetupWindow choice = new(SampleSetup.OptionsFacts);
                    try
                    {
                        bool done = step == SetupStep.Done;
                        choice.Present(SetupScreens.For(step, SetupJob.Install, SetupRefusal.None, Words));
                        choice.Offer([true, true]);
                        if (done) { choice.SayNotSaved([SampleSetup.Choice.NotSaved]); }
                        else { choice.AOptions.IsOpen = true; }
                        Looks.ShowOutOfSight(choice);
                        if (high) { ContrastStandIn.Set(choice.Resources, on: true); }
                        Looks.Settle(choice);
                        Assert.True((done ? choice.ANotSaved : (FrameworkElement)choice.ATicks).IsVisible);
                        BitmapSource at100 = Looks.Picture(choice, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = "setup-" + step.ToString().ToLowerInvariant() + "-install-" + Slug(mode)
                            + (done ? "-choice-not-saved" : "-choice")
                            + (size == 100 ? "" : "-text" + size.ToString(CultureInfo.InvariantCulture));
                        Save(at100, System.IO.Path.Join(folder, name + ".png"));
                        Save(Looks.Picture(choice, 1.5, Colors.Magenta), System.IO.Path.Join(folder, name + "-150.png"));
                    }
                    finally
                    {
                        choice.MayClose = true;
                        choice.Close();
                    }
                }
                // an app with one choice: its box on the page before a first install
                foreach ((int size, string end) in new[] { (100, ""), (225, "-text225") })
                {
                    using IDisposable text = TextScale.Force(size);
                    SetupWindow one = new(SampleSetup.OneChoiceFacts);
                    try
                    {
                        one.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, Words));
                        one.Offer([]);
                        Looks.ShowOutOfSight(one);
                        if (high) { ContrastStandIn.Set(one.Resources, on: true); }
                        Looks.Settle(one);
                        Assert.True(one.AOne.IsVisible);
                        BitmapSource at100 = Looks.Picture(one, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = "setup-ready-install-" + Slug(mode) + "-one-choice" + end;
                        Save(at100, System.IO.Path.Join(folder, name + ".png"));
                        Save(Looks.Picture(one, 1.5, Colors.Magenta), System.IO.Path.Join(folder, name + "-150.png"));
                    }
                    finally
                    {
                        one.MayClose = true;
                        one.Close();
                    }
                }
                // SetupFacts.Removal: the Remove page with its box, ticked and not, and with Learn more open at the largest text
                foreach ((bool goes, int size) in new[] { (true, 100), (false, 100), (true, 225) })
                {
                    using IDisposable text = TextScale.Force(size);
                    SetupWindow removal = new(SampleSetup.Facts with { Removal = SampleSetup.Removal });
                    try
                    {
                        removal.OfferRemoval(SampleSetup.Kept);
                        removal.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Remove, SetupRefusal.None, Words));
                        ((CheckBox)removal.ARemoval.Children[0]).IsChecked = goes;
                        removal.AMore.IsOpen = size > 100;
                        Looks.ShowOutOfSight(removal);
                        if (high) { ContrastStandIn.Set(removal.Resources, on: true); }
                        Looks.Settle(removal);
                        BitmapSource at100 = Looks.Picture(removal, 1, Colors.Magenta);
                        Assert.Equal(0, new Looks.Pixels(at100).Count(Colors.Magenta));
                        if (folder is null) { continue; }
                        string name = "setup-ready-remove-" + Slug(mode) + (goes ? "-too" : "-kept")
                            + (size == 100 ? "" : "-text" + size.ToString(CultureInfo.InvariantCulture));
                        Save(at100, System.IO.Path.Join(folder, name + ".png"));
                        Save(Looks.Picture(removal, 1.5, Colors.Magenta), System.IO.Path.Join(folder, name + "-150.png"));
                    }
                    finally
                    {
                        removal.MayClose = true;
                        removal.Close();
                    }
                }
                // the window that asks after a removal, what became of the files, and the removal's page when it could not be asked
                SetupScreen removed = SetupScreens.For(SetupStep.Done, SetupJob.Remove, SetupRefusal.None, Words);
                SetupScreen restartFirst = SetupScreens.For(SetupStep.Done, SetupJob.Remove, SetupRefusal.None, Words, restartRequired: true);
                foreach ((string page, SetupScreen screen) in new[]
                {
                    ("asked", SetupScreens.AskAfterwards(SampleSetup.Afterwards)),
                    ("deleted", SetupScreens.Afterwards(SampleSetup.Afterwards, someLeft: false)),
                    ("some-left", SetupScreens.Afterwards(SampleSetup.Afterwards, someLeft: true)),
                    ("not-asked", removed with { Page = removed.Page with { Line = SampleSetup.Afterwards.NotAsked } }),
                    ("restart", restartFirst with { Page = restartFirst.Page with { Facts = [SampleSetup.Afterwards.NotAsked] } }),
                })
                {
                    foreach (int size in TextSizes)
                    {
                        using IDisposable text = TextScale.Force(size);
                        SetupWindow after = new(SampleSetup.Facts);
                        try
                        {
                            after.Present(screen);
                            Looks.ShowOutOfSight(after);
                            if (high) { ContrastStandIn.Set(after.Resources, on: true); }
                            Looks.Settle(after);
                            BitmapSource picture = Looks.Picture(after, 1, Colors.Magenta);
                            Assert.Equal(0, new Looks.Pixels(picture).Count(Colors.Magenta));
                            if (folder is null) { continue; }
                            Save(picture, System.IO.Path.Join(folder, $"setup-after-removal-{page}-{Slug(mode)}-text{size}.png"));
                        }
                        finally
                        {
                            after.MayClose = true;
                            after.Close();
                        }
                    }
                }
            }
        }
        finally { BrandTheme.Reader = was; }
    });

    private static string Slug(BrandMode mode) =>
        mode switch { BrandMode.Light => "light", BrandMode.Dark => "dark", _ => "high-contrast" };
}
