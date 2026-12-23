// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Shell.Tests.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>Each key pressed on the tray icon does its work once, by the messages Windows 10 sends for it or by the mouse's.</summary>
public sealed class TrayKeysTests
{
    private static readonly TimeSpan Later = TrayKeys.OnePress + TimeSpan.FromMilliseconds(1);

    private readonly ManualClock _clock = new();
    private readonly List<System.Drawing.Point> _shown = [];
    private int _acts;
    private TimeSpan _takes;
    private ContextMenu? _menu;

    private TrayKeys Keys()
    {
        TrayKeys? keys = null;
        keys = new TrayKeys(() => { _acts++; _clock.Advance(_takes); }, () => Guid.NewGuid(), Show, () => _menu, _clock, _ => false);
        return keys;

        void Show(System.Drawing.Point at)
        {
            if (keys!.MenuOpens()) { _shown.Add(at); }   // as the package does: it asks before it opens the menu
            _clock.Advance(_takes);
        }
    }

    // the package's own opening, on the message of the right mouse button
    private void RightClick(TrayKeys keys)
    {
        if (keys.MenuOpens()) { _shown.Add(default); }
    }

    [Fact]
    public void EnterAndSpaceOnWindows10ActOnceEach()
    {
        TrayKeys keys = Keys();
        keys.Select();
        keys.Select();   // Enter comes twice
        Assert.Equal(1, _acts);
        _clock.Advance(Later);
        keys.Select();   // Space
        Assert.Equal(2, _acts);
    }

    [Fact]
    public void TheSecondMessageOfEnterIsKnownAfterSlowWorkToo()
    {
        _takes = TimeSpan.FromSeconds(2);
        TrayKeys keys = Keys();
        keys.Select();
        keys.Select();
        Assert.Equal(1, _acts);
    }

    [Fact]
    public void ASecondMessageThatComesDuringTheWorkIsTheSamePress()
    {
        TrayKeys? keys = null;
        keys = new TrayKeys(() =>
        {
            _acts++;
            _clock.Advance(Later);
            if (_acts < 5) { keys!.Select(); }
        }, () => Guid.NewGuid(), _ => { }, () => null, _clock, _ => false);
        keys.Select();
        Assert.Equal(1, _acts);
    }

    [Fact]
    public void AKeyOnWindows11IsAClickAndActsOnce()
    {
        TrayKeys keys = Keys();
        keys.Click();
        Assert.Equal(1, _acts);
        keys.Select();   // should Windows send both
        Assert.Equal(1, _acts);
        _clock.Advance(Later);
        keys.Select();
        keys.Click();    // in the other order
        Assert.Equal(2, _acts);
    }

    [Fact]
    public void TwoQuickClicksAreTwo()
    {
        TrayKeys keys = Keys();
        keys.Click();
        keys.Click();
        Assert.Equal(2, _acts);
        RightClick(keys);
        keys.Menu();     // the end of the first right click
        RightClick(keys);
        keys.Menu();
        Assert.Equal(2, _shown.Count);
    }

    [Fact]
    public void AKeyHeldDownActsOnce()
    {
        TrayKeys keys = Keys();
        for (int i = 0; i < 20; i++)
        {
            keys.Select();
            _clock.Advance(TimeSpan.FromMilliseconds(100));
        }
        Assert.Equal(1, _acts);
    }

    [Fact]
    public void TheMenuKeyOpensTheMenuOnceAndByTheClockForAnIconWindowsDoesNotKnow()
    {
        TrayKeys keys = Keys();
        keys.Menu();
        System.Drawing.Point at = Assert.Single(_shown);
        System.Windows.Point corner = System.Windows.SystemParameters.WorkArea.BottomRight;
        Assert.Equal(new System.Drawing.Point((int)corner.X, (int)corner.Y), at);
        RightClick(keys);   // Windows 11 sends a key as a right click, in whichever order
        Assert.Single(_shown);
        _clock.Advance(Later);
        RightClick(keys);
        keys.Menu();
        Assert.Equal(2, _shown.Count);
        Assert.Equal(0, _acts);
    }

    /// <summary>WPF lets the keyboard into a menu only while a window of the thread has it. The tray package puts the menu itself in front, which a test cannot: this window stands in.</summary>
    private static Window WithTheKeyboard()
    {
        Button button = new() { Content = "Start" };
        Window window = new() { Title = "Sample App", Content = button, Width = 300, Height = 200 };
        Looks.ShowOutOfSight(window);
        Assert.Same(button, Keyboard.Focus(button));
        return window;
    }

    [Fact]
    [Trait("Tier", "Window")]
    public void TheKeyboardIsOnTheFirstEntryOfAMenuOpenedByAKey() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Window window = WithTheKeyboard();
        MenuItem first = new() { Header = "Open" };
        _menu = new ContextMenu { Items = { new Label { Content = "Not sharing yet", Focusable = false }, first, new MenuItem { Header = "Close" } } };
        int opened = 0;
        PartSheet.LetHoldTheMouse(_menu);
        TrayKeys keys = new(() => { }, () => Guid.NewGuid(), _ => { opened++; _menu.IsOpen = true; }, () => _menu, _clock, _ => false);
        keys.Menu();
        Assert.True(Sta.Until(() => ReferenceEquals(Keyboard.FocusedElement, first)), $"the keyboard is on {Keyboard.FocusedElement}");
        _clock.Advance(Later);
        keys.Menu();        // the end of a right click whose menu took long to open
        Assert.Equal(1, opened);
        _menu.IsOpen = false;
        window.Close();
    });

    /// <summary>Windows 11 has a key on the icon open the menu as a right click does; only the pointer, which is elsewhere, tells the two apart.</summary>
    [Fact]
    [Trait("Tier", "Window")]
    public void ARightClickPutsTheKeyboardInTheMenuWhenThePointerIsNotOnTheIcon() => RightClickWithThePointer(away: true);

    [Fact]
    [Trait("Tier", "Window")]
    public void ARightClickOnTheIconChoosesNoEntry() => RightClickWithThePointer(away: false);

    private void RightClickWithThePointer(bool away) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Window window = WithTheKeyboard();
        MenuItem first = new() { Header = "Open" };
        _menu = new ContextMenu { Items = { first, new MenuItem { Header = "Close" } } };
        PartSheet.LetHoldTheMouse(_menu);
        TrayKeys keys = new(() => { }, () => Guid.NewGuid(), _ => Assert.Fail("a second menu"), () => _menu, _clock, _ => away);
        Assert.True(keys.MenuOpens());
        _menu.IsOpen = true;
        _clock.Advance(Later);
        keys.Menu();                        // the message that ends the right click, late: the menu took long to open
        Assert.Equal(away, Sta.Until(() => ReferenceEquals(Keyboard.FocusedElement, first), TimeSpan.FromSeconds(away ? 10 : 1)));
        Assert.True(keys.MenuOpens(), "a second right click straight after was lost");
        _menu.IsOpen = false;
        window.Close();
    });
}
