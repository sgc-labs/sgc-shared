// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO;
using Sgc.Shell;

namespace Sgc.Shell.Tests;

/// <summary>
/// Tray app start-up and shutdown with a fake window, tray and lock: single instance, hidden when started at sign-in,
/// close to tray with a one-time note in the app's words, tray-menu Close, and Windows log-off.
/// </summary>
public sealed class AppShellTests
{
    private const string Note = "Still here: right-click the icon to close.";

    private sealed class FakeWindow : IShellWindow
    {
        public readonly List<string> Calls = [];
        public bool IsVisible { get; private set; }
        public bool IsMinimised { get; set; }

        public event Action<CancelEventArgs>? Closing;

        public void Show()
        {
            IsVisible = true;
            Calls.Add("show");
        }

        public void Hide()
        {
            IsVisible = false;
            Calls.Add("hide");
        }

        public void Restore()
        {
            IsMinimised = false;
            Calls.Add("restore");
        }

        public void Activate() => Calls.Add("activate");

        public bool Close()
        {
            CancelEventArgs e = new();
            Closing?.Invoke(e);
            return !e.Cancel;
        }

        public int ClosingHandlers => Closing?.GetInvocationList().Length ?? 0;
    }

    private sealed class FakeTray : IShellTray
    {
        public readonly List<string> Said = [];
        public int Refreshed;
        public bool Disposed;

        public event Action? Missing;

        public bool IsThere { get; set; } = true;

        public void StayAway() => Missing?.Invoke();

        public bool Mute;

        public void Say(string text)
        {
            if (Mute) { throw new InvalidOperationException(); }
            Said.Add(text);
        }

        public void RefreshLook() => Refreshed++;

        public void Dispose() => Disposed = true;
    }

    private sealed class Handle : IDisposable
    {
        public bool Disposed;

        public void Dispose() => Disposed = true;
    }

    private sealed class Rig : IDisposable
    {
        public readonly FakeWindow Window = new();
        public readonly FakeTray Tray = new();
        public readonly Handle Single = new();
        public readonly Handle Watch = new();
        public bool AnotherCopyRuns;
        public Action? ShowRequested;
        public Action? CloseRequested;
        public Action? OnAcquire;
        public Action? Changed;
        public AppShell<FakeWindow>? TrayGot;
        public int ShutdownCalls;
        public int StartupRefreshes;
        public Exception? StartupThrows;
        public Exception? TrayThrows;
        public int WindowsMade;
        public int TraysMade;
        public readonly AppShell<FakeWindow> Shell;

        public void Dispose() => Shell.Dispose();

        public Rig()
        {
            Shell = new AppShell<FakeWindow>(new ShellParts<FakeWindow>(
                (show, close) =>
                {
                    (ShowRequested, CloseRequested) = (show, close);
                    OnAcquire?.Invoke();
                    return AnotherCopyRuns ? null : Single;
                },
                () =>
                {
                    WindowsMade++;
                    return Window;
                },
                shell =>
                {
                    TraysMade++;
                    TrayGot = shell;
                    return TrayThrows is null ? Tray : throw TrayThrows;
                },
                changed =>
                {
                    Changed = changed;
                    return Watch;
                },
                () =>
                {
                    StartupRefreshes++;
                    if (StartupThrows is not null) { throw StartupThrows; }
                },
                () => ShutdownCalls++,
                Note));
        }
    }

    [Fact]
    public void ARunWithNoArgumentsShowsTheWindowAndPutsTheIconInTheTray()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([]));
        Assert.Equal(["show"], rig.Window.Calls);
        Assert.Equal((1, 1), (rig.WindowsMade, rig.TraysMade));
        Assert.Same(rig.Shell, rig.TrayGot);   // the tray's entries reach the window through the shell
        Assert.Equal(1, rig.StartupRefreshes);   // the sign-in choice, if on, is pointed at this program
    }

    [Theory]
    [InlineData("--tray")]
    [InlineData("--TRAY")]
    public void StartedAtSignInWithTheTrayArgumentThereIsOnlyTheTrayIcon(string argument)
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([argument]));
        Assert.Empty(rig.Window.Calls);   // no window
        Assert.False(rig.Window.IsVisible);
        Assert.Equal(1, rig.TraysMade);   // but the icon is there
    }

    [Theory]
    [InlineData()]
    [InlineData("--tray")]
    public void ATrayThatCannotBeMadeLeavesTheWindowAndTheErrorReachesTheApp(params string[] args)
    {
        InvalidOperationException refused = new("refused");
        using Rig rig = new() { TrayThrows = refused };
        Assert.Same(refused, Assert.Throws<InvalidOperationException>(() => rig.Shell.Start(args)));
        Assert.Equal(["show"], rig.Window.Calls);
        Assert.True(rig.Window.Close());        // hidden, nothing could bring it back: closing it ends the app
        Assert.Equal(1, rig.ShutdownCalls);
    }

    [Fact]
    public void StartedAtSignInTheWindowStaysHiddenUntilTheIconHasBeenMissingForLong()
    {
        using Rig rig = new() { Tray = { IsThere = false } };
        Assert.True(rig.Shell.Start(["--tray"]));
        Assert.Empty(rig.Window.Calls);
        rig.Tray.StayAway();
        Assert.Equal(["show"], rig.Window.Calls);
    }

    [Fact]
    public void AMissingIconLeavesAnOpenWindowAloneAndAnAppThatIsEndingClosed()
    {
        using Rig rig = new() { Tray = { IsThere = false } };
        Assert.True(rig.Shell.Start([]));
        rig.Tray.StayAway();
        Assert.Equal(["show"], rig.Window.Calls);
        rig.Window.Hide();
        rig.Shell.OnSessionEnding();
        rig.Tray.StayAway();
        Assert.Equal(["show", "hide"], rig.Window.Calls);
    }

    [Fact]
    public void ANoteThatCannotBeShownDoesNotStopTheWindowFromHiding()
    {
        using Rig rig = new() { Tray = { Mute = true } };
        Assert.True(rig.Shell.Start([]));
        Assert.False(rig.Window.Close());
        Assert.False(rig.Window.IsVisible);
        Assert.Equal(0, rig.ShutdownCalls);
    }

    [Fact]
    public void ClosingTheWindowWithNoIconInTheTrayEndsTheApp()
    {
        using Rig rig = new() { Tray = { IsThere = false } };
        Assert.True(rig.Shell.Start([]));
        Assert.True(rig.Window.Close());
        Assert.Equal(1, rig.ShutdownCalls);
        Assert.DoesNotContain("hide", rig.Window.Calls);
        Assert.Empty(rig.Tray.Said);
    }

    [Fact]
    public void OtherArgumentsDoNotHideTheWindow()
    {
        Assert.False(AppShell.StartsInTray(["--other", "tray", "-tray"]));
        Assert.True(AppShell.StartsInTray(["--other", "--tray"]));
        Assert.False(AppShell.StartsInTray([]));
        Assert.Equal("--tray", Sgc.Core.StartWithWindows.TrayArgument);   // the argument the sign-in command carries
    }

    [Fact]
    public void AShellNeedsTheAppsNoteAboutClosingToTheTray()
    {
        static ShellParts<FakeWindow> With(string note) =>
            new((_, _) => null, () => new FakeWindow(), _ => new FakeTray(), _ => new Handle(), () => { }, () => { }, note);
        Assert.Throws<ArgumentException>(() => new AppShell<FakeWindow>(With(" ")));
        Assert.Throws<ArgumentNullException>(() => new AppShell<FakeWindow>(null!));
    }

    [Fact]
    public void HandingOverLetsGoOfTheLockBeforeTheOtherCopyStartsThenEndsThisOne()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([]));
        bool lockHeldWhenOtherStarted = true;
        Assert.True(rig.Shell.HandOver(() =>
        {
            lockHeldWhenOtherStarted = !rig.Single.Disposed;
            return true;
        }));
        Assert.False(lockHeldWhenOtherStarted);   // the other copy would otherwise find the lock held, ask this one to show itself and end
        Assert.Equal(1, rig.ShutdownCalls);
        Assert.True(rig.Shell.IsExiting);
    }

    [Fact]
    public void WhenTheOtherCopyWillNotStartThisOneCarriesOnAndTakesTheLockAgain()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([]));
        int acquires = 0;
        rig.OnAcquire = () => acquires++;
        Assert.False(rig.Shell.HandOver(() => false));
        Assert.Equal(1, acquires);
        Assert.Equal(0, rig.ShutdownCalls);
        Assert.False(rig.Shell.IsExiting);
        using IDisposable places = Placement.UseFile(Path.Combine(Path.GetTempPath(),
            "sgc-shell-" + Guid.NewGuid().ToString("N"), "windows.json"));
        rig.CloseRequested!();                       // the lock taken again answers setup as the first did
        Assert.Equal(1, rig.ShutdownCalls);
        Assert.False(Placement.Saves);
    }

    [Fact]
    public void WhenTheOtherCopyWillNotStartAndAThirdTookTheLockThisOneEndsRatherThanRunUnlocked()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start([]));
        rig.OnAcquire = () => rig.AnotherCopyRuns = true;   // a third copy took the lock while this one had let go of it
        Assert.True(rig.Shell.HandOver(() => false));
        Assert.Equal(1, rig.ShutdownCalls);   // the third copy was asked to show itself; this one never runs without the lock
        Assert.True(rig.Shell.IsExiting);
    }

    [Fact]
    public void ASecondCopyMakesNothingAndTheAppEnds()
    {
        using Rig rig = new() { AnotherCopyRuns = true };
        Assert.False(rig.Shell.Start([]));
        Assert.Equal((0, 0), (rig.WindowsMade, rig.TraysMade));   // its tray icon is the one
        Assert.Equal(0, rig.StartupRefreshes);
        Assert.Null(rig.TrayGot);
        Assert.False(rig.Shell.WindowOpen);
        rig.Shell.Dispose();   // nothing to let go of
    }

    [Fact]
    public void ASecondCopyAskingShowsTheFirstOnesWindowRestoredAndInFront()
    {
        using Rig rig = new();
        Assert.True(rig.Shell.Start(["--tray"]));
        rig.Window.IsMinimised = true;
        rig.ShowRequested!();
        Assert.Equal(["show", "restore", "activate"], rig.Window.Calls);
        rig.Window.Calls.Clear();
        rig.ShowRequested!();   // not minimised: shown and in front, no restore
        Assert.Equal(["show", "activate"], rig.Window.Calls);
    }

    [Fact]
    public void ARequestBeforeTheWindowExistsDoesNothing()
    {
        using Rig rig = new() { AnotherCopyRuns = true };
        _ = rig.Shell.Start([]);
        rig.ShowRequested!();   // a copy that never got the lock: no window to show
        rig.Shell.ShowWindowThen(_ => rig.Window.Calls.Add("then"));
        Assert.Empty(rig.Window.Calls);
    }

    [Fact]
    public void ClosingTheWindowHidesItToTheTrayAndTellsThemOnceInTheAppsWords()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        Assert.False(rig.Window.Close());            // not closed: cancelled
        Assert.False(rig.Window.IsVisible);          // hidden
        Assert.Equal([Note], rig.Tray.Said);
        rig.ShowRequested!();
        Assert.False(rig.Window.Close());
        Assert.Single(rig.Tray.Said);                // said once
        Assert.Equal(0, rig.ShutdownCalls);          // the app still runs
    }

    [Fact]
    public void CloseInTheTrayMenuEndsTheAppAndTheWindowThenReallyCloses()
    {
        using Rig rig = new();
        using IDisposable places = Placement.UseFile(Path.Combine(Path.GetTempPath(),
            "sgc-shell-" + Guid.NewGuid().ToString("N"), "windows.json"));
        _ = rig.Shell.Start([]);
        Assert.False(rig.Shell.IsExiting);
        rig.TrayGot!.CloseApp();
        Assert.Equal(1, rig.ShutdownCalls);
        Assert.True(rig.Shell.IsExiting);
        Assert.True(Placement.Saves);                // the windows keep their places as they close
        Assert.True(rig.Window.Close());             // WPF closing the window as the app ends: not held back
        Assert.Empty(rig.Tray.Said);
        Assert.DoesNotContain("hide", rig.Window.Calls);
    }

    [Fact]
    public void TheAppsSetupAskingItToCloseEndsItAsCloseInTheTrayMenuDoesButSavesNoPlaces()
    {
        using Rig rig = new();
        using IDisposable places = Placement.UseFile(Path.Combine(Path.GetTempPath(),
            "sgc-shell-" + Guid.NewGuid().ToString("N"), "windows.json"));
        _ = rig.Shell.Start(["--tray"]);
        Assert.True(Placement.Saves);
        rig.CloseRequested!();
        Assert.Equal(1, rig.ShutdownCalls);
        Assert.True(rig.Shell.IsExiting);
        Assert.False(Placement.Saves);               // setup may be removing the app: no file written behind it
        Assert.True(rig.Window.Close());             // the window then really closes, with no "still running in the tray" note
        Assert.Empty(rig.Tray.Said);
    }

    [Fact]
    public void WindowsLoggingOffNeverHasItsWayHeldUp()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        rig.Shell.OnSessionEnding();
        Assert.True(rig.Shell.IsExiting);
        Assert.True(rig.Window.Close());             // not cancelled, not hidden: the session ends
        Assert.Empty(rig.Tray.Said);
        Assert.Equal(0, rig.ShutdownCalls);          // Windows ends the app itself
    }

    [Fact]
    public void TheTrayEntriesBringTheWindowToTheFrontFirst()
    {
        using Rig rig = new();
        _ = rig.Shell.Start(["--tray"]);   // hidden to begin with
        rig.TrayGot!.ShowWindow();
        Assert.Equal(["show", "activate"], rig.Window.Calls);
        rig.Window.Calls.Clear();
        rig.Window.IsMinimised = true;
        rig.TrayGot.ShowWindowThen(w => w.Calls.Add("about"));
        Assert.Equal(["show", "restore", "activate", "about"], rig.Window.Calls);   // the window first, then what opens over it
        rig.Shell.Say("Hello.");
        Assert.Equal(["Hello."], rig.Tray.Said);
    }

    [Fact]
    public void AMinimisedOrHiddenWindowIsNotOpenForTheTrayBecauseItAsksNothingItself()
    {
        using Rig rig = new();
        Assert.False(rig.Shell.WindowOpen);              // no window yet
        _ = rig.Shell.Start([]);
        Assert.True(rig.Shell.WindowOpen);               // on screen: the window asks, the tray need not
        rig.Window.IsMinimised = true;
        Assert.True(rig.Window.IsVisible);               // WPF still calls it visible
        Assert.False(rig.Shell.WindowOpen);              // so the tray asks
        rig.Window.IsMinimised = false;
        Assert.True(rig.Shell.WindowOpen);               // restored: the window asks again
        rig.Window.Hide();
        Assert.False(rig.Shell.WindowOpen);              // hidden to the tray: the tray asks
        rig.Window.IsMinimised = true;
        Assert.False(rig.Shell.WindowOpen);
        Assert.False(AppShell.IsOpen(rig.Window));
    }

    [Fact]
    public void ASignInChoiceThatCannotBeRefreshedDoesNotStopTheApp()
    {
        foreach (Exception e in new Exception[] { new UnauthorizedAccessException(),
            new System.Security.SecurityException(), new IOException() })
        {
            using Rig rig = new() { StartupThrows = e };
            Assert.True(rig.Shell.Start([]));
            Assert.Equal(["show"], rig.Window.Calls);
            Assert.Equal(1, rig.TraysMade);
        }
    }

    [Fact]
    public void ChangesToTheThemeOrContrastReachTheTray()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        Assert.Equal(0, rig.Tray.Refreshed);
        rig.Changed!();
        rig.Changed!();
        Assert.Equal(2, rig.Tray.Refreshed);
    }

    [Fact]
    public void DisposeRemovesTheIconStopsWatchingAndLetsGoOfTheLock()
    {
        using Rig rig = new();
        _ = rig.Shell.Start([]);
        Assert.Equal(1, rig.Window.ClosingHandlers);
        rig.Shell.Dispose();
        Assert.True(rig.Tray.Disposed);
        Assert.True(rig.Watch.Disposed);
        Assert.True(rig.Single.Disposed);
        Assert.Equal(0, rig.Window.ClosingHandlers);   // the window no longer calls the shell
        rig.Shell.Dispose();                           // twice is harmless
        rig.Changed!();                                // a late change after the end reaches nothing
        Assert.Equal(0, rig.Tray.Refreshed);
        rig.ShowRequested!();                          // nor does a late request from a second copy
        Assert.DoesNotContain("activate", rig.Window.Calls);
        rig.Window.Hide();
        rig.Tray.StayAway();                           // nor does the icon
        Assert.False(rig.Window.IsVisible);
    }
}
