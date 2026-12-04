// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Sgc.Shell;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A window that grows after it opens (a "Learn more" is opened, a progress window ends) is moved up, not left with its buttons below the screen.</summary>
public sealed class ScrollAccessTests
{
    /// <summary>A screen that is not there (so that the test shows nothing): 1000 wide, 600 tall, its top left at the far corner where windows are kept out of sight.</summary>
    private static readonly Rect Screen = new(-10000, -10000, 1000, 600);

    private static Window Shown(double top, double height)
    {
        Border content = new() { Height = height };
        Window w = new() { Content = content, Width = 300, SizeToContent = SizeToContent.Height, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, Left = -10000, Top = top };
        w.Show();
        w.UpdateLayout();
        return w;
    }

    [Fact]
    public void AWindowThatRunsOffTheBottomIsMovedUpUntilItsBottomIsOnTheScreen() => Sta.Run(() =>
    {
        Window w = Shown(Screen.Top + 500, 300);       // 100 of it is below the usable area
        double height = w.ActualHeight;
        ScrollAccess.KeepInView(w, Screen);
        Assert.Equal(Screen.Bottom - height, w.Top, 0.5);
        Assert.True(w.Top + w.ActualHeight <= Screen.Bottom + 0.5);
        w.Close();
    });

    [Fact]
    public void AWindowThatFitsIsLeftWhereItIs() => Sta.Run(() =>
    {
        Window w = Shown(Screen.Top + 100, 300);
        ScrollAccess.KeepInView(w, Screen);
        Assert.Equal(Screen.Top + 100, w.Top, 0.5);
        w.Close();
    });

    [Fact]
    public void AWindowTallerThanTheScreenSitsAtItsTopSoItsFirstPartIsSeen() => Sta.Run(() =>
    {
        Window w = Shown(Screen.Top + 300, 800);
        ScrollAccess.KeepInView(w, Screen);
        Assert.Equal(Screen.Top, w.Top, 0.5);
        w.Close();
    });

    [Fact]
    public void AWindowThatIsNotOnTheScreenAtAllIsLeftAloneSoOneKeptOutOfSightStaysThere() => Sta.Run(() =>
    {
        Window w = Shown(-10000 - 2000, 300);           // above the screen
        ScrollAccess.KeepInView(w, Screen);
        Assert.Equal(-12000, w.Top, 0.5);
        Window below = Shown(Screen.Bottom + 50, 300);   // below it
        ScrollAccess.KeepInView(below, Screen);
        Assert.Equal(Screen.Bottom + 50, below.Top, 0.5);
        w.Close();
        below.Close();
    });

    [Fact]
    public void AWindowThatGrowsAfterItOpensIsKeptInViewByFitToScreen() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Screen);
        Border content = new() { Height = 200 };
        Window w = new() { Content = content, Width = 300, SizeToContent = SizeToContent.Height, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, Left = -10000, Top = Screen.Top + 350 };
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(Screen.Top + 350, w.Top, 0.5);      // 200 tall from 350 on a screen 600 tall: it fits
        content.Height = 450;                            // it grows, as a window does when a "Learn more" is opened
        w.UpdateLayout();
        Assert.True(w.Top + w.ActualHeight <= Screen.Bottom + 0.5, "the bottom is " + (w.Top + w.ActualHeight) + " on a screen that ends at " + Screen.Bottom);
        Assert.True(w.Top >= Screen.Top - 0.5);
        w.Close();
    });

    // ---- a "Learn more" opened below the fold: scrolled to, and the keyboard left where it was (#270) ----

    /// <summary>A scroll viewer 300 tall: a button at its top, 400 of other things, then an expander that reveals what it opens, then room after it.</summary>
    private sealed class Reveal
    {
        internal Reveal()
        {
            Text = new Border { Height = 120, Width = 100 };
            Expander = new Expander { Header = "Learn more", Content = Text };
            ScrollAccess.SetRevealWhenOpened(Expander, true);
            First = new Button { Content = "First" };
            StackPanel panel = new();
            _ = panel.Children.Add(First);
            _ = panel.Children.Add(new Border { Height = 400 });
            _ = panel.Children.Add(Expander);
            _ = panel.Children.Add(new Border { Height = 300 });
            Viewer = new ScrollViewer { Content = panel, Height = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Window = new Window { Content = Viewer, Width = 300, Height = 400, ShowInTaskbar = false };
            Looks.ShowOutOfSight(Window);
            Looks.Settle(Window);
            Header = (FrameworkElement)Expander.Template.FindName("HeaderSite", Expander);
        }

        internal Window Window { get; }

        internal ScrollViewer Viewer { get; }

        internal Expander Expander { get; }

        internal FrameworkElement Header { get; }

        internal FrameworkElement Text { get; }

        internal Button First { get; }

        /// <summary>Gives <paramref name="target"/> the keyboard, then puts the viewer back at its top (getting the keyboard may have scrolled to it), with everything queued run.</summary>
        internal void KeyboardOn(UIElement target)
        {
            _ = Looks.FocusWithoutActivating(Window, target);
            Looks.Settle(Window);
            Viewer.ScrollToVerticalOffset(0);
            Looks.Settle(Window);
            Assert.Same(target, Looks.Focused(Window));
            Assert.Equal(0, Viewer.VerticalOffset);
            Assert.True(Looks.Placed(Header, Viewer).Top > Viewer.ViewportHeight, "the expander starts below the fold, so it has to be scrolled to");
        }
    }

    [Fact]
    public void ALearnMoreOpenedFromItsHeaderIsScrolledToAndTheKeyboardStaysOnTheHeader() => Sta.Run(() =>
    {
        Reveal r = new();
        r.KeyboardOn(r.Header);
        r.Expander.IsExpanded = true;   // Enter or Space on the header, or a click on it
        Looks.Settle(r.Window);          // the reveal is queued: it has run once the window is settled
        Assert.True(r.Viewer.VerticalOffset > 0, "the viewer was not scrolled to what opened");
        Assert.Null(Looks.OpenedNotInView(r.Viewer, r.Text));
        Assert.Same(r.Header, Looks.Focused(r.Window));   // the keyboard is where the new text begins: Enter or Space closes it again
        Rect header = Looks.Placed(r.Header, r.Viewer);
        Assert.True(header.Top >= -0.5 && header.Bottom <= r.Viewer.ViewportHeight + 0.5, $"the header is at {header.Top:0.#}..{header.Bottom:0.#} in a view {r.Viewer.ViewportHeight:0.#} tall");
        r.Window.Close();
    });

    [Fact]
    public void ALearnMoreOpenedByAScreenReaderIsScrolledToAndTheKeyboardIsNotMoved() => Sta.Run(() =>
    {
        // a screen reader (or code) opens it through UI Automation while the keyboard is elsewhere: the reveal shows the text and leaves the keyboard where the person had it
        Reveal r = new();
        r.KeyboardOn(r.First);
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(r.Expander);
        ((IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse)).Expand();
        Looks.Settle(r.Window);
        Assert.True(r.Expander.IsExpanded);
        Assert.True(r.Viewer.VerticalOffset > 0, "the viewer was not scrolled to what opened");
        Assert.Null(Looks.OpenedNotInView(r.Viewer, r.Text));
        Assert.Same(r.First, Looks.Focused(r.Window));
        r.Window.Close();
    });
}
