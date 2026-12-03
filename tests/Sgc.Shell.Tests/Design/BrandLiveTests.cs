// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// The look follows Windows in a window that is already open (a virtual machine showed an open window staying light when Windows went dark, while a
/// window opened afterwards was dark). The window holds <c>Brand.xaml</c> loaded from its file, as the application does in <c>App.xaml</c>, and is open
/// before Windows changes. (A test cannot make an <see cref="Application"/>: there is one to a process and it cannot be ended again, and the other
/// tests build windows with none. The window-level dictionary has the same shape, a file inside a file, and showed the same failure when the tokens were
/// swapped inside it; the same experiment with a real Application did too.)
/// </summary>
public sealed class BrandLiveTests
{
    [Fact]
    public void AnOpenWindowFollowsWindowsFromLightToDarkToHighContrastAndBack() => Sta.Run(() =>
    {
        Func<BrandMode> was = BrandTheme.Reader;
        Window? w = null;
        try
        {
            BrandMode now = BrandMode.Light;
            BrandTheme.Reader = () => now;
            w = new Window { Width = 200, Height = 120 };
            w.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml", UriKind.Absolute) });
            BrandTheme.Follow(w.Resources);   // as App.OnStartup does, before the first window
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
            Assert.Equal(1, w.Resources.MergedDictionaries.Count(d => d.Source?.OriginalString.EndsWith("Dark.xaml", StringComparison.Ordinal) == true));   // swapped, not piled up
        }
        finally
        {
            BrandTheme.Reader = was;
            w?.Close();
        }
    });
}
