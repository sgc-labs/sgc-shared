// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Sgc.Shell.Design;
using Path = System.IO.Path;
using static Sgc.Shell.Tests.Design.ChoiceButtons;

namespace Sgc.Shell.Tests.Design;

/// <summary>The choice button's looks: its width, its arrow, its tooltip, where its menu stands, and its pictures.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class ChoiceButtonLookTests
{
    /// <summary>What is drawn, the parts of a template and a row's words included: <see cref="Looks.Walk"/> does not go into
    /// those.</summary>
    private static IEnumerable<DependencyObject> Drawn(DependencyObject root) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => VisualTreeHelper.GetChild(root, i))
            .SelectMany(Drawn)
            .Prepend(root);

    [Fact]
    public void WordsThatAreCutAreWholeInATooltipWhichAScreenReaderDoesNotReadAsWell() => Sta.Run(() =>
    {
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            ChoiceButton button = Unit(Long);
            Window window = Open(button);
            try
            {
                AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(button);
                Assert.Equal(Long, button.ToolTip);
                Assert.True(ToolTipService.GetShowsToolTipOnKeyboardFocus(button));
                Assert.Equal("", peer.GetHelpText());
                AutomationProperties.SetHelpText(button, "Help");
                Assert.Equal("Help", peer.GetHelpText());
                AutomationProperties.SetHelpText(button, "");
                foreach (string fits in Units)
                {
                    button.Words = fits;
                    Looks.Settle(window);
                    Assert.Null(button.ToolTip);
                }
                button.Words = Long;
                Assert.Equal(Long, button.ToolTip);
                button.Words = "MB/s";

                button.ToolTip = "The app's own";
                button.Words = Long;
                Looks.Settle(window);
                Assert.Equal(("The app's own", "The app's own"), (button.ToolTip, peer.GetHelpText()));
            }
            finally { window.Close(); }
        }
    });

    [Fact]
    public void TheTooltipIsRightAtTheBiggestTextSizeAndWhileTheButtonIsOff() => Sta.Run(() =>
    {
        // cut at both sizes, and narrower than the big button if it were measured in the small text
        const string Cut = "Intel(R) Wi-Fi 6E AX211 160MHz";
        ChoiceButton button = Unit(Cut);
        Window window = Open(button);
        try
        {
            Assert.Equal(Cut, button.ToolTip);
            using IDisposable text = TextScale.Force(225);
            Looks.Settle(window);
            Assert.Equal(Cut, button.ToolTip);
            button.Words = "MB/s";
            Looks.Settle(window);
            Assert.Null(button.ToolTip);
            button.IsEnabled = false;
            button.Words = Cut;
            Assert.Equal((Cut, true), (button.ToolTip, ToolTipService.GetShowOnDisabled(button)));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ATooltipTheAppSetsWhileTheButtonsOwnIsThereStaysAndSoDoesABinding() => Sta.Run(() =>
    {
        ChoiceButton button = Unit(Long);
        Window window = Open(button);
        try
        {
            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(button);
            Assert.Equal(Long, button.ToolTip);
            button.ToolTip = "The app's own";
            Assert.Equal("The app's own", peer.GetHelpText());
            foreach (string words in (string[])["MB/s", Long + " (2)"])
            {
                button.Words = words;
                Looks.Settle(window);
                Assert.Equal("The app's own", button.ToolTip);
            }

            TextBlock source = new();
            _ = button.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(FrameworkElement.Tag)) { Source = source });
            foreach (string words in (string[])["MB/s", Long])
            {
                button.Words = words;
                Looks.Settle(window);
                Assert.Null(button.ToolTip);
            }
            source.Tag = "From the binding";
            Assert.Equal(("From the binding", "From the binding"), (button.ToolTip, peer.GetHelpText()));
        }
        finally { window.Close(); }
    });

    [Fact]
    public void TheMenusPlaceIsRightAtAnotherScaleThanThisPcs() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button);
        try
        {
            foreach (double scale in (double[])[1, 1.25, 1.5, 2])
            {
                Size target = new(button.ActualWidth * scale, button.ActualHeight * scale), popup = new(300 * scale, 200 * scale);
                Point[] places = [.. MenuOf(button).CustomPopupPlacementCallback(popup, target, default).Select(place => place.Point)];
                // the card is the popup less the room for its shadow: 12 at the sides, 8 over it, 16 under it
                Assert.All(places, place => Assert.Equal(target.Width, place.X + popup.Width - (12 * scale), 6));
                Assert.Equal(target.Height, places[0].Y + (8 * scale), 6);
                Assert.Equal(0, places[1].Y + popup.Height - (16 * scale), 6);
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public void TheMenuStandsUnderTheButtonRightEdgeOnRightEdgeNoNarrowerThanItAndAboveItAtTheBottomOfTheScreen() => Sta.Run(() =>
    {
        Rect area = SystemParameters.WorkArea;
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            foreach (bool low in (bool[])[false, true])
            {
                foreach (string first in (string[])["Automatic", Long])
                {
                    ChoiceButton button = Unit();
                    button.Choices = () => [new(first, false, static () => { }), new("Mbps", true, static () => { })];
                    Window window = Open(button, at: new Point(area.Left + 700, low ? area.Bottom - 120 : area.Top + 40));
                    try
                    {
                        Opener(button).Expand();
                        Looks.Settle(window);
                        Border card = (Border)MenuOf(button).Template.FindName("AShadow", MenuOf(button));
                        Point start = button.PointToScreen(new Point(0, 0)),
                            end = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
                        Point cardStart = card.PointToScreen(new Point(0, 0)),
                            cardEnd = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
                        Assert.Equal(end.X, cardEnd.X, 1.01);
                        Assert.True(cardStart.X <= start.X + 1.01,
                            $"{percent}%: the menu starts at {cardStart.X}, the button at {start.X}");
                        Assert.Equal(low ? start.Y : end.Y, low ? cardEnd.Y : cardStart.Y, 1.01);
                        TextBlock words = Drawn(Rows(button)[0]).OfType<TextBlock>().First(each => each.ActualWidth > 0);
                        words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Assert.True(words.ActualWidth >= words.DesiredSize.Width - words.Margin.Left - words.Margin.Right - 0.5,
                            $"{percent}%: '{first}' is cut");
                    }
                    finally { window.Close(); }
                }
            }
        }
    });

    [Fact]
    public void AMenuWiderThanItsButtonStaysOnTheScreenAtTheLeftEdge() => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(225);
        ChoiceButton button = Unit();
        button.Choices = () => [new(Long, false, static () => { })];
        Window window = Open(button, at: SystemParameters.WorkArea.TopLeft);
        try
        {
            Opener(button).Expand();
            Looks.Settle(window);
            Border card = (Border)MenuOf(button).Template.FindName("AShadow", MenuOf(button));
            Assert.True(card.ActualWidth > button.ActualWidth + 24, "the menu is not wide enough to prove it");
            Assert.True(card.PointToScreen(new Point(0, 0)).X >= window.PointToScreen(new Point(0, 0)).X - 1.01,
                "the menu starts off the screen");
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ItIsAsWideWhateverIsChosenAndGrowsWithTheText() => Sta.Run(() =>
    {
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            StackPanel column = new() { HorizontalAlignment = HorizontalAlignment.Left };
            ChoiceButton small = Unit("Mbps"), large = Unit(Long);
            _ = column.Children.Add(small);
            _ = column.Children.Add(large);
            Window window = Open(column);
            try
            {
                // the buttons themselves fill their column
                Assert.Equal(((DockPanel)small.Content).ActualWidth, ((DockPanel)large.Content).ActualWidth);
                Assert.Equal((148.0 * percent / 100) + 40,
                    ((DockPanel)small.Content).ActualWidth + small.Padding.Left + small.Padding.Right, 1.0);
                Shape chevron = Assert.Single(Tree.Descendants<Shape>((DockPanel)large.Content));
                TextBlock words = ((DockPanel)large.Content).Children.OfType<TextBlock>().Single();
                double Right(FrameworkElement part, double to) => part.TransformToAncestor(large).Transform(new Point(to, 0)).X;
                Assert.True(Right(words, words.ActualWidth) < Right(chevron, 0), $"{percent}%: the words run into the arrow");
                Assert.True(Right(chevron, chevron.ActualWidth) <= large.ActualWidth, $"{percent}%: the arrow is cut off");
            }
            finally { window.Close(); }
        }
    });

    [Fact]
    public void InACardsRowItIsAsWideAsItsWordsUpToTheUsualWidth() => Sta.Run(() =>
    {
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            StackPanel column = new() { HorizontalAlignment = HorizontalAlignment.Left };
            ChoiceButton small = Unit("Mbps"), large = Unit(Long);
            foreach (ChoiceButton button in (ChoiceButton[])[small, large])
            {
                button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ChoiceButton.InRow");
                button.HorizontalAlignment = HorizontalAlignment.Right;
                _ = column.Children.Add(button);
            }
            Window window = Open(column);
            try
            {
                Assert.InRange(small.ActualWidth, 55 * percent / 100.0, 90 * percent / 100.0);
                Assert.InRange(((DockPanel)large.Content).ActualWidth, 138 * percent / 100.0, 148 * percent / 100.0);   // cut at a letter
                Assert.Equal((null, Long), (small.ToolTip, large.ToolTip));
                small.Words = Long;
                window.UpdateLayout();
                Assert.Equal((large.ActualWidth, Long), (small.ActualWidth, small.ToolTip));
            }
            finally { window.Close(); }
        }
    });

    [Fact]
    public void ItsArrowIsTheColourOfItsWordsInEverySetAndItsPictures() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (int percent in (int[])[100, 225])
        {
            using IDisposable text = TextScale.Force(percent);
            foreach (BrandMode mode in Modes)
            {
                ChoiceButton open = Unit(), wide = Unit(Long), off = Unit();
                open.Choices = () => [new("Automatic", false, static () => { }), new("Mbps", true, static () => { }),
                    new(Long, false, static () => { })];
                off.IsEnabled = false;
                StackPanel column = new() { HorizontalAlignment = HorizontalAlignment.Left };
                foreach (ChoiceButton each in new[] { open, wide, off })
                {
                    each.Margin = new Thickness(0, 0, 0, 12);
                    _ = column.Children.Add(each);
                }
                Window window = Open(column, mode, new Point(200, 100));
                try
                {
                    Color Of(string token) => ((SolidColorBrush)window.FindResource("Brand." + token)).Color;
                    foreach (ChoiceButton each in new[] { open, wide, off })
                    {
                        DockPanel content = (DockPanel)each.Content;
                        Color words = ((SolidColorBrush)content.Children.OfType<TextBlock>().Single().Foreground).Color;
                        Assert.Equal(words, ((SolidColorBrush)Assert.Single(Tree.Descendants<Shape>(content)).Stroke).Color);
                        if (each == off) { Assert.Equal(Of("TextDisabled"), words); }
                    }
                    Opener(open).Expand();
                    Looks.Settle(window);
                    if (dir is null) { continue; }
                    foreach (double scale in Scales)
                    {
                        string name = $"{mode.ToString().ToLowerInvariant()}-{scale * 100:0}{(percent > 100 ? "-text" + percent : "")}.png";
                        Save(Looks.Picture(window, scale, Of("Card")), dir, "choice-" + name);
                        Save(MenuPicture(window, MenuOf(open), scale, Of("Card")), dir, "choice-menu-" + name);
                    }
                }
                finally { window.Close(); }
            }
        }
    });

    /// <summary>The open menu, laid out for a scale: it is in a window of its own, which the window's picture does not show.</summary>
    private static RenderTargetBitmap MenuPicture(Window window, ContextMenu menu, double scale, Color back)
    {
        Visual root = PresentationSource.FromVisual(menu)!.RootVisual;
        VisualTreeHelper.SetRootDpi(root, new DpiScale(scale, scale));
        foreach (UIElement each in Drawn(root).OfType<UIElement>())
        {
            each.InvalidateMeasure();
            each.InvalidateArrange();
            each.InvalidateVisual();
        }
        ((UIElement)root).UpdateLayout();
        window.UpdateLayout();
        RenderTargetBitmap bitmap = new((int)Math.Ceiling(menu.ActualWidth * scale), (int)Math.Ceiling(menu.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        DrawingVisual page = new();
        using (DrawingContext draw = page.RenderOpen())
        {
            draw.DrawRectangle(new SolidColorBrush(back), null, new Rect(0, 0, menu.ActualWidth, menu.ActualHeight));
        }
        bitmap.Render(page);
        bitmap.Render(menu);
        return bitmap;
    }

    private static void Save(BitmapSource picture, string dir, string name)
    {
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(Path.Join(dir, name));
        png.Save(file);
    }
}
