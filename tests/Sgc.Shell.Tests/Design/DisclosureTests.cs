// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// "Learn more" (<c>Brand.Style.Disclosure</c>): a screen reader is told expanded or collapsed, not on or off, and Enter and Space on its
/// header open and close it and never press the window's default button (in a consent window
/// that would agree to what the person only meant to read).
/// </summary>
[Trait("Tier", "Window")]
public sealed class DisclosureTests
{
    /// <summary>A window with a "Learn more" and a default button that counts presses.
    /// Disposing closes the window, so a failed test leaves none open.</summary>
    private sealed class Rig : IDisposable
    {
        public Rig()
        {
            Expander = new Disclosure
            {
                Header = "Learn more",
                Content = new TextBlock { Text = "The rest of it." },
                Margin = new Thickness(0, 0, 0, 8)
            };
            AutomationProperties.SetName(Expander, "Learn more about this");
            Default = new Button { Content = "Start sharing", IsDefault = true };
            Default.Click += (_, _) => Pressed++;
            StackPanel panel = new();
            _ = panel.Children.Add(Expander);
            _ = panel.Children.Add(Default);
            Window = new Window { Content = panel, Width = 300, Height = 200, ShowInTaskbar = false };
            BrandTheme.Use(Window, BrandMode.Light);
            Expander.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
            Looks.ShowOutOfSight(Window);
            Header = (ToggleButton)Expander.Template.FindName("AHeader", Expander);
            _ = Header.Focus();
        }

        public Window Window { get; }

        public Expander Expander { get; }

        public Button Default { get; }

        public ToggleButton Header { get; }

        public int Pressed { get; private set; }

        public void Dispose() => Window.Close();
    }

    [Fact]
    public void TheHeaderIsTheOneStopAndIsOurOwnToggle() => Sta.Run(() =>
    {
        using Rig r = new();
        Assert.IsType<DisclosureHeader>(r.Header);
        Assert.True(r.Header.IsTabStop && r.Header.Focusable);
        Assert.False(r.Expander.IsTabStop);
        Assert.Same(r.Header, Looks.Focused(r.Window));
    });

    [Fact]
    public void AScreenReaderIsToldExpandedOrCollapsedUnderTheNameTheWindowGaveAndNeverOnOrOff() => Sta.Run(() =>
    {
        using Rig r = new();
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(r.Header);
        Assert.Equal("Learn more about this", peer.GetName());
        Assert.Equal(AutomationControlType.Button, peer.GetAutomationControlType());
        Assert.Null(peer.GetPattern(PatternInterface.Toggle));                        // one way to say it, not two
        IExpandCollapseProvider provider =
            Assert.IsAssignableFrom<IExpandCollapseProvider>(peer.GetPattern(PatternInterface.ExpandCollapse));
        Assert.Equal(ExpandCollapseState.Collapsed, provider.ExpandCollapseState);
        Assert.False(r.Expander.IsExpanded);
        provider.Expand();                                                            // what a screen reader's press does
        Assert.True(r.Expander.IsExpanded);
        Assert.Equal(ExpandCollapseState.Expanded, provider.ExpandCollapseState);
        provider.Collapse();
        Assert.False(r.Expander.IsExpanded);
        Assert.Equal(ExpandCollapseState.Collapsed, provider.ExpandCollapseState);
    });

    private static IEnumerable<AutomationPeer> Tree(AutomationPeer peer)
    {
        foreach (AutomationPeer child in peer.GetChildren() ?? [])
        {
            yield return child;
            foreach (AutomationPeer inner in Tree(child)) { yield return inner; }
        }
    }

    [Fact]
    public void TheHeaderSaysItsNameOnceAndHasNoTextUnderItThatSaysItAgain() => Sta.Run(() =>
    {
        using Rig r = new();
        AutomationPeer header = UIElementAutomationPeer.CreatePeerForElement(r.Header);
        Assert.Equal("Learn more about this", header.GetName());
        Assert.Null(header.GetChildren());   // its words are its name: the text inside it was a third mention
        List<AutomationPeer> tree = [.. Tree(UIElementAutomationPeer.CreatePeerForElement(r.Window))];
        // the header's own text
        Assert.DoesNotContain(tree, p => p.GetAutomationControlType() == AutomationControlType.Text && p.GetName() == "Learn more");
        // one button of that name
        Assert.Single(tree,
            p => p.IsControlElement()
                && p.GetAutomationControlType() == AutomationControlType.Button
                && p.GetName() == "Learn more about this");
        Assert.Single(tree, p => p.GetClassName() == nameof(DisclosureHeader));
        // the expander around the header is not a second thing to meet: not a control, not a stop, no name and no open and close of its own
        AutomationPeer group = Assert.Single(tree, p => p.GetClassName() == nameof(Disclosure));
        Assert.False(group.IsControlElement());
        Assert.False(group.IsContentElement());
        Assert.False(group.IsKeyboardFocusable());
        Assert.Equal(string.Empty, group.GetName());
        Assert.Null(group.GetPattern(PatternInterface.ExpandCollapse));
        Assert.False(r.Expander.Focusable);
        Assert.DoesNotContain(Looks.ControlView(r.Window),
            p => p.GetAutomationControlType() == AutomationControlType.Group && p.GetName() == "Learn more about this");
    });

    [Fact]
    public void TheHeaderIsTheOnlyElementOfItsNameInTheTreeAScreenReaderWalksAndTheOnlyTabStop() => Sta.Run(() =>
    {
        using Rig r = new();
        List<AutomationPeer> view = Looks.ControlView(r.Window);
        AutomationPeer one = Assert.Single(view, p => p.GetName() == "Learn more about this");
        Assert.Equal(nameof(DisclosureHeader), one.GetClassName());
        Assert.True(one.IsKeyboardFocusable());
        _ = Assert.IsAssignableFrom<IExpandCollapseProvider>(one.GetPattern(PatternInterface.ExpandCollapse));
        // not even a hidden second one the keyboard could be on
        Assert.Single(Looks.RawView(r.Window), p => p.GetName() == "Learn more about this" && p.IsKeyboardFocusable());
        List<IInputElement> stops = Looks.TabStops(r.Window);
        _ = Assert.Single(stops, s => ReferenceEquals(s, r.Header) || (s is DependencyObject d && r.Expander.IsAncestorOf(d)));
        Assert.DoesNotContain(r.Expander, stops);
    });

    [Fact]
    public void LearnMoreInTheProgressWindowIsOneButtonAndOneTabStop() => Sta.Run(() =>
    {
        ProgressWindow w = new();
        Looks.ShowOutOfSight(w);
        w.End(new Sgc.Core.ElevatedResult(false, Sgc.Core.ElevatedLauncher.NotProtected, true));
        Looks.Settle(w);
        Assert.True(w.AMore.IsVisible);
        AutomationPeer one = Assert.Single(Looks.ControlView(w), p => p.GetName() == "Learn more");
        Assert.Equal(AutomationControlType.Button, one.GetAutomationControlType());
        Assert.True(one.IsKeyboardFocusable());
        _ = Assert.IsAssignableFrom<IExpandCollapseProvider>(one.GetPattern(PatternInterface.ExpandCollapse));
        Assert.Single(Looks.RawView(w), p => p.GetName() == "Learn more" && p.IsKeyboardFocusable());
        _ = Assert.Single(Looks.TabStops(w), s => s is DependencyObject d && (ReferenceEquals(d, w.AMore) || w.AMore.IsAncestorOf(d)));
        w.Close();
    });

    [Fact]
    public void WithoutAGivenNameTheHeaderIsNamedByItsWords() => Sta.Run(() =>
    {
        using Rig r = new();
        r.Expander.ClearValue(AutomationProperties.NameProperty);
        Assert.Equal("Learn more", UIElementAutomationPeer.CreatePeerForElement(r.Header).GetName());
    });

    [Fact]
    public void ADisabledDisclosureCannotBeOpenedByAScreenReader() => Sta.Run(() =>
    {
        using Rig r = new();
        r.Header.IsEnabled = false;
        IExpandCollapseProvider provider = (IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(r.Header)
            .GetPattern(PatternInterface.ExpandCollapse)!;
        _ = Assert.Throws<ElementNotEnabledException>(provider.Expand);
        Assert.False(r.Expander.IsExpanded);
    });

    [Fact]
    public void AChangeOfStateIsToldToAScreenReaderThatIsListening() => Sta.Run(() =>
    {
        using Rig r = new();
        _ = UIElementAutomationPeer.CreatePeerForElement(r.Header);
        List<(ExpandCollapseState Was, ExpandCollapseState Now)> told = [];
        using IDisposable watch = DisclosureHeader.Watch(told);
        r.Expander.IsExpanded = true;
        r.Expander.IsExpanded = false;
        Assert.Equal([(ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded),
            (ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed)], told);
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void EnterAndSpaceOnTheHeaderOpenAndCloseItAndPressNothingElse(Key key) => Sta.Run(() =>
    {
        using Rig r = new();
        Assert.True(Looks.Press(r.Window, key));              // the header handled the key itself
        Assert.True(r.Expander.IsExpanded);
        Assert.Equal(0, r.Pressed);                           // the default button was not offered it
        Assert.True(Looks.Press(r.Window, key));
        Assert.False(r.Expander.IsExpanded);
        Assert.Equal(0, r.Pressed);
    });

    /// <summary>A key pressed and let go on the header, all four halves, as a keyboard sends them;
    /// true when the down half was handled.</summary>
    private static bool PressAndRelease(Rig r, Key key)
    {
        PresentationSource source = PresentationSource.FromVisual(r.Window)!;
        KeyEventArgs down = new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        r.Header.RaiseEvent(down);
        down.RoutedEvent = Keyboard.KeyDownEvent;   // the bubbling half is raised even when the tunnelling half was handled, as WPF does
        r.Header.RaiseEvent(down);
        KeyEventArgs up = new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyUpEvent };
        r.Header.RaiseEvent(up);
        up.RoutedEvent = Keyboard.KeyUpEvent;
        r.Header.RaiseEvent(up);
        return down.Handled;
    }

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void APressAndReleaseOfTheKeyOpensItOnceAndAnotherClosesIt(Key key) => Sta.Run(() =>
    {
        // the whole key, let go as well: opened on the way down and not again (or shut) on the way up
        using Rig r = new();
        Assert.True(PressAndRelease(r, key));
        Assert.True(r.Expander.IsExpanded);
        Assert.True(PressAndRelease(r, key));
        Assert.False(r.Expander.IsExpanded);
        Assert.Equal(0, r.Pressed);
    });

    /// <summary>
    /// Sends repeated key-downs. <see cref="KeyEventArgs.IsRepeat"/> has no public setter, so it is set the way the keyboard device sets
    /// it. True when every one was handled.
    /// </summary>
    private static bool Repeat(Rig r, Key key, int times)
    {
        PresentationSource source = PresentationSource.FromVisual(r.Window)!;
        bool handled = true;
        for (int i = 0; i < times; i++)
        {
            KeyEventArgs down = new(Keyboard.PrimaryDevice, source, Environment.TickCount,
                key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            MethodInfo? setRepeat = typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(setRepeat);
            _ = setRepeat.Invoke(down, [true]);
            Assert.True(down.IsRepeat);   // so the test below cannot pass by sending plain presses
            r.Header.RaiseEvent(down);
            down.RoutedEvent = Keyboard.KeyDownEvent;
            r.Header.RaiseEvent(down);
            handled &= down.Handled;
        }
        return handled;
    }

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void AHeldKeyOpensItOnceAndItsRepeatsNeitherShutItNorReachTheDefaultButton(Key key) => Sta.Run(() =>
    {
        // the first down half opens it; the repeats that follow while the key is held are taken
        // (so the default button never sees them) and change nothing
        using Rig r = new();
        PresentationSource source = PresentationSource.FromVisual(r.Window)!;
        KeyEventArgs first = new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        r.Header.RaiseEvent(first);
        Assert.True(first.Handled);
        Assert.True(r.Expander.IsExpanded);
        Assert.True(Repeat(r, key, 3));   // an odd number, so a header that acted on each repeat would end up shut
        Assert.True(r.Expander.IsExpanded);
        Assert.Equal(0, r.Pressed);
    });

    [Fact]
    public void EnterOpensItAndPressesNothingElseEvenWhereAButtonWouldLeaveEnterToTheWindow() => Sta.Run(() =>
    {
        // A button takes Enter only while KeyboardNavigation.AcceptsReturn is true for it (its default); a stock toggle button told
        // otherwise lets Enter go on to the window's default button. The header takes Enter itself, before any of that is asked.
        using Rig r = new();
        KeyboardNavigation.SetAcceptsReturn(r.Header, false);
        Assert.True(Looks.Press(r.Window, Key.Enter));
        Assert.True(r.Expander.IsExpanded);
        Assert.Equal(0, r.Pressed);
    });

    [Fact]
    public void AStockToggleButtonPassesEnterToTheDefaultButton() => Sta.Run(() =>
    {
        Window window = new() { Width = 300, Height = 200, ShowInTaskbar = false };
        int pressed = 0;
        Button defaultButton = new() { Content = "Start sharing", IsDefault = true };
        defaultButton.Click += (_, _) => pressed++;
        ToggleButton plain = new() { Content = "Learn more" };
        KeyboardNavigation.SetAcceptsReturn(plain, false);
        StackPanel panel = new();
        _ = panel.Children.Add(plain);
        _ = panel.Children.Add(defaultButton);
        window.Content = panel;
        try
        {
            Looks.ShowOutOfSight(window);
            _ = plain.Focus();
            _ = Looks.Press(window, Key.Enter);
            Assert.Equal(1, pressed);
            Assert.False(plain.IsChecked == true);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void EnterOnACheckBoxPressesTheDefaultButton() => Sta.Run(() =>
    {
        // the control: a check box in the same place (a stock toggle button handles Enter itself, a check box does not), so the window's
        // default button gets the key. The test above is not vacuous: Press does reach a default button.
        Window window = new() { Width = 300, Height = 200, ShowInTaskbar = false };
        int pressed = 0;
        Button defaultButton = new() { Content = "Start sharing", IsDefault = true };
        defaultButton.Click += (_, _) => pressed++;
        CheckBox plain = new() { Content = "Learn more" };
        StackPanel panel = new();
        _ = panel.Children.Add(plain);
        _ = panel.Children.Add(defaultButton);
        window.Content = panel;
        try
        {
            Looks.ShowOutOfSight(window);
            _ = plain.Focus();
            _ = Looks.Press(window, Key.Enter);
            Assert.Equal(1, pressed);
        }
        finally { window.Close(); }
    });

    /// <summary>
    /// Under a centred statement (the main window, About, the setup window, the helper's progress) the header is centred, and opening it
    /// moves it not at all: it stays under the pointer that pressed it. By default it sits at the left, as before.
    /// </summary>
    [Theory]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Left)]
    public void OpeningItLeavesTheHeaderWhereItWas(HorizontalAlignment header) => Sta.Run(() =>
    {
        Disclosure more = new()
        {
            Header = "Learn more",
            Content = new TextBlock
            {
                Text = "A line of text that is a good deal wider than the header above it, as Learn more's text always is.",
                TextWrapping = TextWrapping.Wrap
            },
        };
        if (header == HorizontalAlignment.Center) { more.HorizontalContentAlignment = HorizontalAlignment.Center; }
        StackPanel panel = new() { Width = 400 };
        _ = panel.Children.Add(new TextBlock { Text = "One statement", HorizontalAlignment = HorizontalAlignment.Center });
        _ = panel.Children.Add(more);
        Window window = new() { Content = panel, SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false };
        BrandTheme.Use(window, BrandMode.Light);
        more.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        try
        {
            Looks.ShowOutOfSight(window);
            ToggleButton h = (ToggleButton)more.Template.FindName("AHeader", more);
            Point Where() => h.TransformToAncestor(panel).Transform(new Point(0, 0));
            Point closed = Where();
            double middle = (panel.ActualWidth - h.ActualWidth) / 2;
            Assert.Equal(header == HorizontalAlignment.Center ? middle : 0, closed.X, 0.5);
            more.IsExpanded = true;
            window.UpdateLayout();
            Assert.Equal(closed, Where());
        }
        finally { window.Close(); }
    });
}
