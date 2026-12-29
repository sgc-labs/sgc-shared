// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>Headings in one row that open a part each (<see cref="DisclosureHeader.Opens"/>), and the note of an "i"
/// (<see cref="InfoGlyphButton.Note"/>).</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class OpenedPartTests
{
    private sealed class Rig : IDisposable
    {
        internal DisclosureHeader First { get; } = new() { Content = "Is it safe for me?" };

        internal DisclosureHeader Second { get; } = new() { Content = "What's new in 1.0.0" };

        internal TextBlock FirstPart { get; } = new() { Text = "One line.\nTwo lines.\nThree lines." };

        internal TextBlock SecondPart { get; } = new() { Text = "Another line." };

        internal PartSheet Sheet { get; }

        internal Rig(BrandMode mode = BrandMode.Light)
        {
            ButtonRow row = new() { Centred = true, ClosedUp = true, Gap = 24 };
            foreach (DisclosureHeader header in new[] { First, Second })
            {
                header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.DisclosureHeader");
                _ = row.Children.Add(header);
            }
            foreach (TextBlock part in new[] { FirstPart, SecondPart })
            {
                part.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.Body");
            }
            (First.Opens, Second.Opens) = (FirstPart, SecondPart);
            Sheet = new PartSheet(new StackPanel { Margin = new Thickness(28), Children = { row, FirstPart, SecondPart } }, mode, 420);
        }

        public void Dispose() => Sheet.Dispose();
    }

    [Fact]
    public void OneIsOpenAtATimeAndNoHeadingMoves() => Sta.Run(() =>
    {
        using Rig r = new();
        Assert.False(r.FirstPart.IsVisible || r.SecondPart.IsVisible);
        (Rect, Rect) at = (r.Sheet.Place(r.First), r.Sheet.Place(r.Second));
        foreach (DisclosureHeader pressed in new[] { r.First, r.Second, r.First })
        {
            pressed.IsChecked = true;
            Assert.Equal(pressed == r.First, r.FirstPart.Visibility == Visibility.Visible);   // the other is gone at once
            Assert.Equal(pressed == r.Second, r.SecondPart.Visibility == Visibility.Visible);
            Assert.Equal(pressed == r.First, r.First.IsChecked);
            Assert.Equal(pressed == r.Second, r.Second.IsChecked);
            Looks.Settle(r.Sheet.Window);
            Assert.Equal(at, (r.Sheet.Place(r.First), r.Sheet.Place(r.Second)));
        }
        r.First.IsChecked = false;
        Assert.True(Sta.Until(() => !r.FirstPart.IsVisible));
        Assert.False(r.SecondPart.IsVisible);
    });

    [Fact]
    public void AScreenReaderHearsTheFirstCloseAndTheSecondOpen() => Sta.Run(() =>
    {
        using Rig r = new();
        _ = UIElementAutomationPeer.CreatePeerForElement(r.First);
        AutomationPeer second = UIElementAutomationPeer.CreatePeerForElement(r.Second);
        r.First.IsChecked = true;
        List<(ExpandCollapseState Was, ExpandCollapseState Now)> heard = [];
        using (DisclosureHeader.Watch(heard)) { ((IExpandCollapseProvider)second.GetPattern(PatternInterface.ExpandCollapse)).Expand(); }
        Assert.Equal([(ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed),
            (ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded)], heard);
        Assert.Equal("What's new in 1.0.0", second.GetName());
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void TheKeyboardOpensOneAndClosesTheOther(Key key) => Sta.Run(() =>
    {
        using Rig r = new();
        r.First.IsChecked = true;
        Assert.True(r.Second.Focus());
        _ = Looks.Press(r.Sheet.Window, key);
        Assert.True(r.Second.IsChecked);
        Assert.False(r.First.IsChecked);
        Assert.Same(r.Second, Looks.Focused(r.Sheet.Window));
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void TheRowIsDrawnWholeInEverySet(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            using Rig r = new(mode);
            r.First.IsChecked = true;
            foreach (double scale in PartSheet.Scales)
            {
                _ = r.Sheet.Draw($"folds-text{text}", scale);
                Assert.Empty(r.Sheet.WeakWords("Brand.Window"));
                Assert.All(new[] { r.First, r.Second }, h => Assert.InRange(r.Sheet.Place(h).Right, 0, 392.5));
                double foot = Math.Max(r.Sheet.Place(r.First).Bottom, r.Sheet.Place(r.Second).Bottom);
                Assert.True(r.Sheet.Place(r.FirstPart).Top >= foot - 0.5);
            }
        }
    });

    [Fact]
    public void AnInfoGlyphShowsItsNoteAndHasItRead() => Sta.Run(() =>
    {
        InfoGlyphButton glyph = new();
        glyph.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.InfoGlyph");
        TextBlock note = new() { Text = "A change can stop sharing." };
        glyph.Note = note;
        using PartSheet sheet = new(new StackPanel { Children = { glyph, note } }, BrandMode.Light, 420);
        Assert.False(note.IsVisible);
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            glyph.IsChecked = true;
            Assert.True(note.IsVisible);
            Assert.Same(note, Assert.Single(heard));
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(note));
            glyph.IsChecked = false;
        }
        Assert.True(Sta.Until(() => !note.IsVisible));
        Assert.Single(heard);
    });
}
