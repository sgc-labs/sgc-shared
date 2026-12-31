// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Xml.Linq;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.Tray;

namespace Sgc.Shell.Tests;

/// <summary>What the tray package tells the icon, answered.</summary>
public sealed class ShellTrayIconTests
{
    private const string App = "Sample App";
    private const string Adding = "adding the icon by the clock";
    private const string Notifying = "showing a notification";

    /// <summary>Windows 10 sends one press of Enter twice, which would show a window and hide it again.</summary>
    [Fact]
    public void AKeyOnTheIconIsOneClick() => Sta.Run(static () =>
    {
        using ShellTrayIcon icon = Quiet();
        ManualClock clock = new();
        icon.Keys.Clock = clock;
        int clicks = 0;
        icon.Clicked += () => clicks++;
        Raise(icon, TaskbarIcon.TrayKeyboardKeySelectEvent);
        Raise(icon, TaskbarIcon.TrayKeyboardKeySelectEvent);
        Assert.Equal(1, clicks);
        clock.Advance(TimeSpan.FromSeconds(2));   // longer than any keyboard takes to repeat a key
        Raise(icon, TaskbarIcon.TrayKeyboardKeySelectEvent);
        Assert.Equal(2, clicks);
    });

    [Fact]
    public void AClickOnANotificationIsToldApartFromOneOnTheIcon() => Sta.Run(static () =>
    {
        using ShellTrayIcon icon = Quiet();
        int notices = 0, clicks = 0;
        icon.NotificationClicked += () => notices++;
        icon.Clicked += () => clicks++;
        Raise(icon, TaskbarIcon.TrayBalloonTipShownEvent);
        Raise(icon, TaskbarIcon.TrayBalloonTipClosedEvent);
        Assert.Equal((0, 0), (notices, clicks));
        Raise(icon, TaskbarIcon.TrayBalloonTipClickedEvent);
        Assert.Equal((1, 0), (notices, clicks));
    });

    [Fact]
    [Trait("Tier", "Window")]
    public void TheMenuIsMadeAsItOpensAndOnceForOnePress() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        using ShellTrayIcon icon = Quiet();
        icon.Keys.Clock = new ManualClock();
        int made = 0;
        icon.MakeMenu = () => { made++; return Menu(); };
        OpenMenu(icon, byKey: true);
        OpenMenu(icon, byKey: false);   // Windows 11 passes the same key on as a right click
        Assert.Equal((1, true), (made, icon.IsMenuOpen));
        OpenMenu(icon, byKey: true);
        Assert.Equal(1, made);
        icon.Taskbar.ContextMenu.IsOpen = false;
        Assert.False(icon.IsMenuOpen);
    });

    /// <summary>Windows 11 leaves the card open after a click, where it covers a window and stands behind the menu.</summary>
    [Fact]
    [Trait("Tier", "Window")]
    public void TheCardGoesWithAClickAMenuAndATaskbarThatStartsAgain() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        using ShellTrayIcon icon = Quiet();
        icon.MakeCard = static () => new TextBlock { Text = "Card" };
        icon.MakeMenu = Menu;
        ToolTip card = Card(icon);
        Goes(() => Raise(icon, TaskbarIcon.TrayLeftMouseUpEvent));
        Goes(icon.TaskbarStarted);
        Goes(() => OpenMenu(icon, byKey: true));
        Assert.True(IsHeldBack(icon));   // the pointer still rests on the icon
        icon.Taskbar.ContextMenu.IsOpen = false;
        Assert.False(IsHeldBack(icon));

        void Goes(Action what)
        {
            card.IsOpen = true;
            what();
            Assert.False(card.IsOpen);
        }
    });

    /// <summary>A menu can go without a word and leave IsOpen true, which must not keep the card away for good.</summary>
    [Fact]
    [Trait("Tier", "Window")]
    public void AMenuThatIsGoneDoesNotHoldTheCardBack() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        using ShellTrayIcon icon = Quiet();
        icon.MakeCard = static () => new TextBlock { Text = "Card" };
        icon.MakeMenu = Menu;
        OpenMenu(icon, byKey: true);
        PointerRests(icon);
        Assert.False(Card(icon).IsOpen);
        ((HwndSource)PresentationSource.FromVisual(icon.Taskbar.ContextMenu)).Dispose();
        Assert.Equal((true, false), (icon.Taskbar.ContextMenu.IsOpen, icon.IsMenuOpen));
        PointerRests(icon);
        Assert.True(Card(icon).IsOpen);
    });

    [Fact]
    [Trait("Tier", "Window")]
    public void OnlyTheCardShowsAtTheIconAndOnlyOnceItHasSomethingToSay() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        using ShellTrayIcon icon = Quiet();
        Assert.True(IsHeldBack(icon));
        Assert.Equal((true, App), (icon.Taskbar.TrayIcon.UseStandardTooltip, icon.Taskbar.TrayIcon.ToolTip));
        icon.MakeCard = static () => null;
        Assert.True(IsHeldBack(icon));
        Assert.False(icon.Taskbar.TrayIcon.UseStandardTooltip);   // two tips would lie over each other

        int made = 0;
        icon.MakeCard = () => { made++; return new TextBlock { Text = "Card" }; };
        icon.RefreshCard();
        Assert.Equal(0, made);
        ToolTip card = Card(icon);
        card.Placement = PlacementMode.Center;
        Assert.False(IsHeldBack(icon));
        Assert.Equal(PlacementMode.Mouse, card.Placement);   // placed anew: at the pointer, as Windows has no such icon here
        card.IsOpen = true;
        icon.RefreshCard();
        Assert.Equal((2, true), (made, card.IsOpen));
        icon.MakeCard = static () => null;
        icon.RefreshCard();
        Assert.False(card.IsOpen);
    });

    /// <summary>The tests' desktop has no taskbar, so here it is one that takes or refuses the icon.</summary>
    [NoTaskbarFact]
    [Trait("Tier", "Window")]
    public void TheIconComesWithTheTaskbarAndComesBackWithTheNewestPictureAndWords() => Sta.Run(static () =>
    {
        Assert.False(FakeTaskbar.OneIsThere);
        List<string> log = [], added = [];
        using ShellTrayIcon icon = new(App, (what, _) => log.Add(what)) { TipIsTheNameAlone = false };
        icon.MakeCard = static () => new TextBlock { Text = "Card" };
        icon.AddToTray = it => { added.Add(it.TrayIcon.ToolTip); it.ForceCreate(enablesEfficiencyMode: false); };
        using System.Drawing.Icon first = Picture(), second = Picture();
        icon.SetIcon(first);
        icon.SetToolTip("Sample App - Checking");
        icon.Show();
        icon.Show();
        Assert.False(icon.Notify("Nobody sees this."));
        Assert.False(icon.IsThere);
        Assert.Equal([Adding], log);

        using FakeTaskbar bar = new();
        SaysItIsThere(icon);
        Is("Sample App - Checking", adds: 1);
        SaysItIsThere(icon);   // Windows 10 says so too when the screen's scale changes
        Is("Sample App - Checking", adds: 2);

        ToolTip card = Card(icon);
        card.IsOpen = true;
        bar.Refuses = true;
        icon.SetToolTip("Sample App - Ready");
        Assert.Equal((false, false), (icon.IsThere, card.IsOpen));
        bar.Refuses = false;
        icon.Show();
        Is("Sample App - Ready", adds: 4);

        bar.Refuses = true;
        icon.SetIcon(second);
        Assert.False(icon.IsThere);
        bar.Refuses = false;
        icon.Show();
        Is("Sample App - Ready", adds: 6);

        bar.Refuses = true;
        Assert.False(icon.Notify("Nobody sees this."));
        Assert.Equal([Notifying, Adding], log.TakeLast(2));
        Assert.False(icon.IsThere);
        bar.Refuses = false;
        icon.Show();
        Is("Sample App - Ready", adds: 8);

        void Is(string words, int adds)
        {
            Assert.True(icon.IsThere);
            Assert.Equal((words, icon.Taskbar.Icon!.Handle), (icon.Taskbar.TrayIcon.ToolTip, icon.Taskbar.TrayIcon.Icon));
            Assert.Equal(adds, added.Count);
            Assert.All(added, static text => Assert.Equal(App, text));
        }
    });

    [NoTaskbarFact]
    public void OnWindows11TheTipNeverHasAState() => Sta.Run(static () =>
    {
        using FakeTaskbar bar = new();
        using ShellTrayIcon icon = new(App, static (_, _) => { }) { TipIsTheNameAlone = true };
        icon.SetToolTip("Sample App - Checking");
        icon.Show();
        Assert.Equal((true, App), (icon.IsThere, icon.Taskbar.TrayIcon.ToolTip));
        icon.SetToolTip("Sample App - Ready");
        Assert.Equal(App, icon.Taskbar.TrayIcon.ToolTip);
    });

    /// <summary>It lies over the menu's last entries. On Windows 10 it goes with the icon, which is put back.</summary>
    [NoTaskbarTheory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [Trait("Tier", "Window")]
    public void OurNoticeGoesWhenTheMenuOpensAndTheMenuOpensAlsoWhenWindowsKeepsIt(bool byKey, bool windows11, bool refuses) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> log = [];
        using FakeTaskbar bar = new();
        using ShellTrayIcon icon = new(App, (what, _) => log.Add(what)) { EmptyTakesNoticesOff = windows11 };
        icon.MakeMenu = Menu;
        int clicks = 0;
        icon.NotificationClicked += () => clicks++;
        List<bool> menuIsUp = [];
        Action<TaskbarIcon> add = icon.AddToTray;
        icon.AddToTray = taskbar =>
        {
            menuIsUp.Add(taskbar.ContextMenu is { IsOpen: true });
            add(taskbar);
        };
        icon.Show();
        Assert.True(icon.Notify("Still here."));
        Assert.Equal(["Still here."], bar.Notices);
        bar.Refuses = refuses;
        OpenMenu(icon, byKey);
        OpenMenu(icon, byKey: true);   // the same press again, or the end of the right click
        Assert.True(icon.IsMenuOpen);
        Assert.Equal(windows11 ? ["Still here.", ""] : ["Still here."], bar.Notices);
        Assert.Equal(windows11 && !refuses ? [false] : [false, true], menuIsUp);
        Assert.Equal(!refuses, icon.IsThere);
        string[] refused = windows11 ? [Notifying, Adding] : [Adding];
        Assert.Equal(refuses ? refused : [], log);
        Assert.Equal(0, clicks);
        bar.Refuses = false;
        icon.Show();
        Assert.True(icon.IsThere);
        icon.Taskbar.ContextMenu.IsOpen = false;
    });

    [NoTaskbarTheory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Tier", "Window")]
    public void AMenuWithNoNoticeLeavesTheIconAlone(bool windows11) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using FakeTaskbar bar = new();
        using ShellTrayIcon icon = new(App, static (_, _) => { }) { EmptyTakesNoticesOff = windows11, MakeMenu = Menu };
        icon.Show();
        OpenMenu(icon, byKey: true);
        Assert.Equal((true, 1), (icon.IsMenuOpen, bar.Adds));
        Assert.Empty(bar.Notices);
        icon.Taskbar.ContextMenu.IsOpen = false;
    });

    /// <summary>Windows 10 can keep a notice after an empty one, so there it goes with the icon.</summary>
    [NoTaskbarTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEmptyNoticeTakesTheLastAway(bool windows11) => Sta.Run(() =>
    {
        using FakeTaskbar bar = new();
        using ShellTrayIcon icon = new(App, static (_, _) => { }) { EmptyTakesNoticesOff = windows11 };
        icon.Show();
        Assert.True(icon.Notify("Still here."));
        Assert.True(icon.Notify(string.Empty));
        Assert.Equal(windows11 ? (2, 1) : (1, 2), (bar.Notices.Count, bar.Adds));
    });

    [NoTaskbarFact]
    public void ACardGivenLaterPutsWindowsOwnTipAway() => Sta.Run(static () =>
    {
        using FakeTaskbar bar = new();
        using ShellTrayIcon icon = Quiet();
        icon.Show();
        icon.MakeCard = static () => null;
        Assert.Equal((false, 2, true), (icon.Taskbar.TrayIcon.UseStandardTooltip, bar.Adds, icon.IsThere));
        icon.MakeCard = static () => new TextBlock();
        Assert.Equal(2, bar.Adds);
    });

    /// <summary>Otherwise the arrow keys do nothing after it.</summary>
    [NoTaskbarFact]
    [Trait("Tier", "Window")]
    public void EscGivesTheKeyboardBackToTheIcons() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        using FakeTaskbar bar = new();
        using ShellTrayIcon icon = Quiet();
        ContextMenu menu = Menu();
        icon.MakeMenu = () => menu;
        icon.Show();
        OpenMenu(icon, byKey: true);
        Press(Key.Down);
        Press(Key.Escape);   // as in a submenu: the menu stays
        Assert.False(Sta.Until(() => bar.KeyboardBacks > 0, TimeSpan.FromMilliseconds(200)));
        Press(Key.Escape);
        menu.IsOpen = false;
        Assert.True(Sta.Until(() => bar.KeyboardBacks > 0));
        Assert.Equal(1, bar.KeyboardBacks);

        void Press(Key key) => menu.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu)!, 0, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });
    });

    /// <summary>An app that hides its window behind the icon has to hear that there is none.</summary>
    [NoTaskbarFact]
    public void AnIconThatWindowsKeepsRefusingIsMissing() => Sta.Run(static () =>
    {
        using FakeTaskbar bar = new() { Refuses = true };
        List<string> log = [];
        using ShellTrayIcon icon = new(App, (what, _) => log.Add(what));
        ManualClock clock = Clock(icon);
        int missing = 0;
        icon.Missing += () => missing++;
        icon.Show();
        Pass(clock, seconds: 50);
        Assert.Equal(0, missing);
        Pass(clock, seconds: 20);
        Assert.Equal(1, missing);
        Assert.Equal([Adding], log);
        bar.Refuses = false;
        Pass(clock, seconds: 40);
        Assert.Equal((true, 1), (icon.IsThere, missing));
    });

    /// <summary>The package disposes of the picture it holds, which must not be the app's.</summary>
    [Fact]
    public void ThePictureStaysTheAppsAndOursIsLetGo() => Sta.Run(static () =>
    {
        ShellTrayIcon icon = Quiet();
        using System.Drawing.Icon first = Picture(), second = Picture();
        icon.SetIcon(first);
        System.Drawing.Icon ours = icon.Taskbar.Icon!;
        icon.SetIcon(second);
        Assert.Throws<ObjectDisposedException>(() => ours.Handle);
        icon.SetIcon(first);
        ours = icon.Taskbar.Icon!;
        icon.Dispose();
        Assert.Throws<ObjectDisposedException>(() => ours.Handle);
        Assert.NotEqual(first.Handle, second.Handle);
    });

    /// <summary>What an app is asked for can fail, and an error there would end it.</summary>
    [Fact]
    public void AnErrorInWhatTheAppGivesIsLogged() => Sta.Run(static () =>
    {
        List<string> log = [];
        using ShellTrayIcon icon = new(App, (what, _) => log.Add(what));
        icon.MakeMenu = static () => throw new InvalidOperationException("no menu");
        icon.MakeCard = static () => throw new InvalidOperationException("no card");
        icon.Clicked += static () => throw new InvalidOperationException("no click");
        icon.NotificationClicked += static () => throw new InvalidOperationException("no notice");
        Assert.True(IsHeldBack(icon));
        icon.Taskbar.ShowContextMenu(default);
        Raise(icon, TaskbarIcon.TrayLeftMouseUpEvent);
        Raise(icon, TaskbarIcon.TrayBalloonTipClickedEvent);
        Assert.Equal(["making the card", "making the menu", "a click on the icon", "a click on the notification"], log);
        Assert.False(icon.IsMenuOpen);
    });

    /// <summary>The menu's popup does not hear of the app's new colours, so a menu that is open would keep the old ones.</summary>
    [Fact]
    [Trait("Tier", "Window")]
    public void AnOpenMenuIsDrawnAgainWhenWindowsChangesItsColoursAndOnlyThen() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        TrayState state = new() { Words = "Ready", Level = SummaryLevel.Good };
        MenuItem entry = new() { Header = "Settings" };
        entry.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        ContextMenu menu = new() { Items = { state, entry } };
        BrandWindow.Prepare(menu);
        menu.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ContextMenu");
        FrameworkElement[] parts = [menu, state, entry];
        using ShellTrayIcon icon = Quiet();
        icon.MakeMenu = () => menu;
        OpenMenu(icon, byKey: true);
        menu.UpdateLayout();
        Visual[] before = Drawn(parts);

        BrandTheme.WindowsChanged();
        Assert.False(Sta.Until(() => AreNew(before, parts), TimeSpan.FromMilliseconds(300)));
        Assert.Equal(before, Drawn(parts));

        Color light = Behind(menu);
        using (BrandTheme.Force(BrandMode.Dark))
        {
            Assert.True(BrandTheme.Swap(menu.Resources, BrandMode.Dark));
            BrandTheme.WindowsChanged();
            Assert.True(Sta.Until(() => AreNew(before, parts)), "the open menu was not drawn again");
        }
        Assert.NotEqual(light, Behind(menu));
        Assert.Equal(((SolidColorBrush)menu.FindResource("Brand.Card")).Color, Behind(menu));
        Assert.Equal((true, "Ready", SummaryLevel.Good), (icon.IsMenuOpen, state.Words, state.Level));
        Assert.Same(menu.TryFindResource("Brand.Style.MenuItem"), entry.Style);
        menu.IsOpen = false;
    });

    /// <summary>The app can put its new colours in a moment after Windows' report, so the menu looks once more; not when the icon is gone.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Tier", "Window")]
    public void TheSecondLookComesOnlyWhileTheIconIsThere(bool gone) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ContextMenu menu = Menu();
        BrandWindow.Prepare(menu);
        menu.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ContextMenu");
        menu.IsOpen = true;
        menu.UpdateLayout();
        FrameworkElement[] parts = [menu];
        Visual[] before = Drawn(parts);
        using MenuLook look = new(() => menu);
        look.Changed(BrandMode.Light);   // nothing has moved yet
        if (gone) { look.Dispose(); }
        using (BrandTheme.Force(BrandMode.Dark))
        {
            Assert.Equal(!gone, Sta.Until(() => AreNew(before, parts), MenuLook.SettleAfter + TimeSpan.FromSeconds(gone ? 0.5 : 5)));
        }
        menu.IsOpen = false;
    });

    [NoTaskbarFact]
    [Trait("Tier", "Window")]
    public void NothingIsToldOnceTheIconIsGone() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        using FakeTaskbar bar = new();
        int followers = BrandTheme.FollowerCount;
        ShellTrayIcon icon = Quiet();
        Assert.Equal(followers + 1, BrandTheme.FollowerCount);
        ManualClock clock = Clock(icon);
        int told = 0;
        icon.Clicked += () => told++;
        icon.NotificationClicked += () => told++;
        icon.Missing += () => told++;
        icon.MakeMenu = () => { told++; return Menu(); };
        icon.MakeCard = () => { told++; return new TextBlock(); };
        icon.Show();
        OpenMenu(icon, byKey: true);
        ContextMenu menu = icon.Taskbar.ContextMenu;
        ToolTip card = Card(icon);
        card.IsOpen = true;
        Assert.Equal((1, 1, true), (told, bar.Adds, menu.IsOpen));
        bar.Refuses = true;
        icon.Show();
        FakeTaskbar.SaysItIsThere(icon.Taskbar.TrayIcon.MessageWindow.Handle);
        card.IsOpen = true;
        int adds = bar.Adds;

        icon.Dispose();
        icon.Dispose();
        Assert.Equal((false, false), (menu.IsOpen, card.IsOpen));
        Assert.Equal((0, followers), (clock.Set, BrandTheme.FollowerCount));
        Raise(icon, TaskbarIcon.TrayLeftMouseUpEvent);
        Raise(icon, TaskbarIcon.TrayKeyboardKeySelectEvent);
        Raise(icon, TaskbarIcon.TrayBalloonTipClickedEvent);
        Assert.True(IsHeldBack(icon));
        Pass(clock, seconds: 200);
        Assert.Equal((1, false, adds), (told, icon.IsThere, bar.Adds));
    });

    /// <summary>A reading can come in after the app has closed its icon.</summary>
    [NoTaskbarFact]
    public void WhatIsAskedOfAnIconThatIsGoneDoesNothing() => Sta.Run(static () =>
    {
        using FakeTaskbar bar = new();
        ShellTrayIcon icon = Quiet();
        icon.Dispose();
        using System.Drawing.Icon picture = Picture();
        icon.SetIcon(picture);
        icon.SetToolTip("Sample App - Ready");
        icon.MakeCard = static () => new TextBlock();
        icon.RefreshCard();
        icon.Show();
        Assert.False(icon.Notify("Nobody sees this."));
        Assert.Equal((false, 0, false), (icon.IsThere, bar.Adds, icon.Taskbar.TrayIcon.MessageWindow.IsCreated));
        Assert.Null(icon.Taskbar.Icon);
    });

    [Fact]
    [Trait("Tier", "Window")]
    public void TheLastMenuOpensWhenNoneCanBeMade() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        List<string> log = [];
        using ShellTrayIcon icon = new(App, (what, _) => log.Add(what));
        ContextMenu last = Menu();
        icon.MakeMenu = () => last;
        OpenMenu(icon, byKey: false);
        last.IsOpen = false;
        icon.MakeMenu = static () => throw new InvalidOperationException("no menu");
        try
        {
            OpenMenu(icon, byKey: false);
            Assert.True(last.IsOpen);
            Assert.Equal(["making the menu"], log);
        }
        finally { last.IsOpen = false; }
    });

    /// <summary>What the icon asks the app for can be what closes the app.</summary>
    [Fact]
    [Trait("Tier", "Window")]
    public void NothingOpensWhenTheIconGoesWhileItIsAsked() => Sta.Run(static () =>
    {
        Sta.UseDispatcherContext();
        ShellTrayIcon menuCloses = Quiet(), cardCloses = Quiet(), clickCloses = Quiet();
        ContextMenu menu = Menu();
        menuCloses.MakeMenu = () => { menuCloses.Dispose(); return menu; };
        OpenMenu(menuCloses, byKey: true);
        Assert.False(menu.IsOpen);
        cardCloses.MakeCard = () => { cardCloses.Dispose(); return new TextBlock(); };
        PointerRests(cardCloses);
        Assert.Equal((true, false), (cardCloses.Taskbar.IsDisposed, Card(cardCloses).IsOpen));
        clickCloses.Clicked += clickCloses.Dispose;
        Raise(clickCloses, TaskbarIcon.TrayLeftMouseUpEvent);
        Assert.True(clickCloses.Taskbar.IsDisposed);
    });

    [Fact]
    public void OnlyTheTrayProjectNamesThePackage()
    {
        List<string> named = [.. Repo.SourceFiles(Repo.LibraryFile("src"), ".csproj", ".cs")
            .Where(static file => File.ReadAllText(file).Contains("H.NotifyIcon", StringComparison.Ordinal))
            .Select(static file => Path.GetFileName(Path.GetDirectoryName(file)!)).Distinct()];
        Assert.Equal(["Sgc.Tray"], named);
        Assert.DoesNotContain(Repo.SourceFiles(Repo.LibraryFile("src"), ".csproj"),
            static file => File.ReadAllText(file).Contains("Sgc.Tray.csproj", StringComparison.Ordinal));
        XElement package = XDocument.Load(Repo.LibraryFile("src/Sgc.Tray/Sgc.Tray.csproj")).Descendants("PackageReference").Single();
        Assert.Contains($"`H.NotifyIcon.Wpf` {package.Attribute("Version")!.Value},", File.ReadAllText(Repo.LibraryFile("THIRD-PARTY-NOTICES.md")), StringComparison.Ordinal);
    }

    private static ShellTrayIcon Quiet() => new(App, static (_, _) => { });

    private static ManualClock Clock(ShellTrayIcon icon)
    {
        ManualClock clock = new();
        (icon.Keeper.Clock, icon.Keeper.OnUi) = (clock, static act => act());
        return clock;
    }

    private static void Pass(ManualClock clock, int seconds)
    {
        for (int i = 0; i < seconds; i++) { clock.Advance(TimeSpan.FromSeconds(1)); }
    }

    private static Color Behind(ContextMenu menu) =>
        ((SolidColorBrush)((Border)menu.Template.FindName("AShadow", menu)).Background).Color;

    private static ContextMenu Menu() => new() { Items = { new MenuItem { Header = "Settings" } } };

    private static ToolTip Card(ShellTrayIcon icon) => Assert.IsType<ToolTip>(icon.Taskbar.TrayToolTip);

    private static System.Drawing.Icon Picture()
    {
        using System.Drawing.Bitmap dot = new(16, 16);
        return System.Drawing.Icon.FromHandle(dot.GetHicon());
    }

    private static Visual[] Drawn(FrameworkElement[] parts) => [.. parts.Select(static part => (Visual)VisualTreeHelper.GetChild(part, 0))];

    private static bool AreNew(Visual[] before, FrameworkElement[] parts) =>
        parts.All(static part => VisualTreeHelper.GetChildrenCount(part) > 0)
        && before.Zip(Drawn(parts)).All(static pair => !ReferenceEquals(pair.First, pair.Second));

    private static void SaysItIsThere(ShellTrayIcon icon) => FakeTaskbar.SaysItIsThere(icon.Taskbar.TrayIcon.MessageWindow.Handle);

    private static void PointerRests(ShellTrayIcon icon)
    {
        MessageWindow messages = icon.Taskbar.TrayIcon.MessageWindow;
        if (!messages.IsCreated) { messages.Create(); }
        messages.Version = IconVersion.Vista;   // as once the icon is there: the place then comes with the message
        FakeTaskbar.PointerRests(messages.Handle);
    }

    private static void OpenMenu(ShellTrayIcon icon, bool byKey)
    {
        if (byKey) { Raise(icon, TaskbarIcon.TrayKeyboardContextMenuEvent); }
        else { icon.Taskbar.ShowContextMenu(default); }
    }

    private static bool IsHeldBack(ShellTrayIcon icon)
    {
        RoutedEventArgs opening = new(TaskbarIcon.PreviewTrayToolTipOpenEvent);
        icon.Taskbar.RaiseEvent(opening);
        return opening.Handled;
    }

    private static void Raise(ShellTrayIcon icon, RoutedEvent what) => icon.Taskbar.RaiseEvent(new RoutedEventArgs(what));
}
