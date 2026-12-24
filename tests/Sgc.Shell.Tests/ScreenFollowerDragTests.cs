// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using static Sgc.Shell.Tests.FollowedWindows;

namespace Sgc.Shell.Tests;

/// <summary><see cref="ScreenFollower"/> while a person moves or resizes the window: nothing fights the hand, and their size is
/// kept.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ScreenFollowerDragTests
{
    /// <summary>
    /// Runs Windows' keyboard move loop (Alt+Space, Move; no mouse button down) on the window's thread: <paramref name="inside"/> runs
    /// while the loop holds the window, then Enter ends it. Hidden desktop only:
    /// a keyboard move puts the pointer on the window, which would take the person's mouse.
    /// </summary>
    private static void InARealMoveLoop(Window w, Action inside)
    {
        const int SysCommand = 0x0112, Move = 0xF010, KeyDown = 0x0100, Return = 0x0D, CancelMode = 0x001F;
        IntPtr handle = HandleOf(w);
        ExceptionDispatchInfo? failure = null;
        bool ran = false;
        DispatcherTimer during = new() { Interval = TimeSpan.FromMilliseconds(200) };
        during.Tick += (_, _) =>
        {
            during.Stop();
            try { inside(); }
            catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }
            ran = true;
            _ = NativeMethods.PostMessageW(handle, KeyDown, Return, IntPtr.Zero);
        };
        // a loop the key did not end is ended anyway, and the test fails below
        DispatcherTimer rescue = new() { Interval = TimeSpan.FromSeconds(30) };
        rescue.Tick += (_, _) =>
        {
            rescue.Stop();
            _ = NativeMethods.SendMessageW(handle, CancelMode, IntPtr.Zero, IntPtr.Zero);
        };
        during.Start();
        rescue.Start();
        _ = NativeMethods.SendMessageW(handle, SysCommand, Move, IntPtr.Zero);   // returns when the loop ends
        during.Stop();
        rescue.Stop();
        failure?.Throw();
        Assert.True(ran, "Windows' move loop ended before anything ran inside it");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // the app asked for the window's handle before it was shown
    public void WhileThePersonDragsTheWindowIsNeitherResizedNorMovedAndWhenTheyLetGoItIsFittedToTheScreenItIsOn(bool handleFirst) =>
        Sta.Run(() =>
        {
            using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
            using IDisposable text = TextScale.Force(225);
            Window w = Designed(Big.Left + 100, Big.Top + 100);
            ScrollAccess.FitToScreen(w);
            if (handleFirst) { _ = new WindowInteropHelper(w).EnsureHandle(); }
            w.Show();
            w.UpdateLayout();
            (double height, double width) = (w.Height, w.Width);
            using Hold hold = new(w);
            w.Left = Small.Left + 40;   // dragged onto the smaller screen, so that the area under it changes while they hold it
            w.Top = Small.Bottom - 100;
            w.UpdateLayout();
            Assert.Equal(Big.Height, w.MaxHeight, 3);   // the limit, the size and the place all wait
            Assert.Equal(height, w.Height, 3);
            Assert.Equal(width, w.Width, 3);
            Assert.Equal(Small.Bottom - 100, w.Top, 0.5);
            hold.LetGo();
            w.UpdateLayout();
            Assert.Equal(Small.Height, w.MaxHeight, 3);
            Assert.Equal(Small.Height * 0.92, w.Height, 0.5);   // the size for the screen it is on now
            AssertInside(w, Small, "let go");
            w.Close();
        });

    [Fact]
    public void AResizeThePersonMakesIsNotTakenBackWhenTheyLetGoAtALargeTextSize() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(225);
        Window w = Designed(Big.Left + 100, Big.Top);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.True(w.Height < Big.Height * 0.93, "it opens at the 92% held for the text size");
        using (Hold hold = new(w))
        {
            // the bottom edge dragged to the foot of the screen: the window allows it (its maximum is the whole area)
            w.Height = Big.Height;
            w.UpdateLayout();
            hold.LetGo();
        }
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.Height, 0.5);   // as they left it, not snapped back to 92%
        AssertInside(w, Big, "after their resize");
        using (Hold hold = new(w))   // and dragging the enlarged window about the same screen by its title bar changes nothing either
        {
            w.Left += 200;
            hold.LetGo();
        }
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.Height, 0.5);
        w.Close();
    });

    [Fact]
    public void ATextSizeChangeAfterThePersonsResizeStillSizesTheWindowForTheNewText() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Window w = Designed(Big.Left + 100, Big.Top);
        ScrollAccess.FitToScreen(w);
        using (TextScale.Force(100))
        {
            w.Show();
            w.UpdateLayout();
            using (Hold hold = new(w))
            {
                w.Height = 700;
                hold.LetGo();
            }
            w.UpdateLayout();
            Assert.Equal(700, w.Height, 0.5);
            using (TextScale.Force(150))
            {
                // the Size still runs when the text size changed, from the size the person chose
                Assert.Equal(700 * TextScale.GrowthFor(1.5), w.Height, 0.5);
            }
        }
        w.Close();
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    public void AResizeThePersonMadeIsKeptWhenTheyDragTheWindowToAScreenWithAnotherDpi(int percent) => Sta.Run(() =>
    {
        // The person widens the window and lets go (a resize of their own runs no Size, so the follower has not taken it yet); then they
        // drag it to a screen at another DPI. The DPI changes inside the drag, WPF puts back Windows' suggestion (the same width in units),
        // and the Size runs when they let go: it must work from their width
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        using IDisposable text = TextScale.Force(percent);
        DpiProbe w = new()
        {
            Width = 480,
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Big.Left + 50,
            Top = Big.Top,
            ShowActivated = false
        };
        TextScale.SetGrows(w, true);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(480 * TextScale.GrowthFor(percent / 100.0), w.Width, 0.5);
        using (Hold hold = new(w))
        {
            w.Width = 700;   // the right edge dragged out
            hold.LetGo();
        }
        w.UpdateLayout();
        Assert.Equal(700, w.Width, 0.5);
        using (Hold hold = new(w))   // and the window dragged by its title bar onto a screen at another DPI
        {
            w.AfterTheEvent = () => w.Width = 700;   // Windows' suggestion keeps the width it had in units
            w.Say();
            Looks.Settle(w);   // what is queued after Windows' message runs, while the window is still held
            Assert.Equal(700, w.Width, 0.5);   // nothing under the hand
            hold.LetGo();
        }
        Looks.Settle(w);
        Assert.Equal(700, w.Width, 0.5);   // their width, not the 480 the window was designed at
        w.Close();
    });

    [Fact]
    public void AResizeThePersonMadeIsKeptWhenTheDisplayScaleChangesWithoutADrag() => Sta.Run(() =>
    {
        // The display scale is changed in Windows' settings after the person widened the window: the DPI change arrives with no drag, and
        // the Size in the event and the one after Windows' message both work from their width
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        using IDisposable text = TextScale.Force(100);
        DpiProbe w = new()
        {
            Width = 480,
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Big.Left + 50,
            Top = Big.Top,
            ShowActivated = false
        };
        TextScale.SetGrows(w, true);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        using (Hold hold = new(w))
        {
            w.Width = 700;
            hold.LetGo();
        }
        w.UpdateLayout();
        double inTheEvent = double.NaN;
        w.AfterTheEvent = () =>
        {
            inTheEvent = w.Width;   // what the Size in the event left
            w.Width = 700;   // Windows' suggestion
        };
        w.Say();
        Looks.Settle(w);
        Assert.Equal(700, inTheEvent, 0.5);
        Assert.Equal(700, w.Width, 0.5);
        w.Close();
    });

    [Fact]
    public void AResizeThePersonMakesAfterWindowsSuggestionInTheSameDragIsTheirs() => Sta.Run(() =>
    {
        // Only the size WPF set from Windows' rectangle is not the person's. The DPI changes mid edge-resize (the edge crossed onto another
        // DPI), WPF sets the suggestion, they keep dragging, and the height they let go at is theirs
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        using IDisposable text = TextScale.Force(225);
        DpiProbe w = new()
        {
            Width = 480,
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Big.Left + 50,
            Top = Big.Top,
            ShowActivated = false
        };
        TextScale.SetGrows(w, true);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(580 * TextScale.GrowthFor(2.25), w.Height, 0.5);
        using (Hold hold = new(w))
        {
            w.AfterTheEvent = () => w.Height = 900;   // Windows' suggestion
            w.Say();
            Looks.Settle(w);
            w.Height = 800;   // and the person goes on dragging the edge
            hold.LetGo();
        }
        Looks.Settle(w);
        Assert.Equal(800, w.Height, 0.5);   // theirs, not the rule's 942 from the design
        using (TextScale.Force(100))
        {
            Assert.Equal(800 / TextScale.GrowthFor(2.25), w.Height, 0.5);   // and it is the size the window is designed at from now on
        }
        w.Close();
    });

    [HiddenDesktopFact]
    public void InsideWindowsOwnMoveLoopNothingIsResizedEvenWithNoMouseButtonDownAndWhenTheLoopEndsTheWindowIsFitted() => Sta.Run(() =>
    {
        // the real path: Windows' keyboard move loop sends WM_ENTERSIZEMOVE and WM_EXITSIZEMOVE
        // and reports that it holds the window while running
        Assert.True(HiddenDesktop.IsHere, "a real move loop runs only on the hidden desktop: see InARealMoveLoop");
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        Window w = Designed(Big.Left + 100, Big.Top + 50);
        ScrollAccess.FitToScreen(w);
        using IDisposable text = TextScale.Force(100);
        w.Show();
        w.UpdateLayout();
        Assert.False(ScreenFollower.HeldByWindows(w), "no move loop holds a window that is not being moved");
        bool heldInside = false;
        double heightInside = double.NaN;
        IDisposable? bigger = null;
        InARealMoveLoop(w, () =>
        {
            heldInside = ScreenFollower.HeldByWindows(w);
            bigger = TextScale.Force(150);   // the text size changes while the window is held: nothing is done under the hand
            w.UpdateLayout();
            heightInside = w.Height;
        });
        using (bigger)
        {
            Assert.True(heldInside, "Windows' move loop holds the window, keyboard or mouse");
            Assert.Equal(580, heightInside, 0.5);
            Assert.False(ScreenFollower.HeldByWindows(w));
            w.UpdateLayout();
            // done when the loop ended (where: the keyboard move brings a window that is on no screen onto one)
            Assert.Equal(580 * TextScale.GrowthFor(1.5), w.Height, 0.5);
        }
        w.Close();
    });

    [HiddenDesktopFact]
    public void ADragWhoseEndNeverReachedTheWindowIsLetGoOfAtTheNextFitOnceWindowsNoLongerHoldsIt() => Sta.Run(() =>
    {
        // The WM_EXITSIZEMOVE of a real move loop is lost before the follower sees it;
        // the window must not stop following its screen for good
        Assert.True(HiddenDesktop.IsHere, "a real move loop runs only on the hidden desktop: see InARealMoveLoop");
        Rect screen = Big;   // whatever the keyboard move does with the window's place (it brings a window that is on no screen onto one)
        using IDisposable area = ScrollAccess.UseWorkArea(_ => screen);
        Window w = Designed(Big.Left + 100, Big.Top + 50);
        ScrollAccess.FitToScreen(w);
        using IDisposable text = TextScale.Force(100);
        w.Show();
        w.UpdateLayout();
        int lost = 0;
        HwndSource source = HwndSource.FromHwnd(HandleOf(w));
        HwndSourceHook swallow = (IntPtr _, int message, IntPtr _, IntPtr _, ref bool handled) =>
        {
            // added after the follower's own hook, so asked first: the follower never hears it
            if (message == ExitSizeMove)
            {
                lost++;
                handled = true;
            }
            return IntPtr.Zero;
        };
        source.AddHook(swallow);
        InARealMoveLoop(w, () => { });
        source.RemoveHook(swallow);
        Assert.Equal(1, lost);
        using (TextScale.Force(150))   // the next thing that asks for a fit
        {
            w.UpdateLayout();
            Assert.Equal(580 * TextScale.GrowthFor(1.5), w.Height, 0.5);
        }
        screen = Small;   // and it goes on following its screen after that: moved onto the small one
        w.Left = Small.Left + 40;
        w.Top = Small.Top;
        w.UpdateLayout();
        Assert.Equal(Small.Height, w.MaxHeight, 3);
        AssertInside(w, Small, "moved to the small screen after the lost end of a drag");
        w.Close();
    });

    [Fact]
    public void ADragThatIsStillGoingOnIsNotEndedWhenAFitIsAskedFor() => Sta.Run(() =>
    {
        // the guard asks Windows, not the window's state or focus (a maximised window
        // dragged out of its maximum changes state inside the move)
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(225);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        double height = w.Height;
        using Hold hold = new(w);
        w.Left = Small.Left + 40;
        w.Top = Small.Bottom - 100;
        ScreenFollower.Of(w).Refit(force: true);
        using (TextScale.Force(150)) { w.UpdateLayout(); }
        w.UpdateLayout();
        Assert.Equal(height, w.Height, 0.5);   // nothing under the hand
        Assert.Equal(Small.Bottom - 100, w.Top, 0.5);
        hold.LetGo();
        w.UpdateLayout();
        AssertInside(w, Small, "let go");
        w.Close();
    });
}
