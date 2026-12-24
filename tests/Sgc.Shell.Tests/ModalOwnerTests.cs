// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;

namespace Sgc.Shell.Tests;

// A question over a window holds the window under it, and every other window of the app that is open under the same question.
/// <summary>What <see cref="ModalOwner"/> does to the windows under a question.</summary>
[Trait("Tier", "Window")]
public sealed class ModalOwnerTests
{
    private static void OutOfSight(Window w)
    {
        ScreenLimits.MarkOutOfSight(w);
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -30000;
        w.Top = -30000;
        w.ShowActivated = false;
    }

    /// <summary>Closes a window when the test ends, unless it was already closed.</summary>
    private sealed class Closer : IDisposable
    {
        private readonly Window _window;
        private bool _closed;

        internal Closer(Window window)
        {
            _window = window;
            window.Closed += (_, _) => _closed = true;
        }

        public void Dispose()
        {
            if (!_closed) { _window.Close(); }
        }
    }

    private static Closer Closing(Window window) => new(window);

    /// <summary>A main window and a window owned by it, both shown where nobody sees them,
    /// each with a content that can be switched off.</summary>
    private static (Window Main, Grid MainContent, Window Second, Grid SecondContent) TwoWindows()
    {
        Grid mainContent = new() { Children = { new Button { Content = "m" } } };
        Window main = new() { Content = mainContent, Width = 200, Height = 200 };
        OutOfSight(main);
        main.Show();
        Grid secondContent = new() { Children = { new Button { Content = "s" } } };
        Window second = new() { Owner = main, Content = secondContent, Width = 200, Height = 200 };
        OutOfSight(second);
        second.Show();
        return (main, mainContent, second, secondContent);
    }

    [Fact]
    public void AWindowThatIsSwitchedOffOnlyBecauseTheOneAboveIsStaysSwitchedOffByThatAloneAndAWindowWithAValueOfItsOwnGetsItBack() =>
        Sta.Run(() =>
        {
            using IDisposable room = ScreenLimits.ShowingOutOfSight();
            Sta.UseDispatcherContext();
            // the content has no value of its own and is off only because the window is:
            // after the hold it must not be left off by a value of its own once the window is on again
            Grid inherited = new();
            Window w = new() { Content = inherited };
            using Closer closeW = Closing(w);
            Looks.ShowOutOfSight(w);
            w.IsEnabled = false;
            Assert.False(inherited.IsEnabled);                        // off only by inheritance
            Assert.Equal(DependencyProperty.UnsetValue, inherited.ReadLocalValue(UIElement.IsEnabledProperty));
            using (ModalOwner.Hold(w)) { Assert.False(inherited.IsEnabled); }
            Assert.Equal(DependencyProperty.UnsetValue, inherited.ReadLocalValue(UIElement.IsEnabledProperty));
            w.IsEnabled = true;
            Assert.True(inherited.IsEnabled);
            w.Close();
            // a content that was switched off by its own value is back exactly so
            Grid own = new() { IsEnabled = false };
            Window v = new() { Content = own };
            using Closer closeV = Closing(v);
            using (ModalOwner.Hold(v)) { Assert.False(own.IsEnabled); }
            Assert.Equal(false, own.ReadLocalValue(UIElement.IsEnabledProperty));
            Assert.False(own.IsEnabled);
            // and a content with none comes back with none
            Grid plain = new();
            Window x = new() { Content = plain };
            using Closer closeX = Closing(x);
            using (ModalOwner.Hold(x)) { Assert.False(plain.IsEnabled); }
            Assert.Equal(DependencyProperty.UnsetValue, plain.ReadLocalValue(UIElement.IsEnabledProperty));
            Assert.True(plain.IsEnabled);
        });

    // Only the window the question was asked from gets its keyboard focus back. Focus() brings its window forward,
    // so doing it in every window briefly raised the main window, and a screen reader announced it.
    [Fact]
    public void GivingTheWindowsBackNeverBringsAnotherWindowForwardWhileTheOneTheQuestionWasAskedFromKeepsItsKeyboard() => Sta.Run(() =>
    {
        using IDisposable room = ScreenLimits.ShowingOutOfSight();
        Sta.UseDispatcherContext();
        (Window main, Grid _, Window second, Grid secondContent) = TwoWindows();
        try
        {
            Button mainButton = (Button)((Grid)main.Content).Children[0];
            Button secondButton = (Button)secondContent.Children[0];
            _ = mainButton.Focus();
            second.Activate();
            _ = secondButton.Focus();
            int mainActivated = 0;
            int mainFocused = 0;
            main.Activated += (_, _) => mainActivated++;
            mainButton.GotKeyboardFocus += (_, _) => mainFocused++;
            IInputElement? keyboardWas = System.Windows.Input.FocusManager.GetFocusedElement(second);
            IDisposable hold = ModalOwner.Hold(second);
            Assert.True(ModalOwner.IsHeld(main) && ModalOwner.IsHeld(second));
            hold.Dispose();
            Assert.Equal(0, mainActivated);                         // the main window was not brought forward
            Assert.Equal(0, mainFocused);                           // and was not given the keyboard
            // the window the question was asked from has its keyboard back
            Assert.Same(keyboardWas, System.Windows.Input.FocusManager.GetFocusedElement(second));
            Assert.False(ModalOwner.IsHeld(main) || ModalOwner.IsHeld(second));
        }
        finally
        {
            second.Close();
            main.Close();
        }
    });

    // One window failing to come back (a handler of its own throws) must not leave the others, the owner above all, switched off for good.
    [Fact]
    public void AWindowThatFailsToComeBackDoesNotKeepTheOthersSwitchedOffAndTheFailureIsStillToldAndAHoldThatFailsPartWayIsUndone() =>
        Sta.Run(() =>
        {
            using IDisposable room = ScreenLimits.ShowingOutOfSight();
            Sta.UseDispatcherContext();
            (Window main, Grid mainContent, Window second, Grid secondContent) = TwoWindows();
            try
            {
                // giving back: the main window's own handler throws when it comes back on (it is given back before the owner,
                // the last held being the first given back)
                DependencyPropertyChangedEventHandler throwsOn = (_, e) =>
                {
                    if ((bool)e.NewValue) { throw new InvalidOperationException("a handler of its own"); }
                };
                mainContent.IsEnabledChanged += throwsOn;
                IDisposable hold = ModalOwner.Hold(second);
                Assert.False(mainContent.IsEnabled || secondContent.IsEnabled);
                _ = Assert.Throws<InvalidOperationException>(hold.Dispose);   // the failure is told ...
                // ... and nothing is held any more, the owner included
                Assert.False(ModalOwner.IsHeld(second) || ModalOwner.IsHeld(main));
                Assert.True(secondContent.IsEnabled);                    // the owner is back, so it can be closed and pressed
                mainContent.IsEnabledChanged -= throwsOn;
                // and the window whose handler threw has its value back too (the handler ran after the change)
                Assert.True(mainContent.IsEnabled);

                // taking: the main window's handler throws when it goes off, after the second window was already held:
                // it is given back, nothing is left held, and the failure is told
                DependencyPropertyChangedEventHandler throwsOff = (_, e) =>
                {
                    if (!(bool)e.NewValue) { throw new InvalidOperationException("a handler of its own"); }
                };
                mainContent.IsEnabledChanged += throwsOff;
                _ = Assert.Throws<InvalidOperationException>(() => ModalOwner.Hold(second));
                mainContent.IsEnabledChanged -= throwsOff;
                Assert.False(ModalOwner.IsHeld(second) || ModalOwner.IsHeld(main));
                Assert.True(secondContent.IsEnabled && mainContent.IsEnabled);
            }
            finally
            {
                second.Close();
                main.Close();
            }
        });

    [Fact]
    public void HoldsOnTheSameWindowNestAndAreGivenBackInAnyOrderAndEachOnlyOnce() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Grid content = new();
        Window w = new() { Content = content };
        using Closer closeW = Closing(w);
        IDisposable first = ModalOwner.Hold(w);
        IDisposable second = ModalOwner.Hold(w);
        first.Dispose();
        first.Dispose();                                          // a second dispose of the same hold counts for nothing
        Assert.True(ModalOwner.IsHeld(w));
        Assert.False(content.IsEnabled);
        second.Dispose();
        Assert.False(ModalOwner.IsHeld(w));
        Assert.True(content.IsEnabled);
    });

    [Fact]
    public void NoOwnerHoldsNothing()
    {
        using IDisposable none = ModalOwner.Hold(null);
        Assert.False(ModalOwner.IsHeld(null));
    }
}
