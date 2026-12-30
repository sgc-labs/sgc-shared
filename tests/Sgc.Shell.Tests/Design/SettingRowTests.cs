// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>A row of a settings card: words with their info glyph, a number box, its unit and the switch, and what is said under it.</summary>
[Collection("TextScale")]
[Trait("Tier", "Window")]
public sealed class SettingRowTests
{
    private static T Styled<T>(T element, string style)
        where T : FrameworkElement
    {
        element.SetResourceReference(FrameworkElement.StyleProperty, style);
        return element;
    }

    private static Rect Place(FrameworkElement e, PartSheet sheet) =>
        e.TransformToAncestor(sheet.Window).TransformBounds(new Rect(e.RenderSize));

    private sealed class Row
    {
        internal Row(string words, string? number, string note)
        {
            Of = Styled(new Switch { IsChecked = true }, "Brand.Style.Switch.AtEnd");
            Words = Styled(new TextBlock { Text = words, VerticalAlignment = VerticalAlignment.Center }, "Brand.Style.Text.Body");
            SwitchWords.SetOf(Words, Of);
            Note = Styled(new TextBlock { Text = note, Margin = new Thickness(16, 0, 16, 8) }, "Brand.Style.Text.Secondary");
            Info = Styled(new InfoGlyphButton { Note = Note }, "Brand.Style.InfoGlyph.InRow");
            DockPanel.SetDock(Info, Dock.Right);
            EdgeRow line = new() { Gap = 12, Margin = new Thickness(16, 8, 16, 8) };
            _ = line.Children.Add(new DockPanel { Children = { Info, Words } });
            if (number is not null)
            {
                Box = Styled(new TextBox { Text = number }, "Brand.Style.NumberBox.InRow");
                TextBlock unit = Styled(new TextBlock { Text = "people" }, "Brand.Style.Text.Secondary");
                TextScale.SetWidth(unit, 44);
                _ = line.Children.Add(Box);
                _ = line.Children.Add(unit);
            }
            _ = line.Children.Add(Of);
            Whole = new StackPanel { Children = { line, Note } };
        }

        internal Switch Of { get; }

        internal TextBlock Words { get; }

        internal TextBlock Note { get; }

        internal InfoGlyphButton Info { get; }

        internal TextBox? Box { get; }

        internal StackPanel Whole { get; }
    }

    private static Border Card(params Row[] rows)
    {
        CardRows all = new();
        foreach (Row row in rows) { _ = all.Children.Add(row.Whole); }
        return new Border { Child = all };
    }

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void SwitchesEndTogetherBoxesStandTogetherAndEveryRowIsAsHigh(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            Row people = new("Limit people at once", "10", "A note."), speed = new("Limit speed", "20", "Another.");
            Row logs = new("Keep logs", null, "A third.");
            using PartSheet sheet = new(Card(people, speed, logs), mode, 456.0 * percent / 100);
            Looks.Settle(sheet.Window);
            foreach (Row row in new[] { speed, logs })
            {
                Assert.Equal(Place(people.Of, sheet).Right, Place(row.Of, sheet).Right, 0.5);
                Assert.Equal(Place(people.Words, sheet).Left, Place(row.Words, sheet).Left, 0.5);
                Assert.Equal(people.Whole.ActualHeight, row.Whole.ActualHeight, 0.6);
            }
            Assert.Equal(Place(people.Box!, sheet).Left, Place(speed.Box!, sheet).Left, 0.5);
            Assert.Equal(Place(people.Words, sheet).Right, Place(people.Info, sheet).Left, 0.5);
            Assert.Equal(32.0 * percent / 100, people.Info.ActualHeight, 0.6);
            people.Info.IsChecked = true;
            Looks.Settle(sheet.Window);
            Assert.Equal(Place(people.Words, sheet).Left, Place(people.Note, sheet).Left, 0.5);
            if (percent == 100) { _ = sheet.Draw("setting-row", 1); }
        }
    });

    [Fact]
    public void AClosedNoteTakesNoRoom() => Sta.Run(() =>
    {
        Row logs = new("Keep logs", null, "A note.");
        using PartSheet sheet = new(Card(logs), BrandMode.Light, 456);
        Looks.Settle(sheet.Window);
        double closed = logs.Whole.ActualHeight;
        Assert.False(logs.Note.IsVisible);
        logs.Info.IsChecked = true;
        Looks.Settle(sheet.Window);
        Assert.True(logs.Note.IsVisible && logs.Note.ActualHeight > 0);
        Assert.Equal(closed + logs.Note.ActualHeight + logs.Note.Margin.Bottom, logs.Whole.ActualHeight, 0.6);
    });

    [Fact]
    public void WithNoRoomTheWordsTakeALineOfTheirOwnAndNothingIsCutOff() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        Row people = new("Limit people at once", "10", "A note.");
        using PartSheet sheet = new(Card(people), BrandMode.Light, 640);
        Looks.Settle(sheet.Window);
        Assert.True(Place(people.Box!, sheet).Top >= Place(people.Words, sheet).Bottom - 0.5);
        Assert.Equal(640 - 16, Place(people.Of, sheet).Right - Place(people.Whole, sheet).Left, 0.6);
        Assert.True(Place(people.Box!, sheet).Left >= Place(people.Whole, sheet).Left);
    });

    [Fact]
    public void APressOnTheWordsTurnsTheSwitchAndTheyAreGreyedWithIt() => Sta.Run(() =>
    {
        Row logs = new("Keep logs", null, "A note.");
        using PartSheet sheet = new(Card(logs), BrandMode.Light, 456);
        Looks.Settle(sheet.Window);
        int clicks = 0;
        logs.Of.Click += (_, _) => clicks++;
        Raise(Mouse.MouseUpEvent);
        Assert.True(logs.Of.IsChecked);   // the press began elsewhere
        Raise(Mouse.MouseDownEvent);
        Raise(Mouse.MouseUpEvent);
        Assert.False(logs.Of.IsChecked);
        Assert.Equal(1, clicks);
        logs.Of.IsEnabled = false;
        Assert.Equal(sheet.Window.TryFindResource("Brand.TextDisabled"), logs.Words.Foreground);
        Raise(Mouse.MouseDownEvent);
        Raise(Mouse.MouseUpEvent);
        Assert.Equal(1, clicks);

        void Raise(RoutedEvent what) => logs.Words.RaiseEvent(
            new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = what });
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void WhatIsWrongStandsUnderItsRowAndWrapsBeforeItRunsOff(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        TextBlock said = Styled(new TextBlock { Text = "Type a number from 1 to 999999, and a good deal more that does not fit on a line." },
            "Brand.Style.Text.FieldError");
        Row people = new("Limit people at once", "500", "A note.");
        FieldProblem problem = new() { Margin = new Thickness(16, 0, 16, 8), Children = { said } };
        _ = people.Whole.Children.Add(problem);
        using PartSheet sheet = new(Card(people), BrandMode.Light, 456);
        Looks.Settle(sheet.Window);
        Rect at = Place(problem, sheet);
        Assert.Equal(Place(people.Words, sheet).Left, at.Left, 0.5);
        Assert.True(at.Top >= Place(people.Box!, sheet).Bottom - 0.5 && at.Right <= Place(people.Whole, sheet).Right + 0.5);
        Assert.True(said.ActualHeight > said.FontSize * 2);
        Assert.Equal(SummaryLevel.Problem, Assert.Single(problem.Children.OfType<StateMark>()).Level);
    });
}
