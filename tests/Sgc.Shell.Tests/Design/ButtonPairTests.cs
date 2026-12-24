// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Shell.Design;
using Xunit;

namespace Sgc.Shell.Tests.Design;

/// <summary>One or two buttons over the whole width.</summary>
[Trait("Tier", "Window")]
public class ButtonPairTests
{
    private static Button Labelled(string words, string look)
    {
        Button button = new() { Content = words };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button." + look);
        return button;
    }

    private static PartSheet Sheet(BrandMode mode, bool lastLeads, params Button[] buttons)
    {
        ButtonPair pair = new() { LastLeads = lastLeads, Margin = new Thickness(28, 8, 28, 16) };
        foreach (Button button in buttons) { _ = pair.Children.Add(button); }
        return new PartSheet(pair, mode, 420);
    }

    [Fact]
    public void OneButtonHasTheWholeWidthAndTwoHaveHalfEach() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            Button left = Labelled("Save a log file", "Secondary"), right = Labelled("Report a problem", "Secondary");
            using PartSheet sheet = Sheet(mode, false, left, right);
            foreach (double scale in PartSheet.Scales) { _ = sheet.Draw("pair-equal", scale); }
            Assert.Equal(new Rect(28, 8, 178, 36), sheet.Place(left));
            Assert.Equal(new Rect(28 + 178 + 8, 8, 178, 36), sheet.Place(right));
            left.Visibility = Visibility.Collapsed;
            sheet.Window.UpdateLayout();
            Assert.Equal(new Rect(28, 8, 364, 36), sheet.Place(right));
        }
    });

    [Fact]
    public void TheOneThatLeadsHasAllTheWidthTheOtherLeaves() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            // the action's label is too long for a half
            Button second = Labelled("Stop sharing", "Secondary"), action = Labelled("Open network settings", "Primary");
            using PartSheet sheet = Sheet(mode, true, second, action);
            foreach (double scale in PartSheet.Scales) { _ = sheet.Draw("pair", scale); }
            Rect a = sheet.Place(second), b = sheet.Place(action);
            Assert.Equal((28.0, 8.0, 36.0), (a.Left, a.Top, a.Height));
            Assert.Equal(a.Right + 8, b.Left, 1);
            Assert.Equal((392.0, 8.0, 36.0), (Math.Round(b.Right, 1), b.Top, b.Height));
            Assert.InRange(b.Width - a.Width, 40, 364);
            Assert.True(second.Focus());
            Assert.True(second.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
            Assert.Same(action, Keyboard.FocusedElement);
        }
    });

    [Fact]
    public void OnAScreenThatCannotHalveTheRoomThePairStillEndsWhereItShould() => Sta.Run(() =>
    {
        Button left = Labelled("Save a log file", "Secondary"), right = Labelled("Report a problem", "Secondary");
        using PartSheet sheet = Sheet(BrandMode.Light, false, left, right);
        _ = sheet.Draw("pair-equal", 1.25);   // 455 points less 10 between them: 222 and 223
        Rect a = sheet.Place(left), b = sheet.Place(right);
        Assert.Equal((28.0, 177.6), (a.Left, Math.Round(a.Width, 2)));
        Assert.Equal((213.6, 392.0), (Math.Round(b.Left, 2), Math.Round(b.Right, 2)));
    });

    [Fact]
    public void AButtonThatGoesGivesTheKeyboardToTheOneThatStays() => Sta.Run(() =>
    {
        Button left = Labelled("Save a log file", "Secondary"), right = Labelled("Report a problem", "Secondary");
        using PartSheet sheet = Sheet(BrandMode.Light, false, left, right);
        Assert.True(left.Focus());
        left.Visibility = Visibility.Collapsed;
        Looks.Settle(sheet.Window);
        Assert.Same(right, FocusManager.GetFocusedElement(sheet.Window));
        left.Visibility = Visibility.Visible;
        Looks.Settle(sheet.Window);
        Assert.Same(right, FocusManager.GetFocusedElement(sheet.Window));   // one that comes takes nothing
    });

    [Fact]
    public void AButtonThatGoesBeforeTheOtherComesGivesItTheKeyboardThen() => Sta.Run(() =>
    {
        Button left = Labelled("Save a log file", "Secondary"), right = Labelled("Report a problem", "Secondary");
        right.Visibility = Visibility.Collapsed;
        using PartSheet sheet = Sheet(BrandMode.Light, false, left, right);
        FocusManager.SetFocusedElement(sheet.Window, left);
        left.Visibility = Visibility.Collapsed;
        right.Visibility = Visibility.Visible;
        Assert.Same(right, FocusManager.GetFocusedElement(sheet.Window));
    });

    [Fact]
    public void WhileAnotherProgramIsUsedTheKeyboardWaitsAndTheWindowStaysWhereItIs() => Sta.Run(() =>
    {
        Button left = Labelled("Save a log file", "Secondary"), right = Labelled("Report a problem", "Secondary");
        using PartSheet sheet = Sheet(BrandMode.Light, false, left, right);
        Assert.True(left.Focus());
        sheet.WhileAnotherIsUsed(() => left.Visibility = Visibility.Collapsed);
        Assert.Same(right, Keyboard.FocusedElement);
        sheet.WhileAnotherIsUsed(() =>
        {
            left.Visibility = Visibility.Visible;
            right.Visibility = Visibility.Collapsed;
            left.Visibility = Visibility.Collapsed;
            right.Visibility = Visibility.Visible;
        });
        Assert.Same(right, Keyboard.FocusedElement);   // nothing is gone by then
    });

    [Fact]
    public void WhileAnotherWindowOfTheProgramIsUsedItKeepsTheKeyboard() => Sta.Run(() =>
    {
        Button left = Labelled("Save a log file", "Secondary"), right = Labelled("Report a problem", "Secondary"),
            used = Labelled("Close", "Secondary");
        using PartSheet sheet = Sheet(BrandMode.Light, false, left, right);
        Assert.True(left.Focus());
        using PartSheet other = Sheet(BrandMode.Light, false, used);
        Assert.True(used.Focus());
        left.Visibility = Visibility.Collapsed;
        Looks.Settle(sheet.Window);
        Assert.Same(used, Keyboard.FocusedElement);
        Assert.Same(right, FocusManager.GetFocusedElement(sheet.Window));
    });

    /// <summary>The key that opens another program's window is let go there: WPF never hears of it.</summary>
    [Fact]
    public void AKeyLetGoInAnotherWindowPressesAgainNextTime() => Sta.Run(() =>
    {
        int presses = 0;
        Button left = Labelled("Save a log file", "Secondary"), right = Labelled("Report a problem", "Secondary");
        using PartSheet sheet = Sheet(BrandMode.Light, false, left, right);
        right.Click += (_, _) => presses++;
        Assert.True(right.Focus());
        KeyMessages.Down(sheet.Window, Key.Enter, held: true);    // it closed the window that was there before
        Assert.Equal(0, presses);
        KeyMessages.Down(sheet.Window, Key.Enter, held: false);
        Assert.Equal(1, presses);
        KeyMessages.Down(sheet.Window, Key.Enter, held: true);
        Assert.Equal(1, presses);
        KeyMessages.Down(sheet.Window, Key.Enter, held: false);
        Assert.Equal(2, presses);
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void AKeyHeldDownDoesNotPressTheOneThatStays(Key key) => Sta.Run(() =>
    {
        Button left = Labelled("Save a log file", "Secondary"), right = Labelled("Report a problem", "Secondary");
        using PartSheet sheet = Sheet(BrandMode.Light, false, left, right);
        Assert.True(sheet.PressesOnce(right, key));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithLargeTextTheyStandUnderEachOtherAndAreMetAsTheyAreSeen(bool lastLeads) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        Button left = Labelled("Stop sharing", "Secondary"), right = Labelled("Open network settings", "Primary");
        using PartSheet sheet = Sheet(BrandMode.Light, lastLeads, left, right);
        _ = sheet.Draw(lastLeads ? "pair-225" : "pair-equal-225", 1);
        Button first = lastLeads ? right : left, last = lastLeads ? left : right;
        Rect a = sheet.Place(first), b = sheet.Place(last);
        Assert.Equal((364, 364), (a.Width, b.Width));
        Assert.Equal(a.Bottom + 8, b.Top, 1);
        Met(sheet, first, last);
        sheet.Window.Width = 900;
        Looks.Settle(sheet.Window);
        Assert.Equal(sheet.Place(left).Top, sheet.Place(right).Top);
        Met(sheet, left, right);
        sheet.Window.Width = 420;
        Looks.Settle(sheet.Window);
        Met(sheet, first, last);
    });

    /// <summary>The Tab key and a screen reader both come to one before the other.</summary>
    private static void Met(PartSheet sheet, Button first, Button last)
    {
        Assert.True(first.Focus());
        Assert.True(first.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
        Assert.Same(last, Keyboard.FocusedElement);
        Assert.Equal([(string)first.Content, (string)last.Content],
            Looks.ControlView(sheet.Window)
                .Where(p => p.GetAutomationControlType() == AutomationControlType.Button)
                .Select(p => p.GetName()));
    }
}
