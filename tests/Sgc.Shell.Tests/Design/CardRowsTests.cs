// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>A card's rows, the switch at the end of one, and a card that opens.</summary>
[Trait("Tier", "Window")]
public sealed class CardRowsTests
{
    [Fact]
    public void AHiddenRowTakesItsLineWithIt() => Sta.Run(() =>
    {
        Border[] rows = [.. Enumerable.Range(0, 3).Select(static _ => new Border { Height = 40 })];
        CardRows card = new() { Line = Brushes.Red };
        foreach (Border row in rows) { _ = card.Children.Add(row); }
        double line = Math.Floor(VisualTreeHelper.GetDpi(card).DpiScaleY) / VisualTreeHelper.GetDpi(card).DpiScaleY;
        Is(120 + (2 * line), [40, 80 + line]);
        rows[0].Visibility = Visibility.Collapsed;
        Is(80 + line, [40]);
        rows[1].Visibility = rows[2].Visibility = Visibility.Collapsed;
        Is(0, []);

        void Is(double height, double[] at)
        {
            (double now, double[] lines) = Laid(card);
            Assert.Equal(height, now, 0.01);
            Assert.Equal(at, lines, static (a, b) => Math.Abs(a - b) < 0.01);
        }
    });

    // How high it is, and where its lines are.
    private static (double Height, double[] Lines) Laid(CardRows card)
    {
        card.Measure(new Size(300, double.PositiveInfinity));
        card.Arrange(new Rect(0, 0, 300, card.DesiredSize.Height));
        DrawingVisual lines = (DrawingVisual)VisualTreeHelper.GetChild(card, VisualTreeHelper.GetChildrenCount(card) - 1);
        return (card.DesiredSize.Height, [.. (lines.Drawing?.Children ?? []).Select(static line => line.Bounds.Top)]);
    }

    [Theory]
    [InlineData("Brand.Style.Switch", false)]
    [InlineData("Brand.Style.Switch.AtEnd", true)]
    public void ASwitchStandsAtTheStartOrTheEndOfItsRow(string style, bool atEnd) => Sta.Run(() =>
    {
        CheckBox box = new() { Content = "Limit speed", Width = 300 };
        box.SetResourceReference(FrameworkElement.StyleProperty, style);
        _ = BrandHost.Host(BrandMode.Light, 300, box);
        FrameworkElement track = (FrameworkElement)box.Template.FindName("ASwitch", box);
        double left = track.TranslatePoint(default, box).X;
        Assert.Equal(atEnd ? 300 - 44 : 0, left, 0.5);
    });

    [Fact]
    public void AScreenReaderTurningASwitchClicksIt() => Sta.Run(() =>
    {
        Switch box = new();
        int clicks = 0;
        box.Click += (_, _) => clicks++;
        IToggleProvider said = (IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(box).GetPattern(PatternInterface.Toggle);
        said.Toggle();
        Assert.Equal((true, 1, ToggleState.On), (box.IsChecked, clicks, said.ToggleState));
        box.Press();
        Assert.Equal((false, 2, ToggleState.Off), (box.IsChecked, clicks, said.ToggleState));
        box.IsEnabled = false;
        box.Press();
        Assert.Throws<ElementNotEnabledException>(said.Toggle);
        Assert.Equal(2, clicks);
    });

    [Fact]
    public void ACardThatOpensHasItsWholeFirstRowToPress() => Sta.Run(() =>
    {
        Disclosure card = new() { Header = "Advanced", Width = 300, Content = new Border { Height = 80 } };
        card.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure.Card");
        _ = BrandHost.Host(BrandMode.Light, 300, card);
        ToggleButton header = (ToggleButton)card.Template.FindName("AHeader", card);
        Assert.Equal((300, 48, 48), (header.ActualWidth, header.ActualHeight, card.ActualHeight));
        AutomationProperties.SetHelpText(card, "1 to 19 letters");
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(header);
        Assert.Equal(("Advanced", "1 to 19 letters"), (peer.GetName(), peer.GetHelpText()));
        header.IsChecked = true;
        card.UpdateLayout();
        Assert.True(card.IsExpanded);
        Assert.Equal(48 + 1 + 80, card.ActualHeight, 0.5);
    });
}
