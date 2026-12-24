// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;

namespace Sgc.Shell.Tests;

/// <summary>When a window's place is written, and what happens when the file is damaged or cannot be written
/// (<see cref="Placement"/>).</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class PlacementSavingTests : PlacementTestBase
{
    private bool IsSaved => Finished() && File.Exists(PlacesFile);

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":\"1\",\"windows\":{}}")]
    [InlineData("{\"version\":1,\"windows\":{\"main\":7}}")]
    [InlineData("{\"version\":1,\"windows\":{\"main\":{\"left\":1}}}")]
    [InlineData("{\"version\":1,\"windows\":{\"main\":{\"left\":1e99,\"top\":0,\"right\":9,\"bottom\":9,\"maximized\":false}}}")]
    [InlineData("{\"version\":1,\"windows\":{\"main\":{\"left\":-14000,\"top\":-14000,\"right\":-14000,"
        + "\"bottom\":-14000,\"maximized\":false}}}")]
    [InlineData("{\"version\":2,\"windows\":{\"main\":{\"left\":-9500,\"top\":-9500,\"right\":-9000,"
        + "\"bottom\":-9000,\"maximized\":false}}}")]
    public void AFileThatIsDamagedOrOfAnotherVersionIsAsNoneAndTheNextCloseReplacesIt(string content) => Sta.Run(() =>
    {
        _ = Directory.CreateDirectory(_folder);
        File.WriteAllText(PlacesFile, content);
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        AssertAt(w, 60, 60);
        Put(w, 400, 200);
        Window again = desk.Reopen(w, MainWindow());
        AssertAt(again, 400, 200);
        again.Close();
        Assert.True(Finished());
        Assert.False(File.Exists(WindowPlacesFile.Unfinished(PlacesFile)));
    });

    [Fact]
    public void AFileThatCannotBeWrittenIsNoMatterToTheWindow() => Sta.Run(() =>
    {
        _ = Directory.CreateDirectory(PlacesFile);   // a folder stands where the file would
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        Put(w, 400, 200);
        bool quit = false;
        w.Closing += (_, e) =>
        {
            if (quit) { return; }
            e.Cancel = true;   // to the tray
            w.Hide();
        };
        w.Close();
        Assert.True(Finished());
        Assert.True(Directory.Exists(PlacesFile));
        Directory.Delete(PlacesFile);
        quit = true;
        w.Close();   // where it was: the place that was not written is written now
        Assert.Contains("main", Saved, StringComparison.Ordinal);
    });

    [Fact]
    public void ACloseThatOnlyHidesTheWindowSavesItsPlaceToo() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        bool quit = false;
        w.Closing += (_, e) =>
        {
            if (quit) { return; }
            e.Cancel = true;   // to the tray
            w.Hide();
        };
        Put(w, 400, 200);
        w.Close();
        Assert.True(IsSaved);
        string saved = Saved;
        quit = true;
        w.Close();   // and the app's end, with the window hidden, leaves that place as it is
        Assert.Equal(saved, Saved);
    });

    [Fact]
    public void OnceTheAppsSetupAskedItToCloseNoWindowSavesItsPlace() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        Window settings = desk.Open(new Window
        {
            Content = new Grid(),
            Width = 300,
            Height = 200,
            Owner = w,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Big.Left + 100,
            Top = Big.Top + 100
        });
        Placement.SetRemembers(settings, "settings");
        Put(w, 400, 200);
        Placement.StopSaving();
        w.Close();   // with the window it owns
        Assert.False(IsSaved);   // setup may be removing the app: nothing written behind it
        desk.StartAgain();
        Assert.True(Placement.Saves);   // the next run saves again
    });

    [Fact]
    public void AWindowThatWasNeverShownSavesNothing() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        MainWindow().Close();
        Assert.False(IsSaved);
    });

    private static Placement.Place PlaceAt(int left) => new(new Placement.PixelRect(left, 100, left + 480, 680), null, Maximized: false);

    /// <summary>A store whose writes say when they start, wait for <paramref name="go"/> and are recorded, with the thread each ran
    /// on.</summary>
    private Placement.PlaceStore HeldStore(ManualResetEventSlim started, ManualResetEventSlim go,
        List<(string Text, int Thread)> writes) => new(PlacesFile, (path, text) =>
    {
        started.Set();
        Assert.True(go.Wait(TimeSpan.FromSeconds(30)));
        lock (writes) { writes.Add((System.Text.Encoding.UTF8.GetString(text), Environment.CurrentManagedThreadId)); }
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, text);
    });

    [Fact]
    public void APlaceIsWrittenOffTheWindowsThreadAndAHideDoesNotWaitForTheDisk() => Sta.Run(() =>
    {
        using ManualResetEventSlim started = new(false), go = new(false);
        List<(string Text, int Thread)> writes = [];
        Placement.PlaceStore store = HeldStore(started, go, writes);
        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        store.Keep("main", PlaceAt(400));   // the disk is held: a write on this thread would not return
        took.Stop();
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(5), $"keeping a place took {took.Elapsed}");
        Assert.False(File.Exists(PlacesFile));
        go.Set();
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        (string text, int thread) = Assert.Single(writes);
        Assert.NotEqual(Environment.CurrentManagedThreadId, thread);
        Assert.Contains("400", text, StringComparison.Ordinal);
        Assert.Equal(PlaceAt(400), new Placement.PlaceStore(PlacesFile).Find("main"));
    });

    [Fact]
    public void TwoQuickHidesLeaveTheNewerPlace() => Sta.Run(() =>
    {
        using ManualResetEventSlim started = new(false), go = new(false);
        List<(string Text, int Thread)> writes = [];
        Placement.PlaceStore store = HeldStore(started, go, writes);
        store.Keep("main", PlaceAt(100));
        Assert.True(started.Wait(TimeSpan.FromSeconds(30)));   // its write is under way, and held
        store.Keep("main", PlaceAt(200));   // waits behind it
        store.Keep("main", PlaceAt(300));   // takes that one's turn
        go.Set();
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        Assert.Equal(PlaceAt(300), new Placement.PlaceStore(PlacesFile).Find("main"));
        Assert.Equal(2, writes.Count);   // the middle one is never written
        Assert.Contains("\"left\": 100", writes[0].Text, StringComparison.Ordinal);
        Assert.Contains("\"left\": 300", writes[1].Text, StringComparison.Ordinal);
    });

    [Fact]
    public void OnceStoppedAPlaceStillWaitingIsNotWritten() => Sta.Run(() =>
    {
        using ManualResetEventSlim started = new(false), go = new(false);
        List<(string Text, int Thread)> writes = [];
        Placement.PlaceStore store = HeldStore(started, go, writes);
        store.Keep("main", PlaceAt(100));
        Assert.True(started.Wait(TimeSpan.FromSeconds(30)));
        store.Keep("main", PlaceAt(200));   // still waiting when setup asks the app to close
        _ = Task.Run(() =>
        {
            Thread.Sleep(200);
            go.Set();
        });
        store.Stop(TimeSpan.FromSeconds(30));   // waits for the write under way
        store.Keep("main", PlaceAt(300));
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        (string text, _) = Assert.Single(writes);   // the one that was under way
        Assert.Contains("\"left\": 100", text, StringComparison.Ordinal);
    });

    [Fact]
    public void AWriteThatFailsIsTriedAgainAtTheNextKeepOfTheSamePlace() => Sta.Run(() =>
    {
        bool fail = true;
        int tries = 0;
        Placement.PlaceStore store = new(PlacesFile, (path, text) =>
        {
            tries++;
            if (fail) { throw new IOException("the disk is full"); }
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, text);
        });
        store.Keep("main", PlaceAt(400));
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        fail = false;
        store.Keep("main", PlaceAt(400));
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        Assert.Equal(2, tries);
        Assert.Equal(PlaceAt(400), new Placement.PlaceStore(PlacesFile).Find("main"));
    });
}
