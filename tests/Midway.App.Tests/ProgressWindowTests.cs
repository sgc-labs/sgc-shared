// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Midway.Core;
using Midway.Shell;

namespace Midway.App.Tests;

/// <summary>The progress window an app shows while its elevated helper works (issue #165). Built, never shown.</summary>
public sealed class ProgressWindowTests
{
    [Fact]
    public void ItStartsWaitingForApprovalWithNoCloseButton() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        Assert.Equal("Waiting for Windows' approval", w.ASay.Text);
        Assert.Equal(0, w.ABar.Value);
        Assert.Equal(Visibility.Collapsed, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void ItShowsEachStepAndHowFarAlong() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        w.Step(new ElevatedProgress(2, 4, "Setting the speed limit"));
        Assert.Equal("Setting the speed limit", w.ASay.Text);
        Assert.Equal(0.25, w.ABar.Value);
        Assert.Equal(Visibility.Collapsed, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void TheWindowIsTitledWithTheAppsNameWhenItIsGivenOne() => Sta.Run(() =>
    {
        var w = new ProgressWindow("Puddle Jumper");
        Assert.Equal("Puddle Jumper", w.Title);   // not just "Working": whose window is it
        w.Close();
        var plain = new ProgressWindow();
        Assert.Equal("Working", plain.Title);
        plain.Close();
        Assert.Throws<ArgumentException>(() => new ProgressWindow(" "));
    });

    [Fact]
    public void WhenDoneTheBarIsFullAndCloseAppears() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        w.Step(new ElevatedProgress(1, 2, "First"));
        w.End(new ElevatedResult(true, null, false));
        Assert.Equal("Done.", w.ASay.Text);
        Assert.Equal(1, w.ABar.Value);
        Assert.Equal(Visibility.Visible, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void WhenFailedTheReasonShowsTheBarStaysAndCloseAppears() => Sta.Run(() =>
    {
        var w = new ProgressWindow();
        w.Step(new ElevatedProgress(3, 4, "Third"));
        w.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal(ElevatedRunner.PutBack, w.ASay.Text);
        Assert.Equal(0.5, w.ABar.Value);
        Assert.Equal(Visibility.Visible, w.AClose.Visibility);
        w.Close();
    });

    [Fact]
    public void TheTitleFollowsTheRunSoAFinishedWindowIsNotCalledWorking() => Sta.Run(() =>
    {
        var done = new ProgressWindow();
        Assert.Equal("Working", done.Title);
        done.Step(new ElevatedProgress(1, 2, "First"));
        Assert.Equal("Working", done.Title);   // still running
        done.End(new ElevatedResult(true, null, false));
        Assert.Equal(ProgressWindow.DoneTitle, done.Title);
        done.Close();

        var failed = new ProgressWindow();
        failed.End(new ElevatedResult(false, ElevatedRunner.PutBack, true));
        Assert.Equal(ProgressWindow.FailedTitle, failed.Title);
        failed.Close();

        var named = new ProgressWindow("Puddle Jumper");
        Assert.Equal("Puddle Jumper", named.Title);
        named.End(new ElevatedResult(true, null, false));
        Assert.Equal("Puddle Jumper: Done", named.Title);   // still says whose window it is
        named.Close();
        var namedFailed = new ProgressWindow("Puddle Jumper");
        namedFailed.End(new ElevatedResult(false, "No.", false));
        Assert.Equal("Puddle Jumper: It did not finish", namedFailed.Title);
        namedFailed.Close();
    });
}
