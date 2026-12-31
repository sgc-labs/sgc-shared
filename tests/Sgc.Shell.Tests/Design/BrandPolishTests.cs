// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;
using static Sgc.Shell.Tests.Design.BrandHost;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Shared-style checks for low vision, large text and high contrast: a quiet button keeps an edge, the focus ring shows on
/// the dark band, and an opened "Learn more" is in view.
/// </summary>
[Trait("Tier", "Window")]
public sealed class BrandPolishTests
{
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
        Type holder = keyField == "IsPressedPropertyKey" ? typeof(System.Windows.Controls.Primitives.ButtonBase) : typeof(UIElement);
        System.Reflection.FieldInfo field = holder.GetField(keyField,
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException($"{keyField} is not on {holder.Name} in this version of WPF");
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

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    public void ALinkCanBeReadOnTheBand(BrandMode mode) => Sta.Run(() =>
    {
        Button link = new() { Content = "Open the download page" };
        link.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Link");
        Border host = Host(mode, 300, link);
        Color band = Assert.IsType<SolidColorBrush>(host.FindResource("Brand.Header")).Color;
        Color words = Assert.IsType<SolidColorBrush>(link.Foreground).Color;
        Assert.True(BrandContrast.Ratio(words, band) >= BrandContrast.Text, $"{mode}: the words {words} on the band {band}");
    });

    [Fact]
    public void TheEdgedButtonOnTheBandIsAsHeavyAsTheOneOnThePage() => Sta.Run(() =>
    {
        Button band = new() { Content = "Check" }, page = new() { Content = "Save" };
        band.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header.Edged");
        page.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Secondary");
        _ = Host(BrandMode.Light, 300, new StackPanel { Children = { band, page } });
        Assert.Equal((page.FontWeight, page.FontSize), (band.FontWeight, band.FontSize));
    });

    [Theory]
    [InlineData("IsMouseOverPropertyKey")]
    [InlineData("IsKeyboardFocusedPropertyKey")]
    [InlineData("IsPressedPropertyKey")]
    public void TheEdgedButtonOnTheDarkBandIsNeverUnderlined(string reached) => Sta.Run(() =>
    {
        Button button = new() { Content = "Get version 1.2.3" };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header.Edged");
        Border host = Host(BrandMode.Light, 300, button);
        SetReadOnly(button, reached, true);
        host.UpdateLayout();
        Assert.False(LinkCue.GetIsUnderlined(button));
        Assert.Empty(Assert.IsType<TextBlock>(Find<TextBlock>(button)).TextDecorations);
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
        // the disc is the sign; a plate and an edge are the pointer's
        Assert.False(BrandMotion.GetLit(Part("APlate")));
        Assert.Equal(0, ((System.Windows.Shapes.Ellipse)Part("ARing")).StrokeThickness);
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

    // ---- a menu's highlighted row is seen by its ring, and its words stay where they are ----

    // ---- a menu with nothing to tick has no tick column, and its divider lines up with the words ----
}
