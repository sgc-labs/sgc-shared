// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>A number box that holds something unusable shows it as a heavier edge in the danger colour (a 2 px line in Windows' text colour
/// in high contrast), and the sentence under it has its own style.</summary>
[Trait("Tier", "Window")]
public sealed class InputErrorTests
{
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

    private static TextBox Box()
    {
        TextBox box = new() { Text = "300" };
        box.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.TextBox");
        return box;
    }

    private static Border Edge(TextBox box) => Assert.IsType<Border>(box.Template.FindName("AError", box));

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void ABoxWithAnErrorHasAHeavierEdgeInTheDangerColourAndOtherBoxesDoNot(BrandMode mode) => Sta.Run(() =>
    {
        TextBox bad = Box(), fine = Box();
        InputError.SetHasError(bad, true);
        Border host = Host(mode, bad, fine);

        Border edge = Edge(bad);
        Assert.Equal(Visibility.Visible, edge.Visibility);
        Assert.Equal(2, edge.BorderThickness.Left);   // the ordinary edge is 1 px: the extra weight is the cue that is not a colour
        SolidColorBrush danger = Assert.IsType<SolidColorBrush>(host.FindResource("Brand.DangerText"));
        Assert.Equal(danger.Color, Assert.IsType<SolidColorBrush>(edge.BorderBrush).Color);
        if (mode == BrandMode.HighContrast) { Assert.Equal(Colors.White, danger.Color); }   // Windows' text colour: no colour to lean on
        Assert.Equal(Visibility.Collapsed, Edge(fine).Visibility);

        InputError.SetHasError(bad, false);   // mended: the edge goes
        bad.UpdateLayout();
        Assert.Equal(Visibility.Collapsed, Edge(bad).Visibility);
    });

    [Fact]
    public void ANewBoxHasNoErrorAndTheFlagIsAnAttachedProperty() => Sta.Run(() =>
    {
        TextBox box = new();
        Assert.False(InputError.GetHasError(box));
        InputError.SetHasError(box, true);
        Assert.True(InputError.GetHasError(box));
        _ = Assert.Throws<ArgumentNullException>(() => InputError.GetHasError(null!));
        _ = Assert.Throws<ArgumentNullException>(() => InputError.SetHasError(null!, true));
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void TheSentenceUnderABoxIsInTheDangerColourAndWraps(BrandMode mode) => Sta.Run(() =>
    {
        TextBlock sentence = new() { Text = "Type a number from 1 to 200, or turn the limit off." };
        sentence.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Text.FieldError");
        Border host = Host(mode, sentence);
        Assert.Equal(TextWrapping.Wrap, sentence.TextWrapping);
        Assert.Equal(Assert.IsType<SolidColorBrush>(host.FindResource("Brand.DangerText")).Color,
            Assert.IsType<SolidColorBrush>(sentence.Foreground).Color);
    });
}
