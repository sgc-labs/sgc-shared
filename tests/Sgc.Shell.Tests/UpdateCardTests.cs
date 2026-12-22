// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests;

/// <summary>The update's card: what each step says and offers, that only a press starts anything, where the keyboard goes, what a screen reader hears, and its pictures.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class UpdateCardTests
{
    private const string Name = "Example App";
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];
    private static readonly ReleaseSource Source = new("example", "Example", "example-v", "ExampleSetup-", "Example", Name);

    /// <summary>Every step, with what it says and its buttons: the quiet one, then the one the state asks for.</summary>
    public static TheoryData<UpdateStep, string, string?, string?, string> Steps => new()
    {
        { UpdateStep.Found, "Example App 0.9.4 is out (59\u00A0MB).", "Later", "Update", "Downloads from GitHub, then Windows asks for permission." },
        { UpdateStep.PageOnly, "Example App 0.9.4 is out.", "Later", "Open the download page", "Opens in your browser." },
        { UpdateStep.Downloading, "Downloading Example App 0.9.4…", "Cancel", null, "" },
        { UpdateStep.Ready, "Example App 0.9.4 is ready to install.", "Later", "Install", "" },
        { UpdateStep.SetupStarting, "Opening the setup…", null, null, "" },
        { UpdateStep.SetupOpen, "The setup window is open.", null, null, "" },
        { UpdateStep.Stopped, "The download stopped.", "Later", "Try again", "" },
        { UpdateStep.FailedCheck, "The download failed a check. Nothing was installed.", "Later", "Try again", "" },
        { UpdateStep.NoSpace, "Not enough space on this PC.", "Later", "Try again", "" },
        { UpdateStep.NotStarted, "The update could not start.", "Later", "Open the download page", "Opens in your browser." },
    };

    private sealed class Shown : IDisposable
    {
        public UpdateStandIn Stand { get; } = new(Source, "0.9.3", "0.9.4");
        public ManualClock Clock { get; } = new();
        public UpdateCard Card { get; }
        public Button Footer { get; } = new() { Content = "Pause sharing" };
        public Window Window { get; }
        public int Pages { get; private set; }

        public Shown(BrandMode mode = BrandMode.Light, double width = 440)
        {
            Card = new UpdateCard { Clock = Clock };
            Card.KeyboardLeft += (_, _) => FocusManager.SetFocusedElement(FocusManager.GetFocusScope(Footer), Footer);
            Card.Changed += (_, _) => Dress();
            Footer.Margin = new Thickness(0, 16, 0, 0);
            Footer.HorizontalAlignment = HorizontalAlignment.Right;
            Dress();
            StackPanel root = new() { Margin = new Thickness(24), Width = width };
            _ = root.Children.Add(Card);
            _ = root.Children.Add(Footer);
            Window = new Window { Content = root, SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, ShowInTaskbar = false };
            BrandTheme.Use(Window, mode);
            Window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
            Card.Follow(Stand.Update, Name, () => Pages++);
            Looks.ShowOutOfSight(Window);
        }

        private void Dress() => ActionButton.Dress(Footer, removes: false, givesWay: Card.Leads);

        /// <summary>Presses a button as a person does once the card has stood still.</summary>
        public void Press(Button button)
        {
            Clock.Advance(UpdateCard.SettleTime);
            PressNow(button);
        }

        public static void PressNow(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        public void Dispose()
        {
            Card.LetGo();
            Window.Close();
            Stand.Dispose();
        }
    }

    private static string? Label(Button button) => button.Visibility == Visibility.Visible ? (string)button.Content : null;

    [Theory]
    [MemberData(nameof(Steps))]
    public void EachStepSaysItsSentenceAndOffersItsButtons(UpdateStep step, string says, string? quiet, string? main, string help) => Sta.Run(() =>
    {
        using Shown shown = new();
        Assert.Equal(Visibility.Collapsed, shown.Card.Visibility);   // nothing to say yet
        shown.Stand.GoTo(step);
        Assert.Equal(Visibility.Visible, shown.Card.Visibility);
        Assert.Equal(says, shown.Card.Text.Text);
        Assert.Equal(quiet, Label(shown.Card.Quiet));
        Assert.Equal(main, Label(shown.Card.Main));
        Assert.Equal(help, AutomationProperties.GetHelpText(shown.Card.Main));
        Assert.Null(shown.Card.Main.ContentTemplate);   // no shield: the app itself asks for nothing
        Assert.Equal(step == UpdateStep.Downloading, shown.Card.Bar.Visibility == Visibility.Visible);

        // one main button in the window, whichever step it is
        Assert.Equal(main is not null, shown.Card.Leads);
        object filled = shown.Window.FindResource(ActionButton.MainStyleKey);
        Assert.Equal(main is null, ReferenceEquals(shown.Footer.Style, filled));
    });

    [Fact]
    public void EveryStepHasARowAbove() =>
        Assert.Equal(Enum.GetValues<UpdateStep>().Where(s => s != UpdateStep.None).Order(), Steps.Select(row => (UpdateStep)((object?[])row)[0]!).Order());

    [Fact]
    public void NothingIsDownloadedOrStartedUntilTheButtonIsPressed() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(UpdateStep.Found);
        Assert.Equal(0, shown.Stand.Downloads);
        shown.Press(shown.Card.Main);
        Assert.Equal(1, shown.Stand.Downloads);
        shown.Stand.Come(40);
        Assert.Equal(0.4, shown.Card.Bar.Value, 3);
        shown.Stand.End(UpdateStep.Ready);
        Assert.Empty(shown.Stand.Started);   // the window was not in front: it waits for the person
        shown.Press(shown.Card.Main);
        Assert.True(Sta.Until(() => shown.Stand.Update.Step == UpdateStep.SetupOpen));
        Assert.Equal("ExampleSetup-0.9.4.exe", Path.GetFileName(Assert.Single(shown.Stand.Started)));
        Assert.Equal(0, shown.Pages);
    });

    [Fact]
    public void ADoubleClickOnUpdateDoesNotCancelWhatItStarted() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(UpdateStep.Found);
        shown.Press(shown.Card.Main);
        Shown.PressNow(shown.Card.Quiet);   // Cancel has just come where Update was
        Assert.Equal(UpdateStep.Downloading, shown.Stand.Update.Step);
        shown.Press(shown.Card.Quiet);
        Assert.True(Sta.Until(() => shown.Stand.Update.Step == UpdateStep.Found));
        Assert.Equal("Update", Label(shown.Card.Main));
    });

    [Fact]
    public void APressCountsAgainThoughTheClockOnTheWallIsSetBack() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(UpdateStep.Found);
        shown.Clock.SetWall(TimeSpan.FromHours(-1));
        shown.Press(shown.Card.Main);
        Assert.Equal(1, shown.Stand.Downloads);
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void AKeyHeldDownPressesNothingMore(Key key) => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(UpdateStep.Found);
        using HwndSource source = new(new HwndSourceParameters("keys") { WindowStyle = 0 });   // a key press must name a window; this one is never seen
        Assert.False(Down(repeat: false).Handled);
        Assert.True(Down(repeat: true).Handled);

        KeyEventArgs Down(bool repeat)
        {
            KeyEventArgs e = new(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            if (repeat) { typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, [true]); }
            Assert.Equal(repeat, e.IsRepeat);
            shown.Card.Main.RaiseEvent(e);
            return e;
        }
    });

    [Theory]
    [InlineData(UpdateStep.Stopped)]
    [InlineData(UpdateStep.FailedCheck)]
    [InlineData(UpdateStep.NoSpace)]
    public void TryAgainDownloadsAgain(UpdateStep step) => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(step);
        shown.Press(shown.Card.Main);
        Assert.True(Sta.Until(() => shown.Stand.Downloads == 2));
        Assert.Equal(0, shown.Card.Bar.Value);
    });

    [Theory]
    [InlineData(UpdateStep.PageOnly)]
    [InlineData(UpdateStep.NotStarted)]
    public void TheDownloadPageIsOpenedAndNothingIsDownloadedFromItsButton(UpdateStep step) => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(step);
        int before = shown.Stand.Downloads;
        shown.Press(shown.Card.Main);
        Assert.Equal(1, shown.Pages);
        Assert.Equal(before, shown.Stand.Downloads);
    });

    [Fact]
    public void LaterPutsTheCardAwayUntilANewerVersionStill() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(UpdateStep.Found);
        shown.Press(shown.Card.Quiet);
        Assert.Equal(Visibility.Collapsed, shown.Card.Visibility);
        Assert.False(shown.Card.Leads);
        _ = shown.Stand.Check();
        Assert.Equal(Visibility.Collapsed, shown.Card.Visibility);
        shown.Stand.Newest = "0.9.5";
        _ = shown.Stand.Check();
        Assert.Equal(Visibility.Visible, shown.Card.Visibility);
    });

    [Fact]
    public void SayingNoToWindowsBringsUpdateBack() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(UpdateStep.SetupOpen);
        shown.Stand.EndSetup();
        Assert.Equal("Update", Label(shown.Card.Main));
    });

    [Fact]
    public void TheKeyboardStaysInTheCardAndGoesToTheWindowWhenTheCardHasNoButton() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Stand.GoTo(UpdateStep.Found);
        Assert.NotSame(shown.Card.Main, Looks.Focused(shown.Window));   // it takes the keyboard from nobody
        FocusManager.SetFocusedElement(shown.Window, shown.Card.Main);
        shown.Press(shown.Card.Main);
        Assert.Same(shown.Card.Quiet, Looks.Focused(shown.Window));
        shown.Stand.End(UpdateStep.Ready);
        Assert.Same(shown.Card.Main, Looks.Focused(shown.Window));
        shown.Press(shown.Card.Main);
        Assert.True(Sta.Until(() => shown.Stand.Update.Step == UpdateStep.SetupOpen));
        Assert.Same(shown.Footer, Looks.Focused(shown.Window));
        shown.Stand.EndSetup();
        Assert.Same(shown.Footer, Looks.Focused(shown.Window));   // and it is not taken back
    });

    [Fact]
    public void AScreenReaderHearsEachStepOnceAndNoPercentages() => Sta.Run(() =>
    {
        using Shown shown = new();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            shown.Stand.GoTo(UpdateStep.Downloading);
            Assert.Equal(2, heard.Count);   // it is out; it is downloading
            shown.Stand.Come(60);
            shown.Stand.Come(90);
            Assert.Equal(2, heard.Count);
        }
        Assert.All(heard, e => Assert.Same(shown.Card.Text, e));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(shown.Card.Text));
        List<AutomationPeer> view = Looks.ControlView(shown.Window);
        Assert.Contains(view, p => p.GetAutomationControlType() == AutomationControlType.ProgressBar && p.GetName() == "Download");
        Assert.Contains(view, p => p.GetName() == "Cancel");
    });

    [Fact]
    public void ALetGoCardShowsNothingMore() => Sta.Run(() =>
    {
        using Shown shown = new();
        shown.Card.LetGo();
        shown.Stand.GoTo(UpdateStep.Found);
        Assert.Equal(Visibility.Collapsed, shown.Card.Visibility);
    });

    [Theory]
    [InlineData(0, "1")]
    [InlineData(1, "1")]
    [InlineData(61_513_012, "59")]
    [InlineData(1_572_863, "1")]
    [InlineData(1_572_864, "2")]
    [InlineData(200L << 20, "200")]
    public void ASizeIsInTheUnitsFileExplorerUses(long bytes, string says) => Assert.Equal(says, UpdateCard.Megabytes(bytes));

    [Theory]
    [InlineData(100, 440)]
    [InlineData(100, 300)]
    [InlineData(225, 440)]
    public void EveryStepFitsItsWindowAndItsPictureIsWrittenForTheGallery(int text, int width) => Sta.Run(() =>
    {
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;   // set it to look at the pictures: nothing is written otherwise
        using IDisposable size = TextScale.Force(text);
        foreach (BrandMode mode in Modes)
        {
            foreach (UpdateStep step in Enum.GetValues<UpdateStep>().Where(s => s != UpdateStep.None))
            {
                using Shown shown = new(mode, width);
                shown.Stand.GoTo(step);
                Looks.Settle(shown.Window);
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(shown.Window, scale);
                    foreach (FrameworkElement part in new FrameworkElement[] { shown.Card.Text, shown.Card.Quiet, shown.Card.Main, shown.Card.Bar }.Where(p => p.IsVisible))
                    {
                        Rect at = part.TransformToAncestor(shown.Card).TransformBounds(new Rect(part.RenderSize));
                        Assert.True(at.Left >= 16 && at.Right <= shown.Card.ActualWidth - 16 && at.Top >= 12 && at.Bottom <= shown.Card.ActualHeight - 12,
                            $"{step} {mode} at {scale:0.#}, text {text}%: a part is at {at} in a card of {shown.Card.RenderSize}");
                        Assert.True(part.DesiredSize.Width <= part.RenderSize.Width + part.Margin.Left + part.Margin.Right + 0.5, $"{step} text {text}%: a part is cut");
                    }
                    if (dir is null) { continue; }
                    Color back = ((SolidColorBrush)shown.Window.FindResource("Brand.Window")).Color;
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(Looks.Picture(shown.Window, scale, back)));
                    using FileStream file = File.Create(Path.Combine(dir, $"update-card-{step}-{mode}-w{width}-text{text}-{scale * 100:0}.png".ToLowerInvariant()));
                    png.Save(file);
                }
            }
        }
    });
}
