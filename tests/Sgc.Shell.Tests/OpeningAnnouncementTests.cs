// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Sgc.Core;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests;

/// <summary>
/// A window that already knows its state says it when it opens:
/// a screen reader reads out a new window's title and the control in focus, and neither is the state.
/// </summary>
public sealed class OpeningAnnouncementTests
{
    // long enough for an opening to have been said
    private static readonly TimeSpan Quiet = LiveRegion.OpeningStep + LiveRegion.OpeningStep + LiveRegion.OpeningStep;

    private static (Window Window, StatusHero Hero, Button Button) Sample()
    {
        Sta.UseDispatcherContext();
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = "Stopped", Line = "Start when you are ready.", Focusable = true };
        Button button = new() { Content = "Start" };
        Window window = new() { Title = "Sample App", Content = new StackPanel { Children = { hero, button } }, Width = 300, Height = 300 };
        FocusManager.SetFocusedElement(window, button);
        return (window, hero, button);
    }

    [Fact]
    [Trait("Tier", "Window")]
    public void AScreenReadersOwnConnectionHearsTheStateOnceAsTheWindowOpens() => Sta.Run(() =>
    {
        (Window window, _, Button button) = Sample();
        Looks.ShowOutOfSight(window);
        IntPtr handle = new WindowInteropHelper(window).Handle;
        ConcurrentQueue<string> heard = new();
        // UI Automation's client, as a screen reader is one: on a thread of its own, since it asks this one
        AutomationEventHandler told = (sender, _) => heard.Enqueue(((AutomationElement)sender).Current.Name);
        AutomationElement? root = null;
        Task listening = Task.Run(() =>
        {
            root = AutomationElement.FromHandle(handle);
            Automation.AddAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, root, TreeScope.Subtree, told);
        });
        Assert.True(Sta.Until(() => listening.IsCompleted));
        listening.GetAwaiter().GetResult();
        try
        {
            Assert.True(Sta.Until(() => !heard.IsEmpty), "the state was not said as the window opened");
            _ = Sta.Until(() => false, Quiet);
            // one event, by WPF alone: a client in the program it listens to is handed it more than once
            UIElementAutomationPeer.CreatePeerForElement(button).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            Assert.True(Sta.Until(() => heard.Contains("Start")));
            _ = Sta.Until(() => false, Quiet);
            Assert.Equal(["Start", "Stopped. Start when you are ready."], heard.Distinct().Order(StringComparer.Ordinal));
            Assert.Equal(heard.Count(said => said == "Start"), heard.Count(said => said != "Start"));
        }
        finally
        {
            Task leaving = Task.Run(() => Automation.RemoveAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent,
                root!, told));
            _ = Sta.Until(() => leaving.IsCompleted);
            window.Close();
        }
    });

    [Fact]
    public void TheStateIsSaidOnceAndIsTheOneTheWindowHasByThen() => Sta.Run(() =>
    {
        (Window window, StatusHero hero, _) = Sample();
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Looks.ShowOutOfSight(window);
        // known a moment after it opened: part of the opening, not a second announcement
        hero.Headline = "Ready";
        Assert.True(Sta.Until(() => heard.Count > 0));
        _ = Sta.Until(() => heard.Count > 1, Quiet);
        Assert.Same(hero, Assert.Single(heard));
        hero.Headline = "Sharing";                                // later news is said as ever
        Assert.True(Sta.Until(() => heard.Count == 2));
        window.Close();
    });

    [Fact]
    public void AWindowsOwnWordsAreSaidOnceAsItOpens() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TextBlock words = new() { Text = "Welcome." };
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        Window window = new() { Title = "Sample App", Content = words, Width = 300, Height = 300 };
        _ = Assert.Throws<ArgumentNullException>(() => LiveRegion.AnnounceOnOpening(window, null!));
        LiveRegion.AnnounceOnOpening(window, words);
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Looks.ShowOutOfSight(window);
        Assert.True(Sta.Until(() => heard.Count > 0));
        _ = Sta.Until(() => heard.Count > 1, Quiet);
        Assert.Same(words, Assert.Single(heard));
        window.Close();
    });

    [Fact]
    public void AStatementTheKeyboardStartsOnIsLeftToTheFocusToSay() => Sta.Run(() =>
    {
        (Window window, StatusHero hero, _) = Sample();
        FocusManager.SetFocusedElement(window, hero);
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Looks.ShowOutOfSight(window);
        Assert.False(Sta.Until(() => heard.Count > 0, Quiet), "the statement in focus was announced as well");
        hero.Headline = "Ready";
        Assert.True(Sta.Until(() => heard.Count == 1));
        window.Close();
    });

    [Fact]
    public void AWindowShownAgainSaysItsStateAgain() => Sta.Run(() =>
    {
        (Window window, StatusHero hero, _) = Sample();
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Looks.ShowOutOfSight(window);
        Assert.True(Sta.Until(() => heard.Count == 1));
        window.Hide();                                            // closed to the tray
        hero.Headline = "Ready";                                  // what happens there is not said
        Assert.False(Sta.Until(() => heard.Count > 1, Quiet));
        window.Show();
        Assert.True(Sta.Until(() => heard.Count == 2), "opened from the tray, the window did not say its state");
        _ = Sta.Until(() => heard.Count > 2, Quiet);
        Assert.Equal(2, heard.Count);
        window.Close();
    });

    [Fact]
    public void AChangeUnderAnotherWindowIsSaidOnceThatWindowHasClosed() => Sta.Run(() =>
    {
        (Window window, StatusHero hero, _) = Sample();
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Looks.ShowOutOfSight(window);
        Assert.True(Sta.Until(() => heard.Count == 1));
        using (ModalOwner.Hold(window))
        {
            hero.Headline = "Sharing";
            Assert.False(Sta.Until(() => heard.Count > 1, Quiet), "the window behind spoke over the one in front");
        }
        Assert.True(Sta.Until(() => heard.Count == 2));
        using (ModalOwner.Hold(window)) { }                       // nothing changed under this one
        Assert.False(Sta.Until(() => heard.Count > 2, Quiet));
        using (ModalOwner.Hold(window))
        {
            hero.Headline = "Stopped";
            _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(100));
            hero.Headline = "Sharing";                            // there and back: no news
        }
        Assert.False(Sta.Until(() => heard.Count > 2, Quiet));
        window.Close();
    });

    [Fact]
    public void NewsUnderAnotherWindowOutlastsALineThatChangesQuietly() => Sta.Run(() =>
    {
        (Window window, StatusHero hero, _) = Sample();
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Looks.ShowOutOfSight(window);
        Assert.True(Sta.Until(() => heard.Count == 1));
        using (ModalOwner.Hold(window))
        {
            hero.Headline = "Sharing";
            _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(100));
            hero.SetLineQuietly("It started just now.");           // a note about a button press has expired
        }
        Assert.True(Sta.Until(() => heard.Count == 2), "the news was lost");
        window.Close();
    });

    [Fact]
    public void AStateThatChangedAndChangedBackUnderAnotherWindowIsNotSaidAgain() => Sta.Run(() =>
    {
        (Window window, StatusHero hero, _) = Sample();
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Looks.ShowOutOfSight(window);
        Assert.True(Sta.Until(() => heard.Count == 1));
        string before = hero.Headline;
        using (ModalOwner.Hold(window))
        {
            hero.Headline = "Sharing";
            _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(100));
            hero.Headline = before;
            _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(100));
            hero.SetLineQuietly("It started just now.");           // a note about a button press has expired
        }
        Assert.False(Sta.Until(() => heard.Count > 1, Quiet), "the same state was said twice");
        window.Close();
    });

    [Fact]
    public void AWindowShownAgainAndCoveredAtOnceSaysItsStateAfterwards() => Sta.Run(() =>
    {
        (Window window, _, _) = Sample();
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Looks.ShowOutOfSight(window);
        Assert.True(Sta.Until(() => heard.Count == 1));
        window.Hide();
        window.Show();
        using (ModalOwner.Hold(window)) { Assert.False(Sta.Until(() => heard.Count > 1, Quiet)); }
        Assert.True(Sta.Until(() => heard.Count == 2), "the state of the window opened again was not said");
        window.Close();
    });

    [Fact]
    public void AWindowClosedBeforeAnybodyListensSaysNothing() => Sta.Run(() =>
    {
        (Window window, StatusHero hero, _) = Sample();
        Looks.ShowOutOfSight(window);
        bool? told = null;
        LiveRegion.WhenOpened(hero, heard => told = heard);
        window.Close();
        Assert.True(Sta.Until(() => told is not null));
        Assert.False(told);
    });
}
