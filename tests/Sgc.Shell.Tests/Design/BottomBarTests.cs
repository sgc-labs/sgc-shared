// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The bar at the foot of a small window: one base line, one height, and three links that say what they are.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class BottomBarTests
{
    private static readonly string[] s_links = ["AFigure", "ASettings", "AAbout"];

    private static BottomBar Bar() => new() { Figure = "1,284", FigureWords = "connections today", FigureHelp = "Opens the numbers" };

    private static Button Link(BottomBar bar, string name) => (Button)bar.Template.FindName(name, bar);

    /// <summary>Where a link's words stand: the base line of its text, from the window's top.</summary>
    private static double BaseLine(Button link, Window window)
    {
        TextBlock words = Tree.Descendants<TextBlock>(link).First();
        return words.TransformToAncestor((Visual)window.Content).Transform(new Point(0, words.BaselineOffset)).Y;
    }

    [Fact]
    public void TheFigureAndTheLinksStandOnOneBaseLineInEverySet() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            BottomBar bar = Bar();
            using PartSheet sheet = new(bar, mode, 420);
            foreach (double scale in PartSheet.Scales)
            {
                _ = sheet.Draw("bar-text100", scale);
                double figure = BaseLine(Link(bar, "AFigure"), sheet.Window);
                Assert.Equal(figure, BaseLine(Link(bar, "ASettings"), sheet.Window), 0.7);
                Assert.Equal(figure, BaseLine(Link(bar, "AAbout"), sheet.Window), 0.7);
                Assert.InRange(sheet.Place(Link(bar, "AFigure")).Left, 0, 28.5);
                Assert.InRange(sheet.Place(Link(bar, "AAbout")).Right, 391, 420);
                Assert.All(s_links, name => Assert.InRange(sheet.Place(Link(bar, name)).Height, 35.9, 37));   // the family's control height
            }
        }
    });

    [Fact]
    public void AtTheLargestTextNothingIsCut() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            BottomBar bar = Bar();
            using PartSheet sheet = new(bar, mode, 420);
            foreach (double scale in PartSheet.Scales)
            {
                _ = sheet.Draw("bar-text225", scale);
                Assert.Empty(sheet.WeakWords("Brand.Card"));
                Rect[] places = [.. s_links.Select(n => sheet.Place(Link(bar, n)))];
                foreach (FrameworkElement e in s_links.SelectMany(n => PartSheet.Every(Link(bar, n))
                    .OfType<FrameworkElement>()
                    .Prepend(Link(bar, n))))
                {
                    Assert.True(LayoutInformation.GetLayoutClip(e) is null,
                        $"{mode}, {scale}: {e.GetType().Name} {(e as ContentControl)?.Content} is cut");
                }
                foreach (Rect at in places)
                {
                    Assert.True(at.Left >= 0 && at.Right <= 420.5 && at.Bottom <= bar.ActualHeight + 0.5, $"{mode}, {scale}: {at}");
                }
                Assert.True(places[0].Bottom <= places[1].Top + 0.5,
                    $"{mode}, {scale}: the links are not under the figure ({places[0]}, {places[1]})");
            }
        }
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void TheBarKeepsItsHeightWithoutAFigureAndTheLinksStayAtTheEnd(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        BottomBar bar = Bar();
        using PartSheet sheet = new(bar, BrandMode.Light, 420);
        double before = bar.ActualHeight, about = sheet.Place(Link(bar, "AAbout")).Left;
        FocusManager.SetFocusedElement(sheet.Window, Link(bar, "AFigure"));
        bar.Figure = string.Empty;
        Assert.Same(Link(bar, "ASettings"), Looks.Focused(sheet.Window));   // the keyboard is not left on a link that is gone
        Looks.Settle(sheet.Window);
        _ = sheet.Draw($"bar-nofigure-text{text}", 1);
        Assert.Equal(before, bar.ActualHeight, 0.01);
        Assert.Equal(about, sheet.Place(Link(bar, "AAbout")).Left, 0.01);
        Assert.False(Link(bar, "AFigure").IsVisible);
        bar.HasSettings = false;
        Looks.Settle(sheet.Window);
        Assert.False(Link(bar, "ASettings").IsVisible);
        Assert.Equal([Link(bar, "AAbout")], Looks.TabStops(sheet.Window));
    });

    [Theory]
    [InlineData(100, false)]
    [InlineData(150, false)]
    [InlineData(225, false)]
    [InlineData(225, true)]
    public void TheBarIsOneHeightWithAnActionAndWithout(int text, bool grows) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        UacShield.GrowsWithText = grows;
        try
        {
            BottomBar bar = new() { Action = "Stop the bridge", ActionAsks = true };
            using PartSheet sheet = new(bar, BrandMode.Light, text >= TextScale.WideFrom ? 630 : 420);
            double high = bar.ActualHeight;
            Rect about = sheet.Place(Link(bar, "AAbout"));
            _ = sheet.Draw($"bar-action-text{text}{(grows ? "-shield" : string.Empty)}", 1);
            bar.Action = string.Empty;
            Looks.Settle(sheet.Window);
            Assert.Equal(high, bar.ActualHeight, 0.01);
            Assert.Equal(about.Top, sheet.Place(Link(bar, "AAbout")).Top, 0.01);
        }
        finally { UacShield.GrowsWithText = false; }
    });

    [Fact]
    public void SettingsWearsTheShieldOnlyWhereItAlwaysAsks() => Sta.Run(() =>
    {
        BottomBar bar = new() { Figure = "8", FigureWords = "connections today" };
        using PartSheet sheet = new(bar, BrandMode.Light, 420);
        UIElement shield = (UIElement)bar.Template.FindName("AShield", bar);
        double high = bar.ActualHeight;
        Assert.False(shield.IsVisible);
        bar.SettingsAsks = true;
        Looks.Settle(sheet.Window);
        Assert.Equal(UacShield.Picture is not null, shield.IsVisible);
        Assert.Equal(high, bar.ActualHeight, 0.5);
        // the shield is drawn, not said
        Assert.Equal("Settings", AutomationProperties.GetName((Button)bar.Template.FindName("ASettings", bar)));
    });

    [Fact]
    public void TheLinksAreNamedReachedInOrderAndPressed() => Sta.Run(() =>
    {
        BottomBar bar = Bar();
        List<string> pressed = [];
        bar.FigurePressed += (_, _) => pressed.Add("figure");
        bar.SettingsPressed += (_, _) => pressed.Add("settings");
        bar.AboutPressed += (_, _) => pressed.Add("about");
        using PartSheet sheet = new(bar, BrandMode.Light, 420);
        Button[] links = [Link(bar, "AFigure"), Link(bar, "ASettings"), Link(bar, "AAbout")];
        Assert.Equal(links, Looks.TabStops(sheet.Window));
        AutomationPeer[] heard = [.. links.Select(UIElementAutomationPeer.CreatePeerForElement)];
        Assert.Equal(["1,284 connections today", "Settings", "About"], heard.Select(p => p.GetName()));
        Assert.Equal("Opens the numbers", heard[0].GetHelpText());
        // the words inside a link are not met a second time
        Assert.Equal(3, Looks.ControlView(sheet.Window).Count(p => p.GetName().Length > 0));
        foreach (Button link in links) { link.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        Assert.Equal(["figure", "settings", "about"], pressed);
    });
}
