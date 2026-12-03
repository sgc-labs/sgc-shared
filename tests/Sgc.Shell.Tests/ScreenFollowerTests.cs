// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// A window is held to the screen it is on, from the moment it is shown and again whenever the screen, its DPI or its usable area changes (#254, #266, #269). The rule is
/// written once, in <see cref="ScreenFollower"/>; the screens here are made-up areas far from any real one, so a window moved to keep inside one is never seen, and the
/// answer does not depend on the PC the test runs on.
/// </summary>
[Collection("TextScale")]
public sealed class ScreenFollowerTests
{
    /// <summary>The main screen: 1920 by 1040 usable, at 100%, at the far corner.</summary>
    private static readonly Rect Big = new(-10000, -10000, 1920, 1040);

    /// <summary>A second screen to its right: a 1366 by 728 laptop panel at 125%, so 1093 by 582 units, beginning where Big ends.</summary>
    private static readonly Rect Small = ScrollAccess.WorkInUnits(2400, 0, 2400 + 1366, 728, new Matrix(1 / 1.25, 0, 0, 1 / 1.25, -10000, -10000));

    /// <summary>Which of the two screens the window is on: the one its left edge is in.</summary>
    private static Rect? ScreenOf(Window window) => window.Left >= Small.Left ? Small : Big;

    private static Window Designed(double left, double top, double maxHeight = double.PositiveInfinity)
    {
        // like the main window: a size it was designed at, a minimum, text that grows it; a scroll area above a button at its foot
        Button footer = new() { Content = "Close", Height = 30 };
        ScrollViewer scroll = new() { Content = new Border { Height = 2000, Width = 100 }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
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
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            ResizeMode = ResizeMode.CanResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Left = left,
            Top = top,
            MaxHeight = maxHeight,   // before the window follows the screen: what it is designed with is what it is made with
        };
        TextScale.SetGrows(w, true);
        return w;
    }

    private static void AssertInside(Window w, Rect area, string when)
    {
        w.UpdateLayout();
        Assert.True(w.ActualHeight <= area.Height + 0.5, $"{when}: {w.ActualHeight} tall on a screen {area.Height} tall");
        Assert.True(w.ActualWidth <= area.Width + 0.5, $"{when}: {w.ActualWidth} wide on a screen {area.Width} wide");
        Assert.True(w.Top >= area.Top - 0.5 && w.Top + w.ActualHeight <= area.Bottom + 0.5, $"{when}: top {w.Top}, bottom {w.Top + w.ActualHeight}, on a screen {area.Top} to {area.Bottom}");
        Assert.True(w.Left >= area.Left - 0.5 && w.Left + w.ActualWidth <= area.Right + 0.5, $"{when}: left {w.Left}, right {w.Left + w.ActualWidth}, on a screen {area.Left} to {area.Right}");
    }

    // ---- the screen in the window's own units ----

    [Theory]
    [InlineData(1.0, 0, 0, 1920, 1040, 0, 0, 1920, 1040)]
    [InlineData(1.25, 0, 0, 1366, 728, 0, 0, 1092.8, 582.4)]   // a 768 laptop panel at 125%
    [InlineData(1.5, 0, 0, 1920, 1032, 0, 0, 1280, 688)]
    [InlineData(1.5, 1920, 0, 3286, 728, 1280, 0, 2190.6666666666665, 485.3333333333333)]   // a screen to the right of the main one, at 150%: where its units begin is scaled too
    [InlineData(1.25, -1366, 0, 0, 728, -1092.8, 0, 0, 582.4)]   // a screen to the left of the main one, at negative pixels
    public void AScreensUsableAreaIsGivenInTheWindowsOwnUnitsAtAnyDpi(double scale, int left, int top, int right, int bottom, double x, double y, double right2, double bottom2)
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
        Assert.True(Small.Left > Big.Left + Big.Width - 1, "it begins to the right of the main screen");   // 2400 pixels at 125% is 1920 units, from the corner
    }

    // ---- from the moment it is shown ----

    [Fact]
    public void TheWindowIsHeldToItsOwnScreenBeforeItIsFirstDrawnNotOnlyAtItsFirstSizeChange() => Sta.Run(() =>
    {
        // the answer is the second screen's only once the window has a handle, as Windows' is; before it the main screen's
        using IDisposable area = ScrollAccess.UseWorkArea(w => new System.Windows.Interop.WindowInteropHelper(w).Handle == IntPtr.Zero ? null : Small);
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

    [Fact]
    public void ADpiChangeRefitsTheWindowToTheAreaInItsNewUnits() => Sta.Run(() =>
    {
        // the same screen is 1366 units wide at 100% and 911 at 150%
        Rect area = new(-10000, -10000, 1366, 728);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        Window w = new DpiProbe { Width = 1300, Height = 700, WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left, Top = area.Top, ShowActivated = false };
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(1366, w.MaxWidth);
        area = ScrollAccess.WorkInUnits(0, 0, 1366, 728, new Matrix(1 / 1.5, 0, 0, 1 / 1.5, -10000, -10000));   // the person moved it to a 150% screen: the DPI changed
        ((DpiProbe)w).Say();
        w.UpdateLayout();
        Assert.Equal(910.6666666666666, w.MaxWidth, 3);
        Assert.Equal(485.3333333333333, w.MaxHeight, 3);
        Assert.True(w.ActualWidth <= w.MaxWidth + 0.5 && w.ActualHeight <= w.MaxHeight + 0.5, $"{w.ActualWidth} x {w.ActualHeight}");
        w.Close();
    });

    private sealed class DpiProbe : Window
    {
        internal void Say() => OnDpiChanged(new DpiScale(1, 1), new DpiScale(1.5, 1.5));
    }

    [Fact]
    public void TheTaskbarMovingRefitsTheWindowThroughTheRealSubscription() => Sta.Run(() =>
    {
        Rect area = new(-10000, -10000, 1000, 700);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        Window w = Designed(area.Left, area.Top + 20);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(700, w.MaxHeight);
        area = new Rect(-10000, -10000, 1000, 640);   // the taskbar grew: 60 units less
        Delegate mine = Assert.Single(Subscribers(), d => ReferenceEquals(d.Target, ScreenFollower.Of(w)));
        _ = mine.DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.WorkArea)));
        Assert.True(Sta.Until(() => w.MaxHeight == 640, TimeSpan.FromSeconds(5)), $"MaxHeight is {w.MaxHeight}");
        w.UpdateLayout();
        AssertInside(w, area, "taskbar grew");
        area = new Rect(-10000, -10000, 1000, 500);
        _ = mine.DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));   // anything else about the system is not its business
        _ = Sta.Until(() => w.MaxHeight != 640, TimeSpan.FromMilliseconds(300));   // gives it the time it would take
        Assert.Equal(640, w.MaxHeight);
        w.Close();
    });

    private static Delegate[] Subscribers() =>
        ((Delegate?)typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged), BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null))?.GetInvocationList() ?? [];

    // ---- nothing is moved under the person's hand ----

    [Fact]
    public void WhileThePersonDragsTheWindowIsResizedForTheScreenButNotMovedAndWhenTheyLetGoItIsPutInView() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        using IDisposable text = TextScale.Force(100);
        Window w = Designed(Big.Left + 100, Big.Top + 100);
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        ScreenFollower follower = ScreenFollower.Of(w);
        follower.Drag(true);
        w.Left = Small.Left + 40;
        w.Top = Small.Bottom - 100;   // hangs 480 below the bottom of the small screen
        w.UpdateLayout();
        Assert.Equal(Small.Height, w.MaxHeight, 3);
        Assert.Equal(Small.Bottom - 100, w.Top, 0.5);   // not moved: they are holding it
        follower.LetGo();
        w.UpdateLayout();
        AssertInside(w, Small, "let go");
        w.Close();
    });

    // ---- the maximum the window was designed with ----

    [Fact]
    public void AMaximumTheWindowWasDesignedWithIsNeverRaisedByABiggerScreen() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Window w = Designed(Big.Left, Big.Top, maxHeight: 500);
        ScrollAccess.FitToScreen(w);
        w.Show();
        Assert.Equal(500, w.MaxHeight);
        w.Left = Small.Left;
        w.UpdateLayout();
        Assert.Equal(500, w.MaxHeight);   // the small screen is 582 tall
        w.MaxHeight = 400;   // and one the window's own code sets later is its own from then on
        w.Left = Big.Left;
        w.UpdateLayout();
        Assert.Equal(400, w.MaxHeight);
        w.MaxHeight = 700;   // more than the small screen has: the screen holds it, once it is on it
        w.Left = Small.Left;
        w.UpdateLayout();
        Assert.Equal(Small.Height, w.MaxHeight, 3);
        w.Close();
    });

    // ---- one sequence: the text size, the content and the screen ----

    [Fact]
    public void TheTextSizeTheContentAndTheScreenChangingInOneSequenceNeverLeaveTheWindowOffItsScreenOrWithItsButtonCutOff() => Sta.Run(() =>
    {
        // Grower (the text size) and KeepInView (the content, the place) both act on this window; every step ends with it inside the screen it is on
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
                ((Border)scroll.Content).Height = 40;   // the content shrinks and grows: the window does not follow it (a fixed size)
                ScreenFollower.Of(w).Drag(true);   // dragged across, and dropped low on the small screen
                w.Left = Small.Left + 30;
                w.Top = Small.Bottom - 150;
                ScreenFollower.Of(w).LetGo();
                Check(Small, "225% on the small screen, dropped low");
                Assert.Equal(Small.Height * 0.92, w.Height, 0.5);
                using (TextScale.Force(150))
                {
                    Check(Small, "150% on the small screen");
                    w.Left = Big.Left + 10;
                    Check(Big, "150% back on the big screen");
                    Assert.Equal(580 * TextScale.GrowthFor(1.5), w.Height, 0.5);   // raised again, from the design, not from what the small screen cut it to
                }
            }
            Assert.Equal(580, w.Height, 0.5);   // 100% is the design again, whichever screen it passed over
            Check(Big, "100% again");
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
        Assert.Equal(before, Subscribers().Length);   // it is listening to Windows only once it has a handle, so only once it will be closed
        Assert.False(ScreenFollower.Of(w).IsListening);
    });
}
