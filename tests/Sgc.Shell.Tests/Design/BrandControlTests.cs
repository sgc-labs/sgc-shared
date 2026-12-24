// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The design system's controls: what a screen reader is told, and the one motion the family has.</summary>
[Trait("Tier", "Window")]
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
        Window window = new() { Content = Host(hero), Width = 300, Height = 300 };
        Looks.ShowOutOfSight(window);                             // what is not on show is not in what a screen reader sees
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(hero);
        Assert.Equal("Helping 3 people. Waiting for someone to connect.", peer.GetName());
        Assert.Equal(status, peer.GetItemStatus());
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(hero));
        Assert.Equal(AutomationControlType.Text, peer.GetAutomationControlType());
        Assert.True(peer.IsControlElement());
        window.Close();
    });

    [Fact]
    public void TheHeroNamesOnlyTheHeadlineWhenThereIsNoLine() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = "Paused" };
        Assert.Equal("Paused", UIElementAutomationPeer.CreatePeerForElement(hero).GetName());
    });

    [Fact]
    public void TheHeroSaysTheWholeSentenceInPlaceOfAShortLineButNeverALineThatIsNotOnShow() => Sta.Run(() =>
    {
        StatusHero hero = new()
        {
            Level = SummaryLevel.Problem,
            Headline = "It did not finish",
            Line = "Nothing was changed.",
            SpokenLine = "Nothing was changed, because the helper is not where it should be."
        };
        Assert.Equal("It did not finish. Nothing was changed, because the helper is not where it should be.",
            UIElementAutomationPeer.CreatePeerForElement(hero).GetName());
        hero.Line = string.Empty;   // no line on show: nothing under the headline is said either
        Assert.Equal("It did not finish", UIElementAutomationPeer.CreatePeerForElement(hero).GetName());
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
        Assert.True(Sta.Until(() => heard.Count == 1));           // the state it opens in (OpeningAnnouncementTests)
        heard.Clear();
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
        // the name still holds the current figure
        Assert.Equal("Helping 5 people. Sharing now.", UIElementAutomationPeer.CreatePeerForElement(hero).GetName());
        hero.Line = "Waiting for someone to connect.";            // other words
        Assert.True(Sta.Until(() => heard.Count == 2));
        hero.Level = SummaryLevel.Warning;                        // another state
        Assert.True(Sta.Until(() => heard.Count == 3));
        window.Close();
    });

    [Fact]
    public void TheDisclosureChevronGrowsWithTheTextAndStillTurns() => Sta.Run(() =>
    {
        Disclosure learn = new() { Header = "Learn more", Content = new TextBlock { Text = "More." } };
        learn.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        Border host = Host(learn);
        DisclosureHeader header = (DisclosureHeader)learn.Template.FindName("AHeader", learn);
        header.ApplyTemplate();
        FrameworkElement chevron = (FrameworkElement)header.Template.FindName("AChevron", header);
        double Width()
        {
            host.UpdateLayout();
            return chevron.TransformToAncestor(host).TransformBounds(new Rect(chevron.RenderSize)).Width;
        }
        double at100 = Width();
        Assert.True(at100 > 8);
        using (TextScale.Force(225)) { Assert.Equal(at100 * 2.25, Width(), 0.5); }     // the drawing grows with the words
        using (TextScale.Force(150)) { Assert.Equal(at100 * 1.5, Width(), 0.5); }
        // the turn is the chevron's own render transform, so it composes with the zoom around it
        BrandMotion.SetTurned(chevron, true);
        Assert.IsType<RotateTransform>(chevron.RenderTransform);
        Assert.IsType<ScaleTransform>(((FrameworkElement)chevron.Parent).LayoutTransform);
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void ASwitchIsAsTallAsAnInfoGlyphAndATextBoxKeepsTheControlHeightInProportionAtEveryTextSize(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        double factor = percent / 100.0;
        CheckBox toggle = new() { Content = "Pause on battery" };
        toggle.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Switch");
        System.Windows.Controls.Primitives.ToggleButton glyph = new();
        glyph.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.InfoGlyph");
        TextBox box = new() { Text = "10" };
        box.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.TextBox");
        Border host = Host(toggle, glyph, box);
        host.UpdateLayout();
        Assert.Equal(44 * factor, toggle.MinHeight, 0.01);
        Assert.Equal(glyph.ActualHeight, toggle.ActualHeight, 0.5);   // a row that ends in a switch is as tall as one that ends in a glyph
        Assert.Equal(36 * factor, box.MinHeight, 0.01);
        Assert.Equal(36 * factor, box.ActualHeight, 0.5);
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
        // and no further: at the biggest text it would push the words off the window
        using (TextScale.Force(225)) { Assert.Equal(156, Height(), 0.5); }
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

    [Theory]
    [InlineData(SummaryLevel.Good, "AShapeGood")]
    [InlineData(SummaryLevel.Paused, "AShapePaused")]
    [InlineData(SummaryLevel.Warning, "AShapeWarning")]
    [InlineData(SummaryLevel.Problem, "AShapeProblem")]
    public void WhileCheckingTheEmblemIsTheQuietRingWithNoStateShapeWhateverTheLevelAndTheWordsStay(SummaryLevel level,
        string shape) => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 12: checking is the shape-less ring and "Checking…",
        // never a spinner and never a state's shape before the state is known
        StatusHero hero = new() { Level = level, Checking = true, Headline = "Checking…" };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        Border host = Host(hero);
        Shape ring = (Shape)hero.Template.FindName("AEmblemRing", hero);
        Shape halo = (Shape)hero.Template.FindName("AHalo", hero);
        TextBlock headline = (TextBlock)hero.Template.FindName("AHeadline", hero);
        string[] shapes = ["AShapeGood", "AShapePaused", "AShapeWarning", "AShapeProblem"];
        Color Of(Brush brush) => ((SolidColorBrush)brush).Color;
        Color Token(string key) => ((SolidColorBrush)host.FindResource(key)).Color;

        Assert.Equal(Visibility.Visible, ring.Visibility);
        Assert.True(ring.ActualWidth > 0);
        // the quiet grey: the blue ring is the working state's alone (section 2.3)
        Assert.Equal(Token("Brand.Paused"), Of(ring.Stroke));
        Assert.Equal(Token("Brand.PausedTint"), Of(halo.Fill));
        Assert.All(shapes, s => Assert.Equal(Visibility.Collapsed, ((UIElement)hero.Template.FindName(s, hero)).Visibility));
        Assert.Equal(Visibility.Visible, headline.Visibility);
        Assert.Equal("Checking…", headline.Text);
        Assert.False(hero.Breathes);                                 // still: no loop while checking (sections 9.4 and 12)
        Assert.False(hero.LockIn());

        hero.Checking = false;                                       // the state is known: its own shape, and the level it kept
        host.UpdateLayout();
        Assert.Equal(Visibility.Visible, ((UIElement)hero.Template.FindName(shape, hero)).Visibility);
        Assert.Equal(level == SummaryLevel.Good, ring.Visibility == Visibility.Visible);
        if (level == SummaryLevel.Good) { Assert.Equal(Token("Brand.Blue"), Of(ring.Stroke)); }
        Assert.Equal(level == SummaryLevel.Good, hero.Breathes);
    });

    [Fact]
    public void WhileCheckingAScreenReaderHearsCheckingOrTheWindowsOwnWordsAndIsToldWhenItEnds() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        StatusHero hero = new() { Level = SummaryLevel.Paused, Checking = true, Headline = "Checking this PC…" };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        Window window = new() { Content = hero, Width = 300, Height = 300 };
        BrandTheme.Use(window, BrandMode.Light);
        Looks.ShowOutOfSight(window);
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(hero);
        Assert.Equal("Checking this PC…", peer.GetName());
        Assert.Equal(StatusHero.CheckingName, peer.GetItemStatus());   // not "Not helping right now": nothing is known yet
        hero.Status = "Checking…";
        Assert.Equal("Checking…", peer.GetItemStatus());
        hero.Status = string.Empty;
        List<UIElement> heard = [];
        using IDisposable watch = LiveRegion.Watch(heard);
        Assert.True(Sta.Until(() => heard.Count == 1));                 // what it opens on (OpeningAnnouncementTests)
        heard.Clear();
        hero.Checking = false;                                          // the same words, but the state is now known: that is news
        Assert.True(Sta.Until(() => heard.Count == 1));
        Assert.Equal(StatusHero.LevelName(SummaryLevel.Paused), peer.GetItemStatus());
        hero.Checking = true;
        Assert.True(Sta.Until(() => heard.Count == 2));
        window.Close();
    });

    [Fact]
    public void AStatementOrATileThatIsHiddenOrEmptyIsNotAStopForAScreenReader() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused };
        StatTile tile = new() { Header = string.Empty, Content = string.Empty };
        Window window = new() { Content = new StackPanel { Children = { hero, tile } }, Width = 300, Height = 300 };
        Looks.ShowOutOfSight(window);
        void Stops(bool expected, UIElement element)
        {
            AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(element);
            Assert.Equal(expected, peer.IsControlElement());
            Assert.Equal(expected, peer.IsContentElement());
        }
        Stops(false, hero);
        Stops(false, tile);
        hero.Headline = "Paused";
        tile.Content = "5 connections";
        Stops(true, hero);
        Stops(true, tile);
        hero.Visibility = tile.Visibility = Visibility.Collapsed;
        Stops(false, hero);
        Stops(false, tile);
        window.Close();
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

    [Fact]
    public void TheAboutBannerGivesTheMarkItsOwnTokensSquare() => Sta.Run(() =>
    {
        BrandHeader header = new() { Title = "Sample App", Mark = new Viewbox() };
        header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Banner");
        Border host = Host(header);
        host.UpdateLayout();
        double token = (double)host.FindResource("Brand.Size.Mark.About");
        FrameworkElement presented = (FrameworkElement)VisualTreeHelper.GetParent((DependencyObject)header.Mark);
        Assert.Equal((token, token), (presented.Width, presented.Height));
        Assert.True(token > (double)host.FindResource("Brand.Size.Mark.Setup"), "the largest mark of all");
    });

    [Fact]
    public void TheAboutBannersMarkGrowsWithTheTextButNeverPastOneAndAHalfTimes() => Sta.Run(() =>
    {
        Viewbox mark = new() { Child = new Ellipse { Width = 10, Height = 10, Stroke = Brushes.Gray } };
        BrandHeader header = new() { Title = "Sample App", Mark = mark };
        header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Banner");
        Border host = Host(header);
        double token = (double)host.FindResource("Brand.Size.Mark.About");
        double Height()
        {
            host.UpdateLayout();
            return mark.TransformToAncestor(host).TransformBounds(new Rect(mark.RenderSize)).Height;
        }
        Assert.Equal(token, Height(), 0.5);
        // follows the text up to its limit, as the hero's emblem does
        using (TextScale.Force(125)) { Assert.Equal(token * 1.25, Height(), 0.5); }
        using (TextScale.Force(150)) { Assert.Equal(token * 1.5, Height(), 0.5); }
        // and no further: at the biggest text it would push the About words below the fold
        using (TextScale.Force(225)) { Assert.Equal(token * 1.5, Height(), 0.5); }
        Assert.True(token * 1.5 > (double)host.FindResource("Brand.Size.Mark.Setup") * 2.25,
            "still the largest mark of all at every text size");
    });

    [Theory]
    [InlineData("Brand.Style.Header", "Brand.Size.Mark")]
    [InlineData("Brand.Style.Header.Setup", "Brand.Size.Mark.Setup")]
    public void TheBandGivesTheMarkItsTokensSquareWhichGrowsWithTheTextAndTheSetupBandGivesItTheLargerOne(string style,
        string size) => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 1.1: the setup window is the first thing a person sees, so its band carries the mark larger; the rest of
        // the band is the same made without a size, as an app's is
        Viewbox mark = new() { Child = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Stroke = Brushes.Gray } };
        BrandHeader header = new() { Title = "Sample App", Mark = mark };
        header.SetResourceReference(FrameworkElement.StyleProperty, style);
        Border host = Host(header);
        double token = (double)host.FindResource(size);
        Assert.Equal(token, header.MarkSize);
        Rect Placed()
        {
            host.UpdateLayout();
            return mark.TransformToAncestor(host).TransformBounds(new Rect(mark.RenderSize));
        }
        Assert.Equal(new Size(token, token), Placed().Size);                    // the mark fills its square
        using (TextScale.Force(225))
        {
            Rect big = Placed();
            Assert.Equal(token * 2.25, big.Width, 0.5);                          // and grows with the name beside it
            TextBlock name = (TextBlock)header.Template.FindName("AName", header);
            Rect words = name.TransformToAncestor(host).TransformBounds(new Rect(name.RenderSize));
            Assert.True(big.Top >= 0 && big.Bottom <= header.ActualHeight - 3, "the mark is inside the band, above its hairline");
            Assert.True(Math.Abs(((big.Top + big.Bottom) / 2) - ((words.Top + words.Bottom) / 2)) <= 1,
                "the name sits on the mark's middle");
        }
        Assert.Equal(36, (double)host.FindResource("Brand.Size.Mark"));        // the app windows' bands, as they were
        Assert.True((double)host.FindResource("Brand.Size.Mark.Setup") > (double)host.FindResource("Brand.Size.Mark"));
    });

    [Theory]
    [InlineData("Brand.Style.Header")]
    [InlineData("Brand.Style.Header.Setup")]
    [InlineData("Brand.Style.Banner")]
    public void OnEveryWindowsTheBandSaysTheNameAndKeepsItsMarkAndLinks(string style) => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 5: the band says the app's name on Windows 10 as on Windows 11 (the title bar above it leaves its own out)
        foreach (bool older in (bool[])[false, true])
        {
            // Watch takes any Windows as one that can colour it
            using IDisposable pretend = older ? BrandTitleBar.PretendOlderWindows() : BrandTitleBar.Watch([]);
            Button settings = new() { Content = "Settings" };
            Border mark = new() { Width = 24, Height = 24 };
            BrandHeader header = new() { Title = "Sample App", Mark = mark, Actions = settings };
            header.SetResourceReference(FrameworkElement.StyleProperty, style);
            _ = Host(header);
            header.ApplyTemplate();
            Assert.True(header.ShowName);
            TextBlock name = Assert.IsType<TextBlock>(header.Template.FindName("AName", header));
            Assert.Equal(Visibility.Visible, name.Visibility);
            Assert.Equal("Sample App", name.Text);
            Assert.True(mark.ActualWidth > 0);
            Assert.True(settings.ActualWidth > 0);
        }
    });

    /// <summary>DESIGN_SYSTEM.md section 4: the band's links are controls, 36 px tall at least, like every other button.</summary>
    [Fact]
    public void TheBandsLinksAreAsTallAsEveryOtherControl() => Sta.Run(() =>
    {
        Button link = new() { Content = "Settings" };
        link.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header");
        BrandHeader header = new() { Title = "Sample App", Actions = link };
        header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Header");
        _ = Host(header);
        Assert.Equal(36, (double)link.FindResource("Brand.Size.Control"));
        Assert.Equal(36, link.MinHeight);
        Assert.True(link.ActualHeight >= 36);
    });

    /// <summary>DESIGN_SYSTEM.md section 5, content reflows and never clips:
    /// in a narrow window with big text the band's name goes onto a second line beside the mark, whole.</summary>
    [Fact]
    public void InANarrowBandWithBigTextTheNameWrapsWholeAndIsNeverCutShort() => Sta.Run(() =>
    {
        using IDisposable colourable = BrandTitleBar.Watch([]);
        using (TextScale.Force(225))
        {
            Button settings = new() { Content = "Settings" };
            BrandHeader header = new()
            {
                Title = "Puddle Jumper Sample",
                Mark = new Border { Width = 24, Height = 24 },
                Actions = settings
            };
            header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Header");
            Window window = new()
            {
                Content = new StackPanel { Children = { header } },
                Title = "Sample App",
                Width = 300,
                Height = 400,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -5000,
                Top = -5000
            };
            BrandTheme.Use(window, BrandMode.Light);
            try
            {
                window.Show();
                header.ApplyTemplate();
                window.UpdateLayout();
                TextBlock name = Assert.IsType<TextBlock>(header.Template.FindName("AName", header));
                Assert.Equal(TextTrimming.None, name.TextTrimming);
                Assert.Equal(TextWrapping.Wrap, name.TextWrapping);
                double oneLine = name.FontSize * 1.6;
                Assert.True(name.ActualHeight > oneLine,
                    $"the name stayed on one line ({name.ActualHeight:0} px at {name.FontSize:0} px text)");
                Rect words = name.TransformToAncestor(header).TransformBounds(new Rect(name.RenderSize));
                Assert.True(words.Right <= header.ActualWidth + 0.5, "the name runs past the band");
            }
            finally { window.Close(); }
        }
    });

    [Theory]
    [InlineData("Brand.Style.Header")]
    [InlineData("Brand.Style.Banner")]
    public void InHighContrastTheBandStillSaysTheNameHoweverItArrivesAndAnAppMayStillLeaveItOut(string style) => Sta.Run(() =>
    {
        // The band says the name in every set; in high contrast the title bar above it leaves its own out, as in the others
        using IDisposable colourable = BrandTitleBar.Watch([]);
        BrandHeader header = new() { Title = "Sample App", Mark = new Border { Width = 24, Height = 24 } };
        header.SetResourceReference(FrameworkElement.StyleProperty, style);
        Window window = new()
        {
            Content = new StackPanel { Children = { header } },
            Title = "Sample App",
            Width = 300,
            Height = 200,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -5000,
            Top = -5000
        };
        BrandTheme.Use(window, BrandMode.Dark);
        try
        {
            window.Show();
            header.ApplyTemplate();
            TextBlock name = Assert.IsType<TextBlock>(header.Template.FindName("AName", header));
            foreach (BrandMode mode in (BrandMode[])[BrandMode.Dark, BrandMode.HighContrast, BrandMode.Light, BrandMode.HighContrast])
            {
                BrandTitleBar.Apply(window, mode, hideTitle: true);
                window.UpdateLayout();
                Assert.True(header.ShowName);
                Assert.Equal(Visibility.Visible, name.Visibility);
                Assert.Equal("Sample App", window.Title);   // the window keeps its title for the taskbar and screen readers
            }

            // a band added while high contrast is on, one a template makes, and an app's own choice to leave the name out
            BrandHeader later = new() { Title = "Sample App" };
            ContentControl templated = new()
            {
                Content = new object(),
                ContentTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(BrandHeader)) }
            };
            BrandHeader chosen = new() { Title = "Sample App", ShowName = false };
            ((StackPanel)window.Content).Children.Add(later);
            ((StackPanel)window.Content).Children.Add(templated);
            ((StackPanel)window.Content).Children.Add(chosen);
            window.UpdateLayout();
            Assert.True(later.ShowName);
            Assert.True(Assert.Single(Below<BrandHeader>(templated)).ShowName);
            Assert.False(chosen.ShowName);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void AWindowWhoseBandShowsTheMarkHasNoSmallIconOrTitleDrawnInItsTitleBarInAnySet() => Sta.Run(() =>
    {
        // Windows' small icon sat right above the band's larger mark; high contrast too, so the band can say the name
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable colourable = BrandTitleBar.Watch(set);
        Window window = new()
        {
            Title = "Sample App",
            Width = 100,
            Height = 100,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -5000,
            Top = -5000
        };
        Window plain = new()
        {
            Title = "Settings",
            Width = 100,
            Height = 100,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -5000,
            Top = -5000
        };
        try
        {
            window.Show();
            plain.Show();
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            IntPtr plainHandle = new System.Windows.Interop.WindowInteropHelper(plain).Handle;
            foreach (BrandMode mode in (BrandMode[])[BrandMode.Dark, BrandMode.HighContrast, BrandMode.Light])
            {
                BrandTitleBar.Apply(window, mode, hideTitle: true);
                BrandTitleBar.Apply(plain, mode);
                (IntPtr _, int _, int value, int result) = set.Last(s => s.Window == handle
                    && s.Attribute == BrandTitleBar.AttributeNonClientFlags);
                Assert.Equal(BrandTitleBar.NoCaptionNoIcon, value);
                Assert.Equal(0, result);   // Windows took it
                // a window with no band keeps its icon and title
                Assert.DoesNotContain(set, s => s.Window == plainHandle && s.Attribute == BrandTitleBar.AttributeNonClientFlags);
                Assert.Equal("Sample App", window.Title);   // the taskbar, Alt+Tab and screen readers still have it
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
    [InlineData(18363, false)]   // Windows 10 version 1909: not darkened
    public void OnWindows10TheTitleBarIsWindowsOwnDarkOneWithNoTitleOrIconAndIsNotColoured(int build, bool darkens) => Sta.Run(() =>
    {
        // Windows 10 takes no caption colours, so its title bar stayed white over the dark band
        // and repeated the band's name and icon.
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable windows10 = BrandTitleBar.Pretend(build, set);
        Assert.False(BrandTitleBar.IsSupported);
        Window window = new()
        {
            Title = "Sample App",
            Width = 100,
            Height = 100,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -5000,
            Top = -5000
        };
        try
        {
            window.Show();
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            (BrandMode mode, int dark)[] steps = [(BrandMode.Light, 0), (BrandMode.Dark, 1),
                (BrandMode.HighContrast, 0), (BrandMode.Dark, 1)];
            foreach ((BrandMode mode, int dark) in steps)
            {
                set.Clear();
                BrandTitleBar.Apply(window, mode, hideTitle: true);
                List<(IntPtr, int, int)> want = darkens
                    ? [(handle, BrandTitleBar.AttributeUseImmersiveDarkMode, dark),
                        (handle, BrandTitleBar.AttributeNonClientFlags, BrandTitleBar.NoCaptionNoIcon)]
                    : [(handle, BrandTitleBar.AttributeNonClientFlags, BrandTitleBar.NoCaptionNoIcon)];
                // dark or Windows' own, no title or icon, and no colours
                Assert.Equal(want, set.Select(s => (s.Window, s.Attribute, s.Value)));
                // Windows took it (this PC's Windows is newer, and takes the attributes too)
                Assert.All(set, s => Assert.Equal(0, s.Result));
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
        BrandHeader header = new() { Title = "Sample App", Mark = new Border { Width = 24, Height = 24 }, Actions = settings };
        header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Header");
        _ = Host(header);
        header.ApplyTemplate();
        Assert.Equal("Sample App", header.Title);
        Assert.True(header.ActualHeight >= 48);
        Assert.Same(settings, header.Actions);
    });

    [Fact]
    public void ABreathingElementAnimatesWhileWindowsAllowsMotionAndStopsWhenAsked() => Sta.Run(() =>
    {
        Border halo = new() { Width = 40, Height = 40 };
        BrandMotion.SetBreathe(halo, true);
        Window window = new()
        {
            Content = halo,
            Width = 200,
            Height = 200,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -5000,
            Top = -5000
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            ScaleTransform scale = Assert.IsType<ScaleTransform>(halo.RenderTransform);
            // still when Windows says to be still (RDP, animations off), else it moves
            Assert.Equal(!MotionPreference.PrefersStill(), scale.HasAnimatedProperties);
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
        Window window = new()
        {
            Width = 100,
            Height = 100,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -5000,
            Top = -5000
        };
        try
        {
            window.Show();
            foreach (BrandMode mode in Enum.GetValues<BrandMode>())
            {
                BrandTitleBar.Apply(window, mode);
                BrandTitleBar.Apply(window, mode, hideTitle: true);
            }
        }
        finally
        {
            window.Close();
        }
    });
}
