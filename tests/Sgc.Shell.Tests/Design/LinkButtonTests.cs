// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The link button (DESIGN_SYSTEM.md section 6): an outline in high contrast before it is pointed at,
/// a look of its own while it is pressed, and as high as its words.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class LinkButtonTests
{
    private static readonly int[] s_texts = [100, 225];

    private static Button Link(string words)
    {
        Button link = new() { Content = words };
        link.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Link");
        return link;
    }

    private static T Named<T>(Control control, string name) where T : class =>
        Assert.IsType<T>(control.Template.FindName(name, control), exactMatch: false);

    private static void SetReadOnly(DependencyObject element, Type owner, string key, bool value)
    {
        FieldInfo field = owner.GetField(key, BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException($"{key} is not on {owner.Name} in this version of WPF");
        element.SetValue((DependencyPropertyKey)field.GetValue(null)!, value);
    }

    private static void PointAt(UIElement element) => SetReadOnly(element, typeof(UIElement), "IsMouseOverPropertyKey", true);

    private static void Press(ButtonBase button)
    {
        PointAt(button);
        SetReadOnly(button, typeof(ButtonBase), "IsPressedPropertyKey", true);
    }

    private static PartSheet Sheet(BrandMode mode, params UIElement[] rows)
    {
        StackPanel page = new() { Margin = new Thickness(24) };
        foreach (UIElement row in rows) { _ = page.Children.Add(row); }
        PartSheet sheet = new(page, mode, 420);
        if (mode == BrandMode.HighContrast)
        {
            ContrastStandIn.Set(sheet.Window.Resources, on: true);
            Looks.Settle(sheet.Window);
        }
        return sheet;
    }

    private static Expander LearnMore(string words, bool on = true)
    {
        Expander more = new() { Header = words, Content = new TextBlock { Text = "More" }, IsEnabled = on };
        more.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        return more;
    }

    [Fact]
    public void AtRestALinkHasAnOutlineInHighContrastAndNoneElsewhereAndOffItIsDimmed() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            Button on = Link("Learn more"), off = Link("Not now");
            off.IsEnabled = false;
            using PartSheet sheet = Sheet(mode, on, off);
            Looks.Pixels pixels = sheet.Draw("link-rest", 1);
            foreach ((Button link, string token) in new[] { (on, "Ring"), (off, "RingDisabled") })
            {
                Rect edge = sheet.Place(Named<Border>(link, "ARing"));
                Color back = sheet.Colour("Brand.Window");
                int seen = pixels.NotBackground(back, (int)edge.Left, (int)edge.Top + 8, (int)edge.Left + 1, (int)edge.Bottom - 8);
                Assert.True(mode == BrandMode.HighContrast ? seen > 0 : seen == 0,
                    $"{mode}: {link.Content} has {seen} pixels of an outline");
                Assert.Equal(sheet.Colour("Brand." + token), ((SolidColorBrush)Named<Border>(link, "ARing").BorderBrush).Color);
            }
            if (mode == BrandMode.HighContrast) { Assert.NotEqual(sheet.Colour("Brand.Ring"), sheet.Colour("Brand.RingDisabled")); }
        }
    });

    [Fact]
    public void ALinkAndLearnMoreLookDifferentWhilePressedInEverySet() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            // the same words three times, so that only the state can make the pictures differ
            Button[] links = [Link("Learn more"), Link("Learn more"), Link("Learn more")];
            Expander[] headers = [LearnMore("Learn more"), LearnMore("Learn more"), LearnMore("Learn more")];
            using PartSheet sheet = Sheet(mode, [.. links, .. headers]);
            ButtonBase[] openers = [.. headers.Select(h => PartSheet.Inside<ToggleButton>(h))];
            foreach (ButtonBase[] three in new ButtonBase[][] { links, openers })
            {
                PointAt(three[1]);
                Press(three[2]);
                Looks.Settle(sheet.Window);
                double[] edges = [.. three.Select(b => Named<Border>(b, "ARing").BorderThickness.Left)];
                Assert.Equal([1, 2, 3], edges);
                Assert.Equal([(0, 0), (1, 0), (1, 1)],
                    three.Select(b => ((int)Named<Border>(b, "AHover").Opacity, (int)Named<Border>(b, "APress").Opacity)));
                Assert.Equal(sheet.Colour("Brand.Pressed"), ((SolidColorBrush)Named<Border>(three[2], "APress").Background).Color);
            }
            // there the ring says it
            if (mode != BrandMode.HighContrast) { Assert.NotEqual(sheet.Colour("Brand.Pressed"), sheet.Colour("Brand.Well")); }
        }
    });

    [Theory]
    [InlineData(100, 32, 32)]
    [InlineData(150, 32, 36)]
    [InlineData(225, 40, 48)]
    public void ALinkIsAsHighAsItsWordsAndItsOutlineGoesRoundThem(int text, double least, double most) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        Button link = Link("Open firewall settings");
        using PartSheet sheet = Sheet(BrandMode.HighContrast, link);
        Assert.InRange(link.ActualHeight, least, most);
        TextBlock words = PartSheet.Inside<TextBlock>(link);
        Rect edge = sheet.Place(Named<Border>(link, "ARing")), at = sheet.Place(words);
        Assert.True(edge.Contains(at), $"the words at {at} run out of the outline at {edge}");
        Assert.Equal(4, at.Left - edge.Left, 0.5);
        Assert.Equal(4, edge.Right - at.Right, 0.5);
        Assert.All(PartSheet.Every(link).OfType<FrameworkElement>().Append(link), e => Assert.Null(LayoutInformation.GetLayoutClip(e)));
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void TwoLinksSixteenApartKeepEightBetweenTheirOutlines(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        Button first = Link("Update"), second = Link("Later"), under = Link("Later");
        StackPanel row = new() { Orientation = Orientation.Horizontal };
        second.Margin = new Thickness(16, 0, 0, 0);
        _ = row.Children.Add(first);
        _ = row.Children.Add(second);
        using PartSheet sheet = Sheet(BrandMode.HighContrast, row, under);
        Rect a = sheet.Place(Named<Border>(first, "ARing")), b = sheet.Place(Named<Border>(second, "ARing")),
            c = sheet.Place(Named<Border>(under, "ARing"));
        Assert.Equal(8, b.Left - a.Right, 0.5);
        Assert.Equal(4, c.Top - a.Bottom, 0.5);   // one under another with no room given between them
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void LinksThatWrapInANoticeOrAStateLineKeepEightToo(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        foreach (Panel row in new Panel[] { new ButtonRow { Gap = 16, Centred = true, ClosedUp = true }, new CentredRow() })
        {
            Button first = Link("Open firewall settings"), second = Link("Learn more");
            _ = row.Children.Add(first);
            _ = row.Children.Add(second);
            row.Width = 150.0 * text / 100;   // room for one of them
            using PartSheet sheet = Sheet(BrandMode.HighContrast, row);
            Rect a = sheet.Place(Named<Border>(first, "ARing")), b = sheet.Place(Named<Border>(second, "ARing"));
            Assert.Equal(8, b.Top - a.Bottom, 0.5);
        }
    });

    [HiddenDesktopFact]
    public void TheGalleryShowsEveryStateAndTheKeyboardsRingStandsOutsideTheOutline() => Sta.Run(() =>
    {
        PropertyInfo always = typeof(KeyboardNavigation).GetProperty("AlwaysShowFocusVisual", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("AlwaysShowFocusVisual is not in this version of WPF");
        object? was = always.GetValue(null);
        always.SetValue(null, true);
        try
        {
            using IDisposable motion = MotionPreference.Force(still: true);
            foreach (int text in s_texts)
            {
                using IDisposable size = TextScale.Force(text);
                foreach (BrandMode mode in PartSheet.Modes)
                {
                    Button over = Link("Pointed at"), pressed = Link("Pressed"), off = Link("Off"), keyboard = Link("With the keyboard");
                    Expander header = LearnMore("Learn more, pressed");
                    off.IsEnabled = false;
                    using PartSheet sheet = Sheet(mode, Link("At rest"), over, pressed, off, keyboard, header);
                    PointAt(over);
                    Press(pressed);
                    Press(PartSheet.Inside<ToggleButton>(header));
                    _ = sheet.Window.Activate();
                    _ = Keyboard.Focus(keyboard);
                    Looks.Settle(sheet.Window);
                    System.Windows.Shapes.Rectangle ring = Assert.Single(PartSheet.Every(sheet.Window)
                        .OfType<System.Windows.Shapes.Rectangle>(), r => r.IsVisible && r.StrokeThickness is 2 && r.RadiusX is 8);
                    Rect at = sheet.Place(ring), edge = sheet.Place(Named<Border>(keyboard, "ARing"));
                    // 2 of the ring, 2 free
                    Assert.Equal((4, 4, 4, 4),
                        (Math.Round(edge.Left - at.Left), Math.Round(edge.Top - at.Top), Math.Round(at.Right - edge.Right),
                            Math.Round(at.Bottom - edge.Bottom)));
                    foreach (double scale in PartSheet.Scales) { _ = sheet.Draw($"link-states-text{text}", scale); }
                    if (mode != BrandMode.HighContrast)
                    {
                        Assert.DoesNotContain(sheet.WeakWords("Brand.Window"), w => !w.Contains("Off", StringComparison.Ordinal));
                    }
                }
            }
        }
        finally { always.SetValue(null, was); }
    });
}
