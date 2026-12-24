// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Sgc.Shell.Tests.FollowedWindows;

namespace Sgc.Shell.Tests;

/// <summary>
/// Tests that <see cref="ScreenFollower"/> keeps a window on its screen when shown and whenever the screen, its DPI or its usable area
/// changes. The screens are made-up areas far from any real one, so moved windows are never seen and results do not depend on the PC.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ScreenFollowerTests
{
    // ---- the person's hand: Windows' own messages for a move ----

    // ---- the screen in the window's own units ----

    [Theory]
    [InlineData(1.0, 0, 0, 1920, 1040, 0, 0, 1920, 1040)]
    [InlineData(1.25, 0, 0, 1366, 728, 0, 0, 1092.8, 582.4)]   // a 768 laptop panel at 125%
    [InlineData(1.5, 0, 0, 1920, 1032, 0, 0, 1280, 688)]
    // a screen to the right of the main one, at 150%: where its units begin is scaled too
    [InlineData(1.5, 1920, 0, 3286, 728, 1280, 0, 2190.6666666666665, 485.3333333333333)]
    [InlineData(1.25, -1366, 0, 0, 728, -1092.8, 0, 0, 582.4)]   // a screen to the left of the main one, at negative pixels
    public void AScreensUsableAreaIsGivenInTheWindowsOwnUnitsAtAnyDpi(double scale, int left, int top, int right, int bottom, double x,
        double y, double right2, double bottom2)
    {
        Rect units = ScrollAccess.WorkInUnits(left, top, right, bottom, new Matrix(1 / scale, 0, 0, 1 / scale, 0, 0));
        Assert.Equal(x, units.Left, 6);
        Assert.Equal(y, units.Top, 6);
        Assert.Equal(right2, units.Right, 6);
        Assert.Equal(bottom2, units.Bottom, 6);
    }

    [Fact]
    public void TheSecondScreenOfTheTestsIsSmallerThanTheMainOneInUnitsAndBesideIt()
    {
        Assert.Equal(1092.8, Small.Width, 3);
        Assert.Equal(582.4, Small.Height, 3);
        // 2400 pixels at 125% is 1920 units, from the corner
        Assert.True(Small.Left > Big.Left + Big.Width - 1, "it begins to the right of the main screen");
    }

    // ---- from the moment it is shown ----

    [Fact]
    public void TheWindowIsHeldToItsOwnScreenBeforeItIsFirstDrawnNotOnlyAtItsFirstSizeChange() => Sta.Run(() =>
    {
        // the answer is the second screen's only once the window has a handle, as Windows' is; before it the main screen's
        using IDisposable area = ScrollAccess.UseWorkArea(w => new System.Windows.Interop.WindowInteropHelper(w).Handle == IntPtr.Zero
            ? null
            : Small);
        Window w = Designed(Small.Left + 50, Small.Top + 10);
        ScrollAccess.FitToScreen(w);
        double atHandle = double.NaN;
        w.SourceInitialized += (_, _) => atHandle = w.MaxHeight;   // after the follower's own, which was made first
        double atFirstDraw = double.NaN;
        w.ContentRendered += (_, _) => atFirstDraw = w.MaxHeight;
        w.Show();
        Assert.True(Sta.Until(() => w.IsLoaded && !double.IsNaN(atFirstDraw)));
        Assert.Equal(Small.Height, atHandle, 3);
        Assert.Equal(Small.Height, atFirstDraw, 3);
        Assert.Equal(Small.Width, w.MaxWidth, 3);   // wider than the screen is never allowed either
        AssertInside(w, Small, "shown");
        w.Close();
    });

    // ---- when it moves, the DPI changes or the taskbar changes ----

    /// <summary>A window as big as its content, like a dialog, put somewhere before it is shown.</summary>
    private static Window AsBigAsItsContent(double left, double top, SizeToContent sized = SizeToContent.WidthAndHeight)
    {
        Window w = new()
        {
            Content = new Border { Width = 300, Height = 200 },
            SizeToContent = sized,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Left = left,
            Top = top,
        };
        if (sized == SizeToContent.Height) { w.Width = 400; }
        ScrollAccess.FitToScreen(w);
        return w;
    }

    // Windows places it on whole pixels
    private static bool At(Window w, double left, double top) => Math.Abs(w.Left - left) <= 1 && Math.Abs(w.Top - top) <= 1;

    private static string Where(Window w, Rect screen) =>
        $"{w.Left - screen.Left:0.#},{w.Top - screen.Top:0.#} ({w.ActualWidth:0.#} x {w.ActualHeight:0.#})";

    /// <summary>The size such a window comes to, measured in the middle of a screen.</summary>
    private static Size Natural(SizeToContent sized)
    {
        Window w = AsBigAsItsContent(Big.Left + 700, Big.Top + 400, sized);
        w.Show();
        Looks.Settle(w);
        Size size = new(w.ActualWidth, w.ActualHeight);
        w.Close();
        return size;
    }

    // sgc-shared#272: before its content is measured, such a window is as big as Windows made it or as its screen lets it be.
    // That is not its size, and it is not moved for it
    [Theory]
    [InlineData(SizeToContent.Height, false, 500, -10)]          // low, with 10 units to spare below it
    [InlineData(SizeToContent.WidthAndHeight, false, 500, -10)]
    [InlineData(SizeToContent.WidthAndHeight, false, -10, 300)]  // near the right edge
    [InlineData(SizeToContent.WidthAndHeight, false, -10, -10)]  // and in the corner
    [InlineData(SizeToContent.Height, true, 200, -10)]           // the same on the second, smaller screen
    [InlineData(SizeToContent.WidthAndHeight, true, -10, -10)]
    [InlineData(SizeToContent.Manual, false, -10, -10)]          // one with a size of its own
    public void PutWhereItFitsBeforeItIsShownAWindowOpensWhereItWasPut(SizeToContent sized, bool second,
        double across, double down) => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Rect screen = second ? Small : Big;
        Size size = sized == SizeToContent.Manual ? new Size(320, 240) : Natural(sized);
        // below zero: so far from the right or lower edge
        double left = across < 0 ? screen.Right - size.Width + across : screen.Left + across;
        double top = down < 0 ? screen.Bottom - size.Height + down : screen.Top + down;
        Window w = AsBigAsItsContent(left, top, sized);
        if (sized == SizeToContent.Manual) { (w.Width, w.Height) = (size.Width, size.Height); }
        List<string> moved = [];
        w.LocationChanged += (_, _) => { if (!At(w, left, top)) { moved.Add(Where(w, screen)); } };
        w.Show();
        Looks.Settle(w);
        Assert.True(At(w, left, top),
            $"put at {left - screen.Left:0.#},{top - screen.Top:0.#} of {screen.Width:0} x {screen.Height:0}, it opened at "
                + $"{Where(w, screen)}; on the way: {string.Join(" | ", moved)}");
        Assert.Empty(moved);   // nor moved away and back
        Assert.Equal(size.Width, w.ActualWidth, 1.0);
        Assert.Equal(size.Height, w.ActualHeight, 1.0);
        w.Close();
    });

    // and one that does not fit where it was put is moved up and left just far enough, with its own size and before a person sees it
    [Theory]
    [InlineData(SizeToContent.Height, false)]
    [InlineData(SizeToContent.WidthAndHeight, false)]
    [InlineData(SizeToContent.WidthAndHeight, true)]
    public void PutWhereItDoesNotFitItIsMovedJustFarEnoughAndOnlyOnce(SizeToContent sized, bool second) => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Rect screen = second ? Small : Big;
        Size size = Natural(sized);
        Window w = AsBigAsItsContent(screen.Right - 100, screen.Bottom - 60, sized);
        double left = screen.Right - size.Width, top = screen.Bottom - size.Height;
        List<string> moved = [];
        w.LocationChanged += (_, _) => { if (w.Top < top - 1 || w.Left < left - 1) { moved.Add(Where(w, screen)); } };
        w.Show();
        Rect seen = SeenFrame.Of(w);
        // the edge a person sees meets the screen's
        (left, top) = (left + w.Left + w.ActualWidth - seen.Right, top + w.Top + w.ActualHeight - seen.Bottom);
        Assert.True(At(w, left, top),
            $"when Show returned it was at {Where(w, screen)}, not {left - screen.Left:0.#},{top - screen.Top:0.#}");
        Looks.Settle(w);
        Assert.True(At(w, left, top), $"it opened at {Where(w, screen)}, not {left - screen.Left:0.#},{top - screen.Top:0.#}");
        Assert.Empty(moved);   // never further than it needed
        w.Close();
    });

    [Fact]
    public void AWindowDraggedToASmallerScreenIsHeldToItAndRaisedAgainOnTheBiggerOne() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(100);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.MaxHeight);
        Assert.Equal(580, w.ActualHeight, 0.5);   // at 100% the window is the size it was designed at

        w.Top = Small.Top + 10;
        w.Left = Small.Left + 40;   // moved onto the laptop panel: a real move, which raises the window's own LocationChanged
        w.UpdateLayout();
        Assert.Equal(Small.Height, w.MaxHeight, 3);
        Assert.Equal(Small.Width, w.MaxWidth, 3);
        AssertInside(w, Small, "on the small screen");   // 580 tall on a screen 582 tall

        w.Left = Big.Left + 100;   // and back
        w.UpdateLayout();
        Assert.Equal(Big.Height, w.MaxHeight);   // raised again: it is not stuck at the small screen's
        Assert.Equal(Big.Width, w.MaxWidth);
        w.Close();
    });

    [Fact]
    public void ATextSizeThatFilledTheBigScreenIsHeldToTheSmallOneAndComesBackWhenTheWindowDoes() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(225);
        double growth = TextScale.GrowthFor(2.25);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(580 * growth, w.Height, 0.5);   // 942 of the 957 the big screen allows
        AssertInside(w, Big, "big");

        w.Top = Small.Top;
        w.Left = Small.Left + 40;
        w.UpdateLayout();
        Assert.Equal(Small.Height * 0.92, w.Height, 0.5);   // held to 92% of the screen it is on now
        AssertInside(w, Small, "small");

        w.Left = Big.Left + 100;
        w.UpdateLayout();
        Assert.Equal(580 * growth, w.Height, 0.5);   // raised again, not left small, and from the designed size, not the held one
        Assert.Equal(480 * growth, w.Width, 0.5);
        AssertInside(w, Big, "big again");
        w.Close();
    });

    // ---- nothing is resized or moved under the person's hand ----

    [Fact]
    public void AMinimisedWindowIsNotFittedAndIsWhenItIsShownAgain() => Sta.Run(() =>
    {
        Rect screen = Big;
        using IDisposable area = ScrollAccess.UseWorkArea(_ => screen);
        using IDisposable text = TextScale.Force(225);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        double height = w.Height;
        w.WindowState = WindowState.Minimized;
        Assert.True(Sta.Until(() => w.WindowState == WindowState.Minimized));
        screen = Small;   // Windows reports another screen for a window that sits at -32000: nothing is done for it
        ScreenFollower.Of(w).Refit(force: true);
        ScreenFollower.Of(w).LetGo();
        Assert.Equal(Big.Height, w.MaxHeight, 3);
        // a minimised window reports the height of its title bar as its own: that is not a size to work from
        Assert.Equal(height, w.RestoreBounds.Height, 0.5);
        w.WindowState = WindowState.Normal;
        Assert.True(Sta.Until(() => w.WindowState == WindowState.Normal && w.MaxHeight < Big.Height, TimeSpan.FromSeconds(5)),
            $"MaxHeight is {w.MaxHeight}");
        Assert.Equal(Small.Height * 0.92, w.Height, 0.5);   // what could not be done while it was away is done now
        w.Close();
    });

    [Fact]
    public void AWindowThatGrewByItsContentWhileMinimisedIsHeldToItsScreenAndPutInViewWhenItIsShownAgain() => Sta.Run(() =>
    {
        // only the content changed (a Learn more opened by a poll, a message), not the screen or text size,
        // so no Size is pending and the area is the same
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        Border content = new() { Height = 300, Width = 400 };
        Window w = new()
        {
            Content = content,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Left = Big.Left + 100,
            Top = Big.Bottom - 340,   // low on the screen: it fits now, and will not when it grows
        };
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.True(w.Top + w.ActualHeight <= Big.Bottom + 0.5, "it fits to begin with");
        w.WindowState = WindowState.Minimized;
        Assert.True(Sta.Until(() => w.WindowState == WindowState.Minimized));
        content.Height = 700;
        w.UpdateLayout();
        w.WindowState = WindowState.Normal;
        Assert.True(Sta.Until(() => w.WindowState == WindowState.Normal));
        Assert.True(Sta.Until(() =>
        {
            w.UpdateLayout();
            return SeenFrame.Of(w).Bottom <= Big.Bottom + 0.5 && w.ActualHeight >= 700 - 0.5;
        }, TimeSpan.FromSeconds(5)),
            $"top {w.Top}, height {w.ActualHeight}, screen bottom {Big.Bottom}: it hangs below the screen's edge");
        w.Close();
    });

    [TwoScreensFact]
    public void OnASecondScreenTheUsableAreaIsThatScreensNotTheMainOnes() => Sta.Run(() =>
    {
        // On the main screen the answer is the same as the fallback's,
        // so only a second screen shows that the handle's own screen is the one asked for
        TwoScreensFactAttribute.Screen second = TwoScreensFactAttribute.Second();
        Window w = new()
        {
            Width = 300,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -30000,
            Top = -30000,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        w.Show();
        w.UpdateLayout();
        Assert.True(TwoScreensFactAttribute.PutAt(w, second.Work.X + 20, second.Work.Y + 20),
            "the window could not be put on the second screen");
        Assert.True(Sta.Until(() => ScrollAccess.OnScreenWorkArea(w) is { } r && !r.IsEmpty), "no area");
        Rect units = ScrollAccess.OnScreenWorkArea(w)!.Value;
        Matrix toDevice = PresentationSource.FromVisual(w)!.CompositionTarget!.TransformToDevice;
        Rect pixels = new(toDevice.Transform(units.TopLeft), toDevice.Transform(units.BottomRight));
        Assert.Equal(second.Work.X, pixels.X, 1);
        Assert.Equal(second.Work.Y, pixels.Y, 1);
        Assert.Equal(second.Work.Width, pixels.Width, 1);
        Assert.Equal(second.Work.Height, pixels.Height, 1);
        Assert.NotEqual(SystemParameters.WorkArea, units);   // and not the main screen's
        w.Close();
    });

    // ---- maximised: Windows fits the window, not the follower ----

    // ---- the maximum the window was designed with ----

    // ---- one sequence: the text size, the content and the screen ----

    [Fact]
    public void TheTextSizeTheContentAndTheScreenChangingInOneSequenceNeverLeaveTheWindowOffItsScreenOrWithItsButtonCutOff() =>
        Sta.Run(() =>
        {
            // Size (text size) and Place (content, screen) both act on this fixed-size window, like the main one;
            // after every step it must be inside its screen
            using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
            Window w = Designed(Big.Left + 100, Big.Top + 700);   // low on the big screen
            ScrollAccess.FitToScreen(w);
            Button footer = (Button)((Grid)w.Content).Children[1];
            ScrollViewer scroll = (ScrollViewer)((Grid)w.Content).Children[0];
            void Check(Rect screen, string when)
            {
                AssertInside(w, screen, when);
                Rect foot = footer.TransformToAncestor(w).TransformBounds(new Rect(footer.RenderSize));
                Assert.True(footer.IsVisible && foot.Bottom <= w.RenderSize.Height + 0.5, $"{when}: the button is cut off");
            }
            using (TextScale.Force(100))
            {
                w.Show();
                Check(Big, "opened low");   // 580 tall from 700 down on 1040: pulled up when it is first drawn
                using (TextScale.Force(225))
                {
                    Check(Big, "225% on the big screen");
                    // the content shrinks: a window of a fixed size does not follow it (one as tall as its content does, in the next test)
                    ((Border)scroll.Content).Height = 40;
                    Check(Big, "225% with less content");
                    using (Hold hold = new(w))   // dragged across, and dropped low on the small screen
                    {
                        w.Left = Small.Left + 30;
                        w.Top = Small.Bottom - 150;
                        hold.LetGo();
                    }
                    Check(Small, "225% on the small screen, dropped low");
                    Assert.Equal(Small.Height * 0.92, w.Height, 0.5);
                    using (TextScale.Force(150))
                    {
                        Check(Small, "150% on the small screen");
                        w.Left = Big.Left + 10;
                        Check(Big, "150% back on the big screen");
                        // raised again, from the design, not from what the small screen cut it to
                        Assert.Equal(580 * TextScale.GrowthFor(1.5), w.Height, 0.5);
                    }
                }
                Assert.Equal(580, w.Height, 0.5);   // 100% is the design again, whichever screen it passed over
                Check(Big, "100% again");
            }
            w.Close();
        });

    [Fact]
    public void AWindowAsTallAsItsContentFollowsTheTextSizeItsContentAndTheScreenInOneSequence() => Sta.Run(() =>
    {
        // The windows that both grow with the text and are held to the screen (About, Settings, the setup notice, the confirm and progress
        // windows) are as tall as what they hold. Here the text size widens it, a Learn more makes it taller after it is placed,
        // and it is dragged to a smaller screen, in one sequence
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Border content = new() { Height = 300, Width = 100 };
        Button footer = new() { Content = "Close", Height = 30 };
        ScrollViewer scroll = new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid grid = new();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(footer, 1);
        grid.Children.Add(scroll);
        grid.Children.Add(footer);
        Window w = new()
        {
            Content = grid,
            Width = 480,
            MinWidth = 380,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            ShowInTaskbar = false,
            Left = Big.Left + 100,
            Top = Big.Bottom - 450,   // low on the big screen: it fits when it opens, and will not when it grows
        };
        TextScale.SetGrows(w, true);
        ScrollAccess.FitToScreen(w);
        double chrome = double.NaN;   // all but the content: the title bar, the frame and the button
        void Check(Rect screen, string when)
        {
            Looks.Settle(w);
            AssertInside(w, screen, when);
            Rect foot = footer.TransformToAncestor(w).TransformBounds(new Rect(footer.RenderSize));
            Assert.True(footer.IsVisible && foot.Bottom <= w.RenderSize.Height + 0.5, $"{when}: the button is cut off");
            // as tall as what it holds, and never taller than the screen
            Assert.Equal(Math.Min(content.Height + chrome, screen.Height), w.ActualHeight, 1.0);
        }
        using (TextScale.Force(100))
        {
            w.Show();
            Looks.Settle(w);
            chrome = w.ActualHeight - content.Height;
            Check(Big, "opened low at 100%");
            using (TextScale.Force(150))
            {
                Check(Big, "150% on the big screen");
                Assert.Equal(480 * TextScale.GrowthFor(1.5), w.Width, 0.5);
                double top = w.Top;
                content.Height = 700;   // a Learn more opened: it grows past the foot of the screen
                Check(Big, "grown at 150% on the big screen");
                Assert.True(w.Top < top - 100, $"it was not moved up to keep its foot on the screen (top {w.Top}, was {top})");
                using (Hold hold = new(w))   // dragged to the smaller screen and dropped low on it
                {
                    w.Left = Small.Left + 30;
                    w.Top = Small.Bottom - 120;
                    hold.LetGo();
                }
                Check(Small, "dropped low on the small screen, held to it");
                Assert.Equal(Small.Height, w.MaxHeight, 3);
                content.Height = 150;   // the Learn more closed
                Check(Small, "shrunk on the small screen");
                w.Top = Small.Bottom - w.ActualHeight - 10;   // put low on the same screen
                double low = w.Top;
                content.Height = 450;   // and opened again
                Check(Small, "grown again on the small screen");
                Assert.True(w.Top < low - 100, $"it was not moved up on the small screen (top {w.Top}, was {low})");
                using (TextScale.Force(225))
                {
                    Check(Small, "225% on the small screen");
                    Assert.Equal(480 * TextScale.GrowthFor(2.25), w.Width, 0.5);
                    w.Left = Big.Left + 10;   // back to the big screen
                    Check(Big, "225% back on the big screen");
                    Assert.Equal(Big.Height, w.MaxHeight, 3);   // raised again
                    content.Height = 1500;   // more than any screen holds
                    Check(Big, "taller than the big screen at 225%");
                    Assert.Equal(Big.Bottom, SeenFrame.Of(w).Bottom, 0.5);
                }
            }
            Check(Big, "100% again");
            Assert.Equal(480, w.Width, 0.5);
        }
        w.Close();
    });

    // ---- nothing outlives the window ----

    [Fact]
    public void AWindowThatClosesLetsGoOfWindowsSettingsAndOneThatFollowsAgainDoesNotPileUp() => Sta.Run(() =>
    {
        int before = Subscribers().Count(d => d.Target is ScreenFollower);
        for (int i = 0; i < 5; i++)
        {
            Window w = Designed(Big.Left, Big.Top);
            using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
            ScrollAccess.FitToScreen(w);
            w.Show();
            ScreenFollower follower = ScreenFollower.Of(w);
            Assert.True(follower.IsListening);
            Assert.Equal(before + 1, Subscribers().Count(d => d.Target is ScreenFollower));
            w.Close();
            Assert.False(follower.IsListening);
            Assert.Equal(before, Subscribers().Count(d => d.Target is ScreenFollower));
        }
    });

    [Fact]
    public void AWindowThatWasNeverShownHoldsNothingBeyondItself() => Sta.Run(() =>
    {
        int before = Subscribers().Length;
        Window w = Designed(Big.Left, Big.Top);
        ScrollAccess.FitToScreen(w);
        // it is listening to Windows only once it has a handle, so only once it will be closed
        Assert.Equal(before, Subscribers().Length);
        Assert.False(ScreenFollower.Of(w).IsListening);
    });
}
