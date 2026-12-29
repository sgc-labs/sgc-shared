// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The picture has the room the words leave, and goes before a word is cut.</summary>
[Trait("Tier", "Window")]
public sealed class PictureRoomTests
{
    private static (double Picture, Rect Words) Laid(double room, double words, bool open = false)
    {
        (double, Rect) laid = default;
        Sta.Run(() => laid = LaidOut(room, words, open));
        return laid;
    }

    private static (double Picture, Rect Words) LaidOut(double room, double words, bool open)
    {
        Border picture = new(), text = new() { Height = words };
        PictureRoom panel = new() { GivesWay = open };
        _ = panel.Children.Add(picture);
        _ = panel.Children.Add(new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        panel.Measure(new Size(420, room));
        panel.Arrange(new Rect(0, 0, 420, room));
        Assert.Equal(panel.Picture, picture.ActualHeight, 0.01);
        ScrollViewer area = (ScrollViewer)panel.Children[1];
        return (panel.Picture, area.TransformToAncestor(panel).TransformBounds(new Rect(area.RenderSize)));
    }

    [Theory]
    [InlineData(300, 100, 160)]   // all it may have
    [InlineData(200, 100, 100)]   // what is left
    [InlineData(146, 100, 46)]    // the least
    [InlineData(145, 100, 0)]     // less than that: it goes
    [InlineData(80, 100, 0)]      // the words want more than there is, and scroll
    public void ItHasWhatTheWordsLeave(double room, double words, double picture)
    {
        (double at, Rect text) = Laid(room, words);
        Assert.Equal(picture, at, 0.01);
        // the words start under it, and are never outside the room
        Assert.Equal((picture, room), (Math.Round(text.Top, 2), Math.Round(text.Bottom, 2)));
    }

    [Theory]
    [InlineData(200, 100, 100, false)]
    [InlineData(145, 100, 46, true)]
    [InlineData(80, 100, 46, true)]
    public void OneThatStaysIsNeverLowerAndTheWordsScrollUnderIt(double room, double words, double picture, bool scrolls) => Sta.Run(() =>
    {
        ScrollViewer area = new() { Content = new Border { Height = words }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        PictureRoom panel = new() { Stays = true, Children = { new Border(), area } };
        panel.Measure(new Size(420, room));
        panel.Arrange(new Rect(0, 0, 420, room));
        Assert.Equal((picture, room - picture), (panel.Picture, area.ActualHeight));
        Assert.Equal(scrolls, area.ComputedVerticalScrollBarVisibility == Visibility.Visible);
    });

    [Fact]
    public void ItGivesWayWhileTheWordsWantTheRoom()
    {
        (double at, Rect text) = Laid(300, 100, open: true);
        Assert.Equal((0, 0), (at, text.Top));
    }

    [Fact]
    public void AnythingButAPictureAndItsWordsIsRefused() =>
        Sta.Run(() => Assert.Throws<InvalidOperationException>(() => new PictureRoom().Measure(new Size(420, 300))));
}
