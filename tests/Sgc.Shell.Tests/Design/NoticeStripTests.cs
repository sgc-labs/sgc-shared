// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Sgc.Core;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests.Design;

/// <summary>The strip a notice stands in: the room it takes, how it comes and goes, the line of a download,
/// its keyboard and what a screen reader finds, and its pictures.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class NoticeStripTests
{
    private static readonly NoticeLink Get = new("Get it", "version 1.2.3"), Later = new("Later", "version 1.2.3");
    private static readonly NoticeWords Offer = new("Version 1.2.3 is out.", Get, Later);

    private sealed class Telling : INotice
    {
        public NoticeWords? Words { get; private set; }
        public event EventHandler? Changed;
        public void Press(NoticeLink link) { }

        public void Say(NoticeWords? words)
        {
            Words = words;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class Shown : IDisposable
    {
        private readonly IDisposable _motion;

        internal Shown(BrandMode mode = BrandMode.Light, bool still = true, double width = 420)
        {
            _motion = MotionPreference.Force(still);
            ActionButton.Dress(Below, removes: false);
            Below.Margin = new Thickness(28, 16, 28, 16);
            StackPanel page = new();
            _ = page.Children.Add(Strip);
            _ = page.Children.Add(Below);
            Sheet = new PartSheet(page, mode, width);
            Strip.Follow(Notice);
            Looks.Settle(Sheet.Window);
        }

        internal Telling Notice { get; } = new();
        internal NoticeStrip Strip { get; } = new();
        internal Button Below { get; } = new() { Content = "Stop sharing" };
        internal PartSheet Sheet { get; }

        internal void Say(NoticeWords? words)
        {
            Notice.Say(words);
            Looks.Settle(Sheet.Window);
        }

        public void Dispose()
        {
            Strip.Follow(null);
            Sheet.Dispose();
            _motion.Dispose();
        }
    }

    [Fact]
    public void ItTakesRoomOnlyWhileThereIsSomethingToSay() => Sta.Run(() =>
    {
        using Shown shown = new();
        double top = shown.Sheet.Place(shown.Below).Top;
        shown.Say(Offer);
        double room = shown.Strip.ActualHeight;
        Assert.True(room >= shown.Strip.Line.ActualHeight + 9 - 0.5,
            $"the strip is {room:0.#} high round a line of {shown.Strip.Line.ActualHeight:0.#}");
        Assert.Equal(top + room, shown.Sheet.Place(shown.Below).Top, 0.5);
        shown.Say(null);
        Assert.Equal(Visibility.Collapsed, shown.Strip.Visibility);
        Assert.Equal(top, shown.Sheet.Place(shown.Below).Top, 0.5);
    });

    [Fact]
    public void ItSlidesOutAndBackOverTheNormalTimeAndItsWordsStayUntilItIsGone() => Sta.Run(() =>
    {
        using Shown shown = new(still: false);
        List<DoubleAnimationUsingKeyFrames> slides = [];
        BrandMotion.Started = (target, property, tween) => { if (property == NoticeStrip.OutProperty) { slides.Add(tween); } };
        try
        {
            shown.Notice.Say(Offer);
            Assert.True(Sta.Until(() => (double)shown.Strip.GetValue(NoticeStrip.OutProperty) == 1), "it comes out");
            Looks.Settle(shown.Sheet.Window);
            double whole = shown.Strip.ActualHeight, line = shown.Strip.Line.ActualHeight;
            shown.Notice.Say(null);
            Assert.Equal(Visibility.Visible, shown.Strip.Visibility);
            Assert.Equal(Visibility.Visible, shown.Strip.Last.Visibility);   // the words as they were
            Assert.Equal(line, shown.Strip.Last.Height);
            Assert.True(Sta.Until(() => shown.Strip.Visibility == Visibility.Collapsed), "and goes back");
            Assert.Null(shown.Strip.Last.Source);
            Assert.True(whole > 0);
        }
        finally { BrandMotion.Started = null; }
        Assert.Equal(2, slides.Count);
        Assert.All(slides, s => Assert.Equal(new Duration(BrandMotion.Normal), s.Duration));
        Assert.All(slides, s => Assert.Same(BrandMotion.EaseMove, ((SplineDoubleKeyFrame)s.KeyFrames[^1]).KeySpline));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NewsIsSaidOnceAndOnlyWhenItHasAPlace(bool still) => Sta.Run(() =>
    {
        using Shown shown = new(still: still);
        List<(UIElement What, bool Placed)> said = [];
        using IDisposable watch = LiveRegion.Watch(what => said.Add((what,
            what.IsVisible && what.RenderSize is { Width: > 0, Height: > 0 })));
        shown.Say(Offer);   // out of nothing
        Assert.Equal([(shown.Strip.Line.Text, true)], said);
        shown.Say(new("Something else.", Get, Later));
        Assert.Equal([(shown.Strip.Line.Text, true), (shown.Strip.Line.Text, true)], said);
        shown.Say(null);
        Assert.Equal(2, said.Count);
        Telling other = new();
        other.Say(Offer);
        shown.Strip.Follow(other);   // a notice that already has something to say
        Assert.Equal([(shown.Strip.Line.Text, true), (shown.Strip.Line.Text, true), (shown.Strip.Line.Text, true)], said);
    });

    [Fact]
    public void ANoticeThatComesWhileItGoesBackStaysOut() => Sta.Run(() =>
    {
        using Shown shown = new(still: false);
        shown.Notice.Say(Offer);
        Assert.True(Sta.Until(() => (double)shown.Strip.GetValue(NoticeStrip.OutProperty) == 1));
        shown.Notice.Say(null);
        shown.Notice.Say(new("Something else."));
        Assert.True(Sta.Until(() => (double)shown.Strip.GetValue(NoticeStrip.OutProperty) == 1));
        Assert.Equal(Visibility.Visible, shown.Strip.Visibility);
        Assert.Equal(Visibility.Collapsed, shown.Strip.Last.Visibility);
        Assert.Equal("Something\u00A0else.", shown.Strip.Line.Text.Text);   // the last two words stay together
    });

    [Fact]
    public void TheLineAlongItsFootIsAsLongAsTheDownloadHasCome() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Say(Offer);
        Assert.Equal(Visibility.Collapsed, shown.Strip.Progress.Visibility);
        shown.Say(new("Getting version 1.2.3… 25%", null, Later) { Progress = 0.25 });
        Assert.Equal(Visibility.Visible, shown.Strip.Progress.Visibility);
        Assert.Equal(shown.Strip.ActualWidth / 4, shown.Strip.Progress.ActualWidth, 0.5);
        Assert.Equal(shown.Strip.ActualHeight, shown.Strip.Progress.TranslatePoint(new Point(0, 2), shown.Strip).Y, 0.5);
        shown.Say(new("Version 1.2.3 is ready.", Get, Later));
        Assert.Equal(Visibility.Collapsed, shown.Strip.Progress.Visibility);
    });

    [Fact]
    public void AnotherNoticeTakesItsPlaceAndTheFirstIsLetGo() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Say(Offer);
        Telling other = new();
        other.Say(new("Something else."));
        shown.Strip.Follow(other);
        Assert.Equal("Something\u00A0else.", shown.Strip.Line.Text.Text);   // the last two words stay together
        shown.Say(null);   // the first one's words no longer matter
        Assert.Equal(Visibility.Visible, shown.Strip.Visibility);
        shown.Strip.Follow(null);
        Assert.Equal(Visibility.Collapsed, shown.Strip.Visibility);
    });

    [Fact]
    public void TheKeyboardStopsAtItsLinksAndAScreenReaderFindsTheWordsAndLinksOnly() => Sta.Run(() =>
    {
        using Shown shown = new();
        Assert.Equal([shown.Below], Looks.TabStops(shown.Sheet.Window));
        shown.Say(new("Getting version 1.2.3… 25%", Get, Later) { Progress = 0.25 });
        Assert.Equal([shown.Strip.Line.First, shown.Strip.Line.Second, shown.Below], Looks.TabStops(shown.Sheet.Window));
        List<AutomationPeer> found = Looks.ControlView(shown.Sheet.Window);
        Assert.Contains(found, p => p.GetAutomationControlType() == AutomationControlType.Button && p.GetName() == "Get it, version 1.2.3");
        Assert.DoesNotContain(found, p => p.GetAutomationControlType() is AutomationControlType.ProgressBar or AutomationControlType.Image);
    });

    [Fact]
    public void ItTellsTheWindowWhenTheKeyboardHasNowhereToGo() => Sta.Run(() =>
    {
        using Shown shown = new();
        int left = 0;
        shown.Strip.KeyboardLeft += (_, _) => left++;
        shown.Say(Offer);
        Assert.True(Looks.FocusWithoutActivating(shown.Sheet.Window, shown.Strip.Line.First));
        shown.Say(null);
        Assert.Equal(1, left);
    });

    [Theory]
    [InlineData(100, 420)]
    [InlineData(225, 420)]
    [InlineData(100, 320)]
    public void ItsWordsFitAndShowInEverySetAndThePicturesAreWrittenForTheGallery(int text, int width) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            using Shown shown = new(mode, width: width);
            foreach ((string name,
                NoticeWords words) in new[] { ("offer", Offer),
                    ("download", new NoticeWords("Getting version 1.2.3… 40%", null, Later) { Progress = 0.4 }) })
            {
                shown.Say(words);
                foreach (double scale in PartSheet.Scales)
                {
                    Looks.Pixels pixels = shown.Sheet.Draw($"notice-strip-{name}-w{width}-text{text}", scale);
                    Rect strip = shown.Sheet.Place(shown.Strip);
                    foreach (FrameworkElement part in new FrameworkElement[] { shown.Strip.Line.Text, shown.Strip.Line.First,
                        shown.Strip.Line.Second }.Where(p => p.IsVisible))
                    {
                        Rect at = shown.Sheet.Place(part);
                        Assert.True(at.Left >= strip.Left - 0.5 && at.Right <= strip.Right + 0.5 && at.Bottom <= strip.Bottom + 0.5,
                            $"{name} {mode} text {text}%: a part is at {at} in {strip}");
                    }
                    if (words.Progress is null) { continue; }
                    int y = (int)((strip.Bottom - 1) * scale), x = (int)(strip.Width * 0.2 * scale);
                    Assert.True(pixels.NotBackground(shown.Sheet.Colour("Brand.Card"), x, y - 1, x + 4, y + 1) > 0,
                        $"{mode} at {scale:0.#}: the download's line does not show");
                }
                Assert.Empty(shown.Sheet.WeakWords("Brand.Card", shown.Strip));
            }
        }
    });

    [Fact]
    public void AFocusedLinksRingStaysInsideTheStrip() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Say(Offer);
        Rect strip = shown.Sheet.Place(shown.Strip);
        foreach (Button link in new[] { shown.Strip.Line.First, shown.Strip.Line.Second })
        {
            Assert.Same(shown.Sheet.Window.FindResource("Brand.Style.FocusVisual.Link"), link.FocusVisualStyle);
            Rect at = shown.Sheet.Place(link);
            at.Inflate(8, 2);   // where that ring is drawn
            Assert.True(strip.Contains(at), $"the ring at {at} is cut by the strip at {strip}");
        }
    });
}
