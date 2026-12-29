// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A person's choices about an app's windows (<see cref="AppLook"/>): the theme and staying in front, at once in the windows that
/// are open.</summary>
[Trait("Tier", "Window")]
public sealed class AppLookTests
{
    [Theory]
    [InlineData(ThemeChoice.Light, BrandMode.Dark, BrandMode.Light)]
    [InlineData(ThemeChoice.Dark, BrandMode.Light, BrandMode.Dark)]
    [InlineData(ThemeChoice.SameAsWindows, BrandMode.Dark, BrandMode.Dark)]
    [InlineData((ThemeChoice)7, BrandMode.Dark, BrandMode.Dark)]   // a kept number from some other version
    public void AChosenThemeIsWornWhateverWindowsWears(ThemeChoice choice, BrandMode windows, BrandMode worn) => Sta.Run(() =>
    {
        using Windows pc = new(windows);
        AppLook.UseTheme(choice);
        Assert.Equal(worn, BrandTheme.Current);
        AppLook.UseTheme(ThemeChoice.SameAsWindows);
        Assert.Equal(windows, BrandTheme.Current);
    });

    [Fact]
    public void AContrastThemeWinsOverTheChoice() => Sta.Run(() =>
    {
        using Windows pc = new(BrandMode.Light);
        AppLook.UseTheme(ThemeChoice.Dark);
        using (Contrast.Force(true)) { Assert.Equal(BrandMode.HighContrast, BrandTheme.Current); }
        Assert.Equal(BrandMode.Dark, BrandTheme.Current);
    });

    [Fact]
    public void AnOpenWindowChangesAtOnceAndGoesBackToWindows() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using Windows pc = new(BrandMode.Light);
        ResourceDictionary worn = new();
        using IDisposable following = BrandTheme.FollowWhile(worn);
        bool Wears(BrandMode mode) =>
            BrandTheme.TokenSetIn(worn)!.Source.OriginalString.EndsWith(BrandTheme.TokenFile(mode), StringComparison.Ordinal);
        Assert.True(Wears(BrandMode.Light));
        AppLook.UseTheme(ThemeChoice.Dark);
        Assert.True(Sta.Until(() => Wears(BrandMode.Dark)));
        AppLook.UseTheme(ThemeChoice.SameAsWindows);
        Assert.True(Sta.Until(() => Wears(BrandMode.Light)));
    });

    [Fact]
    public void AThemeOnTrialShowsAtOnceAndGoesBackUnlessItIsKept() => Sta.Run(() =>
    {
        using Windows pc = new(BrandMode.Light);
        using (ThemeTrial trial = new())
        {
            trial.Show(ThemeChoice.Dark);
            Assert.Equal(BrandMode.Dark, BrandTheme.Current);
        }
        Assert.Equal(BrandMode.Light, BrandTheme.Current);
        using (ThemeTrial trial = new())
        {
            trial.Show(ThemeChoice.Dark);
            trial.Keep(ThemeChoice.Dark);
            trial.Show(ThemeChoice.Light);   // chosen after the save, and not saved
        }
        Assert.Equal(ThemeChoice.Dark, AppLook.Theme);
    });

    [Fact]
    public void AWindowThatKeepsOnTopFollowsTheChoiceAndItsOwnWindowsComeWithIt() => Sta.Run(() =>
    {
        using Windows pc = new(BrandMode.Light);
        Window main = new() { Content = new Button(), Width = 200, Height = 100 },
            other = new() { Content = new Button(), Width = 200, Height = 100 };
        AppLook.SetKeepsOnTop(main, true);
        Looks.ShowOutOfSight(main);
        Looks.ShowOutOfSight(other);
        Window owned = new() { Content = new Button(), Width = 200, Height = 100, Owner = main };
        Looks.ShowOutOfSight(owned);
        Window question = new() { Content = new Button(), Width = 200, Height = 100, Owner = owned };
        Looks.ShowOutOfSight(question);
        Assert.Equal((false, false, false, false), (InFront(main), InFront(owned), InFront(question), InFront(other)));
        AppLook.KeepOnTop(true);
        // Windows' own answer, not WPF's
        Assert.Equal((true, true, true, false), (InFront(main), InFront(owned), InFront(question), InFront(other)));
        Assert.Equal((true, true, true), (Over(owned, main), Over(question, owned), Over(main, other)));
        Window later = new() { Content = new Button(), Width = 200, Height = 100, Owner = main };
        Looks.ShowOutOfSight(later);
        Assert.True(InFront(later));
        AppLook.KeepOnTop(false);
        Assert.Equal((false, false, false, false, false),
            (InFront(main), InFront(owned), InFront(question), InFront(later), InFront(other)));
        Assert.Equal((true, true), (Over(owned, main), Over(question, owned)));
        later.Close();
        question.Close();
        owned.Close();
        main.Close();
        other.Close();
    });

    [Fact]
    public void AWindowMadeAfterTheChoiceStartsInFront() => Sta.Run(() =>
    {
        using Windows pc = new(BrandMode.Light);
        AppLook.KeepOnTop(true);
        Window main = new() { Content = new Button(), Width = 200, Height = 100 };
        AppLook.SetKeepsOnTop(main, true);
        Looks.ShowOutOfSight(main);
        Assert.True(InFront(main));
        main.Close();
    });

    /// <summary>Whether <paramref name="above"/> is nearer to the person than <paramref name="below"/>.</summary>
    private static bool Over(Window above, Window below)
    {
        const uint Previous = 3;
        IntPtr sought = new System.Windows.Interop.WindowInteropHelper(above).Handle,
            at = new System.Windows.Interop.WindowInteropHelper(below).Handle;
        while (at != IntPtr.Zero && at != sought) { at = GetWindow(at, Previous); }
        return at != IntPtr.Zero;
    }

    private static bool InFront(Window window)
    {
        const int ExtendedStyle = -20, Topmost = 0x8;
        return (GetWindowLong(new System.Windows.Interop.WindowInteropHelper(window).Handle, ExtendedStyle) & Topmost) != 0;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
    private static extern IntPtr GetWindow(IntPtr window, uint which);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
    private static extern int GetWindowLong(IntPtr window, int index);

    /// <summary>A PC whose Windows wears a theme, with both choices as on a new PC; all of it is put back.</summary>
    private sealed class Windows : IDisposable
    {
        private readonly Func<BrandMode> _was = BrandTheme.Reader;

        public Windows(BrandMode mode)
        {
            AppLook.Forget();
            BrandTheme.Reader = () => mode;
        }

        public void Dispose()
        {
            AppLook.Forget();
            BrandTheme.Reader = _was;
        }
    }
}
