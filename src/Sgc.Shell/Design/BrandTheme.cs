// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Sgc.Shell.Design;

/// <summary>Which of the family's three colour sets a window wears.</summary>
public enum BrandMode
{
    Light,

    Dark,

    /// <summary>Windows' own colours only, none of the brand's.</summary>
    HighContrast,
}

/// <summary>Applies the family's look, and swaps its colours when Windows' theme or high contrast changes.</summary>
public static class BrandTheme
{
    private const string Base = "pack://application:,,,/Sgc.Shell;component/Design/";
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    [ThreadStatic]
    private static BrandMode? s_forced;

    private static readonly Lock s_lock = new();
    private static readonly List<Follower> s_followers = [];

    // WPF paints the selection over the words without this switch. It reads it once, at the first text box (AppContextSwitchOverrides).
    static BrandTheme() => AppContext.SetSwitch("Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering", false);

    /// <summary>Reads Windows' choice; AppLook puts the person's own before it, and the tests swap it.</summary>
    internal static Func<BrandMode> Reader { get; set; } = ReadWindows;

    /// <summary>The set to draw in now: Windows' or the person's choice, or the one a test has forced on this thread.</summary>
    public static BrandMode Current => s_forced ?? (Contrast.IsHigh ? BrandMode.HighContrast : Reader());

    public static string TokenFile(BrandMode mode) => mode switch
    {
        BrandMode.Dark => "BrandDark.xaml",
        BrandMode.HighContrast => "BrandHighContrast.xaml",
        _ => "BrandLight.xaml",
    };

    /// <summary>A new dictionary each time: one belongs to one place.</summary>
    public static ResourceDictionary Tokens(BrandMode mode) => Load(TokenFile(mode));

    /// <summary>The styles, sizes and spacing. They need the tokens of some set where they are used.</summary>
    public static ResourceDictionary Styles() => Load("BrandStyles.xaml");

    /// <summary>Gives a window or a panel the styles and a set of its own, beside the resources it already holds.</summary>
    public static void Use(FrameworkElement scope, BrandMode mode)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.Resources.MergedDictionaries.Add(Styles());
        scope.Resources.MergedDictionaries.Add(Tokens(mode));
    }

    /// <summary>
    /// Follows Windows for the life of the app. Call once, on the UI thread, with the resources that hold <c>Brand.xaml</c>.
    /// </summary>
    public static void Follow(ResourceDictionary resources) => _ = FollowWhile(resources);

    /// <summary>Follows Windows until <paramref name="window"/> closes, in resources set up by <see cref="Use"/>.</summary>
    public static void Follow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        IDisposable following = FollowWhile(window.Resources);
        window.Closed += (_, _) => following.Dispose();
    }

    /// <summary>Follows Windows until disposed, and tells <paramref name="changed"/> the set after each change, on this thread.</summary>
    /// <remarks>
    /// The tokens go in at the top level of <paramref name="resources"/>, over those inside <c>Brand.xaml</c>: an open window is not told
    /// of a swap in a nested dictionary.
    /// </remarks>
    public static IDisposable FollowWhile(ResourceDictionary? resources, Action<BrandMode>? changed = null)
    {
        System.Windows.Threading.Dispatcher dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        BrandMode first = Current;
        if (resources is not null)
        {
            if (!resources.MergedDictionaries.Any(IsTokenSet)) { resources.MergedDictionaries.Add(Tokens(first)); }
            _ = Swap(resources, first);
        }
        Follower follower = new(resources, dispatcher, changed, first);
        lock (s_lock)
        {
            s_followers.Add(follower);
            if (s_followers.Count == 1)
            {
                SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
            }
        }
        return follower;
    }

    /// <summary>For the tests, which check that nothing is left behind.</summary>
    internal static int FollowerCount
    {
        get { lock (s_lock) { return s_followers.Count; } }
    }

    private static void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) => WindowsChanged();

    private static void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (Contrast.IsHighContrastSetting(e)) { WindowsChanged(); }
    }

    /// <summary>Has every follower look again at the theme and high contrast. Windows' own messages call this too.</summary>
    internal static void WindowsChanged()
    {
        Follower[] followers;
        lock (s_lock) { followers = [.. s_followers]; }
        foreach (Follower follower in followers) { follower.Again(); }
    }

    /// <summary>System colours settle a moment after Windows' message, so they are looked at again.</summary>
    internal static readonly TimeSpan Settling = TimeSpan.FromSeconds(1);

    /// <summary>The colours the high contrast tokens take. Public, so that the tray menu can tell when they move.</summary>
    public static (Color, Color, Color, Color, Color, Color) Sample() =>
        (SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor,
            SystemColors.HotTrackColor, SystemColors.GrayTextColor);

    private sealed class Follower : IDisposable
    {
        private readonly ResourceDictionary? _resources;
        private readonly System.Windows.Threading.Dispatcher _dispatcher;
        private readonly Action<BrandMode>? _changed;
        private readonly System.Windows.Threading.DispatcherTimer _settle;
        private BrandMode _loaded;
        private (Color, Color, Color, Color, Color, Color) _colours;
        private bool _gone;

        internal Follower(ResourceDictionary? resources, System.Windows.Threading.Dispatcher dispatcher,
            Action<BrandMode>? changed, BrandMode loaded)
        {
            (_resources, _dispatcher, _changed, _loaded) = (resources, dispatcher, changed, loaded);
            _colours = Sample();
            _settle = new System.Windows.Threading.DispatcherTimer(Settling, System.Windows.Threading.DispatcherPriority.Normal, OnSettled,
                dispatcher) { IsEnabled = false };
        }

        internal void Again()
        {
            if (_gone || _dispatcher.HasShutdownStarted) { return; }
            _ = _dispatcher.InvokeAsync(() =>
            {
                if (_gone) { return; }
                Check(always: true);
                // Windows sends several messages per change, the first perhaps before WPF has the new colours: look again once they stop.
                _settle.Stop();
                _settle.Start();
            });
        }

        private void OnSettled(object? sender, EventArgs e)
        {
            _settle.Stop();
            if (!_gone) { Check(always: false); }
        }

        /// <summary>Swaps the set, or reloads it where another contrast theme moved its colours.</summary>
        /// <param name="always">Windows reported a change: the callback runs even if nothing moved.</param>
        private void Check(bool always)
        {
            BrandMode now = Current;
            (Color, Color, Color, Color, Color, Color) colours = Sample();
            bool reload = now != _loaded || (now == BrandMode.HighContrast && colours != _colours);
            if (reload)
            {
                if (_resources is not null) { _ = Put(_resources, now); }
                (_loaded, _colours) = (now, colours);
            }
            if (reload || always) { _changed?.Invoke(now); }
        }

        public void Dispose()
        {
            _gone = true;
            _settle.Stop();
            _settle.Tick -= OnSettled;
            lock (s_lock)
            {
                if (!s_followers.Remove(this) || s_followers.Count > 0) { return; }
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
            }
        }
    }

    /// <summary>Replaces the set held directly, else the first nested one. False if there is none.</summary>
    public static bool Swap(ResourceDictionary resources, BrandMode mode)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return Replace(resources, mode, reread: false);
    }

    /// <summary>In high contrast always a new dictionary: it reads Windows' colours only as it loads.</summary>
    private static bool Put(ResourceDictionary resources, BrandMode mode) =>
        Replace(resources, mode, reread: mode == BrandMode.HighContrast);

    private static bool Replace(ResourceDictionary resources, BrandMode mode, bool reread)
    {
        for (int i = 0; i < resources.MergedDictionaries.Count; i++)
        {
            ResourceDictionary inner = resources.MergedDictionaries[i];
            if (IsTokenSet(inner))
            {
                if (reread || !inner.Source.OriginalString.EndsWith(TokenFile(mode), StringComparison.Ordinal))
                {
                    resources.MergedDictionaries[i] = Tokens(mode);
                }
                return true;
            }
        }
        return resources.MergedDictionaries.Any(inner => Replace(inner, mode, reread));
    }

    /// <summary>For the tests: answers as if Windows asked for this set, on this thread, until disposed.</summary>
    internal static IDisposable Force(BrandMode mode)
    {
        BrandMode? before = s_forced;
        s_forced = mode;
        return new Undo(() => s_forced = before);
    }

    /// <summary>The set held now, directly or nested, or null. Each reload makes a new one, so a caller can tell it was replaced.</summary>
    public static ResourceDictionary? TokenSetIn(ResourceDictionary? resources)
    {
        if (resources is null) { return null; }
        foreach (ResourceDictionary inner in resources.MergedDictionaries)
        {
            if (IsTokenSet(inner)) { return inner; }
        }
        foreach (ResourceDictionary inner in resources.MergedDictionaries)
        {
            if (TokenSetIn(inner) is { } found) { return found; }
        }
        return null;
    }

    private static bool IsTokenSet(ResourceDictionary d) =>
        d.Source is { } s && Enum.GetValues<BrandMode>().Any(m => s.OriginalString.EndsWith(TokenFile(m), StringComparison.Ordinal));

    private static ResourceDictionary Load(string file)
    {
        _ = Application.Current;   // makes the pack: addresses work in a program with no Application of its own (a test)
        return new ResourceDictionary { Source = new Uri(Base + file, UriKind.Absolute) };
    }

    private static BrandMode ReadWindows()
    {
        if (SystemParameters.HighContrast) { return BrandMode.HighContrast; }
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0 ? BrandMode.Dark : BrandMode.Light;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return BrandMode.Light;
        }
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
