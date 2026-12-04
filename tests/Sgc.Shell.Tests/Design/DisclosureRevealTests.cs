// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// What a scrolling window shows when a "Learn more" is opened in it (issue #230): the whole of the expander when it fits, else the whole of the text, else the top of the text with
/// the header, always with the keyboard on the header as it is after a click or a key, which is what used to undo the scroll. Real laid-out windows; the app's own windows that
/// use the disclosure are tested in PuddleJumper.App.Tests, and the progress window, which lives here, at the end of this file.
/// </summary>
public sealed class DisclosureRevealTests
{
    private const double Fold = 300;   // what the scroll viewer shows

    /// <summary>A scroll viewer 300 tall holding 400 of other things, then a disclosure whose text is <paramref name="textHeight"/> tall.</summary>
    private sealed class Rig
    {
        public Rig(double textHeight, bool keyboardOnHeader)
        {
            Text = new Border { Height = textHeight, Background = System.Windows.Media.Brushes.Gray };
            Expander = new Expander { Header = "Learn more", Content = Text };
            AutomationProperties.SetName(Expander, "Learn more");
            StackPanel panel = new() { Margin = new Thickness(10) };
            _ = panel.Children.Add(new Border { Height = 400 });
            _ = panel.Children.Add(Expander);
            _ = panel.Children.Add(new Border { Height = 300 });   // and room after it, so a scroll is never held back by the end of the content
            Scroll = new ScrollViewer { Content = panel, Height = Fold, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Window = new Window { Content = Scroll, Width = 400, Height = 600, ShowInTaskbar = false };
            BrandTheme.Use(Window, BrandMode.Light);
            Expander.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
            Looks.ShowOutOfSight(Window);
            Looks.Settle(Window);
            Header = (FrameworkElement)Expander.Template.FindName("AHeader", Expander);
            if (keyboardOnHeader)
            {
                _ = Window.Activate();
                Assert.True(Header.Focus() && Header.IsKeyboardFocused, "the keyboard could not be put on the header");
                Looks.Settle(Window);   // getting the keyboard brought the header into view (it was below the fold): start from the top
                Scroll.ScrollToVerticalOffset(0);
                Looks.Settle(Window);
            }
        }

        public Window Window { get; }

        public ScrollViewer Scroll { get; }

        public Expander Expander { get; }

        public Border Text { get; }

        public FrameworkElement Header { get; }

        public void Open()
        {
            Expander.IsExpanded = true;
            Looks.Settle(Window);
        }

        public Rect Whole => Looks.Placed(Expander, Scroll);

        public Rect View => Looks.Viewport(Scroll);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenTheHeaderAndTheTextFitTheViewerShowsBothWholly(bool keyboardOnHeader) => Sta.Run(() =>
    {
        Rig r = new(120, keyboardOnHeader);
        Assert.True(r.Whole.Top > r.View.Bottom, "the disclosure starts below the fold, so it has to be scrolled to");
        r.Open();
        Assert.True(r.Whole.Top >= r.View.Top - 0.5 && r.Whole.Bottom <= r.View.Bottom + 0.5, $"the header and its text are at {r.Whole.Top:0}..{r.Whole.Bottom:0} in a viewer showing {r.View.Top:0}..{r.View.Bottom:0}");
        r.Window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenOnlyTheTextFitsTheViewerShowsAllOfIt(bool keyboardOnHeader) => Sta.Run(() =>
    {
        Rig r = new(Fold - 10, keyboardOnHeader);   // the text fits, the text and the header do not
        r.Open();
        Assert.Null(Looks.OpenedNotInView(r.Scroll, r.Text));
        Assert.True(Looks.Placed(r.Text, r.Scroll).Bottom <= r.View.Bottom + 0.5);
        r.Window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenTheTextIsTallerThanTheViewerItsFirstLineIsAtTheTopWithTheHeader(bool keyboardOnHeader) => Sta.Run(() =>
    {
        Rig r = new(Fold * 3, keyboardOnHeader);
        r.Open();
        Assert.Null(Looks.OpenedNotInView(r.Scroll, r.Text));
        Assert.Equal(r.View.Top, r.Whole.Top, 0.5);   // the header is at the top, the first line of the text under it
        Assert.True(r.Scroll.VerticalOffset < r.Scroll.ScrollableHeight, "it is not scrolled to the foot");
        r.Window.Close();
    });

    [Fact]
    public void AnOpenedDisclosureThatIsAlreadyInViewIsNotMoved() => Sta.Run(() =>
    {
        Rig r = new(60, keyboardOnHeader: true);
        r.Scroll.ScrollToVerticalOffset(250);   // the header is in the upper half of the viewer, and what opens under it fits there too
        Looks.Settle(r.Window);
        Assert.Equal(250, r.Scroll.VerticalOffset, 0.5);
        Assert.True(r.Whole.Top >= r.View.Top && r.Whole.Bottom < r.View.Bottom);
        r.Open();
        Assert.Equal(250, r.Scroll.VerticalOffset, 0.5);   // nothing to bring into view: nothing moves
        r.Window.Close();
    });

    [Fact]
    public void AClosedOrHiddenDisclosureIsLeftAlone() => Sta.Run(() =>
    {
        Rig r = new(120, keyboardOnHeader: true);
        ScrollAccess.ScrollOpenedIntoView(r.Expander);   // closed: nothing to show
        Assert.Equal(0, r.Scroll.VerticalOffset);
        r.Expander.IsExpanded = true;
        r.Expander.Visibility = Visibility.Collapsed;
        Looks.Settle(r.Window);
        ScrollAccess.ScrollOpenedIntoView(r.Expander);   // not on show: no layout to go by
        Assert.Equal(0, r.Scroll.VerticalOffset);
        Assert.Throws<ArgumentNullException>(() => ScrollAccess.ScrollOpenedIntoView(null!));
        r.Window.Close();
    });

    [Fact]
    public void AnExpanderWithNoScrollViewerAboveItDoesNothingAndDoesNotFail() => Sta.Run(() =>
    {
        Expander alone = new() { Header = "Learn more", Content = new Border { Height = 40 } };
        Window w = new() { Content = alone, Width = 300, Height = 200, ShowInTaskbar = false };
        BrandTheme.Use(w, BrandMode.Light);
        alone.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        Looks.ShowOutOfSight(w);
        alone.IsExpanded = true;
        Looks.Settle(w);
        Assert.True(alone.IsExpanded);
        w.Close();
    });

    // ---- the progress window ----

    [Theory]
    [InlineData(100, true)]
    [InlineData(100, false)]
    [InlineData(225, true)]
    [InlineData(225, false)]
    public void OpeningLearnMoreInTheProgressWindowShowsTheEndOfTheReason(int percent, bool keyboardOnHeader) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        ProgressWindow w = new();
        Looks.ShowOutOfSight(w);
        w.End(new ElevatedResult(false, ElevatedLauncher.NotProtected, true));
        Looks.Settle(w);
        w.MaxHeight = w.ActualHeight + 30;   // a screen only a little taller than the window as it is closed: what Learn more holds has to be scrolled to
        Looks.Settle(w);
        Assert.False(w.AMore.IsExpanded);
        if (keyboardOnHeader)
        {
            _ = w.Activate();
            FrameworkElement header = (FrameworkElement)w.AMore.Template.FindName("AHeader", w.AMore);
            Assert.True(header.Focus() && header.IsKeyboardFocused);
        }
        w.AMore.IsExpanded = true;
        Looks.Settle(w);
        Assert.True(w.AScroll.ScrollableHeight > 1, "nothing to scroll, so the test would not be about scrolling");
        string? wrong = Looks.OpenedNotInView(w.AScroll, w.AWhy);
        Assert.True(wrong is null, $"Progress, {percent}% text, keyboard on the header {keyboardOnHeader}: {wrong}");
        w.Close();
    });
}
