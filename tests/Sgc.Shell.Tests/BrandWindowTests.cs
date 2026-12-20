// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests;

/// <summary>What <see cref="BrandWindow"/> does for a window that has no application look, and for its title bar.</summary>
[Trait("Tier", "Window")]
public sealed class BrandWindowTests
{
    [Fact]
    public void AWindowBuiltWithNoApplicationLookWearsOneOfItsOwnInTheColoursWindowsAsksFor() => Sta.Run(() =>
    {
        Assert.False(BrandWindow.AppHasLook);   // a test has no App.xaml
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark })
        {
            using IDisposable forced = BrandTheme.Force(mode);
            Window w = new();
            BrandWindow.Prepare(w);
            Assert.NotNull(w.TryFindResource(BrandWindow.WindowStyle));
            Color expected = Assert.IsType<SolidColorBrush>(BrandTheme.Tokens(mode)["Brand.Window"]).Color;
            Assert.Equal(expected, Assert.IsType<SolidColorBrush>(w.FindResource("Brand.Window")).Color);
            w.Close();
        }
    });

    [Fact]
    public void ColouringTheTitleBarNeverThrowsWhetherOrNotTheWindowHasAHandleYet() => Sta.Run(() =>
    {
        Window w = new();
        BrandWindow.Prepare(w);
        BrandWindow.ColourTitleBar(w, hideTitle: true);
        Looks.ShowOutOfSight(w);
        BrandWindow.ColourTitleBar(w, hideTitle: false);
        w.Close();
    });

    [Fact]
    public void AWindowMadeBeforeHighContrastIsSwitchedAndShownAfterItHasTheTitleBarOfTheSetWindowsAsksForWhenItIsShown() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = BrandTitleBar.Watch(set);
        Shown(on: true);
        Shown(on: false);

        void Shown(bool on)
        {
            Window w;
            using (Contrast.Force(!on))   // made, and its title bar asked for, in one set
            {
                w = new Window();
                BrandWindow.Prepare(w);
                BrandWindow.ColourTitleBar(w, hideTitle: true);
            }
            try
            {
                using IDisposable now = Contrast.Force(on);     // high contrast switched before it is shown, with no report reaching it yet
                Looks.ShowOutOfSight(w);
                IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                (IntPtr, int, int, int)[] its = set.Where(s => s.Window == handle && s.Attribute == BrandTitleBar.AttributeCaptionColor).ToArray();
                Assert.NotEmpty(its);
                Assert.All(its, s => Assert.Equal(on ? BrandTitleBar.Default : BrandTitleBar.Surface, s.Item3));   // never drawn in the set it was made in
            }
            finally { w.Close(); }
        }
    });
}
