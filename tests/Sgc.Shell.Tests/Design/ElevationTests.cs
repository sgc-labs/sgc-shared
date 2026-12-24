// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests.Design;

/// <summary>DESIGN_SYSTEM section 4: a tile lies on the page with a card's soft shadow,
/// a menu and a tooltip float with one, and high contrast has none.</summary>
[Trait("Tier", "Window")]
public sealed class ElevationTests
{
    private static double Shadow(Control control)
    {
        _ = control.ApplyTemplate();
        Border plate = Assert.IsType<Border>(control.Template.FindName("AShadow", control));
        return Assert.IsType<DropShadowEffect>(plate.Effect).Opacity;
    }

    // set SGC_LOOKS_DIR to look at the three of them: nothing is written otherwise
    private static void Picture(string name, FrameworkElement element, Color back)
    {
        if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is not { Length: > 0 } dir) { return; }
        const double Scale = 1.5;
        int width = (int)Math.Ceiling(element.ActualWidth * Scale), height = (int)Math.Ceiling(element.ActualHeight * Scale);
        RenderTargetBitmap bitmap = new(width, height, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        DrawingVisual page = new();
        using (DrawingContext draw = page.RenderOpen())
        {
            draw.DrawRectangle(new SolidColorBrush(back), null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        }
        bitmap.Render(page);
        bitmap.Render(element);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        _ = Directory.CreateDirectory(dir);
        using FileStream file = File.Create(Path.Combine(dir, name + ".png"));
        png.Save(file);
    }

    [Theory]
    [InlineData(BrandMode.Light, 0.10)]
    [InlineData(BrandMode.Dark, 0.35)]
    [InlineData(BrandMode.HighContrast, 0.0)]
    public void ATileAMenuAndATooltipCastTheModesShadow(BrandMode mode, double opacity) => Sta.Run(() =>
    {
        Window window = new() { Width = 320, Height = 240 };
        BrandTheme.Use(window, mode);
        StatTile tile = new() { Header = "Today", Content = "5", Detail = "350 KB" };
        tile.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
        ContextMenu menu = new();
        menu.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ContextMenu");
        _ = menu.Items.Add(new MenuItem { Header = "Open" });
        ToolTip tip = new() { Content = "1,234,567" };   // no style named: the implicit one reaches it
        tile.ContextMenu = menu;
        tile.ToolTip = tip;
        Border page = new() { Padding = new Thickness(16), Child = tile };
        page.SetResourceReference(Border.BackgroundProperty, "Brand.Window");
        window.Content = page;
        Looks.ShowOutOfSight(window);
        try
        {
            Assert.Equal(opacity, Shadow(tile), 3);

            menu.PlacementTarget = tile;
            menu.IsOpen = true;
            tip.PlacementTarget = tile;
            tip.IsOpen = true;
            window.UpdateLayout();

            // the popups are see-through, so the room round each plate shows nothing but its shadow
            Assert.True(Assert.IsType<Popup>(LogicalTreeHelper.GetParent(menu)).AllowsTransparency);
            Assert.True(Assert.IsType<Popup>(LogicalTreeHelper.GetParent(tip)).AllowsTransparency);
            Assert.Equal(opacity, Shadow(menu), 3);
            Assert.Equal(opacity, Shadow(tip), 3);

            Color back = ((SolidColorBrush)window.FindResource("Brand.Window")).Color;
            Picture($"elevation-tile-{mode}", page, back);
            Picture($"elevation-menu-{mode}", menu, back);
            Picture($"elevation-tooltip-{mode}", tip, back);
        }
        finally
        {
            tip.IsOpen = false;
            menu.IsOpen = false;
            window.Close();
        }
    });
}
