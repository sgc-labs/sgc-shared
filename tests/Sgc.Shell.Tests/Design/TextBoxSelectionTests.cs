// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>Selected words in a text box can be read.</summary>
[Trait("Tier", "Window")]
public sealed class TextBoxSelectionTests
{
    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void SelectedWordsAreDrawnOverTheHighlight(BrandMode mode) => Sta.Run(() =>
    {
        TextBox box = new() { Text = "HHHH", Width = 200, Margin = new Thickness(20) };
        Window window = new() { Content = box, Width = 300, Height = 160, ShowInTaskbar = false };
        BrandTheme.Use(window, mode);
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, on: true); }
        box.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.TextBox");
        try
        {
            Looks.ShowOutOfSight(window);
            _ = Keyboard.Focus(box);
            box.SelectAll();
            Looks.Settle(window);
            Color Of(string token) => ((SolidColorBrush)window.FindResource("Brand." + token)).Color;
            Looks.Pixels pixels = new(Looks.Picture(window, 2, Of("Card")));
            Rect words = box.GetRectFromCharacterIndex(0);
            words.Union(box.GetRectFromCharacterIndex(box.Text.Length));
            words = box.TransformToAncestor((Visual)VisualTreeHelper.GetChild(window, 0)).TransformBounds(words);
            int highlight = 0, ink = 0;
            for (int y = (int)(words.Top * 2) + 1; y < (int)(words.Bottom * 2) - 1; y++)
            {
                for (int x = (int)(words.Left * 2) + 1; x < (int)(words.Right * 2) - 1; x++)
                {
                    Color at = pixels.At(x, y);
                    if (at == Of("Accent")) { highlight++; }
                    if (at == Of("OnAccent")) { ink++; }
                }
            }
            Assert.True(highlight > 200 && ink > 40, $"{mode}: {highlight} pixels of highlight and {ink} of words in {words}");
        }
        finally { window.Close(); }
    });
}
