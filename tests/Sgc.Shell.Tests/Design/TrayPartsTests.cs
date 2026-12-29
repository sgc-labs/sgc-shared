// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>What the tray icon shows: the state as the menu's first row, which cannot be chosen,
/// and the card while the pointer rests on the icon.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class TrayPartsTests
{
    private static readonly TrayFigure[] s_today = [new("Connections", "8"), new("Passed on", "1.2 GB")];

    private static TrayCard Card(SummaryLevel level = SummaryLevel.Good) =>
        new() { AppName = "Name of the app", Level = level, State = "Helping 3 people now", Figures = s_today };

    /// <summary>Opens a menu with the state row over a small window, tries it, and closes both.</summary>
    private static void InAMenu(BrandMode mode, TrayState state, Action<ContextMenu, MenuItem, MenuItem> test)
    {
        Border page = new() { Width = 40, Height = 40 };
        using PartSheet sheet = new(page, mode, 200);
        ContextMenu menu = new() { PlacementTarget = page, Placement = PlacementMode.Center };
        menu.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ContextMenu");
        MenuItem open = new() { Header = "Open", FontWeight = FontWeights.SemiBold }, close = new() { Header = "Close" };
        Separator line = new();
        line.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuSeparator");
        foreach (MenuItem item in new[] { open, close })
        {
            item.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        }
        _ = menu.Items.Add(state);
        _ = menu.Items.Add(line);
        _ = menu.Items.Add(open);
        _ = menu.Items.Add(close);
        page.ContextMenu = menu;
        menu.IsOpen = true;
        try
        {
            Looks.Settle(sheet.Window);
            menu.UpdateLayout();
            test(menu, open, close);
        }
        finally { menu.IsOpen = false; }
    }

    /// <summary>What a screen reader finds in the menu: its rows.
    /// The scroll area round them is part of the menu's look, so it is passed over.</summary>
    private static IEnumerable<AutomationPeer> Rows(AutomationPeer menu) =>
        (menu.GetChildren() ?? []).SelectMany(p => p.IsControlElement() ? [p] : Rows(p));

    [Fact]
    public void TheStateRowIsTextInTheMenuAndCannotBeChosen() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            TrayState state = new() { Level = SummaryLevel.Warning, Words = "This PC is offline" };
            InAMenu(mode, state, (menu, open, close) =>
            {
                AutomationPeer heard = Assert.Single(Rows(UIElementAutomationPeer.CreatePeerForElement(menu)),
                    p => p.GetName() == "This PC is offline");
                Assert.Equal(AutomationControlType.Text, heard.GetAutomationControlType());
                Assert.True(heard.IsControlElement() && heard.IsContentElement() && heard.IsEnabled());
                Assert.False(heard.IsKeyboardFocusable());
                Assert.Null(heard.GetChildren());
                Assert.False(state.Focusable);
                Assert.NotSame(state, open.PredictFocus(FocusNavigationDirection.Up));
                Assert.NotSame(state, close.PredictFocus(FocusNavigationDirection.Down));

                // drawn as words with a shape, not as a separator's line, and in the words' full colour
                TextBlock words = PartSheet.Every(state).OfType<TextBlock>().Single(t => t.Text == state.Words);
                Assert.True(words.IsVisible && words.ActualWidth > 40 && state.ActualHeight >= 28,
                    $"{mode}: {words.RenderSize} in {state.RenderSize}");
                Assert.True(words.ActualWidth >= words.DesiredSize.Width - 0.5);
                // the menu's own card: ContextMenu.Background is not drawn
                Border card = PartSheet.Every(menu).OfType<Border>().First(b => b.BorderThickness.Top > 0);
                Color ink = ((SolidColorBrush)words.Foreground).Color, plate = ((SolidColorBrush)card.Background).Color;
                Assert.True(Looks.Ratio(ink, plate) >= 4.5, $"{mode}: {Looks.Ratio(ink, plate):0.0} to 1");
                Assert.Equal(1, state.Opacity);

                // the words begin where the menu's other words begin
                TextBlock other = PartSheet.Every(open).OfType<TextBlock>().First(t => t.IsVisible && t.Text.Length > 0);
                StateMark shape = PartSheet.Inside<StateMark>(state);
                double at = shape.TranslatePoint(default, menu).X, there = other.TranslatePoint(default, menu).X;
                Assert.Equal(there, at, 1.0);
                PartSheet.Keep(menu, $"menu-{mode.ToString().ToLowerInvariant()}");
            });
        }
    });

    /// <summary>The arrow keys pass the row by, so the menu's name says it.</summary>
    [Theory]
    [InlineData("", "App, This PC is offline")]
    [InlineData("Turn on Wi-Fi in Windows Settings to go on.", "App, This PC is offline. Turn on Wi-Fi in Windows Settings to go on.")]
    public void TheMenusNameSaysTheStateAndWhatToDo(string advice, string name) => Sta.Run(() =>
    {
        ContextMenu menu = new();
        AutomationProperties.SetName(menu, "App");
        TrayState state = new() { Level = SummaryLevel.Problem, Words = "This PC is offline", Advice = advice };
        state.Head(menu);
        Assert.Same(state, menu.Items[0]);
        Assert.Equal(name, AutomationProperties.GetName(menu));
        foreach (BrandMode mode in PartSheet.Modes)
        {
            TrayState row = new() { Level = SummaryLevel.Problem, Words = "This PC is offline", Advice = advice };
            InAMenu(mode, row, (opened, _, _) =>
            {
                TextBlock under = PartSheet.Every(row).OfType<TextBlock>().Single(t => t.Name == "AAdvice");
                Assert.Equal(advice.Length > 0, under.IsVisible);
                Assert.True(under.ActualWidth <= 240, $"{under.ActualWidth}");
                PartSheet.Keep(opened, $"menu-advice{advice.Length}-{mode.ToString().ToLowerInvariant()}");
            });
        }
    });

    [Fact]
    public void NoShapeStandsBeforeTheWordsWhileChecking() => Sta.Run(() =>
    {
        TrayState state = new() { Checking = true, Words = "Checking" };
        InAMenu(BrandMode.Light, state, (_, _, _) => Assert.False(PartSheet.Inside<StateMark>(state).IsVisible));
        TrayCard card = Card();
        card.Checking = true;
        using PartSheet sheet = new(card, BrandMode.Light, 320);
        Assert.False(PartSheet.Inside<StateMark>(card).IsVisible);
    });

    [Theory]
    [InlineData(100, 280)]
    [InlineData(140, 280)]
    [InlineData(150, 420)]
    [InlineData(225, 420)]
    public void TheCardIsWholeInEverySetAndScale(int text, double wide) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            TrayCard card = Card(SummaryLevel.Problem);
            card.Reason = "What a person should know about it, in a line or two.";
            card.HorizontalAlignment = HorizontalAlignment.Left;
            using PartSheet sheet = new(card, mode, wide + 40);
            foreach (double scale in PartSheet.Scales)
            {
                _ = sheet.Draw($"card-text{text}", scale);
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

    [Fact]
    public void AFigureThatSaysWhichDayItIsOfNeedsNoLineOverIt() => Sta.Run(() =>
    {
        TrayCard card = Card();
        (card.FiguresTitle, card.Figures) = (string.Empty, [new("Data today", "1.2 GB")]);
        using PartSheet sheet = new(card, BrandMode.Light, 320);
        Assert.Equal(["Name of the app", " ", "Helping 3 people now", "Data today", "1.2 GB"],
            PartSheet.Every(card).OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text));
        Assert.Contains(Looks.ControlView(sheet.Window), p => p.GetName() == "Name of the app, Helping 3 people now. Data today 1.2 GB");
    });

    [Fact]
    public void TheReasonStandsUnderTheStateAndIsHeardWithIt() => Sta.Run(() =>
    {
        TrayCard card = Card(SummaryLevel.Warning);
        card.Reason = "It has to be started again.";
        using PartSheet sheet = new(card, BrandMode.Light, 320);
        TextBlock state = Words("Helping 3 people now"), reason = Words("It has to be started again.");
        Assert.Equal(sheet.Place(Words("Name of the app")).Left, sheet.Place(reason).Left, 0.5);
        Assert.True(sheet.Place(reason).Top >= sheet.Place(state).Bottom);
        Assert.StartsWith("Name of the app, Helping 3 people now. It has to be started again. Today:",
            UIElementAutomationPeer.CreatePeerForElement(card).GetName(), StringComparison.Ordinal);

        TextBlock Words(string text) => PartSheet.Every(card).OfType<TextBlock>().Single(t => t.Text == text);
    });

    [Fact]
    public void TheCardSaysItselfOnceAndHoldsNothingToPress() => Sta.Run(() =>
    {
        TrayCard card = Card();
        using PartSheet sheet = new(card, BrandMode.Light, 320);
        AutomationPeer heard = Assert.Single(Looks.ControlView(sheet.Window), p => p.GetName().Length > 0);
        Assert.Equal("Name of the app, Helping 3 people now. Today: Connections 8, Passed on 1.2 GB", heard.GetName());
        Assert.Equal(AutomationControlType.ToolTip, heard.GetAutomationControlType());
        card.FiguresTitle = "Today, up to 14:00";
        sheet.Window.UpdateLayout();
        Assert.Equal("Name of the app, Helping 3 people now. Today, up to 14:00: Connections 8, Passed on 1.2 GB", heard.GetName());
        Assert.Contains(PartSheet.Every(card).OfType<TextBlock>(), t => t.Text == "Today, up to 14:00");
        Assert.Empty(Looks.TabStops(sheet.Window));
        Assert.DoesNotContain(PartSheet.Every(card), e => e is ButtonBase or UIElement { Focusable: true });
    });

    [Fact]
    public void WithoutFiguresOnlyTheNameAndTheStateTakeRoom() => Sta.Run(() =>
    {
        TrayCard full = Card(), bare = Card();
        bare.Figures = [];
        using PartSheet a = new(full, BrandMode.Light, 320), b = new(bare, BrandMode.Light, 320);
        _ = b.Draw("card-bare", 1);
        Assert.Equal("Name of the app, Helping 3 people now", UIElementAutomationPeer.CreatePeerForElement(bare).GetName());
        Assert.DoesNotContain(PartSheet.Every(bare).OfType<TextBlock>(), t => t.IsVisible && t.Text == "Today");
        Assert.True(bare.ActualHeight < full.ActualHeight - 48, $"{bare.ActualHeight} against {full.ActualHeight}");
    });
}
