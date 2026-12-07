// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The design system's controls (issue #4): what a screen reader is told, and the one motion the family has.</summary>
public sealed class BrandControlTests
{
    private static Border Host(params UIElement[] children)
    {
        Border host = new();
        BrandTheme.Use(host, BrandMode.Light);
        StackPanel panel = new();
        foreach (UIElement c in children) { _ = panel.Children.Add(c); }
        host.Child = panel;
        host.Measure(new Size(600, 600));
        host.Arrange(new Rect(0, 0, 600, 600));
        host.UpdateLayout();
        return host;
    }

    [Theory]
    [InlineData(SummaryLevel.Good, "Working")]
    [InlineData(SummaryLevel.Paused, "Not helping right now")]
    [InlineData(SummaryLevel.Warning, "Working, with a warning")]
    [InlineData(SummaryLevel.Problem, "Not working")]
    public void TheHeroTellsAScreenReaderTheHeadlineTheLineAndTheLevel(SummaryLevel level, string status) => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = level, Headline = "Helping 3 people", Line = "Waiting for someone to connect." };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        _ = Host(hero);
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(hero);
        Assert.Equal("Helping 3 people. Waiting for someone to connect.", peer.GetName());
        Assert.Equal(status, peer.GetItemStatus());
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(hero));
        Assert.Equal(AutomationControlType.Text, peer.GetAutomationControlType());
        Assert.True(peer.IsControlElement());
    });

    [Fact]
    public void TheHeroNamesOnlyTheHeadlineWhenThereIsNoLine() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = "Paused" };
        Assert.Equal("Paused", UIElementAutomationPeer.CreatePeerForElement(hero).GetName());
    });

    [Theory]
    [InlineData("Checking…", "It will be a moment.", "Checking… It will be a moment.")]   // not "Checking…. It will be a moment."
    [InlineData("Paused.", "Continue when you are ready.", "Paused. Continue when you are ready.")]
    [InlineData("Paused", "Continue when you are ready.", "Paused. Continue when you are ready.")]
    public void TheHeroNameDoesNotDoublePunctuation(string headline, string line, string name) => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = headline, Line = line };
        Assert.Equal(name, UIElementAutomationPeer.CreatePeerForElement(hero).GetName());
    });

    [Fact]
    public void TheHeroAnnouncesAChangeOnceNotOncePerPropertyAndNothingWhenNothingChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = "Paused", Line = "Continue when you are ready." };
        Window window = new() { Content = hero };
        Looks.ShowOutOfSight(window);                             // a hero that is not on screen says nothing
        _ = UIElementAutomationPeer.CreatePeerForElement(hero);   // a screen reader has asked about it
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        hero.Level = SummaryLevel.Good;                           // a new state sets the three one after the other
        hero.Line = string.Empty;
        hero.Headline = "Ready to share";
        Assert.True(Sta.Until(() => heard.Count > 0));
        Assert.Same(hero, Assert.Single(heard));                  // one announcement, once they are all in
        Assert.False(Sta.Until(() => heard.Count > 1, TimeSpan.FromMilliseconds(300)));
        hero.Headline = "Ready to share";                         // the same again: not a change, and nothing is said
        Assert.False(Sta.Until(() => heard.Count > 1, TimeSpan.FromMilliseconds(300)));
        hero.Headline = "Paused";
        Assert.True(Sta.Until(() => heard.Count == 2));
        window.Close();
    });

    [Fact]
    public void AChangeOfCountAloneIsNotAnnouncedButAChangeOfWhatItSaysIs() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        StatusHero hero = new() { Level = SummaryLevel.Good, Headline = "Helping 3 people", Line = "Sharing now." };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        Window window = new() { Content = hero, Width = 300, Height = 300 };
        BrandTheme.Use(window, BrandMode.Light);
        Looks.ShowOutOfSight(window);
        _ = UIElementAutomationPeer.CreatePeerForElement(hero);
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        hero.Headline = "Helping 4 people";                       // the reading changed, as it does every few seconds
        Assert.True(Sta.Until(() => heard.Count == 1));           // the first state it is shown in is said once
        hero.Headline = "Helping 12 people";
        hero.Headline = "Helping 5 people";
        Assert.False(Sta.Until(() => heard.Count > 1, TimeSpan.FromMilliseconds(400)), "a new number alone was announced");
        Assert.Equal("Helping 5 people. Sharing now.", UIElementAutomationPeer.CreatePeerForElement(hero).GetName());   // the name still holds the current figure
        hero.Line = "Waiting for someone to connect.";            // other words
        Assert.True(Sta.Until(() => heard.Count == 2));
        hero.Level = SummaryLevel.Warning;                        // another state
        Assert.True(Sta.Until(() => heard.Count == 3));
        window.Close();
    });

    [Fact]
    public void TheEmblemGrowsWithTheTextButNeverPastOneAndAHalfTimes() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Good, Headline = "Ready to share" };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        Border host = Host(hero);
        FrameworkElement emblem = (FrameworkElement)hero.Template.FindName("AEmblem", hero);
        double Height()
        {
            host.UpdateLayout();
            return emblem.TransformToAncestor(host).TransformBounds(new Rect(emblem.RenderSize)).Height;
        }
        Assert.Equal(104, Height(), 0.5);
        using (TextScale.Force(125)) { Assert.Equal(130, Height(), 0.5); }            // follows the text up to its limit
        using (TextScale.Force(150)) { Assert.Equal(156, Height(), 0.5); }
        using (TextScale.Force(225)) { Assert.Equal(156, Height(), 0.5); }            // and no further: at the biggest text it would push the words off the window
    });

    [Fact]
    public void AZoomWithNoLimitFollowsTheTextAllTheWayAndALimitCanComeAfterIt() => Sta.Run(() =>
    {
        Border shape = new() { Width = 10, Height = 10 };
        TextScale.SetZoom(shape, true);
        using (TextScale.Force(225)) { Assert.Equal(2.25, ((ScaleTransform)shape.LayoutTransform).ScaleX, 0.001); }
        TextScale.SetZoomLimit(shape, 1.5);                                            // set after the zoom: it binds again with the limit
        using (TextScale.Force(225)) { Assert.Equal(1.5, ((ScaleTransform)shape.LayoutTransform).ScaleX, 0.001); }
        using (TextScale.Force(125)) { Assert.Equal(1.25, ((ScaleTransform)shape.LayoutTransform).ScaleY, 0.001); }
        TextScale.SetZoomLimit(shape, 0);
        using (TextScale.Force(225)) { Assert.Equal(2.25, ((ScaleTransform)shape.LayoutTransform).ScaleX, 0.001); }
    });

    [Fact]
    public void TheHaloBreathesOnlyWhileTheStateIsGood() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused };
        Assert.False(hero.Breathes);
        hero.Level = SummaryLevel.Good;
        Assert.True(hero.Breathes);
        hero.Level = SummaryLevel.Problem;
        Assert.False(hero.Breathes);
    });

    [Fact]
    public void ATileIsReadFigureFirstThenWhatItCounts() => Sta.Run(() =>
    {
        StatTile tile = new() { Header = "Today", Content = "5 connections", Detail = "350 KB" };
        Assert.Equal("5 connections, Today, 350 KB", UIElementAutomationPeer.CreatePeerForElement(tile).GetName());
        tile.Detail = string.Empty;
        Assert.Equal("5 connections, Today", UIElementAutomationPeer.CreatePeerForElement(tile).GetName());
    });

    [Fact]
    public void ANameTheAppGivesATileIsWhatIsRead() => Sta.Run(() =>
    {
        // the number and its unit are one phrase to a person ("5 connections"), though the tile draws the number large and the unit small
        StatTile tile = new() { Header = "Today", Content = "5", Detail = "connections · 350 KB" };
        Assert.Equal("5, Today, connections · 350 KB", UIElementAutomationPeer.CreatePeerForElement(tile).GetName());
        System.Windows.Automation.AutomationProperties.SetName(tile, "5 connections, Today, 350 KB");
        Assert.Equal("5 connections, Today, 350 KB", UIElementAutomationPeer.CreatePeerForElement(tile).GetName());
    });

    [Theory]
    [InlineData("Brand.Style.Header")]
    [InlineData("Brand.Style.Banner")]
    public void WhereWindowsCannotColourATitleBarTheBandLeavesItsNameToTheTitleBarAndKeepsItsMarkAndLinks(string style) => Sta.Run(() =>
    {
        // sgc-labs/Chappaai#249: before Windows 11 the title bar shows the window's title, so the band must not say the name a second time
        (bool older, bool shown)[] cases = [(false, true), (true, false)];
        foreach ((bool older, bool shown) in cases)
        {
            using IDisposable pretend = older ? BrandTitleBar.PretendOlderWindows() : BrandTitleBar.Watch([]);   // Watch takes any Windows as one that can colour it
            Button settings = new() { Content = "Settings" };
            Border mark = new() { Width = 24, Height = 24 };
            BrandHeader header = new() { Title = "Puddle Jumper", Mark = mark, Actions = settings };
            header.SetResourceReference(FrameworkElement.StyleProperty, style);
            _ = Host(header);
            header.ApplyTemplate();
            Assert.Equal(shown, header.ShowName);
            TextBlock name = Assert.IsType<TextBlock>(header.Template.FindName("AName", header));
            Assert.Equal(shown ? Visibility.Visible : Visibility.Collapsed, name.Visibility);
            Assert.Equal("Puddle Jumper", header.Title);   // still the band's title, for what reads it
            Assert.True(mark.ActualWidth > 0);
            Assert.True(settings.ActualWidth > 0);
        }
    });

    [Theory]
    [InlineData("Brand.Style.Header")]
    [InlineData("Brand.Style.Banner")]
    public void InHighContrastTheBandOfAWindowThatHidesItsTitleLeavesItsNameToWindowsTitleBarAndGetsItBackAfter(string style) => Sta.Run(() =>
    {
        // sgc-shared#1: in high contrast the title bar is Windows' own and shows the title, so the band must not say the name a second time
        using IDisposable colourable = BrandTitleBar.Watch([]);
        BrandHeader header = new() { Title = "Puddle Jumper", Mark = new Border { Width = 24, Height = 24 } };
        header.SetResourceReference(FrameworkElement.StyleProperty, style);
        BrandHeader other = new() { Title = "Puddle Jumper" };   // a window that did not ask to hide its title keeps its band's name
        Window window = new() { Content = new StackPanel { Children = { header } }, Title = "Puddle Jumper", Width = 300, Height = 200, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        Window plain = new() { Content = other, Width = 300, Height = 200, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        BrandTheme.Use(window, BrandMode.Dark);
        try
        {
            window.Show();
            plain.Show();
            header.ApplyTemplate();
            TextBlock name = Assert.IsType<TextBlock>(header.Template.FindName("AName", header));
            (BrandMode mode, bool shown)[] steps = [(BrandMode.Dark, true), (BrandMode.HighContrast, false), (BrandMode.Light, true), (BrandMode.HighContrast, false), (BrandMode.Dark, true)];
            foreach ((BrandMode mode, bool shown) in steps)
            {
                BrandTitleBar.Apply(window, mode, hideTitle: true);
                BrandTitleBar.Apply(plain, mode);
                window.UpdateLayout();
                Assert.Equal(shown, header.ShowName);
                Assert.Equal(shown ? Visibility.Visible : Visibility.Collapsed, name.Visibility);
                Assert.True(other.ShowName);
                Assert.Equal("Puddle Jumper", window.Title);   // the window keeps its title for the taskbar and screen readers
            }

            // reached however it arrives: a band added while high contrast is on, and one a template makes
            BrandTitleBar.Apply(window, BrandMode.HighContrast, hideTitle: true);
            BrandHeader later = new() { Title = "Puddle Jumper" };
            ContentControl templated = new() { Content = new object(), ContentTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(BrandHeader)) } };
            BrandHeader chosen = new() { Title = "Puddle Jumper", ShowName = false };   // an app's own choice to leave the name out
            ((StackPanel)window.Content).Children.Add(later);
            ((StackPanel)window.Content).Children.Add(templated);
            ((StackPanel)window.Content).Children.Add(chosen);
            window.UpdateLayout();
            BrandHeader made = Assert.Single(Below<BrandHeader>(templated));
            Assert.False(later.ShowName);
            Assert.False(made.ShowName);
            BrandTitleBar.Apply(window, BrandMode.Dark, hideTitle: true);
            window.UpdateLayout();
            Assert.True(later.ShowName);
            Assert.True(made.ShowName);
            Assert.False(chosen.ShowName);   // never forced back on
        }
        finally
        {
            window.Close();
            plain.Close();
        }
    });

    [Fact]
    public void AWindowWhoseBandShowsTheMarkHasNoSmallIconOrTitleDrawnInItsTitleBarExceptInHighContrast() => Sta.Run(() =>
    {
        // sgc-labs/PuddleJumper#104: Windows' small icon sat right above the band's larger mark
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable colourable = BrandTitleBar.Watch(set);
        Window window = new() { Title = "Puddle Jumper", Width = 100, Height = 100, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        Window plain = new() { Title = "Settings", Width = 100, Height = 100, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        try
        {
            window.Show();
            plain.Show();
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            IntPtr plainHandle = new System.Windows.Interop.WindowInteropHelper(plain).Handle;
            (BrandMode mode, int flags)[] steps = [(BrandMode.Dark, BrandTitleBar.NoCaptionNoIcon), (BrandMode.HighContrast, 0), (BrandMode.Light, BrandTitleBar.NoCaptionNoIcon)];
            foreach ((BrandMode mode, int flags) in steps)
            {
                BrandTitleBar.Apply(window, mode, hideTitle: true);
                BrandTitleBar.Apply(plain, mode);
                (IntPtr _, int _, int value, int result) = set.Last(s => s.Window == handle && s.Attribute == BrandTitleBar.AttributeNonClientFlags);
                Assert.Equal(flags, value);
                Assert.Equal(0, result);   // Windows took it
                Assert.DoesNotContain(set, s => s.Window == plainHandle && s.Attribute == BrandTitleBar.AttributeNonClientFlags);   // a window with no band keeps its icon and title
                Assert.Equal("Puddle Jumper", window.Title);   // the taskbar, Alt+Tab and screen readers still have it
            }
        }
        finally
        {
            window.Close();
            plain.Close();
        }
    });

    [Theory]
    [InlineData(19045, true)]    // Windows 10 22H2
    [InlineData(19041, true)]    // Windows 10 version 2004, the first with Windows' own dark title bar
    [InlineData(18363, false)]   // Windows 10 version 1909: left as it is
    public void OnWindows10TheTitleBarIsWindowsOwnDarkOneAndIsNotColoured(int build, bool darkens) => Sta.Run(() =>
    {
        // sgc-labs/sgc-shared#40: Windows 10 takes no caption colours, so its title bar was white above the dark band in light and dark mode alike
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable windows10 = BrandTitleBar.Pretend(build, set);
        Assert.False(BrandTitleBar.IsSupported);   // still no colours: the band leaves the name to Windows' title bar
        Window window = new() { Title = "Puddle Jumper", Width = 100, Height = 100, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        try
        {
            window.Show();
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            (BrandMode mode, int dark)[] steps = [(BrandMode.Light, 1), (BrandMode.Dark, 1), (BrandMode.HighContrast, 0), (BrandMode.Dark, 1)];
            foreach ((BrandMode mode, int dark) in steps)
            {
                set.Clear();
                BrandTitleBar.Apply(window, mode, hideTitle: true);
                if (!darkens)
                {
                    Assert.Empty(set);
                    continue;
                }

                (IntPtr Window, int Attribute, int Value, int Result) only = Assert.Single(set);   // dark or Windows' own, and nothing else
                Assert.Equal((handle, BrandTitleBar.AttributeUseImmersiveDarkMode, dark), (only.Window, only.Attribute, only.Value));
                Assert.Equal(0, only.Result);   // Windows took it (this PC's Windows is newer, and takes the attribute too)
            }
        }
        finally
        {
            window.Close();
        }
    });

    private static IEnumerable<T> Below<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) { yield return found; }
            foreach (T deeper in Below<T>(child)) { yield return deeper; }
        }
    }

    [Fact]
    public void TheHeaderHoldsTheAppsMarkNameAndLinks() => Sta.Run(() =>
    {
        Button settings = new() { Content = "Settings" };
        BrandHeader header = new() { Title = "Puddle Jumper", Mark = new Border { Width = 24, Height = 24 }, Actions = settings };
        header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Header");
        _ = Host(header);
        header.ApplyTemplate();
        Assert.Equal("Puddle Jumper", header.Title);
        Assert.True(header.ActualHeight >= 48);
        Assert.Same(settings, header.Actions);
    });

    [Fact]
    public void ABreathingElementAnimatesWhileWindowsAllowsMotionAndStopsWhenAsked() => Sta.Run(() =>
    {
        Border halo = new() { Width = 40, Height = 40 };
        BrandMotion.SetBreathe(halo, true);
        Window window = new() { Content = halo, Width = 200, Height = 200, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        try
        {
            window.Show();
            window.UpdateLayout();
            ScaleTransform scale = Assert.IsType<ScaleTransform>(halo.RenderTransform);
            Assert.Equal(!MotionPreference.PrefersStill(), scale.HasAnimatedProperties);   // still when Windows says to be still (RDP, animations off), else it moves
            BrandMotion.SetBreathe(halo, false);
            Assert.False(scale.HasAnimatedProperties);
            Assert.Equal(1.0, halo.Opacity);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void TheTitleBarColoursOnlyAWindowThatIsShownAndNeverThrows() => Sta.Run(() =>
    {
        Window window = new() { Width = 100, Height = 100, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        try
        {
            window.Show();
            foreach (BrandMode mode in Enum.GetValues<BrandMode>()) { BrandTitleBar.Apply(window, mode); BrandTitleBar.Apply(window, mode, hideTitle: true); }
        }
        finally
        {
            window.Close();
        }
    });
}
