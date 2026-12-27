// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// A button whose action always ends in Windows' permission prompt wears the UAC shield before its label (sgc-labs/sgc-shared#179,
/// <c>DESIGN_SYSTEM.md</c> section 6): the confirmation window's "yes" when its copy says so, a footer action that is dressed so. No other
/// button wears one, the label stays the button's content and its spoken name,
/// and the shield is drawn in every set at every scale and at 225% text.
/// </summary>
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class ShieldButtonTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];

    private static readonly bool[] Both = [true, false];
    private static readonly double[] Scales = [1.0, 1.5];
    private static readonly int[] TextSizes = [100, 225];

    private static readonly bool ShieldAvailable = UacShield.Picture is not null;

    private static ConfirmCopy Asks(bool shield,
        bool removes = false) =>
            new("Remove the sample?", "The sample is deleted for good.", string.Empty, "Remove sample", "Keep it", Removes: removes,
                GoesAheadIsMain: !removes, AsksForPermission: shield);

    /// <summary>The elements the button actually draws:
    /// its label template is in the visual tree, which the logical walk does not enter.</summary>
    private static IEnumerable<T> Drawn<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) { yield return found; }
            foreach (T inner in Drawn<T>(child)) { yield return inner; }
        }
    }

    private static UacShieldMark? ShieldOf(Button button) => Drawn<UacShieldMark>(button).FirstOrDefault();

    [Fact]
    public void OnlyTheYesOfAQuestionThatAlwaysAsksWearsTheShieldAndTheLabelIsUnchanged() => Sta.Run(() =>
    {
        foreach (bool shield in Both)
        {
            ConfirmWindow w = new("Sample App", Asks(shield));
            Looks.ShowOutOfSight(w);
            try
            {
                bool shouldWear = shield && ShieldAvailable;
                Assert.Equal(shouldWear, ShieldOf(w.AYes) is not null);
                // the shield is drawn and never spoken: the button's hint says it, and only where it is worn
                Assert.Equal(shield ? ConfirmWindow.AsksForPermissionHelp : ConfirmWindow.GoesAheadHelp,
                    System.Windows.Automation.AutomationProperties.GetHelpText(w.AYes));
                Assert.Null(w.ANo.ContentTemplate);   // the way out never asks Windows for anything
                Assert.Null(ShieldOf(w.ANo));
                Assert.Equal("Remove sample", w.AYes.Content);
                Assert.Equal("Remove sample", UIElementAutomationPeer.CreatePeerForElement(w.AYes).GetName());
                Assert.Equal("Keep it", UIElementAutomationPeer.CreatePeerForElement(w.ANo).GetName());
            }
            finally { w.Close(); }
        }
    });

    [Fact]
    public void ADressedFooterActionWearsTheShieldOnlyWhenItAlwaysAsksAndLosesItWhenTheActionChanges() => Sta.Run(() =>
    {
        Button action = new() { Content = "Update Snowflake" };
        ActionButton.Dress(action, removes: false, asksForPermission: true);
        Assert.Equal(ShieldAvailable, action.ContentTemplate is not null);
        // the footer's action changes while the window is open: the shield goes with the old one
        ActionButton.Dress(action, removes: false);
        Assert.Null(action.ContentTemplate);
        ActionButton.Dress(action, removes: true, asksForPermission: true);
        Assert.Equal(ShieldAvailable, action.ContentTemplate is not null);
        Assert.Equal("Update Snowflake", action.Content);
        Assert.Throws<ArgumentNullException>(() => ActionButton.Shield(null!, true));
    });

    [Fact]
    public void ACopyAsksForNothingUnlessItSaysSoAndOneCopyCanAskWhileRemoving()
    {
        Assert.False(new ConfirmCopy("Sure?", "", "", "Yes", "No").AsksForPermission);
        Assert.True(Asks(true, removes: true).AsksForPermission);
    }

    /// <summary>Windows gives the shield at each screen's own size:
    /// 16 pixels at 100%, 20 at 125%, 24 at 150%, 32 at 200%, each read once and kept.</summary>
    [Fact]
    public void TheShieldIsReadAtTheDevicePixelsOfEachScale()
    {
        if (!ShieldAvailable) { return; }
        foreach ((double scale, int pixels) in new[] { (1.0, 16), (1.25, 20), (1.5, 24), (1.75, 28), (2.0, 32), (3.0, 48) })
        {
            Assert.Equal(pixels, UacShield.PixelsAt(scale));
            BitmapSource picture = Assert.IsAssignableFrom<BitmapSource>(UacShield.PictureAt(scale));
            Assert.Equal((pixels, pixels), (picture.PixelWidth, picture.PixelHeight));
            Assert.True(picture.IsFrozen);
            Assert.Same(picture, UacShield.PictureAt(scale));
        }
        Assert.Same(UacShield.Picture, UacShield.PictureAt(1.0));
        Assert.Equal(16, UacShield.PixelsAt(double.NaN));
        Assert.Equal(16, UacShield.PixelsAt(0));
    }

    /// <summary>
    /// On a screen at 150% the button's shield is the 24-pixel picture Windows gives, drawn on whole device pixels and pixel for pixel:
    /// each pixel of the window's picture is that picture's pixel laid over the button, so nothing was stretched or blurred.
    /// Laid out again at 100%, the same mark draws the 16-pixel one.
    /// </summary>
    [Fact]
    public void TheShieldIsDrawnPixelForPixelFromThePictureForItsScreensScale() => Sta.Run(() =>
    {
        if (!ShieldAvailable) { return; }
        ConfirmWindow w = new("Sample App", Asks(true));
        BrandTheme.Use(w, BrandMode.Light);
        Looks.ShowOutOfSight(w);
        try
        {
            foreach (double scale in Scales)
            {
                Looks.LayOutAt(w, scale);
                Looks.Settle(w);
                UacShieldMark shield = ShieldOf(w.AYes) ?? throw new InvalidOperationException("no shield");
                UacShield.SetEdged(shield, false);   // the shield alone: its keyline is checked on its own below
                Looks.Settle(w);
                BitmapSource source = Assert.IsAssignableFrom<BitmapSource>(shield.Shown);
                int side = UacShield.PixelsAt(scale);
                Assert.Equal(side, source.PixelWidth);
                BitmapSource picture = Looks.Picture(w, scale, Colors.Magenta);
                Point corner = shield.TransformToAncestor(w).Transform(new Point(0, 0));
                double x = corner.X * scale, y = corner.Y * scale;
                Assert.True(Math.Abs(x - Math.Round(x)) < 0.01 && Math.Abs(y - Math.Round(y)) < 0.01,
                    $"at {scale:0.#} the shield starts between device pixels ({x}, {y})");
                Looks.Pixels window = new(picture);
                // the button's fill, just before the shield
                Color under = window.At((int)Math.Round(x) - 3, (int)Math.Round(y) + (side / 2));
                byte[] shieldPixels = new byte[side * side * 4];
                new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0).CopyPixels(shieldPixels, side * 4, 0);
                int worst = 0;
                for (int row = 0; row < side; row++)
                {
                    for (int col = 0; col < side; col++)
                    {
                        int i = ((row * side) + col) * 4;
                        double keep = 1 - (shieldPixels[i + 3] / 255.0);
                        Color drawn = window.At((int)Math.Round(x) + col, (int)Math.Round(y) + row);
                        worst = Math.Max(worst, (int)Math.Ceiling(Math.Abs(drawn.B - (shieldPixels[i] + (under.B * keep)))));
                        worst = Math.Max(worst, (int)Math.Ceiling(Math.Abs(drawn.G - (shieldPixels[i + 1] + (under.G * keep)))));
                        worst = Math.Max(worst, (int)Math.Ceiling(Math.Abs(drawn.R - (shieldPixels[i + 2] + (under.R * keep)))));
                    }
                }
                Assert.True(worst <= 3,
                    $"at {scale:0.#} the shield is not drawn pixel for pixel from the {side}-pixel picture (a channel is off by {worst})");
            }
        }
        finally { w.Close(); }
    });

    /// <summary>
    /// In an app that asks for it the shield grows with the text, to one and a half times, and is the picture of that size.
    /// </summary>
    [Fact]
    public void TheShieldGrowsWithTheTextOnlyWhereTheAppAsksForIt() => Sta.Run(() =>
    {
        if (!ShieldAvailable) { return; }
        foreach ((int text, bool grows, int side) in new[] { (225, false, 16), (100, true, 16), (125, true, 20), (225, true, 24) })
        {
            using IDisposable size = TextScale.Force(text);
            UacShield.GrowsWithText = grows;
            ConfirmWindow w = new("Sample App", Asks(true));
            try
            {
                Looks.ShowOutOfSight(w);
                UacShieldMark shield = ShieldOf(w.AYes) ?? throw new InvalidOperationException("no shield");
                double scale = VisualTreeHelper.GetDpi(shield).DpiScaleX;
                Assert.Equal(UacShield.PixelsAt(scale * side / 16), Assert.IsAssignableFrom<BitmapSource>(shield.Shown).PixelWidth);
                Rect place = shield.TransformToAncestor(w).TransformBounds(new Rect(shield.RenderSize));
                Assert.Equal(side, place.Width, 0.01);
            }
            finally
            {
                UacShield.GrowsWithText = false;
                w.Close();
            }
        }
    });

    /// <summary>The keyline's shape is the shield's grown by one device pixel at 100% and two at 150%,
    /// on a square that much wider each way; read once and kept.</summary>
    [Fact]
    public void TheKeylineIsTheShieldsShapeGrownByAboutOnePixel()
    {
        if (!ShieldAvailable) { return; }
        foreach ((double scale, int grow) in new[] { (1.0, 1), (1.25, 1), (1.5, 2), (2.0, 2), (3.0, 3) })
        {
            Assert.Equal(grow, UacShield.EdgePixelsAt(scale));
            BitmapSource edge = Assert.IsAssignableFrom<BitmapSource>(UacShield.EdgeAt(scale));
            int side = UacShield.PixelsAt(scale) + (2 * grow);
            Assert.Equal((side, side), (edge.PixelWidth, edge.PixelHeight));
            Assert.True(edge.IsFrozen);
            Assert.Same(edge, UacShield.EdgeAt(scale));
        }
        Assert.Equal(1, UacShield.EdgePixelsAt(double.NaN));
        Assert.Throws<ArgumentNullException>(() => UacShield.GetEdged(null!));
    }

    /// <summary>
    /// On the primary button, in every set and at both scales, the shield wears a keyline in the label's colour: every pixel the grown
    /// shape covers and the shield does not is the label's colour, and that colour stands out from the button's fill by at least 3:1,
    /// so the shield's outline does too.
    /// </summary>
    [Fact]
    public void ThePrimaryButtonsShieldWearsAKeylineInTheLabelsColourInEverySet() => Sta.Run(() =>
    {
        if (!ShieldAvailable) { return; }
        foreach (BrandMode mode in Modes)
        {
            ConfirmWindow w = new("Sample App", Asks(true));
            BrandTheme.Use(w, mode);
            Looks.ShowOutOfSight(w);
            try
            {
                if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(w.Resources, on: true); }
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(w, scale);
                    Looks.Settle(w);
                    string where = $"{mode} at {scale:0.#}";
                    UacShieldMark shield = ShieldOf(w.AYes) ?? throw new InvalidOperationException("no shield");
                    Color label = Assert.IsType<SolidColorBrush>(w.AYes.Foreground, exactMatch: false).Color;
                    Assert.Equal(label, Assert.IsType<SolidColorBrush>(shield.Edge, exactMatch: false).Color);
                    BitmapSource picture = Looks.Picture(w, scale, Colors.Magenta);
                    Point corner = shield.TransformToAncestor(w).Transform(new Point(0, 0));
                    int x = (int)Math.Round(corner.X * scale), y = (int)Math.Round(corner.Y * scale);
                    int side = UacShield.PixelsAt(scale), grow = UacShield.EdgePixelsAt(scale), outer = side + (2 * grow);
                    byte[] shieldPixels = new byte[side * side * 4];
                    new FormatConvertedBitmap(Assert.IsAssignableFrom<BitmapSource>(shield.Shown), PixelFormats.Pbgra32, null,
                        0).CopyPixels(shieldPixels, side * 4, 0);
                    byte[] edgeAlpha = Alphas(UacShield.EdgeAt(scale)!, outer);
                    Looks.Pixels window = new(picture);
                    Color fill = window.At(x - grow - 3, y + (side / 2));   // the button's fill, just before the keyline
                    Assert.True(Looks.Ratio(label, fill) >= 3,
                        $"{where}: the label's colour stands out from the fill by only {Looks.Ratio(label, fill):0.##}:1");
                    int keyline = 0, worst = 0;
                    for (int row = 0; row < outer; row++)
                    {
                        for (int col = 0; col < outer; col++)
                        {
                            // fully inside the grown shape: the label's colour, with the shield laid over it
                            if (edgeAlpha[(row * outer) + col] != 255) { continue; }
                            int sr = row - grow, sc = col - grow, i = ((sr * side) + sc) * 4;
                            bool inSquare = sr >= 0 && sc >= 0 && sr < side && sc < side;
                            double keep = inSquare ? 1 - (shieldPixels[i + 3] / 255.0) : 1;
                            if (keep <= 0) { continue; }
                            if (keep >= 0.5) { keyline++; }   // a pixel where the keyline, not the shield, is most of what shows
                            Color drawn = window.At(x - grow + col, y - grow + row);
                            worst = Math.Max(worst,
                                (int)Math.Ceiling(Math.Abs(drawn.B - ((inSquare ? shieldPixels[i] : 0) + (label.B * keep)))));
                            worst = Math.Max(worst,
                                (int)Math.Ceiling(Math.Abs(drawn.G - ((inSquare ? shieldPixels[i + 1] : 0) + (label.G * keep)))));
                            worst = Math.Max(worst,
                                (int)Math.Ceiling(Math.Abs(drawn.R - ((inSquare ? shieldPixels[i + 2] : 0) + (label.R * keep)))));
                        }
                    }
                    Assert.True(keyline >= side * 3 / 2, $"{where}: the keyline shows on only {keyline} pixels");
                    Assert.True(worst <= 3,
                        $"{where}: the keyline is not the label's colour under the shield (a channel is off by {worst})");
                }
            }
            finally { w.Close(); }
        }
    });

    /// <summary>
    /// Any other button keeps the shield as Windows draws it in light and dark, where its own fill sets the shield off, and wears the
    /// keyline in high contrast, where the theme's colours decide everything: a removal that asks for permission is a quiet danger button.
    /// Written as pictures with <c>SGC_LOOKS_DIR</c> set.
    /// </summary>
    [Fact]
    public void AnyOtherButtonsShieldWearsAKeylineOnlyInHighContrast() => Sta.Run(() =>
    {
        if (!ShieldAvailable) { return; }
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            ConfirmWindow w = new("Sample App", Asks(true, removes: true));
            BrandTheme.Use(w, mode);
            Looks.ShowOutOfSight(w);
            try
            {
                if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(w.Resources, on: true); }
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(w, scale);
                    Looks.Settle(w);
                    UacShieldMark shield = ShieldOf(w.AYes) ?? throw new InvalidOperationException("no shield");
                    if (mode == BrandMode.HighContrast)
                    {
                        Color label = Assert.IsType<SolidColorBrush>(w.AYes.Foreground, exactMatch: false).Color;
                        Assert.Equal(label, Assert.IsType<SolidColorBrush>(shield.Edge, exactMatch: false).Color);
                    }
                    else { Assert.Null(shield.Edge); }
                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(Looks.Picture(w, scale, Colors.Magenta)));
                    using FileStream file = File.Create(Path.Join(dir,
                        $"confirm-shield-removes-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                    png.Save(file);
                }
            }
            finally { w.Close(); }
        }
    });

    /// <summary>The link in a main window's bottom bar and a row of the tray's menu have styles of their own.</summary>
    [Theory]
    [InlineData("Brand.Style.Button.Link")]
    [InlineData("Brand.Style.MenuItem")]
    public void TheShieldOfALinkOrAMenuRowWearsAKeylineOnlyInHighContrast(string style) => Sta.Run(() =>
    {
        if (!ShieldAvailable) { return; }
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            UacShieldMark shield = new() { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            StackPanel label = new() { Orientation = Orientation.Horizontal, Children = { shield, new TextBlock { Text = "Settings" } } };
            Control control = style == "Brand.Style.MenuItem" ? new MenuItem { Header = label } : new Button { Content = label };
            control.SetResourceReference(FrameworkElement.StyleProperty, style);
            control.Margin = new Thickness(24);
            Window window = new() { Content = control, SizeToContent = SizeToContent.WidthAndHeight };
            BrandTheme.Use(window, mode);
            window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
            Looks.ShowOutOfSight(window);
            try
            {
                if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, on: true); }
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);
                    Looks.Settle(window);
                    Color? words = mode == BrandMode.HighContrast ? ((SolidColorBrush)control.Foreground).Color : null;
                    Assert.Equal(words, (shield.Edge as SolidColorBrush)?.Color);
                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(Looks.Picture(window, scale, Colors.Magenta)));
                    string name = $"shield-{control.GetType().Name}-{mode}-{scale * 100:0}.png";
                    using FileStream file = File.Create(Path.Join(dir, name));
                    png.Save(file);
                }
            }
            finally { window.Close(); }
        }
    });

    private static byte[] Alphas(BitmapSource picture, int side)
    {
        byte[] pixels = new byte[side * side * 4];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, side * 4, 0);
        byte[] alpha = new byte[side * side];
        for (int i = 0; i < alpha.Length; i++) { alpha[i] = pixels[(i * 4) + 3]; }
        return alpha;
    }

    /// <summary>The shield is a picture in front of the label: drawn, in every set, at 100%, 150% and 225% text,
    /// with the label after it and neither cut off by the button.</summary>
    [Fact]
    public void TheShieldIsDrawnBeforeTheLabelInEverySetAtEveryScaleAndAtLargeText() => Sta.Run(() =>
    {
        if (!ShieldAvailable) { return; }
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            foreach (double scale in Scales)
            {
                foreach (int text in TextSizes)
                {
                    using IDisposable size = TextScale.Force(text);
                    ConfirmWindow w = new("Sample App", Asks(true, removes: false));
                    BrandTheme.Use(w, mode);
                    Looks.ShowOutOfSight(w);
                    try
                    {
                        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(w.Resources, on: true); }
                        Looks.LayOutAt(w, scale);
                        Looks.Settle(w);
                        BitmapSource picture = Looks.Picture(w, scale, Colors.Magenta);
                        UacShieldMark shield = ShieldOf(w.AYes) ?? throw new InvalidOperationException("no shield");
                        AccessText label = Drawn<AccessText>(w.AYes).Single();
                        Rect mark = shield.TransformToAncestor(w).TransformBounds(new Rect(0, 0, shield.ActualWidth, shield.ActualHeight));
                        Rect words = label.TransformToAncestor(w).TransformBounds(new Rect(0, 0, label.ActualWidth, label.ActualHeight));
                        Rect button = w.AYes.TransformToAncestor(w)
                            .TransformBounds(new Rect(0, 0, w.AYes.ActualWidth, w.AYes.ActualHeight));
                        string where = $"{mode} at {scale:0.#} and {text}% text";
                        Assert.True(mark.Right + 7.5 <= words.Left, $"{where}: the shield and the label touch");
                        Assert.True(button.Left < mark.Left && words.Right < button.Right,
                            $"{where}: the shield or the label is cut by the button");
                        Assert.True(Math.Abs((mark.Top + mark.Bottom) / 2 - (words.Top + words.Bottom) / 2) < 3,
                            $"{where}: the shield is not level with the label");
                        Looks.Pixels pixels = new(picture);
                        Color corner = pixels.At((int)(mark.Left * scale) + 1, (int)(mark.Top * scale) + 1);
                        int drawn = pixels.NotBackground(corner, (int)(mark.Left * scale), (int)(mark.Top * scale),
                            (int)(mark.Right * scale), (int)(mark.Bottom * scale));
                        Assert.True(drawn > 40, $"{where}: the shield is not drawn ({drawn} pixels)");
                        if (dir is null) { continue; }
                        PngBitmapEncoder png = new();
                        png.Frames.Add(BitmapFrame.Create(picture));
                        using FileStream file = File.Create(Path.Join(dir,
                            $"confirm-shield-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}-text{text}.png"));
                        png.Save(file);
                    }
                    finally { w.Close(); }
                }
            }
        }
    });
}
