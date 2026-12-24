// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>What <see cref="ScrollAccess"/> does for a window: keeps it on the screen as it grows, and makes its scroll area a tab stop
/// only when there is something to scroll to.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ScrollAccessGrowthTests
{
    /// <summary>A screen's usable area far from any real screen, so a window moved to keep inside it is never seen by anyone.</summary>
    private static readonly Rect Area = new(-10000, -10000, 800, 500);

    /// <summary>A window like About: a scroll area above a button, as tall as its content up to the screen.</summary>
    private sealed class Probe
    {
        internal readonly Window Window;
        internal readonly Border Filler = new() { Height = 60, Width = 100 };
        internal readonly Button Footer = new() { Content = "Close", Height = 30 };
        internal readonly ScrollViewer Scroll;

        internal Probe(SizeToContent size, double left, double top)
        {
            Scroll = new ScrollViewer
            {
                Content = Filler,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            Grid grid = new();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(Footer, 1);
            grid.Children.Add(Scroll);
            grid.Children.Add(Footer);
            Window = new Window
            {
                Content = grid,
                SizeToContent = size,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowActivated = false,
                Left = left,
                Top = top,
                MinHeight = 100,
                Width = size == SizeToContent.Height ? 300 : double.NaN,
            };
            ScrollAccess.FitToScreen(Window);
        }

        /// <summary>True when the whole window, and the button at its foot, is inside <see cref="Area"/>.</summary>
        internal void AssertOnScreen(string when)
        {
            Rect frame = SeenFrame.Of(Window);
            Assert.True(frame.Top >= Area.Top - 0.5, $"{when}: top {frame.Top} is above {Area.Top}");
            Assert.True(frame.Bottom <= Area.Bottom + 0.5, $"{when}: bottom {frame.Bottom} is below {Area.Bottom}");
            Assert.True(frame.Left >= Area.Left - 0.5, $"{when}: left {frame.Left} is left of {Area.Left}");
            Assert.True(frame.Right <= Area.Right + 0.5, $"{when}: right {frame.Right} is right of {Area.Right}");
            Rect foot = Footer.TransformToAncestor(Window).TransformBounds(new Rect(Footer.RenderSize));
            Assert.True(foot.Bottom <= Window.RenderSize.Height + 0.5 && Footer.IsVisible, $"{when}: the button is cut off");
        }
    }

    [Fact]
    public void AWindowThatGrowsAfterItIsPlacedIsMovedUpSoItsButtonIsStillOnTheScreen() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Area);
        // 200 below the top, as About is placed in the middle of its owner
        Probe p = new(SizeToContent.Height, Area.Left + 100, Area.Top + 200);
        p.Window.Show();
        p.Window.UpdateLayout();
        double placed = p.Window.Top;
        p.AssertOnScreen("small");
        Assert.Equal(Area.Top + 200, placed, 0.5);   // inside already: not moved

        p.Filler.Height = 3000;   // the small print is opened at a big text size
        Assert.True(Sta.Until(() => p.Window.ActualHeight > 400), "the window grew");
        p.Window.UpdateLayout();
        Assert.Equal(Area.Height, p.Window.ActualHeight, 1);   // as tall as the screen allows, no taller
        p.AssertOnScreen("grown");
        Assert.True(p.Window.Top < placed, "it was moved up");

        p.Filler.Height = 60;   // and closed again
        Assert.True(Sta.Until(() => p.Window.ActualHeight < 300), "the window shrank");
        p.AssertOnScreen("shrunk");
        p.Window.Close();
    });

    [Fact]
    public void AWindowThatGrowsWiderIsMovedLeftSoItsRightEdgeIsStillOnTheScreen() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Area);
        Probe p = new(SizeToContent.WidthAndHeight, Area.Right - 300, Area.Top);
        p.Window.Show();
        p.Window.UpdateLayout();
        p.AssertOnScreen("small");
        p.Filler.Width = 600;
        Assert.True(Sta.Until(() => p.Window.ActualWidth > 500), "the window grew");
        p.Window.UpdateLayout();
        p.AssertOnScreen("wider");
        p.Window.Close();
    });

    [Fact]
    public void AWindowThatIsPlacedPartlyOffTheScreenIsPulledInWhenItFirstDraws() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Area);
        Probe p = new(SizeToContent.Height, Area.Left + 100, Area.Bottom - 50);   // only its top 50 units are inside
        p.Window.Show();
        Assert.True(Sta.Until(() => p.Window.IsLoaded));
        p.Window.UpdateLayout();
        p.AssertOnScreen("placed low");
        p.Window.Close();
    });

    [Fact]
    public void AWindowThatGrowsSidewaysIsHeldToTheScreenItIsOn() => Sta.Run(() =>
    {
        // a small second screen, 800 by 300
        using IDisposable area = ScrollAccess.UseWorkArea(_ => new Rect(Area.Left, Area.Top, 800, 300));
        Probe p = new(SizeToContent.Height, Area.Left + 100, Area.Top);
        p.Window.MaxHeight = double.PositiveInfinity;   // as a window that was made for a bigger screen (FitToScreen set the main one's)
        p.Window.Show();
        p.Filler.Height = 3000;
        Assert.True(Sta.Until(() => p.Window.ActualHeight > 250), "the window grew");
        p.Window.UpdateLayout();
        Assert.True(p.Window.MaxHeight <= 300, $"the most it may be is {p.Window.MaxHeight}, on a screen 300 tall");
        Assert.True(p.Window.ActualHeight <= 300.5, $"the window is {p.Window.ActualHeight} tall");
        p.Window.Close();
    });

    [RealScreenFact]
    public void TheScreenAWindowIsOnIsFoundFromItsHandleAndTheMainScreenIsUsedBeforeItHasOne() => Sta.Run(() =>
    {
        Window unshown = new();
        Assert.Equal(SystemParameters.WorkArea, ScrollAccess.WorkAreaOf(unshown));
        Window shown = new()
        {
            Width = 100,
            Height = 100,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false
        };
        shown.Show();
        Rect there = ScrollAccess.WorkAreaOf(shown);   // the real screen the window is on: a window far off every screen is on the nearest
        Assert.True(there.Width > 300 && there.Height > 200, $"{there.Width} x {there.Height}");
        shown.Close();
    });

    // ---- the scroll area ----

    private static ScrollViewer Viewer(double contentHeight, double viewportHeight, out Window host)
    {
        ScrollViewer viewer = new()
        {
            Content = new Border { Height = contentHeight },
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Height = viewportHeight,
            Width = 200
        };
        ScrollAccess.KeyboardReachable(viewer, "Text, scrolling text");
        host = new Window
        {
            Content = viewer,
            Width = 300,
            Height = viewportHeight + 100,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false
        };
        host.Show();
        host.UpdateLayout();
        return viewer;
    }

    [Theory]
    [InlineData(0.0, false)]
    [InlineData(0.25, false)]   // the main window at 100%: 99.75% of its content in view
    [InlineData(0.9, false)]
    [InlineData(1.5, true)]
    [InlineData(40.0, true)]
    public void ARoundingErrorIsNotSomethingToScrollTo(double hidden, bool scrolls) => Sta.Run(() =>
    {
        ScrollViewer viewer = Viewer(300 + hidden, 300, out Window host);
        Assert.Equal(hidden, viewer.ScrollableHeight, 0.01);   // the figures are what the test says they are
        Assert.Equal(scrolls, viewer.IsTabStop);
        Assert.Equal(scrolls, viewer.Focusable);
        Assert.Equal(scrolls ? Visibility.Visible : Visibility.Collapsed, viewer.ComputedVerticalScrollBarVisibility);
        host.Close();
    });

    [Theory]
    [InlineData(0.0, false)]
    [InlineData(1.0, false)]                      // exactly one unit: not something to scroll to
    [InlineData(1.0000000000000002, false)]       // the same, as a sum of floating point numbers can come out
    [InlineData(1.0005, false)]
    [InlineData(ScrollAccess.ScrollTolerance + ScrollAccess.ScrollEpsilon, false)]   // one unit and the whole of the allowance for the sums
    [InlineData(1.0011, true)]                    // just past it
    [InlineData(1.01, true)]                      // anything a person could see is
    [InlineData(2.0, true)]
    public void TheBoundaryOfTheToleranceIsExactlyOneUnitWithRoomForRounding(double overhang, bool scrolls) =>
        Assert.Equal(scrolls, ScrollAccess.NeedsScrolling(overhang));

    [Fact]
    public void AnOverhangOfOneUnitAndAFloatingPointCrumbIsNotShownAsABarOrAStop() => Sta.Run(() =>
    {
        double content = Math.BitIncrement(301.0);   // one unit more than the 300 shown, and the next number after it
        ScrollViewer viewer = Viewer(content, 300, out Window host);
        Assert.True(viewer.ScrollableHeight > ScrollAccess.ScrollTolerance,
            $"{viewer.ScrollableHeight:R}: the test is only worth something if the sum really comes out above 1");
        Assert.False(viewer.IsTabStop);
        Assert.Equal(Visibility.Collapsed, viewer.ComputedVerticalScrollBarVisibility);
        ((Border)viewer.Content).Height = 301.01;
        host.UpdateLayout();
        Assert.True(viewer.IsTabStop);
        Assert.Equal(Visibility.Visible, viewer.ComputedVerticalScrollBarVisibility);
        host.Close();
    });

    /// <summary>Text that takes a line more when something narrows it, as a scroll bar does:
    /// 301 units tall at the viewer's whole width, 319 beside a bar.</summary>
    private sealed class Wrapping : FrameworkElement
    {
        protected override Size MeasureOverride(Size availableSize) => new(0, availableSize.Width < 199 ? 319 : 301);
    }

    // A bar shown during an intermediate layout narrows the text, which wraps one line more,
    // and that line alone would keep the bar. Both states hold themselves up;
    // the one without the bar is right, whatever came before.
    [Theory]
    [InlineData(false)]   // the viewer's own height is given
    [InlineData(true)]    // it is as tall as its text, up to a most (a window sized to its content)
    public void ABarThatWasUpForAShorterViewerDoesNotKeepItselfUpByNarrowingTheText(bool sizedToContent) => Sta.Run(() =>
    {
        ScrollViewer viewer = new()
        {
            Content = new Wrapping(),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Width = 200,
            VerticalAlignment = VerticalAlignment.Top
        };
        void Tall(double height)
        {
            if (sizedToContent) { viewer.MaxHeight = height; } else { viewer.Height = height; }
        }

        Tall(200);
        ScrollAccess.KeyboardReachable(viewer, "Text, scrolling text");
        Window host = new()
        {
            Content = viewer,
            Width = 300,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false
        };
        host.Show();
        host.UpdateLayout();
        Assert.Equal(Visibility.Visible, viewer.ComputedVerticalScrollBarVisibility);
        Assert.Equal(319, viewer.ExtentHeight, 0.01);   // the bar narrowed the text

        Tall(300);   // one unit short of the text without a bar: nothing to scroll to
        host.UpdateLayout();
        Assert.Equal(Visibility.Collapsed, viewer.ComputedVerticalScrollBarVisibility);
        Assert.False(viewer.IsTabStop);
        Assert.Equal(1, viewer.ScrollableHeight, 0.01);

        Tall(296);   // really short: the bar, the stop and the longer text
        host.UpdateLayout();
        Assert.Equal(Visibility.Visible, viewer.ComputedVerticalScrollBarVisibility);
        Assert.True(viewer.IsTabStop && viewer.Focusable);
        Assert.Equal(23, viewer.ScrollableHeight, 0.01);

        Tall(250);   // shorter again while the bar is up: it stays
        host.UpdateLayout();
        Assert.Equal(Visibility.Visible, viewer.ComputedVerticalScrollBarVisibility);
        Assert.True(viewer.IsTabStop);
        Assert.Equal(69, viewer.ScrollableHeight, 0.01);
        host.Close();
    });

    [Theory]
    [InlineData(ScrollBarVisibility.Hidden)]
    [InlineData(ScrollBarVisibility.Visible)]
    public void AViewerThatWasGivenNoBarOrAlwaysOneKeepsWhatItWasGivenWhileItsStopStillFollowsWhatThereIsToScrollTo(
        ScrollBarVisibility given) =>
        Sta.Run(() =>
        {
            ScrollViewer viewer = new()
            {
                Content = new Border { Height = 500 },
                VerticalScrollBarVisibility = given,
                Height = 300,
                Width = 200
            };
            ScrollAccess.KeyboardReachable(viewer, "Text, scrolling text");
            Window host = new()
            {
                Content = viewer,
                Width = 300,
                Height = 400,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                ShowActivated = false
            };
            host.Show();
            host.UpdateLayout();
            Assert.Equal(given, viewer.VerticalScrollBarVisibility);
            Assert.True(viewer.IsTabStop);   // there is something to scroll to, so the keyboard reaches it, bar or not
            ((Border)viewer.Content).Height = 100;
            host.UpdateLayout();
            Assert.Equal(given, viewer.VerticalScrollBarVisibility);
            Assert.False(viewer.IsTabStop);
            host.Close();
        });

    [Fact]
    public void TheScrollAreaBecomesAStopAndShowsItsBarWhenTheContentGrowsAndNotWhenItShrinksBack() => Sta.Run(() =>
    {
        ScrollViewer viewer = Viewer(300, 300, out Window host);
        Assert.False(viewer.IsTabStop);
        ((Border)viewer.Content).Height = 420;   // an opened disclosure
        host.UpdateLayout();
        Assert.True(viewer.IsTabStop && viewer.Focusable);
        Assert.Equal(Visibility.Visible, viewer.ComputedVerticalScrollBarVisibility);
        ((Border)viewer.Content).Height = 300.4;
        host.UpdateLayout();
        Assert.False(viewer.IsTabStop);
        Assert.Equal(Visibility.Collapsed, viewer.ComputedVerticalScrollBarVisibility);
        host.Close();
    });
}
