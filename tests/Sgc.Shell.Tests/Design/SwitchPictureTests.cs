// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Draws the switch on and off, enabled and disabled, in a real window for every mode at 100% and 150%.
/// Checks that an on, disabled switch is filled grey, not accent, so it does not look pressable.
/// </summary>
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SwitchPictureTests
{
    private static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    private static readonly double[] Scales = [1.0, 1.5];

    private static CheckBox Switch(string words, bool on, bool enabled)
    {
        CheckBox toggle = new() { Content = words, IsChecked = on, IsEnabled = enabled };
        toggle.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Switch");
        return toggle;
    }

    [Fact]
    public void ASwitchThatIsOnAndGreyedOutIsFilledGreyInEverySetAndThePicturesAreWrittenForTheGallery() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: true);
        // set it to look at the pictures: nothing is written otherwise
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        foreach (BrandMode mode in Modes)
        {
            CheckBox on = Switch("Pause on battery", on: true, enabled: true), off = Switch("Limit speed", on: false, enabled: true);
            CheckBox onGreyed = Switch("On, and not to be changed", on: true, enabled: false),
                offGreyed = Switch("Off, and not to be changed", on: false, enabled: false);
            StackPanel stack = new();
            foreach (CheckBox child in new[] { on, off, onGreyed, offGreyed }) { _ = stack.Children.Add(child); }
            Border page = new() { Child = stack, Padding = new Thickness(24), Width = 320 };
            page.SetResourceReference(Border.BackgroundProperty, "Brand.Card");
            Window window = new()
            {
                Content = page,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false
            };
            BrandTheme.Use(window, mode);
            Looks.ShowOutOfSight(window);
            try
            {
                if (mode == BrandMode.HighContrast)
                {
                    // a real contrast theme cannot be switched on from a test:
                    // the stand-in gives the system colour keys "High contrast black"'s colours
                    ContrastStandIn.Set(window.Resources, on: true);
                    Looks.Settle(window);
                }
                Color Token(string name) => ((SolidColorBrush)window.FindResource("Brand." + name)).Color;
                Color back = Token("Card"), accent = Token("Accent"), greyed = Token("TextDisabled");
                foreach (double scale in Scales)
                {
                    Looks.LayOutAt(window, scale);   // the positions read below are then the picture's (sgc-labs/PuddleJumper#229)
                    BitmapSource picture = Looks.Picture(window, scale, back);
                    Looks.Pixels pixels = new(picture);
                    // a point of a switch's 44 by 24 track: the knob's middle stands at 12 across when off and 32 when on
                    Color At(CheckBox toggle, double across)
                    {
                        FrameworkElement track = (FrameworkElement)toggle.Template.FindName("ATrack", toggle);
                        Point at = track.TransformToAncestor(page).Transform(new Point(across, 12));
                        return pixels.At((int)(at.X * scale), (int)(at.Y * scale));
                    }
                    string where = $"{mode} at {scale:0.#}";
                    Assert.True(At(on, 10) == accent, $"{where}: the track of a switch that is on is {At(on, 10)}, not the accent");
                    Assert.True(At(onGreyed, 10) == greyed,
                        $"{where}: the track of a greyed switch that is on is {At(onGreyed, 10)}, not the disabled colour");
                    Assert.True(BrandContrast.Ratio(At(onGreyed, 32), At(onGreyed, 10)) >= BrandContrast.Shape,
                        $"{where}: the knob does not show on the grey track");
                    Assert.True(At(offGreyed, 12) == greyed, $"{where}: the knob of a greyed switch that is off is {At(offGreyed, 12)}");
                    Assert.True(At(offGreyed, 32) == back, $"{where}: a greyed switch that is off is filled");

                    if (dir is null) { continue; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(dir,
                        $"switch-{mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
                    png.Save(file);
                }
            }
            finally
            {
                window.Close();
            }
        }
    });
}
