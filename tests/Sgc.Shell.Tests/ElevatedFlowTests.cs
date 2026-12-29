// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;

namespace Sgc.Shell.Tests;

/// <summary>What an app does around one run of its elevated helper:
/// a progress window up, the helper's progress passed to it, the run's outcome handed back.</summary>
[Trait("Tier", "Window")]
public sealed class ElevatedFlowTests
{
    private static ElevatedOutcome Done() => new(new ElevatedResult(true, null, false), Declined: false);

    [Fact]
    public void ARunsOutcomeIsHandedBackAndProgressFromAnyThreadReachesTheWindow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> said = [];
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, async (progress, _) =>
        {
            // from a pool thread, as the launcher calls it
            await Task.Run(() => progress(new ElevatedProgress(1, 2, "One")), CancellationToken.None);
            said.Add("sent");
            return Done();
        }, CancellationToken.None);
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.True(flow.Result.Result.Done);
        Assert.Equal(["sent"], said);
    });

    [Fact]
    public void TheLaunchersYesReachesTheWindowAndTakesItsWaitAway() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Func<string?, ProgressWindow> real = ElevatedFlow.MakeWindow;
        ManualClock clock = new();
        ProgressWindow? made = null;
        TaskCompletionSource<ElevatedOutcome> ends = new();
        try
        {
            ElevatedFlow.MakeWindow = name =>
            {
                made = real(name);
                made.Clock = clock;
                return made;
            };
            Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, async (progress, _) =>
            {
                // as the launcher reports it, from a pool thread
                await Task.Run(() => progress(ElevatedProgress.Approved), CancellationToken.None);
                return await ends.Task;
            }, CancellationToken.None, "App");
            // the wait was started as it showed, and the yes stopped it
            Assert.True(Sta.Until(() => made is { IsVisible: true } && clock.Set == 0));
            clock.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal(System.Windows.Visibility.Collapsed, made!.AHint.Visibility);
            Assert.Equal("Waiting for Windows' approval…", made.ASay.Text);
            ends.SetResult(Done() with { Note = "Something to look at." });
            Assert.True(Sta.Until(() => flow.IsCompleted));
            Assert.Equal("Something to look at.", made.AHero.Line);   // the app's own word on a run that is done
            made.Close();
        }
        finally
        {
            ElevatedFlow.MakeWindow = real;
        }
    });

    [Fact]
    public void TheOwnerIsHeldFromTheStartOfARunUntilItsWindowIsClosedAndTheWindowCannotBeClosedMidRun() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        System.Windows.Window owner = new()
        {
            Content = new System.Windows.Controls.Button { Content = "Start" },
            Width = 240,
            Height = 160,
            ShowInTaskbar = false
        };
        owner.Show();
        Func<string?, ProgressWindow> real = ElevatedFlow.MakeWindow;
        ProgressWindow? made = null;
        TaskCompletionSource<ElevatedOutcome> ends = new();
        try
        {
            ElevatedFlow.MakeWindow = name => made = real(name);
            Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(owner, (_, _) => ends.Task, CancellationToken.None, "App");
            Assert.True(Sta.Until(() => made is { IsVisible: true }));
            // nothing under it can start a second run or take the keyboard
            Assert.True(ModalOwner.IsHeld(owner));
            Assert.False(((System.Windows.UIElement)owner.Content).IsEnabled);
            made!.Close();                                                            // Alt+F4 or the title bar's Close, mid-run
            Assert.True(made.IsVisible, "a window showing a run that has not ended must not close");
            ends.SetResult(Done());
            // the outcome is handed back as soon as the run ends ...
            Assert.True(Sta.Until(() => flow.IsCompleted));
            Assert.True(made.IsVisible);
            // ... while the window still says how it ended, over a held owner
            Assert.True(ModalOwner.IsHeld(owner));
            made.Close();
            Assert.False(made.IsVisible);
            Assert.False(ModalOwner.IsHeld(owner));
            Assert.True(((System.Windows.UIElement)owner.Content).IsEnabled);
        }
        finally
        {
            ElevatedFlow.MakeWindow = real;
            owner.Close();
        }
    });

    [Fact]
    public void TheJobsHeadlinesReachTheWindowItShows() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Func<string?, ProgressWindow> real = ElevatedFlow.MakeWindow;
        List<ProgressWindow> made = [];
        try
        {
            ElevatedFlow.MakeWindow = name =>
            {
                ProgressWindow w = real(name);
                made.Add(w);
                return w;
            };
            ProgressHeadlines job = new("Settings are saved", "Settings were not saved");
            Task<ElevatedOutcome> named = ElevatedFlow.RunAsync(null, (_, _) => Task.FromResult(Done()),
                CancellationToken.None, "App", headlines: job);
            Assert.True(Sta.Until(() => named.IsCompleted));
            Assert.Equal("Settings are saved", made[0].AHero.Headline);
            Assert.Equal("App: Settings are saved", made[0].Title);
            Task<ElevatedOutcome> own = ElevatedFlow.RunAsync(null,
                (_, _) => Task.FromResult(Done() with { Note = "It may still start.", Headline = "Sharing has not started yet" }),
                CancellationToken.None, "App", headlines: job);
            Assert.True(Sta.Until(() => own.IsCompleted));
            // neither of the job's two is true
            Assert.Equal(("App: Sharing has not started yet", "Sharing has not started yet", SummaryLevel.Warning),
                (made[1].Title, made[1].AHero.Headline, made[1].AHero.Level));
            Task<ElevatedOutcome> plain = ElevatedFlow.RunAsync(null, (_, _) => Task.FromResult(Done()), CancellationToken.None, "App");
            Assert.True(Sta.Until(() => plain.IsCompleted));
            Assert.Equal("App: " + ProgressWindow.DoneTitle, made[2].Title);   // no headlines: the plain pair, as before
        }
        finally
        {
            ElevatedFlow.MakeWindow = real;
            foreach (ProgressWindow w in made) { w.Close(); }
        }
    });

    [Fact]
    public void ADeclinedOrCancelledRunGivesTheOwnerBackAtOnce() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        System.Windows.Window owner = new()
        {
            Content = new System.Windows.Controls.Button { Content = "Start" },
            Width = 240,
            Height = 160,
            ShowInTaskbar = false
        };
        owner.Show();
        try
        {
            Task<ElevatedOutcome> declined = ElevatedFlow.RunAsync(owner,
                (_,
                    _) => Task.FromResult(new ElevatedOutcome(new ElevatedResult(false, ElevatedLauncher.NothingChanged, true),
                        Declined: true)),
                CancellationToken.None);
            Assert.True(Sta.Until(() => declined.IsCompleted));
            Assert.False(ModalOwner.IsHeld(owner));
            using CancellationTokenSource cancel = new();
            Task<ElevatedOutcome> cancelled = ElevatedFlow.RunAsync(owner, async (_, c) =>
            {
                await Task.Delay(Timeout.Infinite, c);
                return Done();
            }, cancel.Token);
            Assert.True(Sta.Until(() => ModalOwner.IsHeld(owner)));
            cancel.Cancel();
            Assert.True(Sta.Until(() => cancelled.IsCompleted));
            // the app closing mid-run closes the window, which it is allowed to
            Assert.False(ModalOwner.IsHeld(owner));
            Assert.DoesNotContain(owner.OwnedWindows.OfType<ProgressWindow>(), w => w.IsVisible);
        }
        finally { owner.Close(); }
    });

    [Fact]
    public void TheAppsPictureStandsOverItsRunAndItsEnd() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Border picture = new() { Height = 72 };
        ProgressWindow? shown = null;
        ElevatedOutcome failed = new(new ElevatedResult(false, "It did not work.", Undone: true), Declined: false, ElevatedFix.TryAgain);
        int again = 0;
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, (_, _) =>
        {
            shown = Window.GetWindow(picture) as ProgressWindow;
            return Task.FromResult(failed);
        }, CancellationToken.None, onFix: _ => again++, picture: () => picture);
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.NotNull(shown);
        Assert.Same(picture, shown.Picture);
        Button press = Tree.Descendants<Button>(shown).Single(static b => b.Content is "Try again");
        press.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal((1, false), (again, shown.IsVisible));
    });

    [Fact]
    public void ADeclinedRunClosesTheWindowAndSaysSo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null,
            (_,
                _) => Task.FromResult(new ElevatedOutcome(new ElevatedResult(false, ElevatedLauncher.NothingChanged, true),
                    Declined: true)),
            CancellationToken.None);
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.True(flow.Result.Declined);
    });

    [Fact]
    public void ARunThatThrowsAfterTheHelperWasAskedIsAFailureThatDoesNotClaimNothingWasChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null,
            (_, _) => throw new System.IO.IOException("secret detail: the pipe broke"), CancellationToken.None);
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.True(flow.IsCompletedSuccessfully, "the exception must not escape to the button that started the run");
        Assert.False(flow.Result.Result.Done);
        // the helper may have done part of it: only "try again" is known to be true
        Assert.Equal(ElevatedFlow.DidNotFinish, flow.Result.Result.Reason);
        // so it is not said to have been put back, and the window says it may be only part done
        Assert.False(flow.Result.Result.Undone);
        Assert.DoesNotContain("nothing was changed", flow.Result.Result.Reason, StringComparison.OrdinalIgnoreCase);
        // the exception's own words never reach the person
        Assert.DoesNotContain("secret", flow.Result.Result.Reason, StringComparison.Ordinal);
        // the name of the button About really has
        Assert.Contains("save a log file from About", flow.Result.Result.Reason, StringComparison.Ordinal);
        // which is not a button
        Assert.DoesNotContain("support report", flow.Result.Result.Reason, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public void ARunThatEndedHasItsOutcomeHandedBackEvenIfTheWindowCouldNotShowHowItEnded() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Action<ProgressWindow, ElevatedOutcome, Action<ElevatedFix>?> real = ElevatedFlow.ShowEnd;
        try
        {
            ElevatedFlow.ShowEnd = (_, _, _) => throw new InvalidOperationException("the window broke");
            ElevatedOutcome ran = new(new ElevatedResult(true, null, Undone: false), Declined: false);
            Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, (_, _) => Task.FromResult(ran), CancellationToken.None);
            Assert.True(Sta.Until(() => flow.IsCompleted));
            Assert.True(flow.IsCompletedSuccessfully);
            // it worked, and that is what the app is told: the window's trouble changes nothing about what the run came to
            Assert.Same(ran, flow.Result);
        }
        finally { ElevatedFlow.ShowEnd = real; }
    });

    [Fact]
    public void ACancelledRunClosesTheWindowAndTheCancelIsSeen() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using CancellationTokenSource cancel = new();
        Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, async (_, c) =>
        {
            await Task.Delay(Timeout.Infinite, c);
            return Done();
        }, cancel.Token);
        cancel.Cancel();
        Assert.True(Sta.Until(() => flow.IsCompleted));
        Assert.True(flow.IsCanceled);
    });

    [Fact]
    public void AProgressWindowThatCannotBeMadeMeansTheRunNeverStartedAndIsSaidInASentence() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Func<string?, ProgressWindow> real = ElevatedFlow.MakeWindow;
        try
        {
            ElevatedFlow.MakeWindow = _ => throw new System.Windows.Markup.XamlParseException("a resource did not load");
            int runs = 0;
            Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, (_, _) =>
            {
                runs++;
                return Task.FromResult(Done());
            }, CancellationToken.None);
            Assert.True(Sta.Until(() => flow.IsCompleted));
            Assert.True(flow.IsCompletedSuccessfully, "the exception must not escape to the button that started the run");
            Assert.False(flow.Result.Result.Done);
            Assert.False(flow.Result.Declined);
            Assert.Equal(ElevatedRunner.CouldNotGoAhead, flow.Result.Result.Reason);
            Assert.True(flow.Result.Result.Undone);
            Assert.Equal(0, runs);   // the helper was never asked to do anything, so "nothing was changed" is true
        }
        finally { ElevatedFlow.MakeWindow = real; }
    });
}
