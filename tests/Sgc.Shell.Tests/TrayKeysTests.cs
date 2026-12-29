// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Sgc.Shell.Tests.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>Each key pressed on the tray icon does its work once, by the messages Windows 10 sends for it or by the mouse's.</summary>
public sealed class TrayKeysTests
{
    private static readonly TimeSpan Usual = TrayKeys.Held(1, 31);   // as Windows sets it
    private static readonly TimeSpan Later = Usual + TimeSpan.FromMilliseconds(1);

    private readonly ManualClock _clock = new();
    private readonly List<System.Drawing.Point> _shown = [];
    private int _acts;
    private TimeSpan _takes;
    private ContextMenu? _menu;

    private TrayKeys Keys()
    {
        TrayKeys? keys = null;
        keys = new TrayKeys(() =>
        {
            _acts++;
            _clock.Advance(_takes);
        }, () => Guid.NewGuid(), Show, () => _menu, _clock, _ => false, () => Usual);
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
        }, () => Guid.NewGuid(), _ => { }, () => null, _clock, _ => false, () => Usual);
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

    /// <summary>The messages of Windows 10 while a notification shows, as recorded there: its click comes first, the icon's own 60 ms later.</summary>
    [Fact]
    public void ARightClickWhileANotificationShowsOpensTheMenuOnly()
    {
        TrayKeys keys = KeysWithTheNotice(pointerOn: true);
        RightClick(keys);
        keys.Menu();
        Assert.Equal((0, 1), (_acts, _shown.Count));
    }

    [Fact]
    public void ALeftClickWhileANotificationShowsActsOnce()
    {
        TrayKeys keys = KeysWithTheNotice(pointerOn: true);
        keys.Click();
        Assert.Equal((1, 0), (_acts, _shown.Count));
    }

    [Fact]
    public void AClickOnTheNotificationItselfActs()
    {
        _ = KeysWithTheNotice(pointerOn: false);
        Assert.Equal((1, 0), (_acts, _shown.Count));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void TheNotificationCanHaveAnActionOfItsOwn(bool pointerOn, int own)
    {
        int opened = 0;
        TrayKeys keys = new(() => _acts++, () => Guid.NewGuid(), _shown.Add, () => null, _clock, _ => !pointerOn, () => Usual,
            _ => pointerOn, () => "NotifyIconOverflowWindow");
        keys.Notice(() => opened++);
        Assert.Equal((0, own), (_acts, opened));
    }

    [Theory]
    [InlineData("Shell_TrayWnd", 0)]
    [InlineData("NotifyIconOverflowWindow", 0)]
    [InlineData("TopLevelWindowForOverflowXamlIsland", 0)]
    [InlineData("Windows.UI.Core.CoreWindow", 1)]   // the notification, over the icon in its open box
    [InlineData("", 1)]
    public void AtTheIconsPlaceTheNotificationsClickActsUnlessTheIconIsWhatIsSeen(string underPointer, int acts)
    {
        _ = KeysWithTheNotice(pointerOn: true, underPointer);
        Assert.Equal((acts, 0), (_acts, _shown.Count));
    }

    [Fact]
    public void TheWindowSeenAtAPlaceIsKnownByItsClass() => Sta.Run(() =>
    {
        Window w = new() { Width = 300, Height = 200, Left = 0, Top = 0, Topmost = true, ShowActivated = false };
        w.Show();
        Point middle = w.PointToScreen(new Point(100, 60));
        string seen = TrayKeys.WindowAt((int)middle.X, (int)middle.Y);
        w.Close();
        Assert.StartsWith("HwndWrapper", seen, StringComparison.Ordinal);
        Assert.Equal(string.Empty, TrayKeys.WindowAt(-32000, -32000));
    });

    private TrayKeys KeysWithTheNotice(bool pointerOn, string underPointer = "NotifyIconOverflowWindow")
    {
        TrayKeys keys = new(() => _acts++, () => Guid.NewGuid(), _shown.Add, () => null, _clock, _ => !pointerOn, () => Usual,
            _ => pointerOn, () => underPointer);
        keys.Notice();
        _clock.Advance(TimeSpan.FromMilliseconds(60));
        return keys;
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

    /// <summary>Windows waits for the person's own delay before it repeats a held key, then sends it again at their own speed. The first
    /// repeat comes a second after the press at the slowest.</summary>
    [Theory]
    [InlineData(0, 31, 250, 33)]
    [InlineData(1, 31, 500, 33)]
    [InlineData(3, 31, 1000, 33)]
    [InlineData(0, 0, 250, 400)]
    [InlineData(3, 0, 1000, 400)]
    public void AKeyHeldDownActsOnceAtWindowsOwnDelayAndSpeed(int delay, int speed, int first, int each)
    {
        int menus = 0;
        TrayKeys keys = new(() => _acts++, () => Guid.NewGuid(), _ => menus++, () => null, _clock, _ => false,
            () => TrayKeys.Held(delay, speed));
        for (int i = 0; i < 20; i++)
        {
            keys.Select();
            keys.Menu();
            _clock.Advance(TimeSpan.FromMilliseconds((i == 0 ? first : each) * 1.1));   // as much as a keyboard may be off
        }
        Assert.Equal((1, 1), (_acts, menus));
        _clock.Advance(TrayKeys.Held(delay, speed));
        keys.Select();   // let go, and pressed again
        Assert.Equal(2, _acts);
    }

    /// <summary>A click soon after a key is a click: only a message of the same press is left out.</summary>
    [Fact]
    public void AClickIsNotHeldBackByAKeyForLongerThanOnePress()
    {
        TrayKeys keys = Keys();
        keys.Select();
        _clock.Advance(TrayKeys.OnePress + TimeSpan.FromMilliseconds(1));
        keys.Click();
        Assert.Equal(2, _acts);
    }

    // where the menu opens is the corner of the real screen
    [Fact]
    [Trait("Screen", "Size")]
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

    /// <summary>WPF lets the keyboard into a menu only while a window of the thread has it. The tray package puts the menu itself in front,
    /// which a test cannot: this window stands in.</summary>
    private static Window WithTheKeyboard()
    {
        Window window = OnShow();
        TakesTheKeyboard(window);
        return window;
    }

    private static Window OnShow()
    {
        Window window = new() { Title = "Sample App", Content = new Button { Content = "Start" }, Width = 300, Height = 200 };
        Looks.ShowOutOfSight(window);
        return window;
    }

    private static void TakesTheKeyboard(Window window) => Assert.Same(window.Content, Keyboard.Focus((Button)window.Content));

    [Fact]
    [Trait("Tier", "Window")]
    public void TheKeyboardIsOnTheFirstEntryOfAMenuOpenedByAKey() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Window window = WithTheKeyboard();
        MenuItem first = new() { Header = "Open" };
        _menu = new ContextMenu
        {
            Items = { new Label { Content = "Not sharing yet", Focusable = false }, first, new MenuItem { Header = "Close" } },
        };
        int opened = 0;
        PartSheet.LetHoldTheMouse(_menu);
        TrayKeys keys = new(() => { }, () => Guid.NewGuid(), _ =>
        {
            opened++;
            _menu.IsOpen = true;
        }, () => _menu, _clock, _ => false, () => Usual);
        keys.Menu();
        Assert.True(Sta.Until(() => ReferenceEquals(Keyboard.FocusedElement, first)), $"the keyboard is on {Keyboard.FocusedElement}");
        _clock.Advance(Later);
        keys.Menu();        // the end of a right click whose menu took long to open
        Assert.Equal(1, opened);
        _menu.IsOpen = false;
        window.Close();
    });

    /// <summary>Windows 11 has a key on the icon open the menu as a right click does;
    /// only the pointer, which is elsewhere, tells the two apart.</summary>
    [Fact]
    [Trait("Tier", "Window")]
    public void ARightClickPutsTheKeyboardInTheMenuWhenThePointerIsNotOnTheIcon() => RightClickWithThePointer(away: true);

    [Fact]
    [Trait("Tier", "Window")]
    public void ARightClickOnTheIconChoosesNoEntryAndTheMenuTakesTheArrowsAndEsc() => RightClickWithThePointer(away: false);

    private static void Press(Key key)
    {
        IInputElement at = Keyboard.FocusedElement;
        PresentationSource source = PresentationSource.FromVisual((System.Windows.Media.Visual)at);
        at.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    /// <summary>A window that opened behind another program's has the keyboard of the app's own thread all the same. WPF closes a menu that
    /// took it from there once the tray package puts the menu in front.</summary>
    [Theory]
    [Trait("Tier", "Window")]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(false, false, true)]
    public void TheMenuStaysAlsoWhenTheWindowWasNeverInFront(bool byKey, bool neverInFront, bool clickElsewhere) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Window window = OnShow();
        TextBox typed = new();
        window.Content = new StackPanel { Children = { new Button { Content = "Start" }, typed } };
        window.UpdateLayout();
        Assert.Same(typed, Keyboard.Focus(typed));
        if (!neverInFront) { PlainWindow.Use(IntPtr.Zero); }
        MenuItem first = new() { Header = "Open" };
        ContextMenu menu = new() { Items = { first, new MenuItem { Header = "Close" } } };
        PartSheet.LetHoldTheMouse(menu);
        TrayKeys? keys = null;
        keys = new TrayKeys(() => { }, () => Guid.NewGuid(), _ => Open(), () => menu, _clock, _ => false, () => Usual);
        if (byKey) { keys.Menu(); } else { Open(); }
        IInputElement holds = byKey ? first : menu;
        Assert.True(Sta.Until(() => ReferenceEquals(Keyboard.FocusedElement, holds), TimeSpan.FromSeconds(3)),
            $"the menu is {(menu.IsOpen ? "open" : "closed")}, the keyboard is on {Keyboard.FocusedElement}");
        Assert.True(menu.IsOpen);
        if (clickElsewhere) { PlainWindow.TellAnotherProgramIsUsed(HandleOf(menu)); } else { Press(Key.Escape); }
        Assert.True(Sta.Until(() => !menu.IsOpen, TimeSpan.FromSeconds(3)), "the menu did not close");
        PlainWindow.Use(new WindowInteropHelper(window).Handle);   // as Windows does when the person comes back to it
        Assert.Same(typed, Keyboard.FocusedElement);
        window.Close();

        void Open()   // as the package does
        {
            Assert.True(keys!.MenuOpens());
            menu.IsOpen = true;
            PlainWindow.Use(HandleOf(menu));
        }

        static IntPtr HandleOf(ContextMenu menu) => ((HwndSource)PresentationSource.FromVisual(menu)).Handle;
    });

    private void RightClickWithThePointer(bool away) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Window window = OnShow();
        MenuItem first = new() { Header = "Open" };
        _menu = new ContextMenu { Items = { first, new MenuItem { Header = "Close" } } };
        PartSheet.LetHoldTheMouse(_menu);
        TrayKeys keys = new(() => { }, () => Guid.NewGuid(), _ => Assert.Fail("a second menu"), () => _menu,
            _clock, _ => away, () => Usual);
        // as in the tray: no window of the app has the keyboard while the menu opens, and the package brings it just after
        Assert.True(keys.MenuOpens());
        _menu.IsOpen = true;
        Assert.False(_menu.IsKeyboardFocusWithin);
        TakesTheKeyboard(window);
        _clock.Advance(Later);
        keys.Menu();                        // the message that ends the right click, late: the menu took long to open
        IInputElement holds = away ? first : _menu;
        Assert.True(Sta.Until(() => ReferenceEquals(Keyboard.FocusedElement, holds)), $"the keyboard is on {Keyboard.FocusedElement}");
        Assert.Equal(away, first.IsHighlighted);
        if (!away)
        {
            Press(Key.Down);
            Assert.True(first.IsHighlighted, "Down did not mark the first entry");
        }
        Assert.True(keys.MenuOpens(), "a second right click straight after was lost");
        Press(Key.Escape);
        Assert.False(_menu.IsOpen, "Esc did not close the menu");
        window.Close();
    });
}
