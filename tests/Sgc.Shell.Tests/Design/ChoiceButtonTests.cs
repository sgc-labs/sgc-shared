// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Sgc.Shell.Design;
using Sgc.TestSupport;
using Path = System.IO.Path;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The choice of several (<see cref="ChoiceButton"/>): what a screen reader is told, its menu by keyboard, by mouse and by a screen reader,
/// where the menu stands, and its pictures. Plain facts, so that the checks run them too: those stay on the desktop the script is on, and a
/// <see cref="HiddenDesktopFactAttribute"/> skips itself there.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class ChoiceButtonTests
{
    private const string Long = "Intel(R) Wi-Fi 6E AX211 160MHz network_adapter #2";
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];
    private static readonly string[] Units = ["Automatic", "Mbps", "MB/s"], Corners = ["Top left", "Top right"];

    /// <summary>A button for a unit, which says what was chosen last.</summary>
    private static ChoiceButton Unit(string chosen = "Mbps")
    {
        ChoiceButton button = new() { Label = "Unit", Words = chosen };
        button.Choices = () => [.. Units.Select(unit => new Choice(unit, unit == button.Words, () => button.Words = unit))];
        return button;
    }

    private static Window Open(FrameworkElement content, BrandMode mode = BrandMode.Light, Point? at = null, bool mouse = true)
    {
        Border page = new() { Child = content, Padding = new Thickness(24) };
        page.SetResourceReference(Border.BackgroundProperty, "Brand.Card");
        Window window = new()
        {
            Content = page,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };
        BrandTheme.Use(window, mode);
        if (mouse && content is ChoiceButton button) { LetItsMenuHoldTheMouse(button); }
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

    /// <summary>
    /// WPF gives the keyboard to an open menu, and takes it back, only when the menu could take the mouse. For a window the mouse was never
    /// over it asks Windows for the pointer first (HwndMouseInputProvider.CaptureMouse), and Windows gives it only on the desktop in use
    /// (GetCursorPos), never on the hidden one. So the menu's window is told that the mouse was over it.
    /// </summary>
    private static void LetItsMenuHoldTheMouse(ChoiceButton button) => PresentationSource.AddSourceChangedHandler(MenuOf(button), (_, e) =>
    {
        if (e.NewSource is { } source) { SayItHasTheMouse(source, true); }
    });

    private static void SayItHasTheMouse(PresentationSource source, bool has)
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        object? mouse = typeof(PresentationSource).GetMethod("GetInputProvider", Hidden)?.Invoke(source, [typeof(MouseDevice)]);
        FieldInfo active = mouse?.GetType().GetField("_active", Hidden)
            ?? throw new InvalidOperationException("The mouse's part of a window is not as it was in this version of WPF");
        active.SetValue(mouse, has);
    }

    private static ContextMenu MenuOf(ChoiceButton button) => button.ContextMenu!;

    /// <summary>What is drawn, the parts of a template and a row's words included: <see cref="Looks.Walk"/> does not go into
    /// those.</summary>
    private static IEnumerable<DependencyObject> Drawn(DependencyObject root) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => VisualTreeHelper.GetChild(root, i))
            .SelectMany(Drawn)
            .Prepend(root);

    private static List<MenuItem> Rows(ChoiceButton button) => [.. MenuOf(button).Items.Cast<MenuItem>()];

    private static void Mark(KeyEventArgs args, string method, params object[] with)
    {
        MethodInfo mark = typeof(KeyEventArgs).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException(method + " is not in this version of WPF");
        _ = mark.Invoke(args, with);
    }

    /// <summary>One repeat of a key that is held down.</summary>
    private static void Repeat(IInputElement on, Key key)
    {
        KeyEventArgs args = new(Keyboard.PrimaryDevice, PresentationSource.FromDependencyObject((DependencyObject)on)!,
            Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent };
        Mark(args, "SetRepeat", true);
        Assert.True(args.IsRepeat);
        on.RaiseEvent(args);
    }

    /// <summary>Presses and lets go of a key on what has the keyboard; with Alt it arrives as Windows sends it, as a system key.</summary>
    private static void Press(IInputElement on, Key key, bool alt = false)
    {
        PresentationSource source = PresentationSource.FromDependencyObject((DependencyObject)on)!;
        foreach ((RoutedEvent tunnel,
            RoutedEvent bubble) in new[] { (Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent),
                (Keyboard.PreviewKeyUpEvent, Keyboard.KeyUpEvent) })
        {
            KeyEventArgs args = new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = tunnel };
            if (alt)
            {
                Mark(args, "MarkSystem");
                Assert.Equal((Key.System, key), (args.Key, args.SystemKey));
            }
            on.RaiseEvent(args);
            if (args.Handled) { continue; }
            args.RoutedEvent = bubble;
            on.RaiseEvent(args);
        }
    }

    /// <summary>What WPF raises for the right button at a place, or for the menu key at -1.</summary>
    private static ContextMenuEventArgs MenuAsked(ChoiceButton button, double at) =>
        (ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs), BindingFlags.NonPublic | BindingFlags.Instance, null,
            [button, true, at, at], null)!;

    private static IExpandCollapseProvider Opener(ChoiceButton button) =>
        (IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.ExpandCollapse);

    /// <summary>
    /// A press of a mouse button on the control as Windows sends it, down and up: posted to the window that holds the mouse, or else to the
    /// control's own. Only the pointer itself stays where it is, so the control's window is given the mouse first: WPF takes its messages
    /// for stray ones otherwise (HwndMouseInputProvider.ReportInput). And a window that gets the mouse from another one is told that it did
    /// not have it, or WPF goes on listening to the other one alone.
    /// </summary>
    /// <param name="mouse">Whether the menu can take the mouse, as in <see cref="Open"/>. Without a pointer Windows still counts its window
    /// as holding it, where WPF does not: a press would go there and nowhere else, so that window lets go first. A menu that can take it is
    /// told so again for its next opening, because WPF asks Windows anew each time.</param>
    private static void Click(ChoiceButton button, bool right = false, bool mouse = true)
    {
        if (!mouse) { _ = NativeMethods.ReleaseCapture(); }
        IntPtr own = ((HwndSource)PresentationSource.FromVisual(button)!).Handle, last = IntPtr.Zero;
        Point middle = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
        void Send(int message, int held)
        {
            if (NativeMethods.GetCapture() == IntPtr.Zero) { _ = NativeMethods.SetCapture(own); }
            IntPtr to = NativeMethods.GetCapture();
            if (to != last) { SayItHasTheMouse(HwndSource.FromHwnd(to)!, false); }
            last = to;
            NativeMethods.PixelPoint at = new() { X = (int)middle.X, Y = (int)middle.Y };
            Assert.True(NativeMethods.ScreenToClient(to, ref at));
            byte[] keys = new byte[256];
            Assert.True(NativeMethods.GetKeyboardState(keys));
            // a posted message leaves the buttons' state as it was, a real one does not
            keys[right ? 2 : 1] = (byte)(held != 0 ? 0x80 : 0);
            Assert.True(NativeMethods.SetKeyboardState(keys));
            Assert.True(NativeMethods.PostMessageW(to, message, held, (at.Y << 16) | (at.X & 0xFFFF)));
            Looks.Settle(Window.GetWindow(button)!);
        }
        Send(0x0200, 0);   // WM_MOUSEMOVE
        Send(right ? 0x0204 : 0x0201, right ? 2 : 1);
        Send(right ? 0x0205 : 0x0202, 0);
        if (NativeMethods.GetCapture() == own) { _ = NativeMethods.ReleaseCapture(); }
        if (mouse && !MenuOf(button).IsOpen && PresentationSource.FromVisual(MenuOf(button)) is { } closing)
        {
            SayItHasTheMouse(closing, true);
        }
        Thread.Sleep(30);   // the next press is another one, with a time of its own
    }

    /// <summary>
    /// A test that brings about itself what the mouse does. On the desktop in use Windows tells WPF where the real pointer is: a menu takes
    /// the mouse unasked, and a press made here is not where the pointer is. The checks on a PC are on a desktop that is not in use, as the
    /// hidden one is; the trial on GitHub's small screen is on the one in use.
    /// </summary>
    private sealed class NoPointerFactAttribute : FactAttribute
    {
        private static readonly Lazy<bool> Pointer = new(() =>
        {
            bool has = false;
            HiddenDesktop.RunThread(() => has = NativeMethods.GetCursorPos(out _));   // on the desktop the test will be on
            return has;
        });

        public NoPointerFactAttribute()
        {
            if (Pointer.Value) { Skip = "needs a desktop that is not in use: here Windows gives WPF the real pointer"; }
        }
    }

    /// <summary>A pointer that answers where there is none would leave tests out in silence:
    /// on every desktop but Windows' own, by its name, all of them run.</summary>
    [Fact]
    public void NoTestHereIsLeftOutOnADesktopThatIsNotInUse()
    {
        string desktop = "";
        Sta.Run(() =>
        {
            char[] name = new char[256];
            // UOI_NAME
            Assert.True(NativeMethods.GetUserObjectInformationW(NativeMethods.GetThreadDesktop(NativeMethods.GetCurrentThreadId()), 2, name,
                name.Length * sizeof(char), out int bytes));
            desktop = new string(name, 0, (bytes / sizeof(char)) - 1);   // without the null at its end
        });
        Assert.NotEqual("", desktop);
        // the one in use: NoPointerFact may leave its tests out there
        if (desktop.Equals("Default", StringComparison.OrdinalIgnoreCase)) { return; }
        Assert.Equal([],
            typeof(ChoiceButtonTests).GetMethods()
                .Where(test => test.GetCustomAttribute<FactAttribute>()?.Skip is not null)
                .Select(test => test.Name + " on " + desktop));
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct PixelPoint
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetCursorPos(out PixelPoint point);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr GetThreadDesktop(uint thread);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetUserObjectInformationW(IntPtr of, int what, [Out] char[] text, int bytes, out int needed);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr GetCapture();

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr SetCapture(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ReleaseCapture();

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ScreenToClient(IntPtr window, ref PixelPoint point);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetKeyboardState([Out] byte[] keys);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetKeyboardState(byte[] keys);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }

    [Fact]
    public void AScreenReaderHearsWhatItIsForWhatIsChosenAndThatItOpens() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button);
        try
        {
            AutomationPeer peer = Looks.ControlView(window).Single(p => p.GetClassName() == nameof(ChoiceButton));
            Assert.Equal((AutomationControlType.Button, "Unit, Mbps"), (peer.GetAutomationControlType(), peer.GetName()));
            Assert.Equal(ExpandCollapseState.Collapsed, Opener(button).ExpandCollapseState);
            button.Words = "MB/s";
            Assert.Equal("Unit, MB/s", peer.GetName());
            Assert.Equal("Unit", AutomationProperties.GetName(MenuOf(button)));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void EachKeyOpensItOnTheOneInUseAndEscapeComesBackToTheButton() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            foreach ((Key opens, bool alt) in new[] { (Key.Enter, false), (Key.Space, false), (Key.Down, false), (Key.Down, true) })
            {
                _ = Keyboard.Focus(button);
                Press(button, opens, alt);
                Looks.Settle(window);
                Assert.True(MenuOf(button).IsOpen, $"{opens} (Alt: {alt}) did not open it");
                List<MenuItem> rows = Rows(button);
                Assert.Same(rows[1], Keyboard.FocusedElement);
                Assert.True(rows[1].IsHighlighted, $"{opens}: the row in use does not show that it has the keyboard");
                Press(rows[1], Key.Down);
                Press(rows[2], Key.Down);
                Assert.Same(rows[0], Keyboard.FocusedElement);
                Press(rows[0], Key.Escape);
                Looks.Settle(window);
                Assert.False(MenuOf(button).IsOpen);
                Assert.Same(button, Keyboard.FocusedElement);
                Assert.Equal("Mbps", button.Words);
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public void HomeAndEndGoToTheFirstAndTheLastSpaceChoosesAndTabLeaves() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(button);
            Press(button, Key.Down);
            Looks.Settle(window);
            Press(Rows(button)[1], Key.Home);
            Assert.Same(Rows(button)[0], Keyboard.FocusedElement);
            Press(Rows(button)[0], Key.Tab);
            Looks.Settle(window);
            Assert.Equal((false, "Mbps"), (MenuOf(button).IsOpen, button.Words));
            Assert.Same(button, Keyboard.FocusedElement);

            Press(button, Key.Down);
            Looks.Settle(window);
            Press(Rows(button)[1], Key.End);
            Assert.Same(Rows(button)[2], Keyboard.FocusedElement);
            Press(Rows(button)[2], Key.Space);
            Looks.Settle(window);
            Assert.Equal((false, "MB/s"), (MenuOf(button).IsOpen, button.Words));
            Assert.Same(button, Keyboard.FocusedElement);
        }
        finally { window.Close(); }
    });

    [NoPointerFact]
    public void AMenuThatCouldNotTakeTheMouseClosesWithTheKeysThatReachTheButtonAndAfterAChoice() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100), mouse: false);
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(button);
            foreach (Key key in (Key[])[Key.Escape, Key.Tab, Key.Enter, Key.Space])
            {
                Press(button, Key.Down);
                Looks.Settle(window);
                Assert.Equal((true, false), (MenuOf(button).IsOpen, MenuOf(button).IsMouseCaptureWithin));
                Assert.Same(button, Keyboard.FocusedElement);   // where the real keys go then
                Press(button, key);
                Looks.Settle(window);
                Assert.False(MenuOf(button).IsOpen, $"{key} did not close it");
                Assert.Equal("Mbps", button.Words);
            }
            Opener(button).Expand();
            Looks.Settle(window);
            ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(Rows(button)[2]).GetPattern(PatternInterface.Toggle)).Toggle();
            Looks.Settle(window);
            Assert.Equal((false, "MB/s"), (MenuOf(button).IsOpen, button.Words));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void AChoiceLeavesTheKeyboardOnTheButtonAlsoWhenItWasElsewhereBefore() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Button other = new() { Content = "Other" };
        StackPanel column = new();
        _ = column.Children.Add(other);
        _ = column.Children.Add(button);
        Window window = Open(column, at: new Point(200, 100));
        LetItsMenuHoldTheMouse(button);
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(other);
            Opener(button).Expand();
            Looks.Settle(window);
            Assert.Same(Rows(button)[1], Keyboard.FocusedElement);
            Press(Rows(button)[1], Key.Down);
            Press(Rows(button)[2], Key.Enter);
            Looks.Settle(window);
            Assert.Equal("MB/s", button.Words);
            Assert.Same(button, Keyboard.FocusedElement);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ChoosingARowDoesItOnceAndTheTickIsOnItTheNextTime() => Sta.Run(() =>
    {
        int chosen = 0;
        ChoiceButton button = Unit();
        Func<IReadOnlyList<Choice>> units = button.Choices;
        button.Choices = () => [.. units().Select(unit => unit with { Choose = () =>
        {
            chosen++;
            unit.Choose();
        } })];
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(button);
            Press(button, Key.Down);
            Looks.Settle(window);
            Assert.Equal([false, true, false], Rows(button).Select(row => row.IsChecked));
            Press(Rows(button)[1], Key.Down);
            Press(Rows(button)[2], Key.Enter);
            Looks.Settle(window);
            Assert.Equal((1, "MB/s", false), (chosen, button.Words, MenuOf(button).IsOpen));
            Assert.Same(button, Keyboard.FocusedElement);
            Press(button, Key.Down);
            Looks.Settle(window);
            Assert.Equal([false, false, true], Rows(button).Select(row => row.IsChecked));
            Assert.Same(Rows(button)[2], Keyboard.FocusedElement);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void HoldingEnterOrSpaceOpensItOnceAndChoosesNothingAndHeldOnARowChoosesOnce() => Sta.Run(() =>
    {
        foreach (Key key in (Key[])[Key.Enter, Key.Space]) { Hold(key); }
    });

    private static void Hold(Key key)
    {
        int chosen = 0;
        ChoiceButton button = new()
        {
            Label = "Move to a corner",
            Words = "Choose",
            Choices = () => [.. Corners.Select(corner => new Choice(corner, null, () => chosen++))]
        };
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(button);
            Press(button, key);
            Looks.Settle(window);
            Repeat(Rows(button)[0], key);
            Looks.Settle(window);
            Assert.Equal((0, true), (chosen, MenuOf(button).IsOpen));
            Press(Rows(button)[0], key);
            Looks.Settle(window);
            Repeat(button, key);
            Assert.False(button.IsPressed, "letting go of the key would open it again");
            Looks.Settle(window);
            Assert.Equal((1, false), (chosen, MenuOf(button).IsOpen));
        }
        finally { window.Close(); }
    }

    [Fact]
    public void AKeyLetGoInAnotherWindowOpensItAgainNextTime() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        BrandWindow.Prepare(window);   // the window's own guard is on too, as in every app
        try
        {
            _ = window.Activate();
            // no key-up between them: it went to the other window, so WPF calls each after the first a repeat
            foreach (bool held in (bool[])[true, false, true, false])
            {
                _ = Keyboard.Focus(button);
                KeyMessages.Down(window, Key.Enter, held);
                Assert.Equal(!held, MenuOf(button).IsOpen);
                MenuOf(button).IsOpen = false;
                Looks.Settle(window);
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public void TheRightButtonAndTheMenuKeyOpenTheSameMenu() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            foreach (bool key in (bool[])[false, true])
            {
                _ = Keyboard.Focus(button);
                double at = key ? -1 : 5;   // WPF's own mark for the menu key
                ContextMenuEventArgs args = MenuAsked(button, at);
                button.RaiseEvent(args);
                Looks.Settle(window);
                Assert.Equal((true, true, 3), (args.Handled, MenuOf(button).IsOpen, Rows(button).Count));
                Assert.Equal(key, Rows(button)[1].IsKeyboardFocused);
                MenuOf(button).IsOpen = false;
                Looks.Settle(window);
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public void AScreenReaderOpensItHearsTheTickAndChooses() => Sta.Run(() =>
    {
        int chosen = 0;
        ChoiceButton button = Unit();
        Func<IReadOnlyList<Choice>> units = button.Choices;
        button.Choices = () => [.. units().Select(unit => unit with { Choose = () =>
        {
            chosen++;
            unit.Choose();
        } })];
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            IExpandCollapseProvider opener = Opener(button);
            opener.Expand();
            Looks.Settle(window);
            Assert.Equal(ExpandCollapseState.Expanded, opener.ExpandCollapseState);
            IToggleProvider[] rows = [.. Rows(button)
                .Select(row => (IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(row).GetPattern(PatternInterface.Toggle))];
            Assert.Equal([ToggleState.Off, ToggleState.On, ToggleState.Off], rows.Select(row => row.ToggleState));
            rows[2].Toggle();
            Looks.Settle(window);
            Assert.Equal((1, "MB/s", false), (chosen, button.Words, MenuOf(button).IsOpen));

            opener.Expand();
            Looks.Settle(window);
            opener.Collapse();
            Looks.Settle(window);
            Assert.Equal(ExpandCollapseState.Collapsed, opener.ExpandCollapseState);
            button.IsEnabled = false;
            _ = Assert.Throws<ElementNotEnabledException>(opener.Expand);
            _ = Assert.Throws<ElementNotEnabledException>(opener.Collapse);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void CommandsHaveNoTickAndStartAtTheFirstAndNoChoicesOpenNothing() => Sta.Run(() =>
    {
        string? sent = null;
        ChoiceButton button = new()
        {
            Label = "Move to a corner",
            Words = "Choose",
            Choices = () => [.. Corners.Select(corner => new Choice(corner, null, () => sent = corner))]
        };
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(button);
            Press(button, Key.Space);
            Looks.Settle(window);
            Assert.All(Rows(button), row => Assert.False(row.IsCheckable || MenuTicks.HasColumn(row)));
            Assert.Same(Rows(button)[0], Keyboard.FocusedElement);
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(Rows(button)[1]).GetPattern(PatternInterface.Invoke)).Invoke();
            Looks.Settle(window);
            Assert.Equal(("Top right", "Choose"), (sent, button.Words));

            button.Choices = static () => [];
            Press(button, Key.Down);
            Looks.Settle(window);
            Assert.False(MenuOf(button).IsOpen);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void OnlyThePressThatClosedItsMenuIsNotAPressOfTheButton() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            // Windows' own order: the open menu hears of a press outside it and closes, then the same press reaches what is under it
            void Outside(int time)
            {
                Opener(button).Expand();
                Looks.Settle(window);
                Assert.True(MenuOf(button).IsOpen);
                MenuOf(button)
                    .RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, time,
                        MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownOutsideCapturedElementEvent });
                Assert.False(MenuOf(button).IsOpen);
            }
            bool Swallows(int time)
            {
                MouseButtonEventArgs press = new(Mouse.PrimaryDevice, time, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
                button.RaiseEvent(press);
                return press.Handled;
            }
            Outside(1000);
            Assert.True(Swallows(1000), "the press that closed the menu would open it again");
            Assert.False(Swallows(1400), "the press after it opens nothing");
            Outside(2000);   // this one was elsewhere: the button does not hear of it
            Assert.False(Swallows(2400), "the first press of the button after one elsewhere opens nothing");
        }
        finally { window.Close(); }
    });

    [NoPointerFact]
    public void AClickOpensItTheNextOneClosesItForGoodAndTheOneAfterOpensItAgain() => Sta.Run(() =>
    {
        // false: a menu that Windows did not give the mouse to, where the press is the button's alone
        foreach (bool mouse in (bool[])[true, false])
        {
            foreach (bool right in (bool[])[false, true])
            {
                ChoiceButton button = Unit();
                int opened = 0;
                MenuOf(button).Opened += (_, _) => opened++;
                Window window = Open(button, at: new Point(200, 100), mouse: mouse);
                try
                {
                    _ = window.Activate();
                    string which = $"right button: {right}, the menu has the mouse: {mouse}";
                    Click(button, right, mouse);
                    Assert.True(MenuOf(button).IsOpen, "did not open, " + which);
                    Assert.Equal(mouse, MenuOf(button).IsMouseCaptureWithin);
                    Assert.False(Rows(button)[1].IsHighlighted, "a row shows the keyboard after a press of the mouse, " + which);
                    Click(button, right, mouse);
                    Assert.Equal((false, 1), (MenuOf(button).IsOpen, opened));
                    Click(button, right, mouse);
                    Assert.Equal((true, 2), (MenuOf(button).IsOpen, opened));
                    Assert.Equal(mouse, MenuOf(button).IsMouseCaptureWithin);
                    Click(button, !right, mouse);
                    Assert.Equal((false, 2), (MenuOf(button).IsOpen, opened));
                    Assert.Equal("Mbps", button.Words);
                }
                finally { window.Close(); }
            }
        }
    });

    [NoPointerFact]
    public void TheMenuKeyOpensItAlsoAfterAPressThatClosedIt() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            Click(button);
            Click(button);
            Assert.False(MenuOf(button).IsOpen);
            MouseButtonEventArgs later = new(Mouse.PrimaryDevice, Environment.TickCount,
                MouseButton.Right) { RoutedEvent = Mouse.PreviewMouseUpEvent };
            button.RaiseEvent(later);
            Assert.False(later.Handled, "the press that closed the menu was let go before");
            button.RaiseEvent(MenuAsked(button, -1));
            Looks.Settle(window);
            Assert.True(MenuOf(button).IsOpen);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ChoosingMovesNoTickInTheMenuThatIsClosing() => Sta.Run(() =>
    {
        foreach (int row in (int[])[1, 2])   // the one in use, and another
        {
            ChoiceButton button = Unit();
            Window window = Open(button, at: new Point(200, 100));
            try
            {
                _ = window.Activate();
                _ = Keyboard.Focus(button);
                Press(button, Key.Down);
                Looks.Settle(window);
                List<MenuItem> rows = Rows(button);
                List<string> moved = [];
                foreach (MenuItem each in rows)
                {
                    each.Checked += (_, _) => moved.Add(each.Header + " on");
                    each.Unchecked += (_, _) => moved.Add(each.Header + " off");
                }
                if (row == 2) { Press(rows[1], Key.Down); }
                Press(rows[row], Key.Enter);
                Looks.Settle(window);
                Assert.Equal(Units[row], button.Words);
                Assert.Empty(moved);
                Assert.Equal([false, true, false], rows.Select(each => each.IsChecked));
                Assert.All(rows, each => Assert.True(MenuTicks.HasColumn(each)));
            }
            finally { window.Close(); }
        }
    });

    [Fact]
    public void AScreenReaderHearsARowsWordsAsTheyAreAndNoTickOnACommand() => Sta.Run(() =>
    {
        ChoiceButton button = Unit(Long);
        button.Choices = () => [new(Long, true, static () => { }), new("A_command", null, static () => { })];
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            Opener(button).Expand();
            Looks.Settle(window);
            AutomationPeer[] rows = [.. Rows(button).Select(UIElementAutomationPeer.CreatePeerForElement)];
            Assert.Equal([Long, "A_command"], rows.Select(row => row.GetName()));
            Assert.Equal([true, false], rows.Select(row => row.GetPattern(PatternInterface.Toggle) is not null));
            Assert.Equal("Unit, " + Long, UIElementAutomationPeer.CreatePeerForElement(button).GetName());
        }
        finally { window.Close(); }
    });

    [Fact]
    public void WordsThatAreCutAreWholeInATooltipWhichAScreenReaderDoesNotReadAsWell() => Sta.Run(() =>
    {
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            ChoiceButton button = Unit(Long);
            Window window = Open(button);
            try
            {
                AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(button);
                Assert.Equal(Long, button.ToolTip);
                Assert.True(ToolTipService.GetShowsToolTipOnKeyboardFocus(button));
                Assert.Equal("", peer.GetHelpText());
                AutomationProperties.SetHelpText(button, "Help");
                Assert.Equal("Help", peer.GetHelpText());
                AutomationProperties.SetHelpText(button, "");
                foreach (string fits in Units)
                {
                    button.Words = fits;
                    Looks.Settle(window);
                    Assert.Null(button.ToolTip);
                }
                button.Words = Long;
                Assert.Equal(Long, button.ToolTip);
                button.Words = "MB/s";

                button.ToolTip = "The app's own";
                button.Words = Long;
                Looks.Settle(window);
                Assert.Equal(("The app's own", "The app's own"), (button.ToolTip, peer.GetHelpText()));
            }
            finally { window.Close(); }
        }
    });

    [Fact]
    public void TheTooltipIsRightAtTheBiggestTextSizeAndWhileTheButtonIsOff() => Sta.Run(() =>
    {
        // cut at both sizes, and narrower than the big button if it were measured in the small text
        const string Cut = "Intel(R) Wi-Fi 6E AX211 160MHz";
        ChoiceButton button = Unit(Cut);
        Window window = Open(button);
        try
        {
            Assert.Equal(Cut, button.ToolTip);
            using IDisposable text = TextScale.Force(225);
            Looks.Settle(window);
            Assert.Equal(Cut, button.ToolTip);
            button.Words = "MB/s";
            Looks.Settle(window);
            Assert.Null(button.ToolTip);
            button.IsEnabled = false;
            button.Words = Cut;
            Assert.Equal((Cut, true), (button.ToolTip, ToolTipService.GetShowOnDisabled(button)));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ATooltipTheAppSetsWhileTheButtonsOwnIsThereStaysAndSoDoesABinding() => Sta.Run(() =>
    {
        ChoiceButton button = Unit(Long);
        Window window = Open(button);
        try
        {
            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(button);
            Assert.Equal(Long, button.ToolTip);
            button.ToolTip = "The app's own";
            Assert.Equal("The app's own", peer.GetHelpText());
            foreach (string words in (string[])["MB/s", Long + " (2)"])
            {
                button.Words = words;
                Looks.Settle(window);
                Assert.Equal("The app's own", button.ToolTip);
            }

            TextBlock source = new();
            _ = button.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(FrameworkElement.Tag)) { Source = source });
            foreach (string words in (string[])["MB/s", Long])
            {
                button.Words = words;
                Looks.Settle(window);
                Assert.Null(button.ToolTip);
            }
            source.Tag = "From the binding";
            Assert.Equal(("From the binding", "From the binding"), (button.ToolTip, peer.GetHelpText()));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void AScreenReaderIsToldWhenItOpensAndWhenItCloses() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            (int, int) opens = ((int)ExpandCollapseState.Collapsed, (int)ExpandCollapseState.Expanded),
                closes = ((int)ExpandCollapseState.Expanded, (int)ExpandCollapseState.Collapsed);
            System.Collections.Concurrent.ConcurrentQueue<(int, int)> heard = new();
            // the listener asks this thread for what it wants to know, so it goes on working while it waits
            void Wait(Func<bool> until) => Assert.True(Sta.Until(until), "it never came; heard: " + string.Join(", ", heard));
            Task listening = Task.Run(() => Automation.AddAutomationPropertyChangedEventHandler(AutomationElement.FromHandle(handle),
                TreeScope.Subtree,
                (_, e) => heard.Enqueue(((int)e.OldValue, (int)e.NewValue)), ExpandCollapsePattern.ExpandCollapseStateProperty));
            Wait(() => listening.IsCompleted);
            listening.GetAwaiter().GetResult();
            try
            {
                Opener(button).Expand();
                Wait(() => heard.Contains(opens));
                Assert.False(Sta.Until(() => heard.Contains(closes), TimeSpan.FromSeconds(0.3)),
                    "told that it closed while it is open; heard: " + string.Join(", ", heard));
                Opener(button).Collapse();
                Wait(() => heard.Contains(closes));
            }
            finally
            {
                Task over = Task.Run(Automation.RemoveAllEventHandlers);
                _ = Sta.Until(() => over.IsCompleted);   // no assertion here: it would hide the one that failed before it
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public void TheMenusPlaceIsRightAtAnotherScaleThanThisPcs() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button);
        try
        {
            foreach (double scale in (double[])[1, 1.25, 1.5, 2])
            {
                Size target = new(button.ActualWidth * scale, button.ActualHeight * scale), popup = new(300 * scale, 200 * scale);
                Point[] places = [.. MenuOf(button).CustomPopupPlacementCallback(popup, target, default).Select(place => place.Point)];
                // the card is the popup less the room for its shadow: 12 at the sides, 8 over it, 16 under it
                Assert.All(places, place => Assert.Equal(target.Width, place.X + popup.Width - (12 * scale), 6));
                Assert.Equal(target.Height, places[0].Y + (8 * scale), 6);
                Assert.Equal(0, places[1].Y + popup.Height - (16 * scale), 6);
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public void TheMenuStandsUnderTheButtonRightEdgeOnRightEdgeNoNarrowerThanItAndAboveItAtTheBottomOfTheScreen() => Sta.Run(() =>
    {
        Rect area = SystemParameters.WorkArea;
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            foreach (bool low in (bool[])[false, true])
            {
                foreach (string first in (string[])["Automatic", Long])
                {
                    ChoiceButton button = Unit();
                    button.Choices = () => [new(first, false, static () => { }), new("Mbps", true, static () => { })];
                    Window window = Open(button, at: new Point(area.Left + 700, low ? area.Bottom - 120 : area.Top + 40));
                    try
                    {
                        Opener(button).Expand();
                        Looks.Settle(window);
                        Border card = (Border)MenuOf(button).Template.FindName("AShadow", MenuOf(button));
                        Point start = button.PointToScreen(new Point(0, 0)),
                            end = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
                        Point cardStart = card.PointToScreen(new Point(0, 0)),
                            cardEnd = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
                        Assert.Equal(end.X, cardEnd.X, 1.01);
                        Assert.True(cardStart.X <= start.X + 1.01,
                            $"{percent}%: the menu starts at {cardStart.X}, the button at {start.X}");
                        Assert.Equal(low ? start.Y : end.Y, low ? cardEnd.Y : cardStart.Y, 1.01);
                        TextBlock words = Drawn(Rows(button)[0]).OfType<TextBlock>().First(each => each.ActualWidth > 0);
                        words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Assert.True(words.ActualWidth >= words.DesiredSize.Width - words.Margin.Left - words.Margin.Right - 0.5,
                            $"{percent}%: '{first}' is cut");
                    }
                    finally { window.Close(); }
                }
            }
        }
    });

    [Fact]
    public void AMenuWiderThanItsButtonStaysOnTheScreenAtTheLeftEdge() => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(225);
        ChoiceButton button = Unit();
        button.Choices = () => [new(Long, false, static () => { })];
        Window window = Open(button, at: SystemParameters.WorkArea.TopLeft);
        try
        {
            Opener(button).Expand();
            Looks.Settle(window);
            Border card = (Border)MenuOf(button).Template.FindName("AShadow", MenuOf(button));
            Assert.True(card.ActualWidth > button.ActualWidth + 24, "the menu is not wide enough to prove it");
            Assert.True(card.PointToScreen(new Point(0, 0)).X >= window.PointToScreen(new Point(0, 0)).X - 1.01,
                "the menu starts off the screen");
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ItIsAsWideWhateverIsChosenAndGrowsWithTheText() => Sta.Run(() =>
    {
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            StackPanel column = new() { HorizontalAlignment = HorizontalAlignment.Left };
            ChoiceButton small = Unit("Mbps"), large = Unit(Long);
            _ = column.Children.Add(small);
            _ = column.Children.Add(large);
            Window window = Open(column);
            try
            {
                // the buttons themselves fill their column
                Assert.Equal(((DockPanel)small.Content).ActualWidth, ((DockPanel)large.Content).ActualWidth);
                Assert.Equal((148 * percent / 100.0) + 40,
                    ((DockPanel)small.Content).ActualWidth + small.Padding.Left + small.Padding.Right, 1.0);
                Shape chevron = ((DockPanel)large.Content).Children.OfType<Shape>().Single();
                TextBlock words = ((DockPanel)large.Content).Children.OfType<TextBlock>().Single();
                double Right(FrameworkElement part, double to) => part.TransformToAncestor(large).Transform(new Point(to, 0)).X;
                Assert.True(Right(words, words.ActualWidth) < Right(chevron, 0), $"{percent}%: the words run into the arrow");
                Assert.True(Right(chevron, chevron.ActualWidth) <= large.ActualWidth, $"{percent}%: the arrow is cut off");
            }
            finally { window.Close(); }
        }
    });

    [Fact]
    public void ItsArrowIsTheColourOfItsWordsInEverySetAndItsPictures() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            foreach (BrandMode mode in Modes)
            {
                ChoiceButton open = Unit(), wide = Unit(Long), off = Unit();
                open.Choices = () => [new("Automatic", false, static () => { }), new("Mbps", true, static () => { }),
                    new(Long, false, static () => { })];
                off.IsEnabled = false;
                StackPanel column = new() { HorizontalAlignment = HorizontalAlignment.Left };
                foreach (ChoiceButton each in new[] { open, wide, off })
                {
                    each.Margin = new Thickness(0, 0, 0, 12);
                    _ = column.Children.Add(each);
                }
                Window window = Open(column, mode, new Point(200, 100));
                try
                {
                    Color Of(string token) => ((SolidColorBrush)window.FindResource("Brand." + token)).Color;
                    foreach (ChoiceButton each in new[] { open, wide, off })
                    {
                        DockPanel content = (DockPanel)each.Content;
                        Color words = ((SolidColorBrush)content.Children.OfType<TextBlock>().Single().Foreground).Color;
                        Assert.Equal(words, ((SolidColorBrush)content.Children.OfType<Shape>().Single().Stroke).Color);
                        if (each == off) { Assert.Equal(Of("TextDisabled"), words); }
                    }
                    Opener(open).Expand();
                    Looks.Settle(window);
                    if (dir is null) { continue; }
                    foreach (double scale in Scales)
                    {
                        string name = $"{mode.ToString().ToLowerInvariant()}-{scale * 100:0}{(percent > 100 ? "-text" + percent : "")}.png";
                        Save(Looks.Picture(window, scale, Of("Card")), dir, "choice-" + name);
                        Save(MenuPicture(window, MenuOf(open), scale, Of("Card")), dir, "choice-menu-" + name);
                    }
                }
                finally { window.Close(); }
            }
        }
    });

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
        using FileStream file = File.Create(Path.Combine(dir, name));
        png.Save(file);
    }
}
