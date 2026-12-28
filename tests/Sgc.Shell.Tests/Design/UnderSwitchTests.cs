// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>What stands under a switch, and what is wrong with a number box, each on its line, with the pictures for the gallery.</summary>
[Collection("TextScale")]
[Trait("Tier", "Window")]
public sealed class UnderSwitchTests
{
    private static T Styled<T>(T element, string style)
        where T : FrameworkElement
    {
        element.SetResourceReference(FrameworkElement.StyleProperty, style);
        return element;
    }

    private static CheckBox Switch(string words) => Styled(new CheckBox { Content = words }, "Brand.Style.Switch");

    private static TextBlock Note(string words) => Styled(new TextBlock { Text = words }, "Brand.Style.Text.Secondary");

    private static Rect Place(FrameworkElement e, PartSheet sheet) =>
        e.TransformToAncestor(sheet.Window).TransformBounds(new Rect(e.RenderSize));

    private static double Words(CheckBox toggle, PartSheet sheet) =>
        Place(Tree.Descendants<TextBlock>(toggle).First(t => t.Text == (string)toggle.Content), sheet).Left;

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void ANoteStartsWhereItsSwitchsWordsStartAndANestedOneAStepFurther(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            CheckBox parent = Switch("Limit data"), nested = Switch("Spread it");
            TextBlock under = Note("A note that is long enough to stand on more than one line at every size.");
            TextBlock deeper = Note("Under the nested one.");
            StackPanel rows = new()
            {
                Children =
                {
                    parent, new UnderSwitch { Children = { under } }, new UnderSwitch { Children = { nested } },
                    new UnderSwitch { Nested = true, Children = { deeper } },
                },
            };
            using PartSheet sheet = new(rows, mode, 420);
            Looks.Settle(sheet.Window);
            Assert.Equal(Words(parent, sheet), Place(under, sheet).Left, 0.5);
            Assert.Equal(Words(nested, sheet), Place(deeper, sheet).Left, 0.5);
            Assert.True(Place(under, sheet).Right <= Place(rows, sheet).Right + 0.5);
            if (percent == 100) { _ = sheet.Draw("under-switch", 1); }
        }
    });

    [Fact]
    public void ItTakesNoRoomWhileWhatItHoldsIsHidden() => Sta.Run(() =>
    {
        TextBlock note = Note("A note.");
        note.Visibility = Visibility.Collapsed;
        UnderSwitch row = new() { Margin = new Thickness(20, 0, 20, 12), Children = { note } };
        using PartSheet sheet = new(new StackPanel { Children = { row } }, BrandMode.Light, 420);
        Assert.Equal(Visibility.Collapsed, row.Visibility);
        note.Visibility = Visibility.Visible;
        Looks.Settle(sheet.Window);
        Assert.True(row.IsVisible && row.ActualHeight > 0);
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void WhatIsWrongEndsAtItsBoxsRightEdgeAndWrapsBeforeItRunsOff(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        string[] sentences =
            ["Type a day from 1 to 28.", "Type a number from 1 to 999999, and a good deal more that does not fit on a line."];
        foreach (string words in sentences)
        {
            TextBox box = Styled(new TextBox { Text = "500", Width = 76 }, "Brand.Style.TextBox");
            TextBlock said = Styled(new TextBlock { Text = words }, "Brand.Style.Text.FieldError");
            FieldProblem problem = new() { Children = { said } };
            Grid row = new()
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(60) }
                },
                RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } },
                Children = { box, problem },
            };
            Grid.SetColumn(box, 1);
            Grid.SetRow(problem, 1);
            Grid.SetColumnSpan(problem, 2);
            using PartSheet sheet = new(row, BrandMode.Light, 420);
            Looks.Settle(sheet.Window);
            Rect at = Place(problem, sheet), over = Place(box, sheet);
            Assert.Equal(over.Right, at.Right, 0.5);
            // a short one stands at the box, not at the row's start
            if (words == sentences[0]) { Assert.Equal(problem.DesiredSize.Width, at.Width, 0.5); }
            Assert.Equal(over.Bottom, at.Top, 0.5);
            Assert.True(at.Left >= -0.5);
            Assert.Equal(76, over.Width, 0.5);   // the sentence does not widen the box's column
            Assert.Equal(SummaryLevel.Problem, Assert.Single(problem.Children.OfType<StateMark>()).Level);
        }
    });
}
