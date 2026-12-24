// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests;

/// <summary>What <see cref="BrandWindow"/> does for a window that has no application look, and for its title bar.</summary>
[Trait("Tier", "Window")]
public sealed class BrandWindowTests
{
    private static ConfirmWindow Question(bool goesAheadIsMain) =>
        new("Sample App",
            new ConfirmCopy("Restart the sample?", "Sharing stops for a moment.", string.Empty, "Restart",
                "Not now") { GoesAheadIsMain = goesAheadIsMain });

    /// <summary>The keys that press a button: Enter, Space, Esc, and Alt with the letter of the action.</summary>
    public static TheoryData<Key, bool, bool> PressingKeys => new()
    {
        { Key.Enter, false, true }, { Key.Enter, false, false },
        { Key.Space, false, true }, { Key.Space, false, false },
        { Key.Escape, false, true }, { Key.Escape, false, false },
        { Key.R, true, true }, { Key.R, true, false }, { Key.Enter, true, true },
    };

    [Theory]
    [MemberData(nameof(PressingKeys))]
    public void AKeyDownAlreadyWhenAQuestionOpensDoesNotAnswerItAndTheNextPressDoes(Key key, bool alt,
        bool goesAheadIsMain) => Sta.Run(() =>
    {
        ConfirmWindow w = Question(goesAheadIsMain);
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        // it closes a question that waits for its answer, which this one, shown beside the test, does not
        w.ANo.Click += (_, _) => closed = true;
        ActionButton.AltHeldForTest = () => alt;   // a message does not press the keyboard's own Alt
        try
        {
            Looks.ShowOutOfSight(w);
            _ = w.Activate();
            Assert.True((goesAheadIsMain ? w.AYes : w.ANo).Focus());
            for (int i = 0; i < 3; i++) { KeyMessages.Down(w, key, held: true, alt); }
            KeyMessages.Up(w, key);
            Assert.False(closed);
            Assert.False(w.Chosen);
            KeyMessages.Down(w, key, held: false, alt);
            if (!closed) { KeyMessages.Up(w, key); }   // Space presses as it is let go
            Assert.True(closed);
            Assert.Equal(key == Key.R || (goesAheadIsMain && key != Key.Escape), w.Chosen);
        }
        finally
        {
            ActionButton.AltHeldForTest = null;
        }
    });

    [Fact]
    public void InAMenuALetterDownAlreadyChoosesNothingAndTheNextPressAndTheArrowsGoOn() => Sta.Run(() =>
    {
        MenuItem open = new() { Header = "_Open" };
        ContextMenu menu = new() { Items = { open, new MenuItem { Header = "_About" } } };
        BrandWindow.Prepare(menu);
        Window w = new() { Width = 300, Height = 200, ShowInTaskbar = false };
        Looks.ShowOutOfSight(w);
        Assert.True(Taken(Key.A, held: true));
        Assert.False(Taken(Key.A, held: false));
        Assert.True(Taken(Key.Enter, held: true));
        Assert.False(Taken(Key.Down, held: true));   // it walks the menu
        w.Close();

        bool Taken(Key key, bool held)
        {
            KeyEventArgs e = new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w)!, 0,
                key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            if (held)
            {
                MethodInfo again = typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? throw new InvalidOperationException("SetRepeat");
                _ = again.Invoke(e, [true]);   // as WPF marks a key held down
            }
            open.RaiseEvent(e);
            return e.Handled;
        }
    });

    [Fact]
    public void EnterHeldOnAButtonThatOpensAQuestionOpensItOnceAndLeavesItOpen() => Sta.Run(() =>
    {
        Button asks = new() { Content = "Restart" };
        Window under = new() { Content = asks, Width = 300, Height = 200, ShowInTaskbar = false };
        BrandWindow.Prepare(under);
        List<ConfirmWindow> opened = [];
        asks.Click += (_, _) =>
        {
            ConfirmWindow w = Question(goesAheadIsMain: true);
            opened.Add(w);
            Looks.ShowOutOfSight(w);
        };
        Looks.ShowOutOfSight(under);
        _ = under.Activate();
        Assert.True(asks.Focus());
        KeyMessages.Down(under, Key.Enter, held: false);
        ConfirmWindow question = Assert.Single(opened);
        KeyMessages.Down(under, Key.Enter, held: true);   // the repeats that come before the question has the keyboard
        _ = question.Activate();
        Assert.True(question.AYes.Focus());
        KeyMessages.Down(question, Key.Enter, held: true);
        Assert.True(question.IsVisible);
        Assert.False(question.Chosen);
        _ = Assert.Single(opened);
        KeyMessages.Up(question, Key.Enter);
        KeyMessages.Down(question, Key.Enter, held: false);
        Assert.True(question.Chosen);
        under.Close();
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Escape)]
    public void AKeyDownAlreadyWhenTheWorkEndsDoesNotCloseItsWindowAndTheNextPressDoes(Key key) => Sta.Run(() =>
    {
        ProgressWindow w = new("Sample App");
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        Looks.ShowOutOfSight(w);
        _ = w.Activate();
        _ = w.Focus();
        w.End(new ElevatedResult(true, null, false));
        Looks.Settle(w);
        for (int i = 0; i < 3; i++) { KeyMessages.Down(w, key, held: true); }
        Assert.False(closed);
        KeyMessages.Down(w, key, held: false);
        Assert.True(closed);
    });

    [Fact]
    public void AScreenReaderPressesAButtonAtOnceWhileAKeyIsHeld() => Sta.Run(() =>
    {
        ConfirmWindow w = Question(goesAheadIsMain: true);
        Looks.ShowOutOfSight(w);
        _ = w.Activate();
        Assert.True(w.AYes.Focus());
        KeyMessages.Down(w, Key.Enter, held: true);
        Assert.False(w.Chosen);
        ((IInvokeProvider)new ButtonAutomationPeer(w.AYes).GetPattern(PatternInterface.Invoke)).Invoke();
        Looks.Settle(w);
        Assert.True(w.Chosen);
    });

    [Fact]
    public void TypingInATextBoxWithAKeyHeldGoesOnAndEnterThereDoesNotPressTheMainButton() => Sta.Run(() =>
    {
        int pressed = 0;
        TextBox line = new(), page = new() { AcceptsReturn = true };
        PasswordBox secret = new();
        Button main = new() { Content = "Save", IsDefault = true };
        main.Click += (_, _) => pressed++;
        Window w = new()
        {
            Content = new StackPanel { Children = { line, page, secret, main } },
            Width = 300,
            Height = 300,
            ShowInTaskbar = false
        };
        BrandWindow.Prepare(w);
        Looks.ShowOutOfSight(w);
        _ = w.Activate();
        Assert.True(line.Focus());
        KeyMessages.Down(w, Key.D7, held: false);
        string typed = line.Text;   // what the key types is the keyboard layout's affair
        Assert.NotEmpty(typed);
        KeyMessages.Down(w, Key.D7, held: true);
        KeyMessages.Down(w, Key.Space, held: true);
        KeyMessages.Down(w, Key.Space, held: true);
        Assert.Equal(typed + typed + "  ", line.Text);
        KeyMessages.Down(w, Key.Enter, held: true);
        Assert.Equal(0, pressed);
        KeyMessages.Down(w, Key.Enter, held: false);
        Assert.Equal(1, pressed);
        Assert.True(secret.Focus());
        KeyMessages.Down(w, Key.Space, held: true);
        Assert.Equal(1, secret.SecurePassword.Length);
        Assert.True(page.Focus());
        KeyMessages.Down(w, Key.Enter, held: true);
        KeyMessages.Down(w, Key.Enter, held: true);
        Assert.Equal(3, page.LineCount);
        Assert.Equal(1, pressed);
        w.Close();
    });

    [Fact]
    public void AWindowBuiltWithNoApplicationLookWearsOneOfItsOwnInTheColoursWindowsAsksFor() => Sta.Run(() =>
    {
        Assert.False(BrandWindow.AppHasLook);   // a test has no App.xaml
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark })
        {
            using IDisposable forced = BrandTheme.Force(mode);
            Window w = new();
            BrandWindow.Prepare(w);
            Assert.NotNull(w.TryFindResource(BrandWindow.WindowStyle));
            Color expected = Assert.IsType<SolidColorBrush>(BrandTheme.Tokens(mode)["Brand.Window"]).Color;
            Assert.Equal(expected, Assert.IsType<SolidColorBrush>(w.FindResource("Brand.Window")).Color);
            w.Close();
        }
    });

    [Fact]
    public void ColouringTheTitleBarNeverThrowsWhetherOrNotTheWindowHasAHandleYet() => Sta.Run(() =>
    {
        Window w = new();
        BrandWindow.Prepare(w);
        BrandWindow.ColourTitleBar(w, hideTitle: true);
        Looks.ShowOutOfSight(w);
        BrandWindow.ColourTitleBar(w, hideTitle: false);
        w.Close();
    });

    [Fact]
    public void AWindowMadeBeforeHighContrastIsSwitchedAndShownAfterItHasTheTitleBarOfTheSetWindowsAsksForWhenItIsShown() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = BrandTitleBar.Watch(set), light = BrandTheme.Force(BrandMode.Light);
        Shown(on: true);
        Shown(on: false);

        void Shown(bool on)
        {
            Window w;
            using (Contrast.Force(!on))   // made, and its title bar asked for, in one set
            {
                w = new Window();
                BrandWindow.Prepare(w);
                BrandWindow.ColourTitleBar(w, hideTitle: true);
            }
            try
            {
                using IDisposable now = Contrast.Force(on);     // high contrast switched before it is shown, with no report reaching it yet
                Looks.ShowOutOfSight(w);
                IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                (IntPtr, int, int, int)[] its = set.Where(s => s.Window == handle && s.Attribute == BrandTitleBar.AttributeCaptionColor)
                    .ToArray();
                Assert.NotEmpty(its);
                // never drawn in the set it was made in
                Assert.All(its, s => Assert.Equal(on ? BrandTitleBar.Default : BrandTitleBar.LightSky, s.Item3));
            }
            finally { w.Close(); }
        }
    });
}
