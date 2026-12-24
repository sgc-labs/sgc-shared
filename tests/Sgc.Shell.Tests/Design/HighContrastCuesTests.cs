// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>High contrast has no colour to lean on, so the shapes carry it: an edge round every window, a second line inside a removal
/// button's edge, and Windows' disabled colour on every control that can be off.</summary>
[Trait("Tier", "Window")]
public sealed class HighContrastCuesTests
{
    private static readonly Color Grey = ContrastStandIn.HighContrastBlack.First(e => Equals(e.Key, SystemColors.GrayTextColorKey)).Value;

    private static Border Host(BrandMode mode, params UIElement[] children)
    {
        Border host = new() { Width = 400 };
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(host.Resources, true); }
        BrandTheme.Use(host, mode);
        StackPanel panel = new();
        foreach (UIElement c in children) { _ = panel.Children.Add(c); }
        host.Child = panel;
        host.Measure(new Size(400, 600));
        host.Arrange(new Rect(0, 0, 400, 600));
        host.UpdateLayout();
        return host;
    }

    private static Color ColourOf(Brush? brush) => Assert.IsType<SolidColorBrush>(brush).Color;

    [Theory]
    [InlineData(BrandMode.Light, 0)]
    [InlineData(BrandMode.Dark, 0)]
    [InlineData(BrandMode.HighContrast, 2)]
    public void EveryWindowHasAnEdgeInHighContrastInWindowsTextColourAndNoneElsewhere(BrandMode mode, double thickness) => Sta.Run(() =>
    {
        Window window = new();
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, true); }
        BrandTheme.Use(window, mode);
        window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        Assert.Equal(thickness, window.BorderThickness.Left);
        Assert.Equal(thickness, window.BorderThickness.Bottom);
        if (mode == BrandMode.HighContrast) { Assert.Equal(Colors.White, ColourOf(window.BorderBrush)); }
    });

    [Theory]
    [InlineData(BrandMode.Light, 0)]
    [InlineData(BrandMode.Dark, 0)]
    [InlineData(BrandMode.HighContrast, 1)]
    public void ARemovalButtonHasASecondLineInsideItsEdgeInHighContrastAndOtherButtonsDoNot(BrandMode mode, double inset) => Sta.Run(() =>
    {
        Button remove = new() { Content = "Remove sharing" };
        ActionButton.Dress(remove, removes: true);
        Button quiet = new() { Content = "Close" };
        quiet.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Quiet");
        Button main = new() { Content = "Keep it" };
        ActionButton.Dress(main, removes: false);
        _ = Host(mode, remove, quiet, main);

        Border line = Assert.IsType<Border>(remove.Template.FindName("AInset", remove));
        Assert.Equal(Visibility.Visible, line.Visibility);
        Assert.Equal(inset, line.BorderThickness.Left);
        if (inset > 0) { Assert.Equal(Colors.White, ColourOf(line.BorderBrush)); }   // the label's colour, Windows' text colour here
        foreach (Button other in (Button[])[quiet, main])
        {
            Assert.Equal(Visibility.Collapsed, Assert.IsType<Border>(other.Template.FindName("AInset", other)).Visibility);
        }

        remove.IsEnabled = false;   // off: the line goes grey with the label, as the edge does
        remove.UpdateLayout();
        if (inset > 0) { Assert.Equal(Grey, ColourOf(line.BorderBrush)); }
    });

    [Fact]
    public void AMenuItemOrAnyButtonThatIsNotARemovalNeverCarriesTheCue() => Sta.Run(() =>
    {
        Button button = new();
        Assert.False(RemovalCue.GetIsOn(button));
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.QuietDanger");
        _ = Host(BrandMode.HighContrast, button);
        Assert.True(RemovalCue.GetIsOn(button));
        Assert.Throws<ArgumentNullException>(() => RemovalCue.GetIsOn(null!));
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void ALearnMoreHeaderAndAnInfoGlyphThatAreOffAreDrawnInTheDisabledColour(BrandMode mode) => Sta.Run(() =>
    {
        Expander more = new() { Header = "Learn more", Content = new TextBlock { Text = "More" }, IsEnabled = false };
        more.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        ToggleButton glyph = new() { IsEnabled = false };
        glyph.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.InfoGlyph");
        Border host = Host(mode, more, glyph);
        Color off = ColourOf((Brush)host.FindResource("Brand.TextDisabled"));
        if (mode == BrandMode.HighContrast) { Assert.Equal(Grey, off); }

        DisclosureHeader header = Assert.IsType<DisclosureHeader>(Find(more, typeof(DisclosureHeader)));
        Assert.Equal(off, ColourOf(header.Foreground));
        Assert.Equal(off, ColourOf(glyph.Foreground));
        Border ring = Assert.IsType<Border>(header.Template.FindName("ARing", header));
        Assert.Equal(1, ring.BorderThickness.Left);
        if (mode == BrandMode.HighContrast) { Assert.Equal(Grey, ColourOf(ring.BorderBrush)); }   // an edge round grey words is grey too

        more.IsEnabled = true;   // on again: the family's colours come back
        glyph.IsEnabled = true;
        host.UpdateLayout();
        Assert.NotEqual(off, ColourOf(header.Foreground));
        Assert.NotEqual(off, ColourOf(glyph.Foreground));
    });

    private static DependencyObject? Find(DependencyObject root, Type type)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (type.IsInstanceOfType(child)) { return child; }
            if (Find(child, type) is { } deeper) { return deeper; }
        }
        return null;
    }
}
