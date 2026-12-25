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
using Xunit;

namespace Sgc.Shell.Tests.Design;

/// <summary>What an app may put in the small windows' own places: its picture, and a quiet action in the bottom bar.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class AppPictureTests
{
    private static readonly Color s_picture = Color.FromRgb(0xC0, 0x20, 0xC0);

    private static readonly string[] s_buttons = ["AAction", "ASettings", "AAbout"];

    private static Border Picture(double height) => new() { Height = height, Background = new SolidColorBrush(s_picture) };

    private static Button Part(BottomBar bar, string name) => (Button)bar.Template.FindName(name, bar);

    [Fact]
    public void TheQuietActionStandsInTheFiguresPlaceAndIsPressedLikeAnyButton() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            BottomBar bar = new() { Figure = "8", FigureWords = "people today" };
            using PartSheet sheet = new(bar, mode, 420);
            Button action = Part(bar, "AAction");
            Assert.False(action.IsVisible);
            double high = bar.ActualHeight;
            (bar.Action, bar.ActionHelp, bar.ActionAsks) = ("Stop the work", "Stops it", true);
            Looks.Settle(sheet.Window);
            foreach (double scale in PartSheet.Scales) { _ = sheet.Draw("bar-action", scale); }
            Assert.Equal((true, false), (action.IsVisible, Part(bar, "AFigure").IsVisible));
            Assert.Equal(high, bar.ActualHeight, 0.5);
            Assert.InRange(sheet.Place(action).Left, 0, 28.5);
            Assert.Equal(UacShield.Picture is not null, ((UIElement)bar.Template.FindName("AActionShield", bar)).IsVisible);
            Assert.Empty(sheet.WeakWords("Brand.Card"));
            TextBlock words = PartSheet.Every(action).OfType<TextBlock>().Single();
            Assert.DoesNotContain(words.Inlines, run => run.TextDecorations.Count > 0);

            AutomationPeer heard = UIElementAutomationPeer.CreatePeerForElement(action);
            Assert.Equal(("Stop the work", "Stops it", AutomationControlType.Button),
                (heard.GetName(), heard.GetHelpText(), heard.GetAutomationControlType()));
            Assert.Equal([action, Part(bar, "ASettings"), Part(bar, "AAbout")], Looks.TabStops(sheet.Window));
            int presses = 0;
            bar.ActionPressed += (_, _) => presses++;
            action.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(1, presses);

            FocusManager.SetFocusedElement(sheet.Window, action);
            bar.Action = string.Empty;
            Looks.Settle(sheet.Window);
            Assert.Equal((false, true), (action.IsVisible, Part(bar, "AFigure").IsVisible));
            Assert.Same(Part(bar, "AFigure"), Looks.Focused(sheet.Window));
        }
    });

    [Fact]
    public void TheQuietActionIsNotCutAtTheLargestText() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        BottomBar bar = new() { Action = "Stop the bridge", ActionAsks = true };
        using PartSheet sheet = new(bar, BrandMode.Dark, 630);
        _ = sheet.Draw("bar-action-text225", 1);
        foreach (string name in s_buttons)
        {
            Button link = Part(bar, name);
            Rect at = sheet.Place(link);
            Assert.True(at.Left >= 0 && at.Right <= 630.5 && at.Bottom <= bar.ActualHeight + 0.5, $"{name}: {at}");
            Assert.DoesNotContain(PartSheet.Every(link).OfType<FrameworkElement>(), e => LayoutInformation.GetLayoutClip(e) is not null);
        }
    });

    [Fact]
    public void TheCardShowsAnAppsPictureFromEdgeToEdgeWithinItsCorners() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            TrayCard card = new() { AppName = "Name of the app", State = "Ready" };
            using PartSheet sheet = new(card, mode, 280);
            double plain = card.ActualHeight;
            Border picture = Picture(74);
            card.Picture = picture;
            Looks.Settle(sheet.Window);
            Assert.Equal(plain + 74, card.ActualHeight, 0.5);
            Looks.Pixels pixels = sheet.Draw("card-picture", 1);
            Assert.Equal(s_picture, pixels.At(3, 60));
            Assert.Equal(s_picture, pixels.At(276, 60));
            Assert.NotEqual(s_picture, pixels.At(1, 1));
            Assert.NotEqual(s_picture, pixels.At(278, 1));
            Assert.Equal(s_picture, pixels.At(2, 73));
            Assert.Equal("Name of the app, Ready", AutomationProperties.GetName(card));
            card.Picture = null;
            Looks.Settle(sheet.Window);
            Assert.Equal(plain, card.ActualHeight, 0.5);
        }
    });

    [Fact]
    public void TheProgressWindowShowsAnAppsPictureAboveItsStep() => Sta.Run(() =>
    {
        ProgressWindow plain = new("Name of the app"), window = new("Name of the app") { Picture = Picture(72) };
        try
        {
            Looks.ShowOutOfSight(plain);
            Looks.ShowOutOfSight(window);
            Looks.Settle(window);
            FrameworkElement picture = Assert.IsType<Border>(window.Picture);
            Rect at = picture.TransformToAncestor(window).TransformBounds(new Rect(picture.RenderSize));
            Rect step = window.ASay.TransformToAncestor(window).TransformBounds(new Rect(window.ASay.RenderSize));
            Assert.Equal((0.0, 72.0), (Math.Round(at.Left), Math.Round(at.Height)));
            Assert.Equal(window.AScroll.ActualWidth, at.Width, 0.5);
            Assert.Equal(24, step.Top - at.Bottom, 0.5);
            Assert.Null(plain.Picture);
            Assert.Equal(32, plain.APage.Margin.Top);
        }
        finally
        {
            plain.Close();
            window.Close();
        }
    });
}
