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
/// What a scrolling window shows when a "Learn more" is opened in it (issue sgc-labs/PuddleJumper#24): the whole of the expander when it fits; else the end of the text at the foot with most of the
/// header above it, or, when that would hide most of the header, the header at the top; else, when the text is taller than the window, the header at the top with the text's first line
/// under it. Always with the keyboard on the header as it is after a click or a key, which is what used to undo the scroll. Real laid-out windows; the app's own windows that
/// use the disclosure are tested in PuddleJumper.App.Tests, and the progress window, which lives here, at the end of this file.
/// <para>
/// The keyboard is put on the header by <see cref="Looks.FocusWithoutActivating"/>: the window's own choice of what has the keyboard, with no request to Windows for the foreground (which a
/// desktop in use may refuse, and which would make a window nobody can see take the keys of whoever is at the PC).
/// </para>
/// </summary>
public sealed class DisclosureRevealTests
{
    private const double Fold = 300;   // what the scroll viewer shows

    /// <summary>A scroll viewer 300 tall holding 400 of other things, then a disclosure whose text is <paramref name="content"/>.</summary>
    private sealed class Rig
    {
        public Rig(double textHeight, bool keyboardOnHeader)
            : this(new Border { Height = textHeight, Background = System.Windows.Media.Brushes.Gray }, keyboardOnHeader)
        {
        }

        public Rig(object content, bool keyboardOnHeader)
        {
            Expander = new Expander { Header = "Learn more", Content = content };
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
            Opened = content as FrameworkElement ?? (FrameworkElement)Expander.Template.FindName("AContent", Expander);
            if (keyboardOnHeader)
            {
                _ = Looks.FocusWithoutActivating(Window, Header);
                Looks.Settle(Window);   // getting the keyboard may have brought the header into view (it was below the fold): start from the top
                Scroll.ScrollToVerticalOffset(0);
                Looks.Settle(Window);
                Assert.Same(Header, Looks.Focused(Window));
            }
        }

        public Window Window { get; }

        public ScrollViewer Scroll { get; }

        public Expander Expander { get; }

        /// <summary>The opened text: the content when it is an element, else what the template shows it in.</summary>
        public FrameworkElement Opened { get; }

        public FrameworkElement Header { get; }

        public void Open()
        {
            Expander.IsExpanded = true;
            Looks.Settle(Window);
        }

        public Rect Whole => Looks.Placed(Expander, Scroll);

        public Rect View => Looks.Viewport(Scroll);

        /// <summary>What the header shows of itself: the part of it in the viewer, as a share of its height.</summary>
        public double HeaderShown
        {
            get
            {
                Rect head = Looks.Placed(Header, Scroll);
                return Math.Max(0, Math.Min(head.Bottom, View.Bottom) - Math.Max(head.Top, View.Top)) / head.Height;
            }
        }
    }

    /// <summary>What is above the text of an opened disclosure: the header and the space under it, which the arithmetic counts as the header.</summary>
    private static double AboveTheText()
    {
        Rig r = new(10, keyboardOnHeader: false);
        r.Open();
        double above = Looks.Placed(r.Opened, r.Scroll).Top - r.Whole.Top;
        r.Window.Close();
        return above;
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
        Assert.Null(Looks.OpenedNotInView(r.Scroll, r.Opened, r.Expander));
        r.Window.Close();
    });

    /// <summary>The text fits and the header and text do not, with room for most of the header above the text: the end of the text is at the foot, and the header is mostly in view.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenTheTextFitsAndMostOfTheHeaderCanStayInViewTheEndOfTheTextIsAtTheFoot(bool keyboardOnHeader) => Sta.Run(() =>
    {
        double above = AboveTheText();
        Rig r = new(Fold - (above * 0.75), keyboardOnHeader);   // a quarter of the header has to go above the top: less than half
        r.Open();
        Assert.True(r.Whole.Height > r.View.Height, "the header and the text do not fit together, so this is not the case it is meant to be");
        Assert.Equal(r.View.Bottom, Looks.Placed(r.Opened, r.Scroll).Bottom, 0.5);
        Assert.True(r.HeaderShown >= 0.5, $"only {r.HeaderShown:P0} of the header is in view");
        Assert.Null(Looks.OpenedNotInView(r.Scroll, r.Opened, r.Expander));
        r.Window.Close();
    });

    /// <summary>The text fits, but the end of it at the foot would push most of the header above the top (where the keyboard is): the header goes to the top, and the end of the text may be below the fold.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenTheTextFitsButTheHeaderWouldBeMostlyHiddenTheHeaderIsAtTheTopAndTheEndOfTheTextScrolls(bool keyboardOnHeader) => Sta.Run(() =>
    {
        double above = AboveTheText();
        Rig r = new(Fold - (above * 0.25), keyboardOnHeader);   // three quarters of the header would go above the top
        r.Open();
        Assert.True(r.Whole.Height > r.View.Height);
        Assert.Equal(r.View.Top, Looks.Placed(r.Header, r.Scroll).Top, 0.5);
        Assert.Equal(1.0, r.HeaderShown, 0.01);
        Assert.True(Looks.Placed(r.Opened, r.Scroll).Bottom > r.View.Bottom, "the end of the text is below the fold, to be scrolled to");
        Assert.True(r.Scroll.VerticalOffset < r.Scroll.ScrollableHeight, "and there is something to scroll to it with");
        Assert.Null(Looks.OpenedNotInView(r.Scroll, r.Opened, r.Expander));
        r.Window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenTheTextIsTallerThanTheViewerItsFirstLineIsAtTheTopWithTheHeader(bool keyboardOnHeader) => Sta.Run(() =>
    {
        Rig r = new(Fold * 3, keyboardOnHeader);
        r.Open();
        Assert.Null(Looks.OpenedNotInView(r.Scroll, r.Opened, r.Expander));
        Assert.Equal(r.View.Top, r.Whole.Top, 0.5);   // the header is at the top, the first line of the text under it
        Assert.True(r.Scroll.VerticalOffset < r.Scroll.ScrollableHeight, "it is not scrolled to the foot");
        r.Window.Close();
    });

    /// <summary>The text is not an element (a plain string, which the template shows in a presenter of its own): it is found there, and the rule is the same as for one that is.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATextThatIsNotAnElementIsFoundWhereTheTemplateShowsItAndNotTakenForNothing(bool keyboardOnHeader) => Sta.Run(() =>
    {
        Rig r = new(string.Join("\n", Enumerable.Range(1, 60).Select(i => "Line " + i)), keyboardOnHeader);
        r.Open();
        Assert.True(r.Opened.ActualHeight > r.View.Height, "the text is taller than the viewer");
        Assert.Null(Looks.OpenedNotInView(r.Scroll, r.Opened, r.Expander));   // the header at the top and the first line under it: not the foot of the text with the header gone
        Assert.Equal(1.0, r.HeaderShown, 0.01);
        r.Window.Close();
    });

    /// <summary>A text that is not an element and fits (but does not fit with the header): it is told from the rest of the expander, so its last line is put at the foot as a text that is an element is. Taken for nothing, it would be put at the header's top.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATextThatIsNotAnElementAndFitsIsPutAtTheFootLikeOneThatIs(bool keyboardOnHeader) => Sta.Run(() =>
    {
        double above = AboveTheText();
        Rig one = new("Line", keyboardOnHeader: false);
        one.Open();
        double line = one.Opened.ActualHeight;
        one.Window.Close();
        int lines = (int)Math.Floor((Fold - (above * 0.75)) / line);   // as tall as the text of the first of the two cases above, to a line
        Rig r = new(string.Join("\n", Enumerable.Range(1, lines).Select(i => "Line")), keyboardOnHeader);
        r.Open();
        Assert.True(r.Whole.Height > r.View.Height && r.Opened.ActualHeight < r.View.Height, "the text fits and the header with it does not, so this is not the case it is meant to be");
        Assert.Equal(r.View.Bottom, Looks.Placed(r.Opened, r.Scroll).Bottom, 0.5);
        Assert.True(r.HeaderShown >= 0.5, $"only {r.HeaderShown:P0} of the header is in view");
        Assert.Null(Looks.OpenedNotInView(r.Scroll, r.Opened, r.Expander));
        r.Window.Close();
    });

    /// <summary>
    /// The design is one computed position and no request to bring anything into view (the pair of requests it replaced took the view back to where it was: the second was worked out against a scroll
    /// position the first had set and layout had not applied). Counted here whatever has the keyboard, so it does not depend on what Windows gives the test window.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpeningScrollsOnceAndNeverAsksForAnythingToBeBroughtIntoView(bool keyboardOnHeader) => Sta.Run(() =>
    {
        Rig r = new(Fold * 3, keyboardOnHeader);
        int asked = 0;
        r.Expander.AddHandler(FrameworkElement.RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler((_, _) => asked++), handledEventsToo: true);
        r.Open();
        Assert.Equal(0, asked);
        Assert.Equal(r.View.Top, r.Whole.Top, 0.5);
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
            FrameworkElement header = (FrameworkElement)w.AMore.Template.FindName("AHeader", w.AMore);
            _ = Looks.FocusWithoutActivating(w, header);
        }
        w.AMore.IsExpanded = true;
        Looks.Settle(w);
        Assert.True(w.AScroll.ScrollableHeight > 1, "nothing to scroll, so the test would not be about scrolling");
        string? wrong = Looks.OpenedNotInView(w.AScroll, w.AWhy, w.AMore);
        Assert.True(wrong is null, $"Progress, {percent}% text, keyboard on the header {keyboardOnHeader}: {wrong}");
        w.Close();
    });
}
