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
    /// <summary>Windows' light theme.</summary>
    Light,

    /// <summary>Windows' dark theme.</summary>
    Dark,

    /// <summary>A Windows high contrast theme: Windows' own colours only, none of the brand's.</summary>
    HighContrast,
}

/// <summary>
/// Applies the family's look. <c>Brand.xaml</c> holds the styles and the light tokens; this swaps in the dark tokens or Windows' own colours
/// when Windows' theme or high contrast changes. The styles use the tokens as dynamic resources, so swapping the dictionary is enough.
/// </summary>
public static class BrandTheme
{
    private const string Base = "pack://application:,,,/Sgc.Shell;component/Design/";
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    [ThreadStatic]
    private static BrandMode? s_forced;

    private static readonly Lock s_lock = new();
    private static readonly List<Follower> s_followers = [];

    // or WPF paints the highlight over the words (Microsoft Learn, AppContextSwitchOverrides). It reads this once, when it first meets a text box or its style
    static BrandTheme() => AppContext.SetSwitch("Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering", false);

    /// <summary>What reads Windows' choice (the registry and the high contrast switch; the tests swap it).</summary>
    internal static Func<BrandMode> Reader { get; set; } = ReadWindows;

    /// <summary>The set Windows is asking for now.</summary>
    public static BrandMode Current => s_forced ?? (Contrast.IsHigh ? BrandMode.HighContrast : Reader());   // high contrast is Windows' switch, or the one a test has forced on this thread

    /// <summary>The file name of the tokens of a set.</summary>
    /// <param name="mode">The set.</param>
    public static string TokenFile(BrandMode mode) => mode switch
    {
        BrandMode.Dark => "BrandDark.xaml",
        BrandMode.HighContrast => "BrandHighContrast.xaml",
        _ => "BrandLight.xaml",
    };

    /// <summary>A new dictionary of the tokens of a set (a dictionary belongs to one place, so each use makes its own).</summary>
    /// <param name="mode">The set.</param>
    public static ResourceDictionary Tokens(BrandMode mode) => Load(TokenFile(mode));

    /// <summary>A new dictionary of the styles, text styles, sizes and spacing, which need the tokens of some set to be found from where they are used.</summary>
    public static ResourceDictionary Styles() => Load("BrandStyles.xaml");

    /// <summary>
    /// Adds the styles and the tokens for <paramref name="mode"/> to the element's own resources, so a window or gallery panel can wear its own set.
    /// Resources the element already holds are kept.
    /// </summary>
    public static void Use(FrameworkElement scope, BrandMode mode)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.Resources.MergedDictionaries.Add(Styles());
        scope.Resources.MergedDictionaries.Add(Tokens(mode));
    }

    /// <summary>
    /// Follows Windows for the life of the app: puts the right tokens in <paramref name="resources"/> (which hold <c>Brand.xaml</c>) now and on each theme
    /// or high contrast change. Call once, on the UI thread, at startup. Use <see cref="Follow(Window)"/> for one window, <see cref="FollowWhile"/> to stop later.
    /// </summary>
    public static void Follow(ResourceDictionary resources) => _ = FollowWhile(resources);

    /// <summary>
    /// Follows Windows while <paramref name="window"/> is open, swapping the tokens in its resources (set up by <see cref="Use"/>).
    /// Stops following when the window closes.
    /// </summary>
    public static void Follow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        IDisposable following = FollowWhile(window.Resources);
        window.Closed += (_, _) => following.Dispose();
    }

    /// <summary>
    /// Follows Windows until the returned object is disposed: <paramref name="resources"/> (when there are any) get the tokens for Windows' set now and each time Windows'
    /// theme or high contrast changes, then <paramref name="changed"/> (when there is one) is told the set, on the thread this was called on. When nothing follows any more,
    /// Windows' settings are let go of.
    /// </summary>
    /// <remarks>
    /// The tokens are put at the top level of <paramref name="resources"/>, over the light ones inside <c>Brand.xaml</c>. A dictionary inside a
    /// dictionary that was loaded from a file can be swapped, and a window made afterwards then wears the new set, but a window that is already open is
    /// not told (seen in a virtual machine: the open window stayed light when Windows went dark). A swap at the top level is told to every open window.
    /// </remarks>
    /// <param name="resources">The resources that hold the look (the application's, or a window's), or null for none.</param>
    /// <param name="changed">What to do after each change, or null.</param>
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

    /// <summary>How many things follow Windows now (for the tests, which check that nothing is left behind).</summary>
    internal static int FollowerCount
    {
        get { lock (s_lock) { return s_followers.Count; } }
    }

    private static void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) => WindowsChanged();

    private static void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (Contrast.IsHighContrastSetting(e)) { WindowsChanged(); }
    }

    /// <summary>Tells every app that follows Windows that its theme or high contrast changed (what Windows' own messages do; the tests call it after changing <see cref="Reader"/>).</summary>
    internal static void WindowsChanged()
    {
        Follower[] followers;
        lock (s_lock) { followers = [.. s_followers]; }
        foreach (Follower follower in followers) { follower.Again(); }
    }

    /// <summary>Delay before Windows is asked again after a report: system colours settle a moment after the change message (<c>LookWatcher</c> waits the same).</summary>
    internal static readonly TimeSpan Settling = TimeSpan.FromSeconds(1);

    /// <summary>The colours of Windows that the high contrast tokens take (<c>BrandHighContrast.xaml</c> names exactly these six): what a reload is for, so one is made only when one of them has moved. Public so that what draws from them outside a window (the tray menu) can tell whether they moved.</summary>
    public static (Color, Color, Color, Color, Color, Color) Sample() =>
        (SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor, SystemColors.HotTrackColor, SystemColors.GrayTextColor);

    private sealed class Follower : IDisposable
    {
        private readonly ResourceDictionary? _resources;
        private readonly System.Windows.Threading.Dispatcher _dispatcher;
        private readonly Action<BrandMode>? _changed;
        private readonly System.Windows.Threading.DispatcherTimer _settle;
        private BrandMode _loaded;
        private (Color, Color, Color, Color, Color, Color) _colours;
        private bool _gone;

        /// <param name="resources">What the tokens are in, or null.</param>
        /// <param name="dispatcher">The thread it works on.</param>
        /// <param name="changed">What to do after each change, or null.</param>
        /// <param name="loaded">The set that is in <paramref name="resources"/> now, read with the colours of Windows now.</param>
        internal Follower(ResourceDictionary? resources, System.Windows.Threading.Dispatcher dispatcher, Action<BrandMode>? changed, BrandMode loaded)
        {
            (_resources, _dispatcher, _changed, _loaded) = (resources, dispatcher, changed, loaded);
            _colours = Sample();
            _settle = new System.Windows.Threading.DispatcherTimer(Settling, System.Windows.Threading.DispatcherPriority.Normal, OnSettled, dispatcher) { IsEnabled = false };
        }

        internal void Again()
        {
            if (_gone || _dispatcher.HasShutdownStarted) { return; }
            _ = _dispatcher.InvokeAsync(() =>
            {
                if (_gone) { return; }
                Check(always: true);
                // Windows sends several messages per theme change, and the first can arrive before WPF updates its copy of the colours.
                // Each report restarts the wait; once they stop, check once more so the set does not keep the old theme's colours.
                _settle.Stop();
                _settle.Start();
            });
        }

        private void OnSettled(object? sender, EventArgs e)
        {
            _settle.Stop();
            if (!_gone) { Check(always: false); }
        }

        /// <summary>
        /// Brings the tokens in line with Windows: swaps in a different set, or in high contrast reloads it when its colours changed
        /// (switching contrast themes moves the colours, not the set). A report that changes neither leaves open windows alone.
        /// The callback runs after each report and after a later check that reloaded, so it reads current colours.
        /// </summary>
        /// <param name="always">True when a report from Windows started the check: the callback runs even if nothing moved.</param>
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

    /// <summary>
    /// Replaces the token set in <paramref name="resources"/> with the one for <paramref name="mode"/>: the directly held set if any, else the first nested one.
    /// Returns false if there is none.
    /// </summary>
    public static bool Swap(ResourceDictionary resources, BrandMode mode)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return Replace(resources, mode, reread: false);
    }

    /// <summary>
    /// Puts in the set for <paramref name="mode"/>; in high contrast, always as a new dictionary, even if it is the same set.
    /// High contrast tokens are Windows' colours, read when the dictionary loads. Switching contrast themes changes them without changing
    /// the set, and an application-held dictionary is not told; only a new dictionary reads the new colours.
    /// </summary>
    private static bool Put(ResourceDictionary resources, BrandMode mode) => Replace(resources, mode, reread: mode == BrandMode.HighContrast);

    private static bool Replace(ResourceDictionary resources, BrandMode mode, bool reread)
    {
        for (int i = 0; i < resources.MergedDictionaries.Count; i++)
        {
            ResourceDictionary inner = resources.MergedDictionaries[i];
            if (IsTokenSet(inner))
            {
                if (reread || !inner.Source.OriginalString.EndsWith(TokenFile(mode), StringComparison.Ordinal)) { resources.MergedDictionaries[i] = Tokens(mode); }
                return true;
            }
        }
        return resources.MergedDictionaries.Any(inner => Replace(inner, mode, reread));
    }

    /// <summary>For the tests: answers as if Windows were in <paramref name="mode"/>, on this thread, until the result is disposed.</summary>
    /// <param name="mode">The set.</param>
    internal static IDisposable Force(BrandMode mode)
    {
        BrandMode? before = s_forced;
        s_forced = mode;
        return new Undo(() => s_forced = before);
    }

    /// <summary>
    /// The token set <paramref name="resources"/> holds now (held directly, else the first nested one), or null.
    /// Each reload makes a new dictionary, so a caller can tell the one it drew from was replaced.
    /// </summary>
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
