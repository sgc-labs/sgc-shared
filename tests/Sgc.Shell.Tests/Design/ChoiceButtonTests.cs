// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Sgc.Shell.Design;
using static Sgc.Shell.Tests.Design.ChoiceButtons;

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
    /// <summary>What WPF raises for the right button at a place, or for the menu key at -1.</summary>
    private static ContextMenuEventArgs MenuAsked(ChoiceButton button, double at) =>
        (ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs), BindingFlags.NonPublic | BindingFlags.Instance, null,
            [button, true, at, at], null)!;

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
}
