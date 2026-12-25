// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The card with a connection's state, the bar of a limit, and the keys of the two ways.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class StatusPartsTests
{
    private static readonly StatusFacts s_full = new()
    {
        About = "Wi-Fi on 2.4 GHz, signal 31% (weak), link speed 72 Mbps down, 65 Mbps up",
        State = "Poor connection",
        Level = SummaryLevel.Problem,
        Figures = [new("To the router", "168 ms"), new("On to the internet", "189 ms"), new("Jitter", "31 ms"), new("Lost", "0%")],
        Advice = "Weak Wi-Fi. Move closer to the router, or use a cable.",
        Second = new("Data allowance", "70.1 of 100 GB"),
        SecondNote = "On pace for about 93 of 100 GB",
        Notice = "Another app was using the shortcut.",
    };

    [Theory]
    [InlineData(100, 280)]
    [InlineData(150, 420)]
    [InlineData(200, 560)]
    [InlineData(225, 560)]
    public void TheCardIsWholeInEverySetAndScale(int text, double wide) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            StatusCard card = new() { Facts = s_full, HorizontalAlignment = HorizontalAlignment.Left };
            using PartSheet sheet = new(card, mode, wide + 40);
            foreach (double scale in PartSheet.Scales)
            {
                _ = sheet.Draw($"status-text{text}", scale);
                Assert.Equal(wide, card.ActualWidth, 0.7);
                Assert.Empty(sheet.WeakWords("Brand.Card"));
                foreach (TextBlock words in PartSheet.Every(card).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0))
                {
                    Rect at = sheet.Place(words);
                    Assert.True(at.Left >= 15.5 && at.Right <= wide - 15.5 && at.Bottom <= card.ActualHeight - 11.5,
                        $"{mode}, {text}%, {scale}: '{words.Text}' at {at}");
                }
            }
        }
    });

    [Theory]
    [InlineData(SummaryLevel.Problem, "Brand.Problem")]
    [InlineData(SummaryLevel.Warning, "Brand.Warning")]
    public void TheFigureTheStateComesFromIsHeavierAndInTheStatesColour(SummaryLevel level, string colour) => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            StatusCard card = new()
            {
                Facts = s_full with { Level = level, Figures = [new("Jitter", "31 ms"), new("Lost", "15%") { IsCause = true }] },
            };
            using PartSheet sheet = new(card, mode, 320);
            _ = sheet.Draw($"status-cause-{level}", 1);
            Assert.Equal((FontWeights.Bold, FontWeights.Bold), (Of("Lost").FontWeight, Of("15%").FontWeight));
            Assert.Equal(sheet.Colour(colour), Ink("15%"));
            Assert.Equal((FontWeights.SemiBold, sheet.Colour("Brand.Text")), (Of("31 ms").FontWeight, Ink("31 ms")));
            Assert.Empty(sheet.WeakWords("Brand.Card"));

            TextBlock Of(string words) => PartSheet.Every(card).OfType<TextBlock>().Single(t => t.Text == words);
            Color Ink(string words) => ((SolidColorBrush)Of(words).Foreground).Color;
        }
    });

    [Fact]
    public void TheCardSaysItselfOnceInOrderAndHoldsNothingToPress() => Sta.Run(() =>
    {
        StatusCard card = new() { Facts = s_full };
        using PartSheet sheet = new(card, BrandMode.Light, 320);
        AutomationPeer heard = Assert.Single(Looks.ControlView(sheet.Window), p => p.GetName().Length > 0);
        Assert.Equal("Wi-Fi on 2.4 GHz, signal 31% (weak), link speed 72 Mbps down, 65 Mbps up. Poor connection. To the router 168 ms, On "
            + "to the internet 189 ms, Jitter 31 ms, Lost 0%. "
            + "Weak Wi-Fi. Move closer to the router, or use a cable. Data allowance 70.1 of 100 GB. On pace for about 93 of 100 GB. "
            + "Another app was using the shortcut", heard.GetName());
        Assert.Equal(AutomationControlType.ToolTip, heard.GetAutomationControlType());
        Assert.Empty(Looks.TabStops(sheet.Window));
        Assert.DoesNotContain(PartSheet.Every(card), e => e is ButtonBase or UIElement { Focusable: true });
    });

    [Fact]
    public void APictureStandsUnderTheFiguresAndIsNotReadOut() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            StatusCard card = new() { Facts = s_full, HorizontalAlignment = HorizontalAlignment.Left };
            using PartSheet sheet = new(card, mode, 320);
            double without = card.ActualHeight;
            string heard = UIElementAutomationPeer.CreatePeerForElement(card).GetName();

            Border picture = new() { Height = 20, Background = Brushes.Gray, Child = new TextBlock { Text = "A picture" } };
            card.Foot = picture;
            Looks.Settle(sheet.Window);
            _ = sheet.Draw("status-foot", 1);
            Assert.Equal(without + 28, card.ActualHeight, 0.7);   // the picture and the gap above it
            TextBlock figure = PartSheet.Every(card).OfType<TextBlock>().Single(t => t.Text == "0%");
            TextBlock advice = PartSheet.Every(card).OfType<TextBlock>().Single(t => t.Text == s_full.Advice);
            Assert.True(sheet.Place(picture).Top >= sheet.Place(figure).Bottom);
            Assert.True(sheet.Place(picture).Bottom <= sheet.Place(advice).Top);
            Assert.Equal(heard, UIElementAutomationPeer.CreatePeerForElement(card).GetName());
            _ = Assert.Single(Looks.ControlView(sheet.Window), p => p.GetName().Length > 0);

            card.Foot = null;
            Looks.Settle(sheet.Window);
            Assert.Equal(without, card.ActualHeight, 0.7);
        }
    });

    [Fact]
    public void WhatIsEmptyTakesNoRoomAndComesBack() => Sta.Run(() =>
    {
        StatusCard card = new() { Facts = new() { State = "Measuring…" } };
        using PartSheet sheet = new(card, BrandMode.Light, 320);
        double bare = card.ActualHeight;
        Assert.InRange(bare, 40, 60);   // one line of words, a gap and the edges
        Assert.Equal(["Measuring…"], PartSheet.Every(card).OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text));
        Assert.False(PartSheet.Inside<StateMark>(card).IsVisible);
        _ = sheet.Draw("status-bare", 1);

        card.Facts = s_full;
        Looks.Settle(sheet.Window);
        Assert.Equal(SummaryLevel.Problem, PartSheet.Inside<StateMark>(card).Level);
        Assert.True(PartSheet.Inside<StateMark>(card).IsVisible && card.ActualHeight > bare + 200);

        card.Facts = s_full with { Second = null, SecondNote = "" };
        Looks.Settle(sheet.Window);
        Assert.DoesNotContain(PartSheet.Every(card).OfType<Separator>(), s => s.IsVisible);
    });

    [Theory]
    [InlineData(0, LimitLevel.Within, "Brand.Accent")]
    [InlineData(79.9, LimitLevel.Within, "Brand.Accent")]
    [InlineData(80, LimitLevel.Nearly, "Brand.Warning")]
    [InlineData(99.9, LimitLevel.Nearly, "Brand.Warning")]
    [InlineData(100, LimitLevel.Reached, "Brand.Problem")]
    [InlineData(160, LimitLevel.Reached, "Brand.Problem")]
    public void TheBarOfALimitChangesItsColourAt80AndAt100(double percent, LimitLevel level, string colour) => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            LimitBar bar = new() { Value = percent, Margin = new Thickness(20) };
            using PartSheet sheet = new(bar, mode, 440);
            Border fill = PartSheet.Inside<Border>(bar, "AFill");
            Looks.Settle(sheet.Window);
            Looks.Pixels pixels = sheet.Draw($"limit-{percent:0}", 1);
            Assert.Equal(level, bar.Level);
            Assert.Equal(sheet.Colour(colour), ((SolidColorBrush)fill.Background).Color);
            Assert.True(Looks.Ratio(sheet.Colour(colour), sheet.Colour("Brand.Card")) >= 3,
                $"{mode}: {colour} does not stand out from the track");
            if (percent >= 100) { Assert.Equal(sheet.Colour(colour), pixels.At(410, 24)); }
            IRangeValueProvider heard = (IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(bar)
                .GetPattern(PatternInterface.RangeValue);
            Assert.Equal((Math.Min(percent, 100), 100, true), (heard.Value, heard.Maximum, heard.IsReadOnly));
            Assert.Empty(Looks.TabStops(sheet.Window));
        }
    });

    [Fact]
    public void TheKeysDifferByColourAndInHighContrastByShape() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
            SeriesKey down = new() { HorizontalAlignment = HorizontalAlignment.Left },
                up = new() { Up = true, HorizontalAlignment = HorizontalAlignment.Left };
            using PartSheet sheet = new(new StackPanel { Children = { down, up } }, mode, 100);
            using IDisposable still = Contrast.Force(mode == BrandMode.HighContrast);   // the sheet draws each set as itself
            up.InvalidateVisual();
            Looks.Pixels pixels = sheet.Draw("keys", 1);
            Rect a = sheet.Place(down), b = sheet.Place(up);
            Assert.Equal((new Size(14, 3), new Size(14, 3)), (a.Size, b.Size));
            Color Middle(Rect at, double x) => pixels.At((int)(at.Left + x), (int)(at.Top + 1));
            Assert.Equal((sheet.Colour("Brand.ChartUse"), sheet.Colour("Brand.ChartSecond")), (Middle(a, 7), Middle(b, 3)));
            Assert.Equal(sheet.Colour(mode == BrandMode.HighContrast ? "Brand.Window" : "Brand.ChartSecond"), Middle(b, 7));   // dashed
        }
    });
}
