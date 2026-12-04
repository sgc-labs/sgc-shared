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

    [Fact]
    public void AnOpenWindowFollowsWindowsFromOneHighContrastThemeToAnother() => Sta.Run(() =>
    {
        Func<BrandMode> was = BrandTheme.Reader;
        int followers = BrandTheme.FollowerCount;
        IDisposable? following = null;
        Window? w = null;
        try
        {
            BrandTheme.Reader = () => BrandMode.HighContrast;   // Windows is in a contrast theme before the window opens, and stays in one
            w = new Window { Width = 200, Height = 120 };
            // Windows' theme, simulated the way the tokens read it (as BrandTokenTests does): the system colour keys held in the window's own resources
            w.Resources[SystemColors.WindowColorKey] = Colors.Black;
            w.Resources[SystemColors.WindowTextColorKey] = Colors.White;
            w.Resources[SystemColors.HighlightColorKey] = Colors.Cyan;
            w.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml", UriKind.Absolute) });
            following = BrandTheme.FollowWhile(w.Resources);
            w.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
            Looks.ShowOutOfSight(w);
            Window open = w;
            Color Page() => Assert.IsType<SolidColorBrush>(open.Background).Color;
            Color Of(string token) => Assert.IsType<SolidColorBrush>(open.TryFindResource(token)).Color;
            Color Drawn() => new Looks.Pixels(Looks.Picture(open, 1, Colors.Magenta)).At(100, 60);
            Assert.Equal(Colors.Black, Page());
            Assert.Equal(Colors.Black, Drawn());

            void WindowsChangesTheme(Color window, Color text, Color highlight)
            {
                open.Resources[SystemColors.WindowColorKey] = window;
                open.Resources[SystemColors.WindowTextColorKey] = text;
                open.Resources[SystemColors.HighlightColorKey] = highlight;
                BrandTheme.WindowsChanged();   // the answer to "which set" is still high contrast, so it is the same set
                Assert.True(Sta.Until(() => Page() == window && Of("Brand.Text") == text && Of("Brand.Accent") == highlight, TimeSpan.FromSeconds(10)),
                    $"the open window's background is {Page()} (wanted {window}), its text {Of("Brand.Text")} (wanted {text}), its accent {Of("Brand.Accent")} (wanted {highlight})");
                open.UpdateLayout();
                Assert.Equal(window, Drawn());
            }

            WindowsChangesTheme(Colors.White, Colors.Black, Colors.Blue);   // high contrast black to high contrast white
            WindowsChangesTheme(Colors.Yellow, Colors.Black, Colors.Red);   // and on to another
            Assert.Equal(1, w.Resources.MergedDictionaries.Count(d => d.Source?.OriginalString.EndsWith("HighContrast.xaml", StringComparison.Ordinal) == true));   // replaced, not piled up
        }
        finally
        {
            BrandTheme.Reader = was;
            following?.Dispose();
            w?.Close();
        }
        Assert.Equal(followers, BrandTheme.FollowerCount);
    });

    /// <summary>
    /// The case the virtual machine showed (hcblack to hcwhite left every open window black): Windows changes its colours and the answer to "which set" stays
    /// high contrast. WPF tells the application's resources about a swapped dictionary but not about colours that moved under one, so the set must be loaded again.
    /// The stand-in for the application's resources is a dictionary that belongs to no element: it reads Windows' colours as the application's does, through WPF's own
    /// copy of them, and it is not told when they change (checked in a probe with a real Application: after WPF's <c>InvalidateResources(true)</c>, the open window's
    /// background and its <c>Brand.Window</c> kept the old colour while a new dictionary had the new one; a dictionary in the window's own resources did follow, which
    /// the test above holds). The test moves the colours as Windows does: WPF's copy holds the old theme's, then WPF drops it, as it does on <c>WM_SYSCOLORCHANGE</c>,
    /// and reads the new ones.
    /// </summary>
    [Fact]
    public void ResourcesThatFollowWindowsReadTheNewColoursWhenOneHighContrastThemeBecomesAnother() => Sta.Run(() =>
    {
        Func<BrandMode> was = BrandTheme.Reader;
        int followers = BrandTheme.FollowerCount;
        ResourceDictionary application = new();   // what Application.Resources is to the follower
        application.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml", UriKind.Absolute) });
        IDisposable? following = null;
        try
        {
            BrandTheme.Reader = () => BrandMode.HighContrast;   // Windows is in a high contrast theme before the app starts, and in one after the change
            Color newWindow = SystemColors.WindowColor, newText = SystemColors.WindowTextColor, newAccent = SystemColors.HighlightColor;
            static Color Invert(Color c) => Color.FromRgb((byte)(255 - c.R), (byte)(255 - c.G), (byte)(255 - c.B));
            Color oldWindow = Invert(newWindow), oldText = Invert(newText), oldAccent = Invert(newAccent);
            SystemColours.Hold(oldWindow, oldText, oldAccent);   // the first theme
            following = BrandTheme.FollowWhile(application);
            (Color, Color, Color) Tokens() => (Of("Brand.Window"), Of("Brand.Text"), Of("Brand.Accent"));
            Color Of(string token) => Assert.IsType<SolidColorBrush>(application[token]).Color;
            Assert.Equal((oldWindow, oldText, oldAccent), Tokens());

            SystemColours.WpfReadsThemeAgain();   // Windows changed theme: what WPF's own message handler does about its copy of the colours
            Assert.Equal((newWindow, newText, newAccent), (SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor));
            int swaps = 0;
            ((System.Collections.Specialized.INotifyCollectionChanged)application.MergedDictionaries).CollectionChanged +=
                (_, e) => { if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Replace) { swaps++; } };
            BrandTheme.WindowsChanged();
            Assert.True(Sta.Until(() => Tokens() == (newWindow, newText, newAccent), TimeSpan.FromSeconds(10)),
                $"after Windows changed theme the follower's (window, text, accent) are {Tokens()}, not {(newWindow, newText, newAccent)}");
            Assert.Equal(1, application.MergedDictionaries.Count(d => d.Source?.OriginalString.EndsWith("HighContrast.xaml", StringComparison.Ordinal) == true));   // replaced, not piled up

            // and once more when nothing more urgent is waiting, in case WPF had not brought its copy up to date when the first report arrived
            Assert.True(Sta.Until(() => swaps >= 2, TimeSpan.FromSeconds(10)), $"the set was put in {swaps} time(s), not twice");
            Assert.Equal((newWindow, newText, newAccent), Tokens());
        }
        finally
        {
            BrandTheme.Reader = was;
            following?.Dispose();
            SystemColours.Release();
        }
        Assert.Equal(followers, BrandTheme.FollowerCount);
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
