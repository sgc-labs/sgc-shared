// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>Settings, About and the like open in the middle of the window they were asked from, one at a time, and lock it.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SecondWindowTests : PlacementTestBase
{
    private static Window Second(string? remembers = null, double height = 300)
    {
        Window w = new()
        {
            Content = new Border { Height = height },
            Width = 400,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.CanResize,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        TextScale.SetGrows(w, true);
        if (remembers is not null) { Placement.SetRemembers(w, remembers); }
        return w;
    }

    private static Point Middle(Window w)
    {
        Rect seen = SeenFrame.Of(w);
        return new Point(seen.Left + (seen.Width / 2), seen.Top + (seen.Height / 2));
    }

    private static void AssertOver(Window asker, Window opened)
    {
        (Point a, Point b) = (Middle(asker), Middle(opened));
        Assert.True((a - b).Length <= 2, $"the middle of the one is at {b}, of the other at {a}");
    }

    private static T WhileOpen<T>(Window asker, Window second, Func<T> look)
    {
        T? seen = default;
        using IDisposable shows = SecondWindow.UseShow(w =>
        {
            w.Show();
            Looks.Settle(w);
            seen = look();
            w.Close();
            return null;
        });
        _ = SecondWindow.Show(() => second, asker);
        return seen!;
    }

    [Fact]
    public void ItOpensInTheMiddleOfTheWindowItWasAskedFromWhereverThatIs() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        foreach ((double left, double top) in new[] { (700.0, 300.0), (300.0, 200.0) })
        {
            Put(main, left, top);
            Window second = Second();
            _ = WhileOpen(main, second, () => { AssertOver(main, second); return 0; });
        }
        main.Close();
    });

    [Fact]
    public void OverAWindowAtTheScreensEdgeAllOfItIsInView() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        Put(main, 1700, 900);
        Window second = Second(height: 500);
        Rect seen = WhileOpen(main, second, () => SeenFrame.Of(second));
        Assert.Equal(Big.Right, seen.Right, 1.5);
        Assert.Equal(Big.Bottom, seen.Bottom, 1.5);
        main.Close();
    });

    [Fact]
    public void ItKeepsTheSizeAPersonGaveItAndNotItsPlace() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        Put(main, 700, 200);
        Window second = Second("settings");
        _ = WhileOpen(main, second, () =>
        {
            second.SizeToContent = SizeToContent.Manual;   // the person sizes it, which has WPF stop fitting it to its content
            (second.Width, second.Height) = (520, 460);
            Put(second, 20, 20);
            return 0;
        });
        desk.StartAgain();
        Window again = Second("settings");
        _ = WhileOpen(main, again, () =>
        {
            AssertSize(again, 520, 460);
            AssertOver(main, again);
            return 0;
        });
        main.Close();
    });

    [Fact]
    public void AfterItOpenedItStaysWhereThePersonPutsItAsItGrows() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        Window second = Second();
        _ = WhileOpen(main, second, () =>
        {
            Assert.True(Sta.Until(() => second.IsLoaded));
            Looks.Settle(second);
            Put(second, 900, 100);
            ((Border)second.Content).Height = 420;
            Looks.Settle(second);
            AssertAt(second, 900, 100);
            return 0;
        });
        main.Close();
    });

    [Fact]
    public void AskedForFromTheTrayItStandsInTheMiddleOfTheScreenAndInTheTaskbar() => Sta.Run(() =>
    {
        Window main = new() { ShowActivated = false };
        Window second = Second();
        _ = new WindowInteropHelper(main).EnsureHandle();
        (Rect Seen, Rect Screen, bool Listed) at = WhileOpen(main, second,
            () => (SeenFrame.Of(second), ScrollAccess.OnScreenWorkArea(second)!.Value, second.ShowInTaskbar));
        Assert.Equal(at.Screen.Left + (at.Screen.Width / 2), at.Seen.Left + (at.Seen.Width / 2), 2.0);
        Assert.Equal(at.Screen.Top + (at.Screen.Height / 2), at.Seen.Top + (at.Seen.Height / 2), 2.0);
        Assert.True(at.Listed);
        main.Close();
    });

    [Fact]
    public void WhileOneIsOpenNoOtherOpensAndTheMainWindowIsSwitchedOff() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        Assert.False(SecondWindow.BringForward());
        bool made = false;
        Window second = Second();
        _ = WhileOpen(main, second, () =>
        {
            Assert.True(ModalOwner.IsHeld(main));
            Assert.False(((UIElement)main.Content).IsEnabled);
            _ = SecondWindow.Show(() => { made = true; return Second(); }, main);
            Assert.True(SecondWindow.BringForward());
            return 0;
        });
        Assert.False(made);
        Assert.False(ModalOwner.IsHeld(main));
        Assert.True(((UIElement)main.Content).IsEnabled);
        Assert.False(SecondWindow.BringForward());
        main.Close();
    });

    [Fact]
    public void OneAskedFromTheOpenOneOpensOverIt() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        Window second = Second(), third = Second(height: 120);
        Window[] owners = WhileOpen(main, second, () => WhileOpen(second, third, () =>
        {
            AssertOver(second, third);
            return new[] { second.Owner!, third.Owner! };
        }));
        Assert.Equal([main, second], owners);
        main.Close();
    });

    [Theory]
    [InlineData(0x201, true)]    // the left button pressed
    [InlineData(0x204, true)]
    [InlineData(0x200, false)]   // the pointer moves over it
    public void APressOnTheLockedWindowBringsTheOpenOneToTheFront(int mouse, bool comes) => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        Window second = Second();
        WindowState after = WhileOpen(main, second, () =>
        {
            second.WindowState = WindowState.Minimized;
            // as Windows sends it to a window that is switched off
            _ = NativeMethods.SendMessageW(new WindowInteropHelper(main).Handle, 0x20, IntPtr.Zero, new IntPtr((mouse << 16) | 0xFFFE));
            return second.WindowState;
        });
        Assert.Equal(comes ? WindowState.Normal : WindowState.Minimized, after);
        main.Close();
    });

    [Fact]
    public void AMainWindowThatComesOutOfTheTrayMeanwhileIsLockedToo() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        main.Hide();
        IntPtr handle = new WindowInteropHelper(main).Handle;
        Window second = Second();
        _ = WhileOpen(main, second, () =>
        {
            main.Show();
            Assert.False(NativeMethods.IsWindowEnabled(handle));
            return 0;
        });
        Assert.True(NativeMethods.IsWindowEnabled(handle));
        main.Close();
    });

    [Fact]
    public void AMainWindowThatCameOutOfTheTrayHasTheKeyboardWhenTheOpenOneCloses() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        main.Hide();
        IntPtr handle = new WindowInteropHelper(main).Handle;
        Window second = Second();
        bool ready = false, given = false;
        IntPtr open = IntPtr.Zero, keyboard = IntPtr.Zero;
        InDialog(second, () =>
        {
            main.Show();
            open = new WindowInteropHelper(second).Handle;
            HwndSource.FromHwnd(open)!.AddHook(OnGoing);
            HwndSource.FromHwnd(handle)!.AddHook(OnUsed);
            PlainWindow.Use(open);
            Assert.Equal(open, NativeMethods.GetFocus());
            second.Close();
        });
        _ = SecondWindow.Show(() => second, main);
        Assert.True(ready);
        Assert.True(given);
        Assert.Equal(handle, keyboard);
        main.Close();

        IntPtr OnGoing(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // WM_DESTROY. Not after Show: on a desktop in use another program may have come to the front by then
            if (message == 0x02) { (ready, keyboard) = (NativeMethods.IsWindowEnabled(handle), NativeMethods.GetFocus()); }
            return IntPtr.Zero;
        }

        // WM_ACTIVATE while the open one is still on show. Once it is hidden Windows chooses, and on a desktop in use not this window
        IntPtr OnUsed(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            given |= message == 0x06 && wParam != IntPtr.Zero && NativeMethods.IsWindowVisible(open);
            return IntPtr.Zero;
        }
    });

    [Fact]
    public void AMainWindowThatCameOutOfTheTrayDoesNotComeForwardWhenTheOpenOneClosesUnused() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        main.Hide();
        IntPtr handle = new WindowInteropHelper(main).Handle;
        Window second = Second();
        bool used = false;
        PlainWindow? other = null;
        InDialog(second, () =>
        {
            main.Show();
            other = new();
            other.Use();
            HwndSource.FromHwnd(handle)!.AddHook(OnUsed);
            second.Close();
        });
        _ = SecondWindow.Show(() => second, main);
        Assert.True(NativeMethods.IsWindowEnabled(handle));
        Assert.False(used);
        other?.Dispose();
        main.Close();

        IntPtr OnUsed(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            used |= message == 0x06 && wParam != IntPtr.Zero;   // WM_ACTIVATE
            return IntPtr.Zero;
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMainWindowOutOfSightDoesNotGetTheKeyboardWhenTheOpenOneCloses(bool minimized) => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        if (minimized) { main.WindowState = WindowState.Minimized; }
        else { main.Hide(); }
        Window second = Second();
        bool used = false;
        PlainWindow? other = null;
        InDialog(second, () =>
        {
            other = new();
            HwndSource.FromHwnd(new WindowInteropHelper(main).Handle)!.AddHook(OnUsed);
            PlainWindow.Use(new WindowInteropHelper(second).Handle);
            second.Close();
        });
        _ = SecondWindow.Show(() => second, main);
        Assert.False(used);
        other?.Dispose();
        main.Close();

        IntPtr OnUsed(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            used |= message == 0x06 && wParam != IntPtr.Zero;   // WM_ACTIVATE
            return IntPtr.Zero;
        }
    });

    [Fact]
    public void AMainWindowThatCameOutOfTheTrayStaysLockedWhileTheOpenOneRefusesToCloseOrIsMinimizedWithIt() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window main = desk.Open(MainWindow());
        main.Hide();
        IntPtr handle = new WindowInteropHelper(main).Handle;
        Window second = Second();
        bool refuses = true;
        List<bool> enabled = [];
        second.Closing += (_, e) => e.Cancel = refuses;
        InDialog(second, () =>
        {
            main.Show();
            second.Close();
            enabled.Add(NativeMethods.IsWindowEnabled(handle));
            main.WindowState = WindowState.Minimized;
            Assert.False(NativeMethods.IsWindowVisible(new WindowInteropHelper(second).Handle));
            enabled.Add(NativeMethods.IsWindowEnabled(handle));
            main.WindowState = WindowState.Normal;
            refuses = false;
            second.Close();
        });
        _ = SecondWindow.Show(() => second, main);
        Assert.Equal([false, false], enabled);
        Assert.True(NativeMethods.IsWindowEnabled(handle));
        main.Close();
    });

    // once the window is up in ShowDialog
    private static void InDialog(Window window, Action act) =>
        window.ContentRendered += (_, _) => _ = window.Dispatcher.BeginInvoke(act);

    [TwoScreensFact]
    public void OverAWindowOnARealSecondScreenItIsInTheMiddleOfItAtThatScreensScale() => Sta.RunOnNewThread(() =>
    {
        TwoScreensFactAttribute.ScaleAsTheAppsDo();
        Rect work = TwoScreensFactAttribute.Second().Work;
        using IDisposable area = ScrollAccess.UseWorkArea(ScrollAccess.OnScreenWorkArea);
        Window main = MainWindow();
        (main.Left, main.Top, main.ShowActivated) = (60, 60, false);
        main.Show();
        foreach (Point at in new[] { new Point(60, 60), new Point(work.Left + 200, work.Top + 150) })
        {
            Assert.True(TwoScreensFactAttribute.PutAt(main, at.X, at.Y));
            Looks.Settle(main);
            Window second = Second();
            _ = WhileOpen(main, second, () =>
            {
                Assert.Equal(Scale(main), Scale(second));
                AssertOver(main, second);
                return 0;
            });
        }
        main.Close();

        static double Scale(Window w) => PresentationSource.FromVisual(w)!.CompositionTarget.TransformToDevice.M11;
    });

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowEnabled(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr GetFocus();
    }
}
