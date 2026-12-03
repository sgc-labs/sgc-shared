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
/// before Windows changes.
/// <para>
/// A test cannot make an <see cref="Application"/>: there is one to a process and it cannot be ended and made again, and the other tests build windows with none
/// (and ask whether there is one). The window-level dictionary has the same shape as the application's (a file inside a file) and showed the same failure when the
/// tokens were swapped inside it. What the shipped path adds is the application telling its windows when its resources change; that was run for real, in a program of its
/// own with a real Application, a <c>Brand.xaml</c> merged as App.xaml does, <see cref="BrandTheme.FollowWhile"/> on <c>Application.Resources</c> and an open window with the
/// window style: through light, dark, high contrast, light and dark again, the open window's background and its <c>Brand.Window</c> resource followed every swap (#271).
/// <c>PjBrandStartTests</c> holds that the real App.xaml has the shape this test uses, so the one stays a fair stand-in for the other.
/// </para>
/// </summary>
public sealed class BrandLiveTests
{
    [Fact]
    public void AnOpenWindowFollowsWindowsFromLightToDarkToHighContrastAndBack() => Sta.Run(() =>
    {
        Func<BrandMode> was = BrandTheme.Reader;
        int followers = BrandTheme.FollowerCount;
        IDisposable? following = null;
        Window? w = null;
        try
        {
            BrandMode now = BrandMode.Light;
            BrandTheme.Reader = () => now;
            w = new Window { Width = 200, Height = 120 };
            w.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml", UriKind.Absolute) });
            following = BrandTheme.FollowWhile(w.Resources);   // as App.OnStartup does, before the first window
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
            following?.Dispose();
            w?.Close();
        }
        Assert.Equal(followers, BrandTheme.FollowerCount);   // and nothing is left following
    });

    private static Delegate[] Listeners() =>
        ((Delegate?)typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null))?.GetInvocationList()
            .Where(d => d.Method.DeclaringType == typeof(BrandTheme)).ToArray() ?? [];

    [Fact]
    public void FollowingCanBeLetGoOfAndTheSystemSettingsAreOnlyListenedToWhileSomeoneFollows() => Sta.Run(() =>
    {
        int before = BrandTheme.FollowerCount;
        Assert.Equal(before > 0 ? 1 : 0, Listeners().Length);
        ResourceDictionary a = new(), b = new();
        IDisposable first = BrandTheme.FollowWhile(a);
        IDisposable second = BrandTheme.FollowWhile(b);
        Assert.Equal(before + 2, BrandTheme.FollowerCount);
        Assert.Single(Listeners());   // once, however many follow
        Assert.Single(a.MergedDictionaries);   // each was given the tokens
        first.Dispose();
        first.Dispose();   // twice is the same as once
        Assert.Equal(before + 1, BrandTheme.FollowerCount);
        second.Dispose();
        Assert.Equal(before, BrandTheme.FollowerCount);
        Assert.Equal(before > 0 ? 1 : 0, Listeners().Length);   // the last one to go takes the listener with it
        for (int i = 0; i < 20; i++) { BrandTheme.FollowWhile(new ResourceDictionary()).Dispose(); }   // a test, or a window, that follows again and again does not pile up
        Assert.Equal(before, BrandTheme.FollowerCount);
    });

    [Fact]
    public void AWindowThatFollowsLetsGoWhenItCloses() => Sta.Run(() =>
    {
        int before = BrandTheme.FollowerCount;
        Window w = new() { Width = 100, Height = 100 };
        BrandTheme.Use(w, BrandMode.Light);
        BrandTheme.Follow(w);
        Assert.Equal(before + 1, BrandTheme.FollowerCount);
        Looks.ShowOutOfSight(w);
        w.Close();
        Assert.Equal(before, BrandTheme.FollowerCount);
    });

    [Fact]
    public void AFollowerIsToldTheSetWindowsAsksForEachTimeItChangesAndNotAfterItIsLetGo() => Sta.Run(() =>
    {
        Func<BrandMode> was = BrandTheme.Reader;
        try
        {
            BrandMode now = BrandMode.Light;
            BrandTheme.Reader = () => now;
            List<BrandMode> told = [];
            using IDisposable following = BrandTheme.FollowWhile(null, told.Add);
            now = BrandMode.Dark;
            BrandTheme.WindowsChanged();
            Assert.True(Sta.Until(() => told.Count == 1), "it was not told");
            Assert.Equal([BrandMode.Dark], told);
            following.Dispose();
            now = BrandMode.HighContrast;
            BrandTheme.WindowsChanged();
            _ = Sta.Until(() => told.Count > 1, TimeSpan.FromMilliseconds(300));
            Assert.Single(told);
        }
        finally { BrandTheme.Reader = was; }
    });
}
