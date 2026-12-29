// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Sgc.Core;

namespace Sgc.Shell.Tests;

/// <summary>The update in words, with no window: what each step says and offers,
/// that only a press starts anything, and which presses count.</summary>
[Trait("Tier", "Window")]   // the update stand-in needs a window's thread
public sealed class UpdateNoticeTests
{
    internal static readonly ReleaseSource Source = new("example", "Example", "example-v", "ExampleSetup-", "Example", "Example App");
    private const string Page = "Opens the download page in your browser.";

    /// <summary>Every step, with its sentence, its links as they are spoken, what the first one does, and whether it can wait.</summary>
    public static TheoryData<UpdateStep, string, string?, string?, string, bool> Steps => new()
    {
        { UpdateStep.Found, "Version 0.9.4 is out (59\u00A0MB).", "Update, version 0.9.4", "Later, version 0.9.4",
            "Downloads it, then opens setup.", true },
        { UpdateStep.PageOnly, "Version 0.9.4 is out.", "Download page, version 0.9.4", "Later, version 0.9.4", Page, true },
        { UpdateStep.Downloading, "Downloading version 0.9.4… 40%", null, "Cancel, the download", "", false },
        { UpdateStep.Ready, "Version 0.9.4 is ready to install.", "Install, version 0.9.4", "Later, version 0.9.4", "Opens setup.", false },
        { UpdateStep.SetupStarting, "Opening setup…", null, null, "", false },
        { UpdateStep.SetupOpen, "The setup window is open.", null, null, "", false },
        { UpdateStep.Stopped, "The download stopped.", "Try again, version 0.9.4", "Later, version 0.9.4", "", false },
        { UpdateStep.FailedCheck, "Update not installed. It failed a check.", "Try again, version 0.9.4",
            "Later, version 0.9.4", "", false },
        { UpdateStep.NoSpace, "Not enough space on this PC.", "Try again, version 0.9.4", "Later, version 0.9.4", "", false },
        { UpdateStep.NotStarted, "The update did not start.", "Download page, version 0.9.4", "Later, version 0.9.4", Page, false },
    };

    [Fact]
    public void OnlyAWindowOfThisProgramOnShowCountsAsInFront() => Sta.Run(() =>
    {
        using PlainWindow ours = new();
        using PlainWindow hidden = new(visible: false);
        Assert.True(InFront(ours.Handle));
        Assert.False(InFront(hidden.Handle));
        Assert.False(InFront(PlainWindow.NotOurs));
        Assert.False(InFront(IntPtr.Zero));   // none is in front, as while the screen is locked

        static bool InFront(IntPtr window) => UpdateParts.Real(Source, () => true, () => false, () => window).InFront();
    });

    private sealed class Told : IDisposable
    {
        public UpdateStandIn Stand { get; } = new(Source, "0.9.3", "0.9.4");
        public ManualClock Clock { get; } = new();
        public UpdateNotice Notice { get; }
        public List<NoticeWords?> Said { get; } = [];
        public int Pages { get; private set; }
        public bool NoPage { get; set; }

        /// <summary>Set while Windows has not answered yet.</summary>
        public TaskCompletionSource<bool>? Slow { get; set; }

        public Told()
        {
            Notice = new UpdateNotice(Stand.Update, OpenPage, Clock);
            Notice.Changed += (_, _) => Said.Add(Notice.Words);
        }

        private Task<bool> OpenPage()
        {
            if (NoPage) { return Task.FromResult(false); }
            Pages++;
            return Slow?.Task ?? Task.FromResult(true);
        }

        public NoticeWords Now => Assert.IsType<NoticeWords>(Notice.Words);

        /// <summary>Presses a link as a person does once it has stood still.</summary>
        public void Press(NoticeLink? link)
        {
            Clock.Advance(UpdateNotice.SettleTime);
            Notice.Press(Assert.IsType<NoticeLink>(link));
        }

        public void Dispose()
        {
            Notice.Dispose();
            Stand.Dispose();
        }
    }

    [Theory]
    [MemberData(nameof(Steps))]
    public void EachStepSaysItsSentenceAndOffersItsLinks(UpdateStep step, string says, string? first, string? second, string help,
        bool canWait) => Sta.Run(() =>
    {
        using Told told = new();
        Assert.Null(told.Notice.Words);   // nothing to say yet
        told.Stand.GoTo(step);
        Assert.Equal(says, told.Now.Text);
        Assert.Equal(first, told.Now.First?.Name);
        Assert.Equal(second, told.Now.Second?.Name);
        Assert.Equal(help, told.Now.First?.Help ?? "");
        Assert.Equal(canWait, told.Now.CanWait);
        Assert.Equal(told.Now, told.Said[^1]);
    });

    [Fact]
    public void EveryStepHasARowAbove() =>
        Assert.Equal(Enum.GetValues<UpdateStep>().Where(s => s != UpdateStep.None).Order(),
            Steps.Select(row => (UpdateStep)((object?[])row)[0]!).Order());

    [Fact]
    public void AStepThatIsAlreadyThereIsSaidAtOnce() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.Found);
        using UpdateNotice later = new(told.Stand.Update, () => Task.FromResult(true), told.Clock);
        Assert.Equal(told.Now, later.Words);
    });

    [Fact]
    public void NothingIsDownloadedOrStartedUntilTheLinkIsPressed() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.Found);
        Assert.Equal(0, told.Stand.Downloads);
        told.Press(told.Now.First);
        Assert.Equal(1, told.Stand.Downloads);
        told.Stand.End(UpdateStep.Ready);
        Assert.Empty(told.Stand.Started);   // the window was not in front: it waits for the person
        told.Press(told.Now.First);
        Assert.True(Sta.Until(() => told.Stand.Update.Step == UpdateStep.SetupOpen));
        Assert.Equal("ExampleSetup-0.9.4.exe", Path.GetFileName(Assert.Single(told.Stand.Started)));
        Assert.Equal(0, told.Pages);
    });

    [Fact]
    public void ADoubleClickOnUpdateDoesNotCancelWhatItStarted() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.Found);
        told.Press(told.Now.First);
        NoticeLink cancel = told.Now.Second!;
        told.Clock.Advance(UpdateNotice.SettleTime - TimeSpan.FromMilliseconds(1));
        told.Notice.Press(cancel);   // it has just come
        Assert.Equal(UpdateStep.Downloading, told.Stand.Update.Step);
        told.Stand.Come(40);   // a percent more does not make it wait again
        Assert.True(Sta.Until(() => told.Notice.Words?.Progress == 0.4));   // and it shows only while the download goes on
        told.Clock.Advance(TimeSpan.FromMilliseconds(1));
        told.Notice.Press(cancel);
        Assert.True(Sta.Until(() => told.Stand.Update.Step == UpdateStep.Found));
    });

    [Theory]
    [InlineData(200, 500)]
    [InlineData(500, 500)]
    [InlineData(900, 900)]
    public void ASlowerDoubleClickSetInWindowsIsWaitedFor(uint set, int waits)
    {
        Assert.Equal(TimeSpan.FromMilliseconds(waits), UpdateNotice.SettleFor(set));
        Assert.True(UpdateNotice.SettleTime >= TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public void ALinkThatIsNoLongerOfferedDoesNothing() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.Found);
        NoticeLink update = told.Now.First!, later = told.Now.Second!;
        told.Press(update);
        told.Press(update);
        told.Press(later);
        Assert.Equal(1, told.Stand.Downloads);
        Assert.Equal(UpdateStep.Downloading, told.Stand.Update.Step);
        Assert.Throws<ArgumentNullException>(() => told.Notice.Press(null!));
    });

    [Fact]
    public void AnUpdateForAnotherVersionThanTheOneShownIsNotTaken() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.Found);
        NoticeLink old = told.Now.First!;
        told.Stand.Newest = "0.9.5";
        _ = told.Stand.Check();
        told.Press(old);
        Assert.Equal(0, told.Stand.Downloads);
        Assert.Equal("Update, version 0.9.5", told.Now.First!.Name);
    });

    [Fact]
    public void APressCountsThoughTheClockOnTheWallIsSetBack() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.Found);
        told.Clock.SetWall(TimeSpan.FromHours(-1));
        told.Press(told.Now.First);
        Assert.Equal(1, told.Stand.Downloads);
    });

    [Theory]
    [InlineData(UpdateStep.Stopped)]
    [InlineData(UpdateStep.FailedCheck)]
    [InlineData(UpdateStep.NoSpace)]
    public void TryAgainDownloadsAgainFromNothing(UpdateStep step) => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(step);
        told.Press(told.Now.First);
        Assert.True(Sta.Until(() => told.Stand.Downloads == 2));
        Assert.Equal("Downloading version 0.9.4…", told.Now.Text);
    });

    [Theory]
    [InlineData(UpdateStep.PageOnly)]
    [InlineData(UpdateStep.NotStarted)]
    public void TheDownloadPageIsOpenedAndNothingIsDownloaded(UpdateStep step) => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(step);
        int before = told.Stand.Downloads;
        told.Press(told.Now.First);
        Assert.Equal(1, told.Pages);
        Assert.Equal(before, told.Stand.Downloads);
    });

    [Theory]
    [InlineData(UpdateStep.PageOnly)]
    [InlineData(UpdateStep.NotStarted)]
    public void APageThatDoesNotOpenIsSaidAndCanBeTriedAgain(UpdateStep step) => Sta.Run(() =>
    {
        using Told told = new() { NoPage = true };
        told.Stand.GoTo(step);
        NoticeWords offered = told.Now;
        told.Press(offered.First);
        Assert.Equal("The download page did not open.", told.Now.Text);
        Assert.Equal((offered.First, offered.Second), (told.Now.First, told.Now.Second));
        // it waits when the offer did, and then it is the offer that waits
        Assert.Equal((offered.CanWait, offered.Text), (told.Now.CanWait, told.Now.Waiting));
        told.NoPage = false;
        told.Press(told.Now.First);
        Assert.Equal((1, offered), (told.Pages, told.Now));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AsAPageIsSlowToOpenAnotherPressOpensNoneAndAFailureThatComesTooLateIsNotSaid(bool putAway) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TaskCompletionSource<bool> slow = new();
        using Told told = new() { Slow = slow };
        told.Stand.GoTo(UpdateStep.PageOnly);
        NoticeWords offered = told.Now;
        told.Press(offered.First);
        told.Press(offered.First);
        Assert.Equal((1, offered), (told.Pages, told.Now));
        if (putAway) { told.Press(offered.Second); }
        slow.SetResult(false);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.Equal(putAway ? null : "The download page did not open.", told.Notice.Words?.Text);
    });

    [Fact]
    public void ASecondPageInARowThatDoesNotOpenIsNewsAgain() => Sta.Run(() =>
    {
        using Told told = new() { NoPage = true };
        told.Stand.GoTo(UpdateStep.PageOnly);
        told.Said.Clear();
        for (int tries = 1; tries <= 3; tries++)
        {
            told.Press(told.Now.First);
            Assert.Equal(("The download page did not open.", tries - 1), (told.Now.Text, told.Now.Again));
            Assert.Equal(tries, told.Said.Count);
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhileThePageIsStillOpeningASecondPressOpensNothingAndALateAnswerCounts(bool opens) => Sta.Run(() =>
    {
        TaskCompletionSource<bool> slow = new();
        using Told told = new() { Slow = slow };
        told.Stand.GoTo(UpdateStep.PageOnly);
        NoticeWords offered = told.Now;
        told.Press(offered.First);
        told.Press(offered.First);
        Assert.Equal((1, offered), (told.Pages, told.Now));
        slow.SetResult(opens);
        Assert.True(Sta.Until(() => opens || told.Now != offered));
        Assert.Equal(opens ? offered.Text : "The download page did not open.", told.Now.Text);
        told.Slow = null;
        told.Press(told.Now.First);
        Assert.Equal((2, offered), (told.Pages, told.Now));
    });

    [Theory]
    [InlineData("step")]
    [InlineData("later")]
    [InlineData("done")]
    public void ALateFailureIsNotSaidOverSomethingNewer(string what) => Sta.Run(() =>
    {
        TaskCompletionSource<bool> slow = new();
        using Told told = new() { Slow = slow };
        told.Stand.GoTo(UpdateStep.PageOnly);
        told.Press(told.Now.First);
        if (what == "step") { told.Stand.GoTo(UpdateStep.NotStarted); }
        else if (what == "later") { told.Press(told.Now.Second); }
        else { told.Notice.Dispose(); }
        NoticeWords? now = told.Notice.Words;
        int said = told.Said.Count;
        slow.SetResult(false);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.Equal((now, said), (told.Notice.Words, told.Said.Count));
    });

    [Fact]
    public void APageWhoseOpeningThrowsDidNotOpen() => Sta.Run(() =>
    {
        using UpdateStandIn stand = new(Source, "0.9.3", "0.9.4");
        ManualClock clock = new();
        using UpdateNotice notice = new(stand.Update, () => throw new InvalidOperationException("no browser"), clock);
        stand.GoTo(UpdateStep.PageOnly);
        clock.Advance(UpdateNotice.SettleTime);
        notice.Press(notice.Words!.First!);
        Assert.Equal("The download page did not open.", notice.Words!.Text);
    });

    [Fact]
    public void AFailureOfWhoListensDoesNotEndTheApp() => Sta.Run(() =>
    {
        using Told told = new() { NoPage = true };
        told.Stand.GoTo(UpdateStep.PageOnly);
        told.Notice.Changed += (_, _) => throw new InvalidOperationException("a window that is gone");
        told.Press(told.Now.First);
        Assert.Equal("The download page did not open.", told.Now.Text);
        // what an async method throws comes back by the queue, and would fail here
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    });

    [Fact]
    public void LaterSaysNothingMoreUntilANewerVersionStill() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.Found);
        told.Press(told.Now.Second);
        Assert.Null(told.Notice.Words);
        _ = told.Stand.Check();
        Assert.Null(told.Notice.Words);
        told.Stand.Newest = "0.9.5";
        _ = told.Stand.Check();
        Assert.StartsWith("Version 0.9.5 is out", told.Now.Text, StringComparison.Ordinal);
    });

    [Fact]
    public void SayingNoToWindowsBringsUpdateBack() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.SetupOpen);
        told.Stand.EndSetup();
        Assert.Equal("Update", told.Now.First?.Label);
    });

    [Fact]
    public void ThePercentIsShownAndIsNoNews() => Sta.Run(() =>
    {
        using Told told = new();
        told.Stand.GoTo(UpdateStep.Found);
        told.Press(told.Now.First);
        Assert.Equal("Downloading version 0.9.4…", told.Now.Text);   // nothing has come yet
        string news = told.Now.News;
        told.Stand.Come(60);
        Assert.Equal("Downloading version 0.9.4… 60%", told.Now.Text);
        Assert.Equal(0.6, told.Now.Progress);
        Assert.Equal(news, told.Now.News);
        told.Stand.End(UpdateStep.Stopped);
        Assert.Null(told.Now.Progress);
    });

    [Fact]
    public void TheSameWordsAreNotToldTwice() => Sta.Run(() =>
    {
        using Told told = new();
        int changed = 0;
        told.Stand.Update.Changed += (_, _) => changed++;
        told.Stand.CanInstall = false;
        _ = told.Stand.Check();
        told.Press(told.Now.Second);   // Later
        int said = told.Said.Count, before = changed;
        told.Stand.CanInstall = true;
        _ = told.Stand.Check();   // it can be installed now, and is still put away
        Assert.NotEqual(before, changed);
        Assert.Equal(said, told.Said.Count);
    });

    [Fact]
    public void AfterItIsLetGoItSaysNothingMoreAndTheUpdateGoesOn() => Sta.Run(() =>
    {
        using Told told = new();
        told.Notice.Dispose();
        told.Stand.GoTo(UpdateStep.Found);
        Assert.Empty(told.Said);
        Assert.Equal(UpdateStep.Found, told.Stand.Update.Step);
    });

    [Theory]
    [InlineData(0, "1")]
    [InlineData(1, "1")]
    [InlineData(61_513_012, "59")]
    [InlineData(1_572_863, "1")]
    [InlineData(1_572_864, "2")]
    [InlineData(200L << 20, "200")]
    public void ASizeIsInTheUnitsFileExplorerUses(long bytes, string says) => Assert.Equal(says, UpdateNotice.Megabytes(bytes));
}
