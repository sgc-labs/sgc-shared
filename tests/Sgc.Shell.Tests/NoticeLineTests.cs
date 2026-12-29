// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests;

/// <summary>The line that draws a notice: its links press what they show, where the keyboard goes,
/// what a screen reader hears, and its pictures.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class NoticeLineTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];
    private static readonly NoticeLink Go = new("Go", "the thing", "Does the thing."), Leave = new("Leave", "the thing");

    private sealed class Telling : INotice
    {
        public NoticeWords? Words { get; private set; }
        public List<NoticeLink> Pressed { get; } = [];
        public event EventHandler? Changed;
        public void Press(NoticeLink link) => Pressed.Add(link);

        public void Say(NoticeWords? words)
        {
            Words = words;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class Shown : IDisposable
    {
        public Telling Notice { get; } = new();
        public NoticeLine Line { get; } = new();
        public Button Footer { get; } = new() { Content = "Stop sharing" };
        public Window Window { get; }
        public int Left { get; private set; }

        public Shown(BrandMode mode = BrandMode.Light, double width = 420, INotice? notice = null)
        {
            Line.KeyboardLeft += (_, _) =>
            {
                Left++;
                FocusManager.SetFocusedElement(FocusManager.GetFocusScope(Footer), Footer);
            };
            ActionButton.Dress(Footer, removes: false);
            Footer.Margin = new Thickness(24);
            Border strip = new() { Child = Line, Padding = new Thickness(16, 4, 16, 4), BorderThickness = new Thickness(0, 0, 0, 1) };
            strip.SetResourceReference(Border.BackgroundProperty, "Brand.Card");
            strip.SetResourceReference(Border.BorderBrushProperty, "Brand.BorderControl");
            StackPanel root = new() { Width = width };
            _ = root.Children.Add(strip);
            _ = root.Children.Add(Footer);
            Window = new Window
            {
                Content = root,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false
            };
            BrandTheme.Use(Window, mode);
            Window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
            Line.Follow(notice ?? Notice);
            Looks.ShowOutOfSight(Window);
        }

        public void Dispose()
        {
            Line.Follow(null);
            Window.Close();
        }
    }

    private static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>How far down the first line's letters stand.</summary>
    private static double Letters(FrameworkElement part, Visual from)
    {
        TextBlock text = part as TextBlock ?? Tree.Descendants<TextBlock>(part).First();
        return text.TransformToAncestor(from).Transform(new Point(0, text.BaselineOffset)).Y;
    }

    private static bool IsBesideOneLine(Button link, NoticeLine line) =>
        line.Text.ActualHeight < 1.5 * line.Text.LineHeight
        && link.TranslatePoint(default, line).X >= line.Text.TranslatePoint(new Point(line.Text.ActualWidth, 0), line).X;

    private static string? Label(Button button) => button.Visibility == Visibility.Visible ? (string)button.Content : null;

    [Fact]
    public void ItShowsWhatTheNoticeSaysAndNothingWhenThereIsNothing() => Sta.Run(() =>
    {
        using Shown shown = new();
        Assert.Equal(Visibility.Collapsed, shown.Line.Visibility);
        shown.Notice.Say(new("Something.", Go, Leave));
        Assert.Equal(Visibility.Visible, shown.Line.Visibility);
        Assert.Equal("Something.", shown.Line.Text.Text);
        Assert.Equal("Go", Label(shown.Line.First));
        Assert.Equal("Leave", Label(shown.Line.Second));
        Assert.Equal("Go, the thing", AutomationProperties.GetName(shown.Line.First));
        Assert.Equal("Does the thing.", AutomationProperties.GetHelpText(shown.Line.First));
        shown.Notice.Say(new("Something else."));
        Assert.Null(Label(shown.Line.First));
        Assert.Null(Label(shown.Line.Second));
        shown.Notice.Say(null);
        Assert.Equal(Visibility.Collapsed, shown.Line.Visibility);
    });

    [Fact]
    public void WhatDoesSomethingIsAButtonAndWhatOpensTheBrowserIsALinkWithTheArrow() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go with { Outside = true }, Leave));
        Assert.Same(shown.Window.FindResource(WindowRules.LinkStyle), shown.Line.First.Style);
        Assert.Equal(LinkSignKind.OpensOutside, LinkSign.GetKind(shown.Line.First));
        Assert.Same(shown.Window.FindResource("Brand.Style.Button.Small"), shown.Line.Second.Style);
        shown.Notice.Say(new("Something else.", Go, Leave));   // the same button, now for something the app does
        Assert.Same(shown.Window.FindResource("Brand.Style.Button.Small"), shown.Line.First.Style);
        Assert.Equal(LinkSignKind.None, LinkSign.GetKind(shown.Line.First));
    });

    [Fact]
    public void ItIsAsHighWithoutLinksAsWithThem() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go, Leave));
        Looks.Settle(shown.Window);
        double with = shown.Line.ActualHeight;
        shown.Notice.Say(new("Something."));
        Looks.Settle(shown.Window);
        Assert.Equal(with, shown.Line.ActualHeight, 0.5);
    });

    [Fact]
    public void ASentenceWithoutLinksIsInTheMiddle() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go, Leave));
        Looks.Settle(shown.Window);
        shown.Notice.Say(new("Something."));
        Looks.Settle(shown.Window);
        Rect at = shown.Line.Text.TransformToAncestor(shown.Line).TransformBounds(new Rect(shown.Line.Text.RenderSize));
        Assert.Equal(shown.Line.ActualWidth / 2, (at.Left + at.Right) / 2, 1.0);
    });

    [Fact]
    public void WhatIsAnnouncedAlreadyHasItsPlace() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go, Leave));   // the line was collapsed until now
        Assert.True(shown.Line.Text.RenderSize.Width > 0);
    });

    [Fact]
    public void EachLinkPressesWhatItShows() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go, Leave));
        Press(shown.Line.First);
        Press(shown.Line.Second);
        Assert.Equal([Go, Leave], shown.Notice.Pressed);
    });

    [Fact]
    public void AnotherNoticeTakesThePlaceOfTheFirstWhichIsLetGo() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go));
        Telling other = new();
        other.Say(new("Other.", Leave));
        shown.Line.Follow(other);
        Assert.Equal("Other.", shown.Line.Text.Text);
        shown.Notice.Say(new("Something more.", Go));
        Assert.Equal("Other.", shown.Line.Text.Text);
        Press(shown.Line.First);
        Assert.Empty(shown.Notice.Pressed);
        Assert.Equal(Leave, Assert.Single(other.Pressed));
        shown.Line.Follow(null);
        Assert.Equal(Visibility.Collapsed, shown.Line.Visibility);
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void AKeyHeldDownPressesNothingMore(Key key) => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go));
        // a key press must name a window; this one is never seen
        using HwndSource source = new(new HwndSourceParameters("keys") { WindowStyle = 0 });
        Assert.False(Down(repeat: false).Handled);
        Assert.True(Down(repeat: true).Handled);

        KeyEventArgs Down(bool repeat)
        {
            KeyEventArgs e = new(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            if (repeat) { typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, [true]); }
            Assert.Equal(repeat, e.IsRepeat);
            shown.Line.First.RaiseEvent(e);
            return e;
        }
    });

    [Fact]
    public void TheKeyboardStaysInTheLineAndGoesToTheWindowWhenThereIsNoLink() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go, Leave));
        Assert.NotSame(shown.Line.First, Looks.Focused(shown.Window));   // it takes the keyboard from nobody
        FocusManager.SetFocusedElement(shown.Window, shown.Line.First);
        shown.Notice.Say(new("Doing it.", null, Leave));
        Assert.Same(shown.Line.Second, Looks.Focused(shown.Window));
        shown.Notice.Say(new("Nearly.", Go, Leave));
        Assert.Same(shown.Line.First, Looks.Focused(shown.Window));
        FocusManager.SetFocusedElement(shown.Window, shown.Line.Second);
        shown.Notice.Say(new("Nearly, 40%.", Go, Leave));   // the same links: it stays where the person put it
        Assert.Same(shown.Line.Second, Looks.Focused(shown.Window));
        Assert.Equal(0, shown.Left);
        shown.Notice.Say(new("Done."));
        Assert.Same(shown.Footer, Looks.Focused(shown.Window));
        Assert.Equal(1, shown.Left);
        shown.Notice.Say(new("Again.", Go));
        Assert.Same(shown.Footer, Looks.Focused(shown.Window));   // and it is not taken back
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // the link goes and there is no other
    public void WhileAnotherWindowIsUsedTheKeyboardWaits(bool another) => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go, Leave));
        Assert.True(shown.Line.First.Focus());
        Assert.True(shown.Window.IsActive);
        using PlainWindow other = new();   // not one of WPF's, as another app's is not
        other.Use();
        Assert.False(shown.Window.IsActive);
        shown.Notice.Say(another ? new("Doing it.", null, Leave) : new("Done."));
        shown.Notice.Say(another ? new("Doing it, 1%.", null, Leave) : new("Done!"));
        Assert.False(shown.Window.IsActive);
        Assert.Null(Keyboard.FocusedElement);
        Assert.Equal(0, shown.Left);
        PlainWindow.Use(new WindowInteropHelper(shown.Window).Handle);
        Assert.Same(another ? shown.Line.Second : shown.Footer, Keyboard.FocusedElement);
        Assert.Equal(another ? 0 : 1, shown.Left);
        Assert.True(shown.Line.Second.Focus() == another);
        other.Use();
        PlainWindow.Use(new WindowInteropHelper(shown.Window).Handle);
        Assert.Equal(another ? 0 : 1, shown.Left);   // once
    });

    [Fact]
    public void APersonWhoMovedOnKeepsTheKeyboardWhenTheWindowIsUsedAgain() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go, Leave));
        Assert.True(shown.Footer.Focus());
        using PlainWindow other = new();
        other.Use();
        shown.Notice.Say(new("Doing it.", null, Leave));
        PlainWindow.Use(new WindowInteropHelper(shown.Window).Handle);
        Assert.Same(shown.Footer, Keyboard.FocusedElement);
    });

    [Fact]
    public void AWindowThatGivesTheKeyboardElsewhereAsItIsUsedAgainKeepsItThere() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Notice.Say(new("Something.", Go, Leave));
        Assert.True(shown.Line.First.Focus());
        shown.Window.Activated += (_, _) => shown.Footer.Focus();   // before the line hears of it
        using PlainWindow other = new();
        other.Use();
        shown.Notice.Say(new("Doing it.", null, Leave));   // the line waits to move the keyboard
        PlainWindow.Use(new WindowInteropHelper(shown.Window).Handle);
        Assert.True(shown.Window.IsActive);
        Assert.Same(shown.Footer, Keyboard.FocusedElement);
        Assert.Equal(0, shown.Left);
    });

    [Fact]
    public void AScreenReaderHearsNewsOnce() => Sta.Run(() =>
    {
        using Shown shown = new();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            shown.Notice.Say(new("Coming… 1%", null, Leave) { News = "Coming…" });
            shown.Notice.Say(new("Coming… 2%", null, Leave) { News = "Coming…" });
            Assert.Equal("Coming…\u00A02%", shown.Line.Text.Text);
            Assert.Single(heard);
            shown.Notice.Say(null);
            Assert.Single(heard);
            shown.Notice.Say(new("Coming… 1%", null, Leave) { News = "Coming…" });   // it went and came back
            Assert.Equal(2, heard.Count);
        }
        Assert.All(heard, e => Assert.Same(shown.Line.Text, e));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(shown.Line.Text));
        Looks.Settle(shown.Window);
        Looks.Settle(shown.Window);
        Assert.Contains(Looks.ControlView(shown.Window),
            p => p.GetAutomationControlType() == AutomationControlType.Button && p.GetName() == "Leave, the thing");
    });

    [Fact]
    public void AScreenReaderHearsTheSameNewsAgainWhenItCameAgain() => Sta.Run(() =>
    {
        using Shown shown = new();
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        shown.Notice.Say(new("It did not open.", Go, Leave));
        shown.Notice.Say(new("It did not open.", Go, Leave) { Again = 1 });
        shown.Notice.Say(new("It did not open.", Go, Leave) { Again = 1 });
        shown.Notice.Say(new("It did not open.", Go, Leave) { Again = 2 });
        Assert.Equal([shown.Line.Text, shown.Line.Text, shown.Line.Text], heard);
    });

    [Fact]
    public void ANoticeThatCameBeforeTheWindowIsSaidOnceTheWindowIsUpAndNotEachTimeItOpens() => Sta.Run(() =>
    {
        Telling notice = new();
        notice.Say(new("Something came.", Go, Leave));
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        using Shown shown = new(notice: notice);
        heard.Clear();   // said to nobody while the window was made
        Assert.True(Sta.Until(() => heard.Count > 0), "the notice was not said as the window came up");
        Assert.False(Sta.Until(() => heard.Count > 1, TimeSpan.FromSeconds(1)));
        shown.Window.Hide();
        shown.Window.Show();
        Assert.False(Sta.Until(() => heard.Count > 1, TimeSpan.FromSeconds(1)));
        shown.Window.Hide();
        notice.Say(new("Something else came.", Go, Leave));   // while the window is in the tray
        heard.Clear();
        shown.Window.Show();
        Assert.True(Sta.Until(() => heard.Count > 0), "what came while the window was away was not said");
        Assert.All(heard, e => Assert.Same(shown.Line.Text, e));
        Assert.False(Sta.Until(() => heard.Count > 1, TimeSpan.FromSeconds(1)));
    });

    /// <summary>About over the main window says an update's steps itself;
    /// the strip under it is not to say them at the same moment.</summary>
    [Fact]
    public void WhileAnotherWindowIsOverItNewsWaitsAndTheWordsStillChange() => Sta.Run(() =>
    {
        using Shown shown = new();
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        using (ModalOwner.Hold(shown.Window))
        {
            shown.Notice.Say(new("One."));
            shown.Notice.Say(new("Two."));
            Looks.Settle(shown.Window);
            Assert.Equal("Two.", shown.Line.Text.Text);
            Assert.Empty(heard);
        }
        Assert.Single(heard);   // once, and what stands there now
        using (ModalOwner.Hold(shown.Window)) { shown.Notice.Say(null); }
        Assert.Single(heard);   // what came and went is not said
        using (ModalOwner.Hold(shown.Window)) { }
        Assert.Single(heard);
    });

    [Fact]
    public void ALinkThatSaysItAllIsNamedByItsLabel()
    {
        Assert.Equal("Go, the thing", Go.Name);
        Assert.Equal("Open firewall settings", new NoticeLink("Open firewall settings", string.Empty).Name);
    }

    [Theory]
    [InlineData(100, 420)]
    [InlineData(100, 320)]
    [InlineData(225, 420)]
    public void EveryStepOfAnUpdateFitsAndItsPictureIsWrittenForTheGallery(int text, int width) => Sta.Run(() =>
    {
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        using IDisposable size = TextScale.Force(text);
        foreach (BrandMode mode in Modes)
        {
            foreach (UpdateStep step in Enum.GetValues<UpdateStep>().Where(s => s != UpdateStep.None))
            {
                using UpdateStandIn stand = new(UpdateNoticeTests.Source, "0.9.3", "0.9.4");
                using UpdateNotice notice = new(stand.Update, () => Task.FromResult(true));
                using Shown shown = new(mode, width, notice);
                stand.GoTo(step);
                Looks.Settle(shown.Window);
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(shown.Window, scale);
                    foreach (FrameworkElement part in new FrameworkElement[] { shown.Line.Text, shown.Line.First,
                        shown.Line.Second }.Where(p => p.IsVisible))
                    {
                        Rect at = part.TransformToAncestor(shown.Line).TransformBounds(new Rect(part.RenderSize));
                        Assert.True(at.Left >= -0.5
                            && at.Right <= shown.Line.ActualWidth + 0.5
                            && at.Top >= -0.5
                            && at.Bottom <= shown.Line.ActualHeight + 0.5,
                            $"{step} {mode} at {scale:0.#}, text {text}%: a part is at {at} in a line of {shown.Line.RenderSize}");
                        Assert.True(part.DesiredSize.Width <= part.RenderSize.Width + 0.5, $"{step} text {text}%: a part is cut");
                    }
                    foreach (Button link in new[] { shown.Line.First,
                        shown.Line.Second }.Where(l => l.IsVisible && IsBesideOneLine(l, shown.Line)))
                    {
                        // a link a pixel higher than the words is seen
                        Assert.Equal(Letters(shown.Line.Text, shown.Line), Letters(link, shown.Line), 0.1);
                    }
                    if (dir is null) { continue; }
                    Color back = ((SolidColorBrush)shown.Window.FindResource("Brand.Window")).Color;
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(Looks.Picture(shown.Window, scale, back)));
                    using FileStream file = File.Create(Path.Join(dir,
                        $"notice-{step}-{mode}-w{width}-text{text}-{scale * 100:0}.png".ToLowerInvariant()));
                    png.Save(file);
                }
            }
        }
    });
}
