// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Shell.Design;
using static Sgc.Shell.Tests.Design.ChoiceButtons;

namespace Sgc.Shell.Tests.Design;

/// <summary>The choice button's menu by keyboard: it opens, moves, chooses and closes, and the keyboard comes back to the button.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class ChoiceButtonKeyTests
{
    /// <summary>One repeat of a key that is held down.</summary>
    private static void Repeat(IInputElement on, Key key)
    {
        KeyEventArgs args = new(Keyboard.PrimaryDevice, PresentationSource.FromDependencyObject((DependencyObject)on)!,
            Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent };
        Mark(args, "SetRepeat", true);
        Assert.True(args.IsRepeat);
        on.RaiseEvent(args);
    }

    [Fact]
    public void EachKeyOpensItOnTheOneInUseAndEscapeComesBackToTheButton() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            foreach ((Key opens, bool alt) in new[] { (Key.Enter, false), (Key.Space, false), (Key.Down, false), (Key.Down, true) })
            {
                _ = Keyboard.Focus(button);
                Press(button, opens, alt);
                Looks.Settle(window);
                Assert.True(MenuOf(button).IsOpen, $"{opens} (Alt: {alt}) did not open it");
                List<MenuItem> rows = Rows(button);
                Assert.Same(rows[1], Keyboard.FocusedElement);
                Assert.True(rows[1].IsHighlighted, $"{opens}: the row in use does not show that it has the keyboard");
                Press(rows[1], Key.Down);
                Press(rows[2], Key.Down);
                Assert.Same(rows[0], Keyboard.FocusedElement);
                Press(rows[0], Key.Escape);
                Looks.Settle(window);
                Assert.False(MenuOf(button).IsOpen);
                Assert.Same(button, Keyboard.FocusedElement);
                Assert.Equal("Mbps", button.Words);
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public void HomeAndEndGoToTheFirstAndTheLastSpaceChoosesAndTabLeaves() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(button);
            Press(button, Key.Down);
            Looks.Settle(window);
            Press(Rows(button)[1], Key.Home);
            Assert.Same(Rows(button)[0], Keyboard.FocusedElement);
            Press(Rows(button)[0], Key.Tab);
            Looks.Settle(window);
            Assert.Equal((false, "Mbps"), (MenuOf(button).IsOpen, button.Words));
            Assert.Same(button, Keyboard.FocusedElement);

            Press(button, Key.Down);
            Looks.Settle(window);
            Press(Rows(button)[1], Key.End);
            Assert.Same(Rows(button)[2], Keyboard.FocusedElement);
            Press(Rows(button)[2], Key.Space);
            Looks.Settle(window);
            Assert.Equal((false, "MB/s"), (MenuOf(button).IsOpen, button.Words));
            Assert.Same(button, Keyboard.FocusedElement);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void AChoiceLeavesTheKeyboardOnTheButtonAlsoWhenItWasElsewhereBefore() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Button other = new() { Content = "Other" };
        StackPanel column = new();
        _ = column.Children.Add(other);
        _ = column.Children.Add(button);
        Window window = Open(column, at: new Point(200, 100));
        LetItsMenuHoldTheMouse(button);
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(other);
            Opener(button).Expand();
            Looks.Settle(window);
            Assert.Same(Rows(button)[1], Keyboard.FocusedElement);
            Press(Rows(button)[1], Key.Down);
            Press(Rows(button)[2], Key.Enter);
            Looks.Settle(window);
            Assert.Equal("MB/s", button.Words);
            Assert.Same(button, Keyboard.FocusedElement);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void ChoosingARowDoesItOnceAndTheTickIsOnItTheNextTime() => Sta.Run(() =>
    {
        int chosen = 0;
        ChoiceButton button = Unit();
        Func<IReadOnlyList<Choice>> units = button.Choices;
        button.Choices = () => [.. units().Select(unit => unit with { Choose = () =>
        {
            chosen++;
            unit.Choose();
        } })];
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(button);
            Press(button, Key.Down);
            Looks.Settle(window);
            Assert.Equal([false, true, false], Rows(button).Select(row => row.IsChecked));
            Press(Rows(button)[1], Key.Down);
            Press(Rows(button)[2], Key.Enter);
            Looks.Settle(window);
            Assert.Equal((1, "MB/s", false), (chosen, button.Words, MenuOf(button).IsOpen));
            Assert.Same(button, Keyboard.FocusedElement);
            Press(button, Key.Down);
            Looks.Settle(window);
            Assert.Equal([false, false, true], Rows(button).Select(row => row.IsChecked));
            Assert.Same(Rows(button)[2], Keyboard.FocusedElement);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void HoldingEnterOrSpaceOpensItOnceAndChoosesNothingAndHeldOnARowChoosesOnce() => Sta.Run(() =>
    {
        foreach (Key key in (Key[])[Key.Enter, Key.Space]) { Hold(key); }
    });

    private static void Hold(Key key)
    {
        int chosen = 0;
        ChoiceButton button = new()
        {
            Label = "Move to a corner",
            Words = "Choose",
            Choices = () => [.. Corners.Select(corner => new Choice(corner, null, () => chosen++))]
        };
        Window window = Open(button, at: new Point(200, 100));
        try
        {
            _ = window.Activate();
            _ = Keyboard.Focus(button);
            Press(button, key);
            Looks.Settle(window);
            Repeat(Rows(button)[0], key);
            Looks.Settle(window);
            Assert.Equal((0, true), (chosen, MenuOf(button).IsOpen));
            Press(Rows(button)[0], key);
            Looks.Settle(window);
            Repeat(button, key);
            Assert.False(button.IsPressed, "letting go of the key would open it again");
            Looks.Settle(window);
            Assert.Equal((1, false), (chosen, MenuOf(button).IsOpen));
        }
        finally { window.Close(); }
    }

    [Fact]
    public void AKeyLetGoInAnotherWindowOpensItAgainNextTime() => Sta.Run(() =>
    {
        ChoiceButton button = Unit();
        Window window = Open(button, at: new Point(200, 100));
        BrandWindow.Prepare(window);   // the window's own guard is on too, as in every app
        try
        {
            _ = window.Activate();
            // no key-up between them: it went to the other window, so WPF calls each after the first a repeat
            foreach (bool held in (bool[])[true, false, true, false])
            {
                _ = Keyboard.Focus(button);
                KeyMessages.Down(window, Key.Enter, held);
                Assert.Equal(!held, MenuOf(button).IsOpen);
                MenuOf(button).IsOpen = false;
                Looks.Settle(window);
            }
        }
        finally { window.Close(); }
    });
}
