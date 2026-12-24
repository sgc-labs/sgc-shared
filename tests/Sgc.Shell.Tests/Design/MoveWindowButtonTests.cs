// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The Move window button (<see cref="MoveWindowButton"/>): what a screen reader is told, its menu by keyboard and by mouse, its looks and
/// its picture of a screen. The tests that open the menu run on the hidden desktop: a menu opens on a real screen, wherever its window is.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class MoveWindowButtonTests
{
    private static readonly string[] Places = ["Top left", "Top right", "Bottom left", "Bottom right", "Centre"];
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    /// <summary>A window with the button at the right end of a band, as in a title bar.</summary>
    private static Window Open(MoveWindowButton button, BrandMode mode = BrandMode.Light, Point? at = null)
    {
        button.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel page = new() { LastChildFill = false };
        Border band = new() { Child = button };
        band.SetResourceReference(Border.BackgroundProperty, "Brand.TitleBar");
        DockPanel.SetDock(band, Dock.Top);
        _ = page.Children.Add(band);
        page.SetResourceReference(Panel.BackgroundProperty, "Brand.Window");
        Window window = new()
        {
            Content = page,
            Width = 420,
            Height = 260,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };
        BrandTheme.Use(window, mode);
        if (at is { } place)
        {
            (window.WindowStartupLocation, window.Left, window.Top, window.ShowActivated) = (WindowStartupLocation.Manual,
                place.X, place.Y, false);
            window.Show();
        }
        else { Looks.ShowOutOfSight(window); }
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, on: true); }
        Looks.Settle(window);
        return window;
    }

    private static ContextMenu MenuOf(MoveWindowButton button) => button.ContextMenu!;

    private static List<MenuItem> Rows(MoveWindowButton button) => [.. MenuOf(button).Items.Cast<MenuItem>()];

    private static void SetReadOnly(DependencyObject element, Type owner, string key, bool value)
    {
        FieldInfo field = owner.GetField(key, BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException($"{key} is not on {owner.Name} in this version of WPF");
        element.SetValue((DependencyPropertyKey)field.GetValue(null)!, value);
    }

    /// <summary>
    /// The rows the keyboard is sent to, last one last. Windows gives a menu no keyboard on a desktop nobody sees (a plain menu of WPF's
    /// neither), so what can be tested there is which row is asked for; that the row then has it is on the list to try by hand.
    /// </summary>
    private static List<string> AskedFor(MoveWindowButton button)
    {
        List<string> asked = [];
        MenuOf(button).AddHandler(Keyboard.PreviewGotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, e) =>
        {
            if (e.NewFocus is MenuItem row) { asked.Add(NameOf(row)); }
        }), handledEventsToo: true);
        return asked;
    }

    private static string NameOf(MenuItem row) => AutomationProperties.GetName(row);

    /// <summary>Presses and lets go of a key on what has the keyboard, or, held,
    /// only sends the press Windows sends again while a key stays down.</summary>
    private static void Key(IInputElement on, Key key, bool held = false)
    {
        PresentationSource source = PresentationSource.FromDependencyObject((DependencyObject)on)!;
        foreach ((RoutedEvent tunnel,
            RoutedEvent bubble) in new[] { (Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent),
                (Keyboard.PreviewKeyUpEvent, Keyboard.KeyUpEvent) }.Take(held ? 1 : 2))
        {
            KeyEventArgs args = new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = tunnel };
            if (held)
            {
                MethodInfo again = typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? throw new InvalidOperationException("SetRepeat is not in this version of WPF");
                _ = again.Invoke(args, [true]);
                Assert.True(args.IsRepeat);
            }
            on.RaiseEvent(args);
            if (args.Handled) { continue; }
            args.RoutedEvent = bubble;
            on.RaiseEvent(args);
        }
    }

    [Fact]
    public void AScreenReaderHearsItsNameAndThatItOpensAMenu() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button);
        try
        {
            AutomationPeer peer = Assert.Single(Looks.ControlView(window), p => p.GetName() == "Move window");
            Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
            Assert.Equal("Move window", button.ToolTip);
            Assert.True(WindowChrome.GetIsHitTestVisibleInChrome(button));   // in a title bar the app draws, a click reaches it
            Assert.Equal("", peer.GetHelpText());   // not the name a second time
            Assert.Equal(ExpandCollapseState.Collapsed,
                ((IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse)).ExpandCollapseState);
            Assert.NotNull(peer.GetPattern(PatternInterface.Invoke));
            Assert.Empty(peer.GetChildren() ?? []);   // its picture is not a thing of its own
            Assert.Equal(Places, Rows(button).Select(AutomationProperties.GetName));
            Assert.Contains(button, Looks.TabStops(window));
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void TheKeyboardOpensItOnTheFirstRowAndEscOrTabComesBackToTheButton() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        List<string> asked = AskedFor(button);
        try
        {
            _ = window.Activate();
            foreach ((Key opens,
                Key leaves) in new[] { (System.Windows.Input.Key.Enter, System.Windows.Input.Key.Escape),
                    (System.Windows.Input.Key.Space, System.Windows.Input.Key.Tab),
                    (System.Windows.Input.Key.Down, System.Windows.Input.Key.Escape) })
            {
                asked.Clear();
                _ = Keyboard.Focus(button);
                Assert.Same(button, Keyboard.FocusedElement);
                Key(button, opens);
                Looks.Settle(window);
                Assert.True(MenuOf(button).IsOpen, $"{opens} did not open it");
                MenuItem first = Rows(button)[0];
                Assert.Equal([NameOf(first)], asked);
                Key(first, leaves);
                Looks.Settle(window);
                Assert.False(MenuOf(button).IsOpen, $"{leaves} left it open");
                Assert.Same(button, Keyboard.FocusedElement);
            }
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void UpAndDownGoRoundAndHomeAndEndGoToTheFirstRowAndTheLast() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        List<string> asked = AskedFor(button);
        try
        {
            _ = window.Activate();
            MenuOf(button).IsOpen = true;
            Looks.Settle(window);
            List<MenuItem> rows = Rows(button);
            void Goes(int from, int to, Action by)
            {
                _ = rows[from].Focus();
                asked.Clear();
                by();
                Assert.Equal([NameOf(rows[to])], asked);
            }
            Goes(1, 2, () => rows[1].MoveFocus(new TraversalRequest(FocusNavigationDirection.Down)));   // what WPF does for the arrow keys
            Goes(4, 0, () => rows[4].MoveFocus(new TraversalRequest(FocusNavigationDirection.Down)));
            Goes(0, 4, () => rows[0].MoveFocus(new TraversalRequest(FocusNavigationDirection.Up)));
            Goes(2, 0, () => Key(rows[2], System.Windows.Input.Key.Home));
            Goes(2, 4, () => Key(rows[2], System.Windows.Input.Key.End));
            Assert.True(MenuOf(button).IsOpen);
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void AKeyHeldDownCountsAsOnePress() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        List<string> heard = [];
        MoveWindowButton.Hear(heard.Add);
        try
        {
            _ = window.Activate();
            foreach (Key key in (Key[])[System.Windows.Input.Key.Enter, System.Windows.Input.Key.Space])
            {
                heard.Clear();
                _ = Keyboard.Focus(button);
                Key(button, key);
                Looks.Settle(window);
                Key(Rows(button)[0], key, held: true);   // still down: it chooses nothing
                Looks.Settle(window);
                Assert.Equal(["Expanded"], heard);
                Key(Rows(button)[0], key);
                Looks.Settle(window);
                // still down, back on the button: it opens nothing
                foreach (Key down in (Key[])[key, System.Windows.Input.Key.Down]) { Key(button, down, held: true); }
                Looks.Settle(window);
                Assert.Equal(["Expanded", "Collapsed", "Top left"], heard);
                Assert.False(MenuOf(button).IsOpen);
            }
        }
        finally
        {
            MoveWindowButton.Hear(null);
            window.Close();
        }
    });

    [HiddenDesktopFact]
    public void TheMenuKeyOpensTheSameMenuOnItsFirstRowAndTheRightButtonOnNone() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        List<string> asked = AskedFor(button);
        try
        {
            _ = window.Activate();
            foreach (double pointer in (double[])[-1, 5])   // WPF gives -1 for the key
            {
                asked.Clear();
                _ = Keyboard.Focus(button);   // the menu key is pressed on it; and where nothing has the keyboard, WPF asks for a row twice
                ContextMenuEventArgs args = (ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs),
                    BindingFlags.NonPublic | BindingFlags.Instance, null, [button, true, pointer, pointer], null)!;
                args.RoutedEvent = FrameworkElement.ContextMenuOpeningEvent;
                button.RaiseEvent(args);
                Looks.Settle(window);
                Assert.True(args.Handled);
                Assert.True(MenuOf(button).IsOpen);
                Assert.Equal(pointer < 0 ? [NameOf(Rows(button)[0])] : [], asked);
                MenuOf(button).IsOpen = false;
                Looks.Settle(window);
            }
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void TheKeyboardRingIsSeenOnEveryFill() => Sta.Run(() =>
    {
        PropertyInfo always = typeof(KeyboardNavigation).GetProperty("AlwaysShowFocusVisual", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("AlwaysShowFocusVisual is not in this version of WPF");
        object? was = always.GetValue(null);
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        always.SetValue(null, true);
        try
        {
            foreach (BrandMode mode in Modes)
            {
                MoveWindowButton button = new();
                Window window = Open(button, mode, new Point(200, 100));
                try
                {
                    _ = window.Activate();
                    _ = Keyboard.Focus(button);
                    Border hover = (Border)button.Template.FindName("AHover", button),
                        press = (Border)button.Template.FindName("APress", button);
                    foreach ((string state,
                        string token) in new[] { ("rest", "FocusOnTitleBar"), ("pointer", "OnTitleBarButton"),
                            ("pressed", "OnTitleBarButton") })
                    {
                        SetReadOnly(button, typeof(UIElement), "IsMouseOverPropertyKey", state != "rest");
                        SetReadOnly(button, typeof(ButtonBase), "IsPressedPropertyKey", state == "pressed");
                        Looks.Settle(window);
                        hover.BeginAnimation(UIElement.OpacityProperty, null);
                        press.BeginAnimation(UIElement.OpacityProperty, null);
                        System.Windows.Shapes.Rectangle ring = Assert.Single(Drawn(window).OfType<System.Windows.Shapes.Rectangle>(),
                            each => each.Name == "ARing");
                        Color ink = ((SolidColorBrush)ring.Stroke).Color;
                        Assert.Equal(((SolidColorBrush)window.FindResource("Brand." + token)).Color, ink);
                        Border fill = state == "pressed" ? press : hover;
                        if (state != "rest") { Assert.NotEqual(((SolidColorBrush)fill.Background).Color, ink); }
                        if (dir is null) { continue; }
                        foreach (double scale in Scales)
                        {
                            Save(Looks.Picture(window, scale, ((SolidColorBrush)window.FindResource("Brand.TitleBar")).Color), dir,
                                $"move-window-ring-{state}-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png");
                        }
                    }
                }
                finally { window.Close(); }
            }
        }
        finally { always.SetValue(null, was); }
    });

    [HiddenDesktopFact]
    public void OpenedByTheMouseNoRowIsMarked() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        List<string> asked = AskedFor(button);
        try
        {
            _ = window.Activate();
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 1000,
                MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            SetReadOnly(button, typeof(System.Windows.Controls.Primitives.ButtonBase), "IsPressedPropertyKey", true);
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 1100,
                MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
            Looks.Settle(window);
            Assert.True(MenuOf(button).IsOpen);
            Assert.Empty(asked);
            Assert.DoesNotContain(Rows(button), row => row.IsHighlighted);
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void EnterOrSpaceOnARowMovesTheWindowSaysWhereOnceAndLeavesTheKeyboardOnTheButton() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        List<string> said = [];
        MoveWindowButton.Hear(said.Add);
        try
        {
            _ = window.Activate();
            foreach ((Key chooses, int row) in new[] { (System.Windows.Input.Key.Enter, 0), (System.Windows.Input.Key.Space, 4) })
            {
                _ = Keyboard.Focus(button);
                Key(button, System.Windows.Input.Key.Enter);
                Looks.Settle(window);
                MenuItem on = Rows(button)[row];
                _ = on.Focus();
                (double left, double top) = (window.Left, window.Top);
                Key(on, chooses);
                Looks.Settle(window);
                Assert.False(MenuOf(button).IsOpen, $"{chooses} left the menu open");
                Assert.NotEqual((left, top), (window.Left, window.Top));
                Assert.Equal(["Expanded", "Collapsed", Places[row]], said);
                Assert.Same(button, Keyboard.FocusedElement);
                said.Clear();
            }
        }
        finally
        {
            MoveWindowButton.Hear(null);
            window.Close();
        }
    });

    [HiddenDesktopFact]
    public void AScreenReaderOpensAndClosesItAndHearsWhichItIs() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        List<string> heard = [];
        MoveWindowButton.Hear(heard.Add);
        try
        {
            IExpandCollapseProvider peer = (IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(button)
                .GetPattern(PatternInterface.ExpandCollapse);
            peer.Expand();
            Looks.Settle(window);
            Assert.True(MenuOf(button).IsOpen);
            Assert.Equal(ExpandCollapseState.Expanded, peer.ExpandCollapseState);
            peer.Collapse();
            Looks.Settle(window);
            Assert.False(MenuOf(button).IsOpen);
            Assert.Equal(ExpandCollapseState.Collapsed, peer.ExpandCollapseState);
            Assert.Equal(["Expanded", "Collapsed"], heard);
            button.IsEnabled = false;
            _ = Assert.Throws<ElementNotEnabledException>(peer.Expand);
        }
        finally
        {
            MoveWindowButton.Hear(null);
            window.Close();
        }
    });

    [HiddenDesktopFact]
    public void PressingItWhileItsMenuIsOpenClosesTheMenuAndOpensNoOther() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            MenuOf(button).IsOpen = true;
            Looks.Settle(window);
            // Windows' own order: the open menu hears of a press outside it and closes, then the same press reaches the button
            MouseButtonEventArgs Press(int time,
                RoutedEvent routed) => new(Mouse.PrimaryDevice, time, MouseButton.Left) { RoutedEvent = routed };
            MenuOf(button).RaiseEvent(Press(1000, Mouse.PreviewMouseDownOutsideCapturedElementEvent));
            MenuOf(button).IsOpen = false;
            MouseButtonEventArgs same = Press(1000, UIElement.PreviewMouseLeftButtonDownEvent);
            button.RaiseEvent(same);
            Assert.True(same.Handled);
            MouseButtonEventArgs next = Press(1400, UIElement.PreviewMouseLeftButtonDownEvent);
            button.RaiseEvent(next);
            Assert.False(next.Handled);
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void TheMenuStandsUnderTheButtonRightEdgeOnRightEdgeAndAboveItAtTheBottomOfTheScreen() => Sta.Run(() =>
    {
        Rect area = SystemParameters.WorkArea;
        foreach (bool low in (bool[])[false, true])
        {
            MoveWindowButton button = new();
            Window window = Open(button, at: new Point(area.Left + 60, low ? area.Bottom - 60 : area.Top + 40));
            try
            {
                MenuOf(button).IsOpen = true;
                Looks.Settle(window);
                Border card = (Border)MenuOf(button).Template.FindName("AShadow", MenuOf(button));
                Point start = button.PointToScreen(new Point(0, 0)),
                    end = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
                Point cardStart = card.PointToScreen(new Point(0, 0)),
                    cardEnd = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
                Assert.Equal(end.X, cardEnd.X, 1.01);
                Assert.Equal(low ? start.Y : end.Y, low ? cardEnd.Y : cardStart.Y, 1.01);
            }
            finally { window.Close(); }
        }
    });

    [Theory]
    [InlineData(100, 46, 12, 10)]
    [InlineData(125, 57.5, 15, 13)]
    [InlineData(150, 69, 18, 15)]
    [InlineData(225, 69, 18, 15)]   // it stands in a title bar: it stops growing there
    public void ItGrowsWithTheTextAndStopsAtHalfAsMuchAgain(int percent, double width, double across, double down) => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(percent);
        MoveWindowButton button = new();
        Window window = Open(button);
        try
        {
            Looks.LayOutAt(window, 1);
            Assert.Equal(width, button.MinWidth, 3);
            Assert.Equal(32, button.ActualHeight, 3);
            Assert.Equal(new Size(across, down), ((SpotGlyph)button.Content).DesiredSize);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(1.0, 12, 10, 1)]
    [InlineData(1.25, 15, 13, 1)]
    [InlineData(1.5, 18, 15, 1)]
    [InlineData(1.75, 21, 18, 1)]
    [InlineData(2.0, 24, 20, 2)]
    public void ItsIconIsSharpAndItsLineAsThinAsWindowsOwn(double scale, int width, int height, int line) => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button);
        try
        {
            SetReadOnly(window, typeof(Window), "IsActivePropertyKey", true);
            Looks.Settle(window);
            Looks.LayOutAt(window, scale);
            Color back = ((SolidColorBrush)window.FindResource("Brand.TitleBar")).Color,
                ink = ((SolidColorBrush)window.FindResource("Brand.TitleBarText")).Color;
            Looks.Pixels pixels = new(Looks.Picture(window, scale, back));
            int right = pixels.Width, bar = (int)(32 * scale), from = right - (int)(46 * scale);
            List<(int X, int Y)> drawn = [.. from y in Enumerable.Range(0,
                bar) from x in Enumerable.Range(@from, right - @from) where pixels.At(x, y) != back select (x, y)];
            (int left, int top) = (drawn.Min(p => p.X), drawn.Min(p => p.Y));
            Assert.Equal((width, height), (drawn.Max(p => p.X) - left + 1, drawn.Max(p => p.Y) - top + 1));
            // down the middle of it: the line, whole pixels of it,
            // then nothing until the line at the other side (the block is to the right)
            int middle = left + (int)(4 * scale);
            Assert.Equal([.. Enumerable.Range(0, line), .. Enumerable.Range(height - line, line)],
                Enumerable.Range(0, height).Where(y => pixels.At(middle, top + y) != back));
            Assert.All(Enumerable.Range(0, line), y => Assert.Equal(ink, pixels.At(middle, top + y)));
            // the block is solid, and clear of the line
            int block = left + width - line - (int)Math.Round(1 * scale, MidpointRounding.AwayFromZero);
            Assert.Equal(ink, pixels.At(block - 1, top + height - line - (int)Math.Round(1 * scale, MidpointRounding.AwayFromZero) - 1));
            Assert.Equal(back, pixels.At(block, top + (height / 2)));
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void TheMenusPicturesAreSharpAtEveryScale() => Sta.Run(() =>
    {
        MoveWindowButton button = new();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            MenuOf(button).IsOpen = true;
            Looks.Settle(window);
            foreach (double scale in (double[])[1, 1.25, 1.5, 1.75, 2])
            {
                Looks.Pixels pixels = new(MenuPicture(window, MenuOf(button), scale, Colors.White));
                foreach (MenuItem row in Rows(button))
                {
                    SpotGlyph picture = Assert.Single(Looks.Walk(row).OfType<SpotGlyph>());
                    Point at = picture.TranslatePoint(new Point(0, 0), MenuOf(button));
                    (double left, double top) = (at.X * scale, at.Y * scale);
                    Assert.Equal((Math.Round(left), Math.Round(top)), (Math.Round(left, 3), Math.Round(top, 3)));
                    int corner = (int)Math.Ceiling(3 * scale), wide = (int)Math.Round(picture.ActualWidth * scale),
                        high = (int)Math.Round(picture.ActualHeight * scale);
                    HashSet<Color> colours = [];
                    for (int x = corner; x < wide - corner; x++)
                    {
                        for (int y = 0; y < high; y++) { _ = colours.Add(pixels.At((int)Math.Round(left) + x, (int)Math.Round(top) + y)); }
                    }
                    // the ink and the card, nothing between them
                    Assert.True(colours.Count == 2, $"{AutomationProperties.GetName(row)} at {scale}: {string.Join(", ", colours)}");
                }
            }
        }
        finally { window.Close(); }
    });

    [HiddenDesktopFact]
    public void ItsLooksAreTheTitleBarsInEverySetAndItsPictures() => Sta.Run(() =>
    {
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            foreach (BrandMode mode in Modes)
            {
                MoveWindowButton button = new();
                Window window = Open(button, mode, new Point(200, 100));
                Border hover = (Border)button.Template.FindName("AHover", button),
                    press = (Border)button.Template.FindName("APress", button);
                Color Of(string token) => ((SolidColorBrush)window.FindResource("Brand." + token)).Color;
                void Look(string name, string icon, bool lit, bool pressed)
                {
                    Looks.Settle(window);
                    hover.BeginAnimation(UIElement.OpacityProperty, null);
                    press.BeginAnimation(UIElement.OpacityProperty, null);
                    Assert.Equal((lit, pressed), (BrandMotion.GetLit(hover), BrandMotion.GetLit(press)));
                    Assert.Equal(Of(icon), ((SolidColorBrush)button.Foreground).Color);
                    if (dir is null) { return; }
                    foreach (double scale in Scales)
                    {
                        Save(Looks.Picture(window, scale, Of("TitleBar")), dir,
                            $"move-window-{name}-{mode.ToString().ToLowerInvariant()}-"
                                + $"{scale * 100:0}{(percent > 100 ? "-text" + percent : "")}.png");
                    }
                }
                try
                {
                    SetReadOnly(window, typeof(Window), "IsActivePropertyKey", false);
                    Look("inactive", "TitleBarInactive", false, false);
                    SetReadOnly(window, typeof(Window), "IsActivePropertyKey", true);
                    Look("rest", "TitleBarText", false, false);
                    SetReadOnly(button, typeof(UIElement), "IsMouseOverPropertyKey", true);
                    Look("pointer", "OnTitleBarButton", true, false);
                    SetReadOnly(button, typeof(UIElement), "IsMouseOverPropertyKey", false);
                    MenuOf(button).IsOpen = true;
                    Look("open", "OnTitleBarButton", false, true);
                    MenuOf(button).IsOpen = false;
                    button.IsEnabled = false;
                    Look("off", "TextDisabled", false, false);
                    button.IsEnabled = true;
                    MenuOf(button).IsOpen = true;
                    Looks.Settle(window);
                    Tree.Mark(Rows(button)[1]);   // the row the keyboard or the pointer is on
                    Looks.Settle(window);
                    if (dir is not null)
                    {
                        foreach (double scale in Scales)
                        {
                            Save(MenuPicture(window, MenuOf(button), scale, Of("Window")), dir,
                                $"move-window-menu-{mode.ToString().ToLowerInvariant()}-"
                                    + $"{scale * 100:0}{(percent > 100 ? "-text" + percent : "")}.png");
                        }
                    }
                }
                finally { window.Close(); }
            }
        }
    });

    /// <summary>Everything that is drawn, the parts of templates and the keyboard ring too.</summary>
    private static IEnumerable<DependencyObject> Drawn(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (DependencyObject inner in Drawn(VisualTreeHelper.GetChild(root, i))) { yield return inner; }
        }
    }

    /// <summary>The open menu, laid out for a scale: it is in a window of its own, which the window's picture does not show.</summary>
    private static RenderTargetBitmap MenuPicture(Window window, ContextMenu menu, double scale, Color back)
    {
        Visual root = PresentationSource.FromVisual(menu)!.RootVisual;
        VisualTreeHelper.SetRootDpi(root, new DpiScale(scale, scale));
        foreach (UIElement each in Drawn(root).OfType<UIElement>())
        {
            each.InvalidateMeasure();
            each.InvalidateArrange();
            each.InvalidateVisual();
        }
        ((UIElement)root).UpdateLayout();
        window.UpdateLayout();
        RenderTargetBitmap bitmap = new((int)Math.Ceiling(menu.ActualWidth * scale), (int)Math.Ceiling(menu.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        DrawingVisual page = new();
        using (DrawingContext draw = page.RenderOpen())
        {
            draw.DrawRectangle(new SolidColorBrush(back), null, new Rect(0, 0, menu.ActualWidth, menu.ActualHeight));
        }
        bitmap.Render(page);
        bitmap.Render(menu);
        return bitmap;
    }

    private static void Save(BitmapSource picture, string dir, string name)
    {
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        _ = Directory.CreateDirectory(dir);
        using FileStream file = File.Create(Path.Combine(dir, name));
        png.Save(file);
    }
}
