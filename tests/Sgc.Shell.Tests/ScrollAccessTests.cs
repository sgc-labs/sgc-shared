// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A window that grows after it opens (a "Learn more" is opened, a progress window ends) is moved up,
/// not left with its buttons below the screen.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ScrollAccessTests
{
    /// <summary>A screen that is not there (so that the test shows nothing):
    /// 1000 wide, 600 tall, its top left at the far corner where windows are kept out of sight.</summary>
    private static readonly Rect Screen = new(-10000, -10000, 1000, 600);

    private static Window Shown(double top, double height)
    {
        Border content = new() { Height = height };
        Window w = new()
        {
            Content = content,
            Width = 300,
            SizeToContent = SizeToContent.Height,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Left = -10000,
            Top = top
        };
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
        Assert.Equal(Screen.Bottom, SeenFrame.Of(w).Bottom, 0.5);   // the edge a person sees, flush with the screen's
        Assert.Equal(height, w.ActualHeight, 0.5);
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
        Window w = new()
        {
            Content = content,
            Width = 300,
            SizeToContent = SizeToContent.Height,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Left = -10000,
            Top = Screen.Top + 350
        };
        ScrollAccess.FitToScreen(w);
        w.Show();
        w.UpdateLayout();
        Assert.Equal(Screen.Top + 350, w.Top, 0.5);      // 200 tall from 350 on a screen 600 tall: it fits
        content.Height = 450;                            // it grows, as a window does when a "Learn more" is opened
        w.UpdateLayout();
        double bottom = SeenFrame.Of(w).Bottom;
        Assert.True(bottom <= Screen.Bottom + 0.5, "the bottom is " + bottom + " on a screen that ends at " + Screen.Bottom);
        Assert.True(w.Top >= Screen.Top - 0.5);
        w.Close();
    });

    // ---- a "Learn more" opened below the fold: scrolled to,
    // and the keyboard where the new text begins or left where it was, in sight ----

    /// <summary>
    /// A scroll viewer 300 tall above a Close button: in the viewer a button at its top, 400 of other things, a button just above an
    /// expander that reveals what it opens, the expander, then room after it. With <paramref name="brand"/>, the expander is the app's own
    /// disclosure (its header a <see cref="DisclosureHeader"/>).
    /// </summary>
    private sealed class Reveal
    {
        internal Reveal(bool brand = false)
        {
            Text = new Border { Height = 120, Width = 100 };
            Expander = new Expander { Header = "Learn more", Content = Text };
            ScrollAccess.SetRevealWhenOpened(Expander, true);
            First = new Button { Content = "First" };
            Near = new Button { Content = "Near" };
            StackPanel panel = new();
            _ = panel.Children.Add(First);
            _ = panel.Children.Add(new Border { Height = 400 });
            _ = panel.Children.Add(Near);
            _ = panel.Children.Add(Expander);
            _ = panel.Children.Add(new Border { Height = 300 });
            Viewer = new ScrollViewer
            {
                Content = panel,
                Height = 300,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalAlignment = VerticalAlignment.Top
            };
            Close = new Button { Content = "Close" };
            DockPanel window = new();
            DockPanel.SetDock(Close, Dock.Bottom);
            _ = window.Children.Add(Close);
            _ = window.Children.Add(Viewer);
            Window = new Window { Content = window, Width = 300, Height = 420, ShowInTaskbar = false };
            if (brand)
            {
                BrandTheme.Use(Window, BrandMode.Light);
                Expander.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
            }
            Looks.ShowOutOfSight(Window);
            Looks.Settle(Window);
            Header = (FrameworkElement)Expander.Template.FindName(brand ? "AHeader" : "HeaderSite", Expander);
        }

        internal Window Window { get; }

        internal ScrollViewer Viewer { get; }

        internal Expander Expander { get; }

        internal FrameworkElement Header { get; }

        internal FrameworkElement Text { get; }

        internal Button First { get; }

        internal Button Near { get; }

        internal Button Close { get; }

        /// <summary>Gives <paramref name="target"/> the keyboard, then puts the viewer back at its top (getting the keyboard may have
        /// scrolled to it), with everything queued run.</summary>
        internal void KeyboardOn(UIElement target)
        {
            _ = Looks.FocusWithoutActivating(Window, target);
            Looks.Settle(Window);
            Viewer.ScrollToVerticalOffset(0);
            Looks.Settle(Window);
            Assert.Same(target, Looks.Focused(Window));
            Assert.Equal(0, Viewer.VerticalOffset);
            Assert.True(Looks.Placed(Header, Viewer).Top > Viewer.ViewportHeight,
                "the expander starts below the fold, so it has to be scrolled to");
        }

        /// <summary>Opens it as a screen reader or code does, through UI Automation (the expander's own pattern,
        /// or the app's header's), and lets the queued reveal run.</summary>
        internal void OpenFromAScreenReader()
        {
            UIElement owner = Header is DisclosureHeader ? Header : Expander;
            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(owner);
            // a request to bring something into view, made on the way, would undo the reveal's own position: there must be none, wherever
            // the keyboard goes
            int asked = 0;
            RequestBringIntoViewEventHandler count = (_, _) => asked++;
            Viewer.AddHandler(FrameworkElement.RequestBringIntoViewEvent, count, handledEventsToo: true);
            ((IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse)).Expand();
            Looks.Settle(Window);
            Viewer.RemoveHandler(FrameworkElement.RequestBringIntoViewEvent, count);
            Assert.True(asked == 0, $"opening asked {asked} times for something to be brought into view");
            Assert.True(Expander.IsExpanded);
            Assert.True(Viewer.VerticalOffset > 0, "the viewer was not scrolled to what opened");
            Assert.Null(Looks.OpenedNotInView(Viewer, Text));
        }

        internal void AssertHeaderInView()
        {
            Rect header = Looks.Placed(Header, Viewer);
            Assert.True(header.Top >= -0.5 && header.Bottom <= Viewer.ViewportHeight + 0.5,
                $"the header is at {header.Top:0.#}..{header.Bottom:0.#} in a view {Viewer.ViewportHeight:0.#} tall");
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
        r.AssertHeaderInView();
        r.Window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALearnMoreOpenedByAScreenReaderWhileTheKeyboardIsOnSomethingTheScrollTakesOutOfSightPutsTheKeyboardOnItsHeader(
        bool brand) =>
        Sta.Run(() =>
        {
            // the keyboard is on the button at the top of the viewer; the reveal scrolls it out of sight, and a keyboard out of sight is
            // lost: it goes to the header, where the new text begins
            Reveal r = new(brand);
            r.KeyboardOn(r.First);
            bool keyboard = r.First.IsKeyboardFocused;
            r.OpenFromAScreenReader();
            Assert.Same(r.Header, Looks.Focused(r.Window));
            Assert.Equal(keyboard, r.Header.IsKeyboardFocused);   // the keys go there too, when they were on the button
            r.AssertHeaderInView();
            Rect first = Looks.Placed(r.First, r.Viewer);
            Assert.True(first.Bottom < 0, "the button that had the keyboard is out of sight, which is why the keyboard was moved");
            r.Window.Close();
        });

    [Fact]
    public void ALearnMoreOpenedByAScreenReaderLeavesTheKeyboardOnTheWindowsOwnButtonOutsideTheScrollArea() => Sta.Run(() =>
    {
        Reveal r = new();
        r.KeyboardOn(r.Close);
        r.OpenFromAScreenReader();
        Assert.Same(r.Close, Looks.Focused(r.Window));   // the scroll does not move it out of sight
        r.Window.Close();
    });

    [Fact]
    public void ALearnMoreOpenedByAScreenReaderLeavesTheKeyboardOnSomethingTheScrollLeavesInSight() => Sta.Run(() =>
    {
        Reveal r = new();
        r.KeyboardOn(r.Near);
        r.OpenFromAScreenReader();
        Assert.Same(r.Near, Looks.Focused(r.Window));
        Rect near = Looks.Placed(r.Near, r.Viewer);
        Assert.True(near.Top >= -0.5 && near.Bottom <= r.Viewer.ViewportHeight + 0.5,
            $"the button just above the expander is at {near.Top:0.#}..{near.Bottom:0.#}, so it is in sight");
        r.Window.Close();
    });
}
