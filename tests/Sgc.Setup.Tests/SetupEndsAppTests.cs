// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;
using Sgc.Setup;

namespace Sgc.Setup.Tests;

/// <summary>The setup's own ender asks the app's copy in this session to close through the app's close signal,
/// named by its one-copy lock, before it ends anything.</summary>
public sealed class SetupEndsAppTests
{
    private const string App = @"C:\Program Files\Fake\current\Fake.App.exe";

    /// <summary>A copy of the app in this session that closes when, and only when, the app's close request has been sent.</summary>
    private sealed class ListeningCopy(EventWaitHandle request) : IOpenedProcess, IProcessTable
    {
        public bool Asked { get; private set; }
        public bool Ended { get; private set; }

        public string? ImagePath => App;
        public bool InThisSession => true;
        public bool Terminate() => Ended = true;

        public bool WaitForExit(TimeSpan span)
        {
            Asked |= request.WaitOne(0);
            return Asked || Ended;
        }

        public void Dispose() { }
        public IReadOnlyList<int> IdsNamed(string imageName) => [1];
        public IOpenedProcess? Open(int id) => this;
    }

    [Fact]
    public void TheSetupAsksTheAppsCopyToCloseByItsOneCopyNameAndEndsNothingThatClosed()
    {
        string name = "SgcSetupEndsAppTest" + Guid.NewGuid().ToString("N");
        // where the app's copy listens
        using EventWaitHandle request = new(false, EventResetMode.AutoReset, AppCloseSignal.EventName(name));
        ListeningCopy copy = new(request);
        Assert.Equal(1,
            SetupApplication.EnderFor(SampleSetup.Facts with { OneCopyName = name }, copy).EndRunning(App, TimeSpan.FromSeconds(10)));
        Assert.True(copy.Asked);
        Assert.False(copy.Ended);
    }

    [Fact]
    public void AnAppThatNamesNoOneCopyLockIsEndedWithoutBeingAsked()
    {
        using EventWaitHandle request = new(false, EventResetMode.AutoReset);
        ListeningCopy copy = new(request);
        Assert.Null(SampleSetup.Facts.OneCopyName);
        Assert.Equal(1, SetupApplication.EnderFor(SampleSetup.Facts, copy).EndRunning(App, TimeSpan.FromSeconds(10)));
        Assert.False(copy.Asked);
        Assert.True(copy.Ended);
    }
}
