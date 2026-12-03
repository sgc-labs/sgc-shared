// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The look follows Windows in a window that is already open (a virtual machine showed an open window staying light when Windows went dark, while a
/// window opened afterwards was dark). These tests use a real <see cref="Application"/> that holds <c>Brand.xaml</c> as the apps do, and a window that is
/// open before Windows changes. There is one Application per process, so this is the only test that makes one.
/// </summary>
public sealed class BrandLiveTests
{
    [Fact]
    public void AnOpenWindowFollowsWindowsFromLightToDarkToHighContrastAndBack() => Sta.Run(() =>
    {
        Func<BrandMode> was = BrandTheme.Reader;
        Application? app = null;
        Window? w = null;
        try
        {
            BrandMode now = BrandMode.Light;
            BrandTheme.Reader = () => now;
            app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml", UriKind.Absolute) });
            BrandTheme.Follow(app.Resources);   // as App.OnStartup does, before the first window
            w = new Window { Width = 200, Height = 120 };
            w.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");   // the style every window of the apps names
            Looks.ShowOutOfSight(w);   // open now, and still open when Windows changes
            Window open = w;
            Color Page() => Assert.IsType<SolidColorBrush>(open.Background).Color;
            Color Drawn() => new Looks.Pixels(Looks.Picture(open, 1, Colors.Magenta)).At(100, 60);

            Color light = Color.FromRgb(0xF3, 0xF5, 0xF8);
            Assert.Equal(light, Page());
            Assert.Equal(light, Drawn());

            void WindowsGoes(BrandMode mode, Color expected)
            {
                now = mode;
                BrandTheme.WindowsChanged();
                Assert.True(Sta.Until(() => Page() == expected, TimeSpan.FromSeconds(10)), $"{mode}: the open window's background is {Page()}, not {expected}");
                open.UpdateLayout();
                Assert.Equal(expected, Drawn());   // and what is drawn, not only what the property says
                Assert.Equal(expected, Assert.IsType<SolidColorBrush>(open.TryFindResource("Brand.Window")).Color);
            }

            WindowsGoes(BrandMode.Dark, Color.FromRgb(0x14, 0x17, 0x1B));
            WindowsGoes(BrandMode.HighContrast, SystemColors.WindowColor);   // high contrast still switches live: Windows' own colours
            WindowsGoes(BrandMode.Light, light);
            WindowsGoes(BrandMode.Dark, Color.FromRgb(0x14, 0x17, 0x1B));   // and again, not only the first time
            Assert.Equal(1, app.Resources.MergedDictionaries.Count(d => d.Source?.OriginalString.EndsWith("Dark.xaml", StringComparison.Ordinal) == true));   // swapped, not piled up
        }
        finally
        {
            BrandTheme.Reader = was;
            w?.Close();
            app?.Shutdown();
        }
    });
}
