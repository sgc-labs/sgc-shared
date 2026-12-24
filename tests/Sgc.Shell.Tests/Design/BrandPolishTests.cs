// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Shared-style checks for low vision, large text and high contrast: a quiet button keeps an edge, the focus ring shows on
/// the dark band, a big figure fits its tile, an opened "Learn more" is in view, and a menu tick grows with its text.
/// </summary>
[Trait("Tier", "Window")]
public sealed class BrandPolishTests
{
    private static Border Host(BrandMode mode, double width, params UIElement[] children)
    {
        Border host = new() { Width = width };
        BrandTheme.Use(host, mode);
        StackPanel panel = new();
        foreach (UIElement c in children) { _ = panel.Children.Add(c); }
        host.Child = panel;
        host.Measure(new Size(width, 800));
        host.Arrange(new Rect(0, 0, width, 800));
        host.UpdateLayout();
        return host;
    }

    private static string Dump(DependencyObject n, int depth = 0) =>
        new string(' ', depth * 2) + n.GetType().Name + "|"
        + string.Concat(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(n))
            .Select(i => Dump(VisualTreeHelper.GetChild(n, i), depth + 1)));

    private static T? Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) { return found; }
            if (Find<T>(child) is { } deeper) { return deeper; }
        }
        return null;
    }

    // ---- a button with no fill still has an edge in high contrast ----

    [Theory]
    [InlineData("Brand.Style.Button.Header", BrandMode.Light, false)]
    [InlineData("Brand.Style.Button.Header", BrandMode.Dark, false)]
    [InlineData("Brand.Style.Button.Header", BrandMode.HighContrast, true)]
    public void AHeaderLinkHasNoEdgeInLightAndDarkAndWindowsTextColourEdgeInHighContrast(string style,
        BrandMode mode, bool edge) => Sta.Run(() =>
    {
        Button button = new() { Content = "Settings" };
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
        _ = Host(mode, 300, button);
        SolidColorBrush border = Assert.IsType<SolidColorBrush>(button.BorderBrush);
        if (edge) { Assert.Equal(SystemColors.WindowTextColor, border.Color); }
        else { Assert.Equal(Colors.Transparent, border.Color); }
    });

    // ---- a quiet button reads as a button: a one pixel outline in its label's colour in every set (sgc-shared#176) ----

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void AQuietButtonHasAOneLineOutlineInItsLabelColourAndWindowsTextColourInHighContrast(BrandMode mode) => Sta.Run(() =>
    {
        Button button = new() { Content = "Delete logs..." };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Quiet");
        Border host = Host(mode, 300, button);
        Assert.Equal(1, button.BorderThickness.Left);
        SolidColorBrush edge = Assert.IsType<SolidColorBrush>(button.BorderBrush);
        SolidColorBrush label = Assert.IsType<SolidColorBrush>(button.Foreground);
        Assert.Same(host.FindResource("Brand.QuietEdge"), button.BorderBrush);
        Assert.NotEqual(Colors.Transparent, edge.Color);
        if (mode == BrandMode.HighContrast) { Assert.Equal(SystemColors.WindowTextColor, edge.Color); }
        else
        {
            Assert.Equal(label.Color, edge.Color);   // the outline is the label's colour
            foreach (string surface in (string[])["Window", "Card", "Well"])
            {
                Color on = ((SolidColorBrush)host.FindResource("Brand." + surface)).Color;
                Assert.True(BrandContrast.Ratio(edge.Color, on) >= BrandContrast.Shape,
                    $"{mode}: the outline {edge.Color} on {surface} {on}");
            }
        }
    });

    [Fact]
    public void AQuietButtonThatIsOffDrawsNoBrightOutline() => Sta.Run(() =>
    {
        Button button = new() { Content = "Delete logs...", IsEnabled = false };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Quiet");
        Border host = Host(BrandMode.Light, 300, button);
        Assert.Same(host.FindResource("Brand.RingDisabled"), button.BorderBrush);
        Assert.Equal(Colors.Transparent, ((SolidColorBrush)button.BorderBrush).Color);
    });

    /// <summary>Sets a state WPF only lets the input system set (the pointer over a button,
    /// the keyboard on it), as the input system does.</summary>
    private static void SetReadOnly(UIElement element, string keyField, bool value)
    {
        System.Reflection.FieldInfo field = typeof(UIElement).GetField(keyField,
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException(keyField + " is not on UIElement in this version of WPF");
        element.SetValue((DependencyPropertyKey)field.GetValue(null)!, value);
    }

    // ---- a link on the dark band is full strength, and shows when it is reached (sgc-shared#176) ----

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void AHeaderLinkIsAtFullTextStrengthAndUnderlinedOnlyWhileItIsReached(BrandMode mode) => Sta.Run(() =>
    {
        Button link = new() { Content = "Settings" };
        link.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header");
        Border host = Host(mode, 300, link);
        Assert.Same(host.FindResource("Brand.HeaderText"), link.Foreground);
        TextBlock words = Assert.IsType<TextBlock>(Find<TextBlock>(link));
        Assert.False(LinkCue.GetIsUnderlined(link));
        Assert.Empty(words.TextDecorations);

        // the pointer over it: the link is reached, and its words are underlined
        SetReadOnly(link, "IsMouseOverPropertyKey", true);
        host.UpdateLayout();
        Assert.True(LinkCue.GetIsUnderlined(link));
        Assert.Single(words.TextDecorations);
        Assert.Equal(TextDecorationLocation.Underline, words.TextDecorations[0].Location);

        SetReadOnly(link, "IsMouseOverPropertyKey", false);
        host.UpdateLayout();
        Assert.False(LinkCue.GetIsUnderlined(link));
        Assert.Empty(words.TextDecorations);

        // off: no cue, whatever reaches it
        link.IsEnabled = false;
        host.UpdateLayout();
        Assert.False(LinkCue.GetIsUnderlined(link));
        Assert.Empty(words.TextDecorations);
    });

    [Fact]
    public void AHeaderLinkIsUnderlinedWhileItHasTheKeyboardAndAnyOtherButtonIsNever() => Sta.Run(() =>
    {
        Button link = new() { Content = "About" };
        link.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header");
        Button quiet = new() { Content = "Quiet" };
        quiet.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Quiet");
        Border host = Host(BrandMode.Light, 300, link, quiet);
        SetReadOnly(link, "IsKeyboardFocusedPropertyKey", true);   // what the keyboard on it sets
        host.UpdateLayout();
        Assert.True(LinkCue.GetIsUnderlined(link));
        Assert.Single(Assert.IsType<TextBlock>(Find<TextBlock>(link)).TextDecorations);

        SetReadOnly(quiet, "IsMouseOverPropertyKey", true);
        host.UpdateLayout();
        Assert.False(LinkCue.GetIsUnderlined(quiet));
        Assert.Empty(Assert.IsType<TextBlock>(Find<TextBlock>(quiet)).TextDecorations);
    });

    [Theory]
    [InlineData(BrandMode.Light, false)]
    [InlineData(BrandMode.Dark, false)]
    [InlineData(BrandMode.HighContrast, true)]
    public void LearnMoreHasAnEdgeOnlyInHighContrast(BrandMode mode, bool edge) => Sta.Run(() =>
    {
        Disclosure more = new() { Header = "Learn more", Content = new TextBlock { Text = "Detail" } };
        more.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        _ = Host(mode, 300, more);
        DisclosureHeader header = Assert.IsType<DisclosureHeader>(Find<DisclosureHeader>(more));
        Border ring = Assert.IsType<Border>(header.Template.FindName("ARing", header));
        SolidColorBrush border = Assert.IsType<SolidColorBrush>(ring.BorderBrush);
        Assert.Equal(1, ring.BorderThickness.Left);
        if (edge) { Assert.Equal(SystemColors.WindowTextColor, border.Color); }
        else { Assert.Equal(Colors.Transparent, border.Color); }
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void TheEdgedButtonOnTheDarkBandCanBeSeenAsAButtonInEverySet(BrandMode mode) => Sta.Run(() =>
    {
        Button button = new() { Content = "Get version 1.2.3" };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header.Edged");
        Border host = Host(mode, 300, button);
        SolidColorBrush edge = Assert.IsType<SolidColorBrush>(button.BorderBrush);
        SolidColorBrush label = Assert.IsType<SolidColorBrush>(button.Foreground);
        SolidColorBrush band = Assert.IsType<SolidColorBrush>(host.FindResource("Brand.Header"));
        Assert.Equal(1, button.BorderThickness.Left);
        Assert.Same(host.FindResource("Brand.Style.FocusVisual.OnHeader"), button.FocusVisualStyle);
        if (mode == BrandMode.HighContrast)
        {
            Assert.Equal(SystemColors.WindowTextColor, edge.Color);
            Assert.Equal(SystemColors.WindowTextColor, label.Color);
        }
        else
        {
            Assert.True(BrandContrast.Ratio(edge.Color, band.Color) >= BrandContrast.Shape,
                $"{mode}: the edge {edge.Color} on the band {band.Color}");
            Assert.True(BrandContrast.Ratio(label.Color, band.Color) >= BrandContrast.Text,
                $"{mode}: the words {label.Color} on the band {band.Color}");
        }
    });

    // ---- a removal button is told apart by an outline, not by its colour alone ----

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void ARemovalButtonHasAnOutlineInItsLabelColourInEverySetAndWindowsTextColourInHighContrast(BrandMode mode) => Sta.Run(() =>
    {
        Button button = new() { Content = "Remove" };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.QuietDanger");
        Border host = Host(mode, 300, button);
        Assert.Equal(1, button.BorderThickness.Left);
        SolidColorBrush edge = Assert.IsType<SolidColorBrush>(button.BorderBrush);
        SolidColorBrush label = Assert.IsType<SolidColorBrush>(button.Foreground);
        SolidColorBrush window = Assert.IsType<SolidColorBrush>(host.FindResource("Brand.Window"));
        Assert.Equal(label.Color, edge.Color);
        Assert.NotEqual(Colors.Transparent, edge.Color);
        // Windows' colour, not the design's red
        if (mode == BrandMode.HighContrast) { Assert.Equal(SystemColors.WindowTextColor, edge.Color); }
        else
        {
            Assert.True(BrandContrast.Ratio(edge.Color, window.Color) >= BrandContrast.Shape,
                $"{mode}: the outline {edge.Color} on the window {window.Color}");
        }
        // a quiet button that is not a removal one has an outline in its own colour (the accent) in light and dark,
        // so a removal is told apart by its colour and its second line
        Button quiet = new() { Content = "Quiet" };
        quiet.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Quiet");
        _ = Host(mode, 300, quiet);
        if (mode != BrandMode.HighContrast) { Assert.NotEqual(((SolidColorBrush)quiet.BorderBrush).Color, edge.Color); }
    });

    [Fact]
    public void ADisabledRemovalButtonLosesItsOutlineColourWithItsLabel() => Sta.Run(() =>
    {
        Button button = new() { Content = "Remove", IsEnabled = false };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.QuietDanger");
        Border host = Host(BrandMode.Light, 300, button);
        Assert.Equal(((SolidColorBrush)host.FindResource("Brand.TextDisabled")).Color, ((SolidColorBrush)button.Foreground).Color);
        Assert.Equal(((SolidColorBrush)host.FindResource("Brand.Border")).Color, ((SolidColorBrush)button.BorderBrush).Color);
    });

    // ---- the info glyph has a 44 pixel touch target around the 32 pixel circle it draws ----

    [Fact]
    public void TheInfoGlyphStaysAnIWhileItsNoteIsOpenAndNeverBecomesACross() => Sta.Run(() =>
    {
        InfoGlyphButton glyph = new();
        glyph.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.InfoGlyph");
        _ = Host(BrandMode.Light, 300, glyph);
        FrameworkElement Part(string name) => (FrameworkElement)glyph.Template.FindName(name, glyph);
        Assert.Equal(Visibility.Visible, Part("AOutline").Visibility);   // the outlined "i"
        Assert.Equal(Visibility.Visible, Part("ALetter").Visibility);
        Assert.Equal(Visibility.Collapsed, Part("ASolid").Visibility);
        glyph.IsChecked = true;
        // the same "i", cut out of a solid disc: never a cross, which reads as "clear the box"
        Assert.Equal(Visibility.Collapsed, Part("AOutline").Visibility);
        Assert.Equal(Visibility.Collapsed, Part("ALetter").Visibility);
        Assert.Equal(Visibility.Visible, Part("ASolid").Visibility);
        Assert.Equal(16, Part("AIcon").ActualWidth, 0.01);   // Windows' standard 16 px icon size, inside the zoomed target
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void TheInfoGlyphTakesAPressWithin44PixelsAtOneHundredPercentAndDrawsItsCircleAt32(int percent) => Sta.Run(() =>
    {
        using (TextScale.Force(percent))
        {
            double scale = percent / 100.0;
            InfoGlyphButton glyph = new();
            glyph.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.InfoGlyph");
            _ = Host(BrandMode.Light, 300, glyph);
            Assert.Equal(44 * scale, glyph.ActualWidth, 1);
            Assert.Equal(44 * scale, glyph.ActualHeight, 1);   // the hit area is square and at least 44 at 100 percent
            System.Windows.Shapes.Ellipse circle = Find<System.Windows.Shapes.Ellipse>(glyph)
                ?? throw new InvalidOperationException(Dump(glyph));
            Rect drawn = circle.TransformToAncestor(glyph).TransformBounds(new Rect(circle.RenderSize));
            Assert.Equal(32 * scale, drawn.Width, 1);          // the circle is the size it always was
            Assert.Equal(32 * scale, drawn.Height, 1);
            // a press in the margin outside the circle but inside 44 lands on the glyph; one outside the 44 does not
            double edge = (44 * scale - 32 * scale) / 4;
            Assert.True(HitTest(glyph, new Point(edge, glyph.ActualHeight / 2)), "a press in the margin misses the glyph");
            Assert.False(HitTest(glyph, new Point(glyph.ActualWidth + 2, glyph.ActualHeight / 2)),
                "a press outside the target hits the glyph");
        }
    });

    [Theory]
    [InlineData(BrandMode.Light, 100)]
    [InlineData(BrandMode.Dark, 225)]
    [InlineData(BrandMode.HighContrast, 150)]
    public void TheInfoGlyphsKeyboardRingIsRoundAndHugsTheDrawnCircleAtEveryTextSize(BrandMode mode, int percent) => Sta.Run(() =>
    {
        using (TextScale.Force(percent))
        {
            double scale = percent / 100.0;
            InfoGlyphButton glyph = new();
            glyph.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.InfoGlyph");
            Border host = Host(mode, 300, glyph);
            Style ring = Assert.IsType<Style>(glyph.FocusVisualStyle);
            Assert.Same(host.FindResource("Brand.Style.FocusVisual.Round"), ring);
            Control adorned = new()
            {
                Template = (ControlTemplate)ring.Setters.OfType<Setter>().Single(t => t.Property == Control.TemplateProperty).Value,
                Width = glyph.ActualWidth,
                Height = glyph.ActualHeight
            };
            host.Child = adorned;
            host.Measure(new Size(300, 800));
            host.Arrange(new Rect(0, 0, 300, 800));
            host.UpdateLayout();
            System.Windows.Shapes.Ellipse line = Find<System.Windows.Shapes.Ellipse>(adorned)
                ?? throw new InvalidOperationException(Dump(adorned));
            Rect drawn = line.TransformToAncestor(adorned).TransformBounds(new Rect(line.RenderSize));
            Assert.Equal(36 * scale, drawn.Width, 1);        // the 32 circle and 2 clear around it, not the 44 target
            Assert.Equal(36 * scale, drawn.Height, 1);
            SolidColorBrush stroke = Assert.IsType<SolidColorBrush>(line.Stroke);
            SolidColorBrush window = Assert.IsType<SolidColorBrush>(host.FindResource("Brand.Window"));
            if (mode == BrandMode.HighContrast) { Assert.Equal(SystemColors.HighlightColor, stroke.Color); }   // Windows' own focus colour
            else
            {
                Assert.True(BrandContrast.Ratio(stroke.Color, window.Color) >= BrandContrast.Shape,
                    $"{mode}: the ring {stroke.Color} on the window {window.Color}");
            }
        }
    });

    private static bool HitTest(UIElement element, Point at)
    {
        HitTestResult? result = VisualTreeHelper.HitTest(element, at);
        for (DependencyObject? n = result?.VisualHit; n is not null; n = VisualTreeHelper.GetParent(n))
        {
            if (ReferenceEquals(n, element)) { return true; }
        }
        return false;
    }

    [Fact]
    public void TheKeyboardRingOnTheDarkBandIsTheLightOneAndEveryOtherButtonKeepsItsOwn() => Sta.Run(() =>
    {
        Button header = new() { Content = "Settings" };
        header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header");
        Button quiet = new() { Content = "Quiet" };
        quiet.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Quiet");
        Border host = Host(BrandMode.Light, 300, header, quiet);
        Assert.Same(host.FindResource("Brand.Style.FocusVisual.OnHeader"), header.FocusVisualStyle);
        Assert.NotSame(header.FocusVisualStyle, quiet.FocusVisualStyle);
    });

    // ---- a figure too big for its tile is drawn smaller, to half, then cut with an ellipsis ----

    private static (Border Host, StatTile Stat, FigureFit Fit, TextBlock Text) Tile(string figure, double tile,
        BrandMode mode = BrandMode.Light)
    {
        StatTile stat = new() { Header = "Today", Content = figure, Detail = "connections" };
        stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
        Border host = Host(mode, tile + 36 + 2, stat);   // the tile's own padding and edge are 36 and 2 wide
        FigureFit fit = Find<FigureFit>(stat) ?? throw new InvalidOperationException(Dump(stat));
        return (host, stat, fit, (TextBlock)fit.Child);
    }

    [Theory]
    [InlineData("5", 100, false)]                    // a small figure is never made bigger or smaller
    [InlineData("1,234", 100, true)]                 // a big one in a narrow tile at big text is made to fit
    public void AFigureThatIsTooBigForItsTileIsDrawnSmallerAndNeverCutOff(string figure, double tile, bool shrinks) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            (Border host, _, FigureFit fit, TextBlock text) = Tile(figure, tile);
            Rect drawn = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
            Assert.True(drawn.Right <= host.ActualWidth + 0.5, $"the figure ends at {drawn.Right}, past the tile's {host.ActualWidth}");
            double shown = drawn.Width / text.ActualWidth;
            if (shrinks) { Assert.True(shown < 0.95 && shown >= fit.MinScale - 0.001, $"the figure was drawn at {shown}"); }
            else { Assert.Equal(1.0, shown, 0.01); }
            Assert.Equal(shown, fit.Scale, 0.01);
        }
    });

    [Fact]
    public void AFigureTooBigEvenAtHalfItsSizeIsNeverDrawnSmallerThanHalfAndIsCutWithAnEllipsisNotWrapped() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            const string figure = "123,456,789,012";
            (Border host, StatTile stat, FigureFit fit, TextBlock text) = Tile(figure, 90);
            Assert.Equal(0.5, fit.Scale, 0.001);   // the floor, not smaller
            Rect drawn = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
            Assert.True(drawn.Right <= host.ActualWidth + 0.5, $"the figure ends at {drawn.Right}, past the tile's {host.ActualWidth}");
            // one line (the height is one line's), cut short, not wrapped
            Assert.Equal(TextWrapping.NoWrap, text.TextWrapping);
            Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming);
            (Border _, StatTile _, FigureFit _, TextBlock one) = Tile("1", 90);
            Assert.Equal(one.ActualHeight, text.ActualHeight, 0.5);
            Assert.True(text.ActualWidth * fit.Scale <= 90 + 0.5);
            // and the whole figure is in what a screen reader says, though the eye sees it cut
            Assert.Contains(figure, UIElementAutomationPeer.CreatePeerForElement(stat).GetName());
        }
    });

    [Fact]
    public void AFigureCutWithAnEllipsisIsShownWholeInATooltipAndTheKeyboardCanReachItAndAWholeFigureIsNeither() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            const string figure = "123,456,789,012";
            (Border host, StatTile stat, FigureFit fit, _) = Tile(figure, 90);
            host.UpdateLayout();
            Assert.True(fit.IsCut, "the figure is cut in a tile this narrow");
            Assert.Equal(figure, stat.ToolTip);   // not "123,45…" alone: the whole figure, for hover and for keyboard focus
            Assert.True(stat.Focusable && stat.IsTabStop, "the keyboard can reach the tile while its figure is cut");
            Assert.True(ToolTipService.GetShowsToolTipOnKeyboardFocus(stat) == true);
            // the figure is changed to one that fits: no tooltip, not a tab stop
            stat.Content = "5";
            Assert.True(Sta.Until(() => !stat.Focusable, TimeSpan.FromSeconds(5)));
            Assert.Null(stat.ToolTip);
            Assert.False(stat.IsTabStop);
            // and to a cut one again
            stat.Content = figure;
            Assert.True(Sta.Until(() => stat.Focusable, TimeSpan.FromSeconds(5)));
            Assert.Equal(figure, stat.ToolTip);
            (_, StatTile roomy, _, _) = Tile("1,234", 400);
            Assert.Null(roomy.ToolTip);
            Assert.False(roomy.Focusable);
        }
    });

    [Fact]
    public void AFigureThatStopsBeingCutDoesNotTakeTheKeyboardFromAPersonWhoIsOnTheTileUntilTheyLeaveIt() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            const string figure = "123,456,789,012";
            StatTile stat = new() { Header = "Today", Content = figure, Detail = "connections", Width = 90 + 36 + 2 };
            stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
            Button other = new() { Content = "Other" };
            StackPanel panel = new();
            _ = panel.Children.Add(stat);
            _ = panel.Children.Add(other);
            Window window = new() { Content = panel, Width = 400, Height = 300, ShowInTaskbar = false };
            BrandTheme.Use(window, BrandMode.Light);
            Looks.ShowOutOfSight(window);
            Assert.True(Sta.Until(() => stat.Focusable, TimeSpan.FromSeconds(5)), "the figure is cut, so the keyboard can reach the tile");
            Assert.True(stat.Focus());
            Assert.True(stat.IsKeyboardFocused, "the keyboard is on the tile");
            stat.Content = "5";                                           // a shorter figure: no longer cut
            Assert.True(Sta.Until(() => stat.ToolTip is null, TimeSpan.FromSeconds(5)));   // the tooltip goes at once
            window.UpdateLayout();
            Assert.True(stat.IsKeyboardFocused, "the person's place was not taken from them");
            Assert.True(stat.Focusable && stat.IsTabStop);
            _ = other.Focus();                                             // they leave
            Assert.True(Sta.Until(() => !stat.Focusable && !stat.IsTabStop, TimeSpan.FromSeconds(5)),
                "once they have left, a whole figure is not a tab stop");
            window.Close();
        }
    });

    [Fact]
    public void ATooltipOrFocusabilityTheAppSetOnATileIsTheAppsAndIsNotOverwritten() => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            StatTile stat = new()
            {
                Header = "Today",
                Content = "123,456,789,012",
                Detail = "connections",
                Width = 90 + 36 + 2,
                ToolTip = "Today's connections"
            };
            stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
            Window window = new() { Content = stat, Width = 400, Height = 300, ShowInTaskbar = false };
            BrandTheme.Use(window, BrandMode.Light);
            Looks.ShowOutOfSight(window);
            Assert.True(Sta.Until(() => Find<FigureFit>(stat) is { IsCut: true }, TimeSpan.FromSeconds(5)));
            stat.Content = "5";
            stat.Content = "123,456,789,012";
            window.UpdateLayout();
            Assert.Equal("Today's connections", stat.ToolTip);            // not replaced by the figure, and not removed when it was whole
            window.Close();
            StatTile own = new() { Header = "Today", Content = "5", Detail = "connections", Focusable = true, IsTabStop = true };
            own.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
            Window w2 = new() { Content = own, Width = 400, Height = 300, ShowInTaskbar = false };
            BrandTheme.Use(w2, BrandMode.Light);
            Looks.ShowOutOfSight(w2);
            w2.UpdateLayout();
            Assert.True(Sta.Until(() => Find<FigureFit>(own) is not null, TimeSpan.FromSeconds(5)));
            Assert.True(own.Focusable && own.IsTabStop, "a tile the app made focusable stays so while its figure is whole");
            w2.Close();
        }
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void FiguresSideBySideStandLevelWhenOneTilesNameTakesMoreLines(int percent) => Sta.Run(() =>
    {
        using (TextScale.Force(percent))
        {
            StatTile first = new() { Header = "Today", Content = "5", Detail = "350 KB" };
            StatTile second = new() { Header = "Since the twenty-eighth of September", Content = "12", Detail = "1.2 GB" };
            Grid row = new();
            Grid.SetIsSharedSizeScope(row, true);
            foreach (StatTile stat in new[] { first, second })
            {
                stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                Grid.SetColumn(stat, row.ColumnDefinitions.Count);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                _ = row.Children.Add(stat);
            }
            Window window = new() { Content = row, Width = 420, Height = 600, ShowInTaskbar = false };
            BrandTheme.Use(window, BrandMode.Light);
            Looks.ShowOutOfSight(window);
            try
            {
                Looks.Settle(window);
                double Top(FrameworkElement e) => e.TransformToAncestor(row).Transform(default).Y;
                TextBlock Name(StatTile t) => Find<TextBlock>(t)!;
                Assert.True(Name(second).DesiredSize.Height > Name(first).DesiredSize.Height * 1.5,
                    "the second name takes more lines, so the test means something");
                Assert.Equal(Top(Find<FigureFit>(first)!), Top(Find<FigureFit>(second)!), 0.5);
            }
            finally { window.Close(); }
        }
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void At225PercentTwoCardsWithLabelsOfOneAndTwoLinesKeepTheirFiguresOnOneLineAndLevel(BrandMode mode) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            StatTile first = new() { Header = "Connections today", Content = "5", Detail = "350 KB" };
            StatTile second = new() { Header = "Connections since 1 Dec", Content = "1,284", Detail = "12.9 GB" };
            Grid row = new();
            Grid.SetIsSharedSizeScope(row, true);
            foreach (StatTile stat in new[] { first, second })
            {
                stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                Grid.SetColumn(stat, row.ColumnDefinitions.Count);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
                _ = row.Children.Add(stat);
            }
            Window window = new() { Content = row, Width = 720, Height = 700, ShowInTaskbar = false };
            BrandTheme.Use(window, mode);
            Looks.ShowOutOfSight(window);
            try
            {
                Looks.Settle(window);
                double Top(FrameworkElement e) => e.TransformToAncestor(row).Transform(default).Y;
                TextBlock Name(StatTile t) => Find<TextBlock>(t)!;
                Assert.True(Name(second).DesiredSize.Height > Name(first).DesiredSize.Height * 1.5,
                    "one name takes two lines, so the test means something");
                FigureFit one = Find<FigureFit>(first)!, two = Find<FigureFit>(second)!;
                Assert.Equal(Top(one), Top(two), 0.5);
                foreach ((StatTile tile, FigureFit fit) in new[] { (first, one), (second, two) })
                {
                    TextBlock text = (TextBlock)fit.Child;
                    Assert.True(text.ActualHeight < text.FontSize * 2,
                        $"\"{text.Text}\" takes more than one line: {text.ActualHeight} high at {text.FontSize}");
                    Rect drawn = text.TransformToAncestor(row).TransformBounds(new Rect(text.RenderSize));
                    Rect room = tile.TransformToAncestor(row).TransformBounds(new Rect(tile.RenderSize));
                    Assert.True(drawn.Right <= room.Right + 0.5 && drawn.Left >= room.Left - 0.5, $"\"{text.Text}\" runs out of its card");
                }
            }
            finally { window.Close(); }
        }
    });

    private static readonly int[] TextSizes = [100, 150, 225];

    [Fact]
    public void AFigureThatFitsIsNotScaledAtAnyTextSizeAndTheFloorIsHonouredWhenSetHigher() => Sta.Run(() =>
    {
        foreach (int percent in TextSizes)
        {
            using (TextScale.Force(percent))
            {
                (_, _, FigureFit fit, _) = Tile("7", 300);
                Assert.Equal(1.0, fit.Scale);
            }
        }
        using (TextScale.Force(225))
        {
            (_, _, FigureFit fit, _) = Tile("123,456,789,012", 90);
            fit.MinScale = 0.8;
            fit.UpdateLayout();
            Assert.Equal(0.8, fit.Scale, 0.001);
        }
    });

    [Theory]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void ARowOfFiguresAt225PercentStaysInsideItsTilesInDarkAndHighContrast(BrandMode mode) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            StackPanel row = new() { Orientation = Orientation.Horizontal };
            foreach ((string header, string figure) in new[] { ("Today", "5"), ("Helping now", "1,234"), ("All time", "123,456,789") })
            {
                StatTile stat = new()
                {
                    Header = header,
                    Content = figure,
                    Detail = "connections",
                    Width = 150,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
                _ = row.Children.Add(stat);
            }
            Border host = new() { Child = row, Padding = new Thickness(12) };
            BrandTheme.Use(host, mode);
            host.Background = (Brush)host.FindResource("Brand.Window");
            host.Measure(new Size(760, 400));
            host.Arrange(new Rect(0, 0, 760, 400));
            host.UpdateLayout();
            // set it to look at the picture: nothing is written otherwise
            if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } dir)
            {
                RenderTargetBitmap picture = new(760, 400, 96, 96, PixelFormats.Pbgra32);
                picture.Render(host);
                PngBitmapEncoder png = new();
                png.Frames.Add(BitmapFrame.Create(picture));
                using FileStream file = File.Create(Path.Combine(dir, $"stat-tiles-225-{mode}.png"));
                png.Save(file);
            }
            Assert.All(row.Children.OfType<StatTile>(), t =>
            {
                // the text itself, where it is drawn (a Decorator's own box can never be wider than the room it was given,
                // so that proves nothing): inside the tile's padding
                FigureFit fit = Find<FigureFit>(t)!;
                TextBlock text = (TextBlock)fit.Child;
                Rect drawn = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
                Rect tile = t.TransformToAncestor(host).TransformBounds(new Rect(t.RenderSize));
                // 18 of padding and the 1 of edge
                Assert.True(drawn.Right <= tile.Right - 19 + 0.5,
                    $"a figure runs out of its tile: it ends at {drawn.Right}, the tile's room at {tile.Right - 19}");
                // the tiles are narrow enough for the test to mean something
                if (t.Content is not "5")
                {
                    Assert.True(fit.Scale < 1.0, $"\"{t.Content}\" needs to be drawn smaller in a tile this narrow at 225%");
                }
            });
        }
    });

    // ---- an opened "Learn more" near the foot of a scrolling window is brought into view ----

    private sealed class Scrolling
    {
        internal Scrolling(bool reveal)
        {
            Expander = new Expander { Header = "Learn more", Content = new Border { Height = 160, Width = 100 } };
            Expander.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
            if (!reveal) { ScrollAccess.SetRevealWhenOpened(Expander, false); }
            StackPanel panel = new();
            _ = panel.Children.Add(new Border { Height = 100, Width = 100 });
            _ = panel.Children.Add(Expander);
            Viewer = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 180 };
            Window = new Window { Content = Viewer, Width = 300, Height = 220, ShowInTaskbar = false };
            BrandTheme.Use(Window, BrandMode.Light);
            Looks.ShowOutOfSight(Window);
        }

        internal Window Window { get; }

        internal ScrollViewer Viewer { get; }

        internal Expander Expander { get; }
    }

    [Fact]
    public void ADisclosureOpenedFromTheKeyboardKeepsTheFocusOnItsHeaderAndTheHeaderInViewEvenWhenWhatOpenedIsTallerThanTheWindow() =>
        Sta.Run(() =>
        {
            Scrolling s = new(reveal: true);
            s.Expander.Content = new Border { Height = 900, Width = 100 };   // taller than the view: the window can show only a part of it
            // and the header is at the foot of the view, half out of it
            ((Border)((StackPanel)s.Viewer.Content).Children[0]).Height = 165;
            s.Window.UpdateLayout();
            DisclosureHeader header = FindHeader(s.Expander) ?? throw new InvalidOperationException("no header");
            Assert.True(header.Focus());
            Assert.True(header.IsKeyboardFocused);
            header.IsChecked = true;   // Enter or Space on the header
            Assert.True(Sta.Until(() => s.Viewer.VerticalOffset > 10), "the window did not scroll to what opened");
            s.Window.UpdateLayout();
            Assert.True(header.IsKeyboardFocused, "the focus moved away from the control the person pressed");
            Rect where = header.TransformToAncestor(s.Viewer).TransformBounds(new Rect(header.RenderSize));
            Assert.True(where.Top >= -0.5 && where.Bottom <= s.Viewer.ViewportHeight + 0.5,
                $"the header is at {where.Top} to {where.Bottom} in a view {s.Viewer.ViewportHeight} tall");
            s.Window.Close();
        });

    private static DisclosureHeader? FindHeader(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is DisclosureHeader found) { return found; }
            if (FindHeader(child) is { } deeper) { return deeper; }
        }
        return null;
    }

    [Fact]
    public void ADisclosureThatOpensBelowTheFoldIsScrolledIntoView() => Sta.Run(() =>
    {
        Scrolling s = new(reveal: true);
        Assert.True(ScrollAccess.GetRevealWhenOpened(s.Expander));   // the shared style asks for it
        Assert.Equal(0, s.Viewer.VerticalOffset);
        s.Expander.IsExpanded = true;
        Assert.True(Sta.Until(() => s.Viewer.VerticalOffset > 10),
            $"the offset is {s.Viewer.VerticalOffset}: what was opened is still below the fold");
        s.Window.Close();
    });

    [Fact]
    public void WithoutTheRevealTheSameDisclosureStaysBelowTheFold() => Sta.Run(() =>
    {
        Scrolling s = new(reveal: false);
        s.Expander.IsExpanded = true;
        Assert.False(Sta.Until(() => s.Viewer.VerticalOffset > 10, TimeSpan.FromMilliseconds(500)));
        s.Window.Close();
    });

    // ---- a menu's tick grows with its words ----

    [Theory]
    [InlineData(100, 1, 24)]
    [InlineData(225, 2.25, 54)]
    public void ATickInAMenuAndItsColumnGrowWithTheText(int percent, double zoom, double column) => Sta.Run(() =>
    {
        using (TextScale.Force(percent))
        {
            MenuItem item = new() { Header = "Ticked entry", IsCheckable = true, IsChecked = true };
            item.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
            _ = Host(BrandMode.Light, 400, new Menu { Items = { item } });
            System.Windows.Shapes.Path tick = (System.Windows.Shapes.Path)item.Template.FindName("ATick", item);
            FrameworkElement zoomed = (FrameworkElement)tick.Parent;
            Assert.Equal(zoom, ((ScaleTransform)zoomed.LayoutTransform).ScaleX, 0.01);   // the drawn tick grows with the words
            Assert.Equal(column, ((FrameworkElement)zoomed.Parent).Width, 0.01);
            Assert.Equal(Visibility.Visible, tick.Visibility);
            Assert.True(zoomed.ActualWidth * 2 <= column);   // and stays within its column
        }
    });

    // ---- the apps' tests find a scroll area without the family's style ----

    [Fact]
    public void TheTreeWalkFindsABareScrollAreaButNotAStyledOneOrOneInsideAControl() => Sta.Run(() =>
    {
        ScrollViewer bare = new() { Name = "ABare", Content = new TextBlock { Text = "Words" } };
        ScrollViewer styled = new() { Content = new TextBlock { Text = "Words" } };
        styled.SetResourceReference(FrameworkElement.StyleProperty, Tree.ScrollStyle);
        TextBox box = new() { Text = "10" };   // its template holds a scroll area of its own
        box.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.TextBox");
        Border host = Host(BrandMode.Light, 300, bare, styled, box);
        Assert.Equal(["ABare"], Tree.UnstyledScrollAreas(host));
        Assert.Equal(3, Tree.Descendants<ScrollViewer>(host).Count());
    });

    // ---- the row of a menu that the pointer or the arrows are on ----

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void AMenusMarkedRowHasARingAPersonCanSeeAndItsWordsStayStill(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable high = Contrast.Force(mode == BrandMode.HighContrast);
        MenuItem row = new() { Header = "Open" };
        MenuItem next = new() { Header = "Second entry" };
        foreach (MenuItem item in new[] { row, next })
        {
            item.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        }
        Menu menu = new() { Items = { row, next }, ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel))) };
        Border host = Host(mode, 400, menu);
        Border ring = (Border)row.Template.FindName("ARing", row), plate = (Border)row.Template.FindName("APlate", row);
        Rect Words(MenuItem item)
        {
            ContentPresenter words = Tree.Descendants<ContentPresenter>(item).First(static p => p.ContentSource == "Header");
            return words.TransformToAncestor(menu).TransformBounds(new Rect(words.RenderSize));
        }
        Rect before = Words(row), after = Words(next);
        double tall = menu.ActualHeight;
        Assert.Equal(Visibility.Collapsed, ring.Visibility);

        Tree.Mark(row);
        host.UpdateLayout();
        Assert.Equal(Visibility.Visible, ring.Visibility);
        Assert.Equal(new Thickness(2), ring.BorderThickness);
        Assert.Equal(((SolidColorBrush)host.FindResource("Brand.BorderControl")).Color, ((SolidColorBrush)ring.BorderBrush).Color);
        Assert.Equal(((SolidColorBrush)host.FindResource("Brand.Well")).Color, ((SolidColorBrush)plate.Background).Color);
        Assert.Equal(before, Words(row));
        Assert.Equal(after, Words(next));
        Assert.Equal(tall, menu.ActualHeight);
    });

    // ---- a menu's highlighted row is seen by its ring, and its words stay where they are ----

    private sealed class RowUnderThePointer : MenuItem
    {
        public void Highlight(bool on) => IsHighlighted = on;
    }

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void AMenusHighlightedRowHasARingThatStandsOutAndDoesNotMoveItsWords(BrandMode mode) => Sta.Run(() =>
    {
        RowUnderThePointer row = new() { Header = "Stop sharing" };
        row.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        Border host = Host(mode, 400, new Menu { Items = { row } });
        Border ring = (Border)row.Template.FindName("ARing", row), plate = (Border)row.Template.FindName("APlate", row);
        (Point Words, Size Row) Where() =>
            (Tree.Descendants<ContentPresenter>(row)
                .First(p => p.ContentSource == "Header")
                .TransformToAncestor(host)
                .Transform(new Point(0, 0)), row.RenderSize);

        (Point Words, Size Row) still = Where();
        Assert.Equal(Visibility.Collapsed, ring.Visibility);
        row.Highlight(true);
        host.UpdateLayout();
        Assert.Equal(Visibility.Visible, ring.Visibility);
        Assert.Equal(new Thickness(2), ring.BorderThickness);
        Assert.Equal(still, Where());
        Assert.Equal(new Thickness(0), plate.BorderThickness);
        Assert.Same(row.FindResource("Brand.BorderControl"), ring.BorderBrush);
        Assert.Same(row.FindResource("Brand.Well"), plate.Background);
        Assert.All(["Card", "Well"],
            under => Assert.Contains(BrandContrast.Pairings,
                p => (p.Foreground, p.Background) == ("BorderControl", under) && p.Minimum >= 3));
        row.Highlight(false);
        host.UpdateLayout();
        Assert.Equal(still, Where());
    });

    // ---- a menu with nothing to tick has no tick column, and its divider lines up with the words ----

    [Fact]
    public void AMenuOfPlainCommandsHasNoTickColumnAndOneWithATickKeepsItForEveryEntry() => Sta.Run(() =>
    {
        static (MenuItem Plain, MenuItem Other, Separator Line) Make(bool ticked)
        {
            MenuItem plain = new() { Header = "Open" };
            MenuItem other = new() { Header = "Second entry", IsCheckable = ticked };
            Separator line = new();
            plain.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
            other.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
            line.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuSeparator");
            _ = Host(BrandMode.Light, 400, new Menu { Items = { plain, line, other } });
            return (plain, other, line);
        }
        static FrameworkElement Column(MenuItem item) => (FrameworkElement)item.Template.FindName("ATickColumn", item);
        static double WordsLeft(MenuItem item)
        {
            ContentPresenter words = Tree.Descendants<ContentPresenter>(item).First(p => p.ContentSource == "Header");
            return words.TransformToAncestor(item).Transform(new Point(0, 0)).X;
        }

        (MenuItem plain, MenuItem other, Separator line) = Make(ticked: false);
        Assert.Equal(Visibility.Collapsed, Column(plain).Visibility);
        Assert.Equal(Visibility.Collapsed, Column(other).Visibility);
        Assert.Equal(line.Margin.Left, WordsLeft(plain), 0.5);   // the divider starts where the words do
        Assert.Equal(line.Margin.Left, line.Margin.Right);   // and ends as far in as they start

        (plain, other, _) = Make(ticked: true);
        Assert.Equal(Visibility.Visible, Column(plain).Visibility);   // the plain entry keeps the column, so the labels line up
        Assert.Equal(Visibility.Visible, Column(other).Visibility);
        Assert.Equal(WordsLeft(other), WordsLeft(plain), 0.5);
    });

    [Fact]
    public void AChoiceTickedButNotTickableByAClickKeepsItsTickAndEveryLabelStaysLinedUpWhenTheTickMoves() => Sta.Run(() =>
    {
        MenuItem first = new() { Header = "First choice", IsChecked = true };   // the current choice: a click does not untick it
        MenuItem second = new() { Header = "Second choice" };
        MenuItem added = new() { Header = "Added later" };
        foreach (MenuItem m in new[] { first, second, added })
        {
            m.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        }
        Menu menu = new() { Items = { first, second } };
        _ = Host(BrandMode.Light, 400, menu);
        static FrameworkElement Column(MenuItem item) => (FrameworkElement)item.Template.FindName("ATickColumn", item);
        static FrameworkElement Tick(MenuItem item) => (FrameworkElement)item.Template.FindName("ATick", item);

        Assert.False(first.IsCheckable);
        Assert.Equal(Visibility.Visible, Column(first).Visibility);
        Assert.Equal(Visibility.Visible, Tick(first).Visibility);
        Assert.True(Tick(first).ActualWidth > 0);   // drawn, not only set: its column is there
        Assert.Equal(Visibility.Visible, Column(second).Visibility);

        first.IsChecked = false;   // the tick moves, one change at a time
        second.IsChecked = true;
        Assert.Equal(Visibility.Visible, Column(first).Visibility);
        Assert.Equal(Visibility.Visible, Column(second).Visibility);
        menu.UpdateLayout();
        Assert.True(Tick(second).ActualWidth > 0);

        menu.Items.Add(added);
        menu.UpdateLayout();
        Assert.Equal(Visibility.Visible, Column(added).Visibility);

        second.IsChecked = false;   // nothing ticked or tickable now: no column anywhere
        foreach (MenuItem m in new[] { first, second, added }) { Assert.Equal(Visibility.Collapsed, Column(m).Visibility); }
    });
}
