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
/// A button whose action always ends in Windows' permission prompt wears the UAC shield before its label (sgc-labs/sgc-shared#179, <c>DESIGN_SYSTEM.md</c> section 5):
/// the confirmation window's "yes" when its copy says so, a footer action that is dressed so. No other button wears one, the label stays the button's content and its
/// spoken name, and the shield is drawn in every set at every scale and at 225% text.
/// </summary>
[Trait("Screen", "Size")]
public sealed class ShieldButtonTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];

    private static readonly bool[] Both = [true, false];
    private static readonly double[] Scales = [1.0, 1.5];
    private static readonly int[] TextSizes = [100, 225];

    private static readonly bool ShieldAvailable = UacShield.Picture is not null;

    private static ConfirmCopy Asks(bool shield, bool removes = false) => new("Remove the sample?", "The sample is deleted for good.", "Windows asks for your permission next.", "Remove sample", "Keep it", Removes: removes, GoesAheadIsMain: !removes, AsksForPermission: shield);

    /// <summary>The elements the button actually draws: its label template is in the visual tree, which the logical walk does not enter.</summary>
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

    private static Border? ShieldOf(Button button) => Drawn<Border>(button).FirstOrDefault(border => border.Background is ImageBrush);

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
                Assert.Equal(shouldWear, w.AYes.ContentTemplate is not null);
                Assert.Equal(shouldWear, ShieldOf(w.AYes) is not null);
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
        ActionButton.Dress(action, removes: false);   // the footer's action changes while the window is open: the shield goes with the old one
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

    /// <summary>The shield is a picture in front of the label: drawn, in every set, at 100%, 150% and 225% text, with the label after it and neither cut off by the button.</summary>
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
                        Border shield = ShieldOf(w.AYes) ?? throw new InvalidOperationException("no shield");
                        TextBlock label = Drawn<TextBlock>(w.AYes).First(block => block.Text == "Remove sample");
                        Rect mark = shield.TransformToAncestor(w).TransformBounds(new Rect(0, 0, shield.ActualWidth, shield.ActualHeight));
                        Rect words = label.TransformToAncestor(w).TransformBounds(new Rect(0, 0, label.ActualWidth, label.ActualHeight));
                        Rect button = w.AYes.TransformToAncestor(w).TransformBounds(new Rect(0, 0, w.AYes.ActualWidth, w.AYes.ActualHeight));
                        string where = $"{mode} at {scale:0.#} and {text}% text";
                        Assert.True(mark.Right + 7.5 <= words.Left, $"{where}: the shield and the label touch");
                        Assert.True(button.Left < mark.Left && words.Right < button.Right, $"{where}: the shield or the label is cut by the button");
                        Assert.True(Math.Abs((mark.Top + mark.Bottom) / 2 - (words.Top + words.Bottom) / 2) < 3, $"{where}: the shield is not level with the label");
                        Looks.Pixels pixels = new(picture);
                        Color corner = pixels.At((int)(mark.Left * scale) + 1, (int)(mark.Top * scale) + 1);
                        int drawn = pixels.NotBackground(corner, (int)(mark.Left * scale), (int)(mark.Top * scale), (int)(mark.Right * scale), (int)(mark.Bottom * scale));
                        Assert.True(drawn > 40, $"{where}: the shield is not drawn ({drawn} pixels)");
                        if (dir is null) { continue; }
                        PngBitmapEncoder png = new();
                        png.Frames.Add(BitmapFrame.Create(picture));
                        using FileStream file = File.Create(Path.Combine(dir, $"confirm-shield-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}-text{text}.png"));
                        png.Save(file);
                    }
                    finally { w.Close(); }
                }
            }
        }
    });
}
