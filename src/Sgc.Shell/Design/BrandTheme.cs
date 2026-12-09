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
/// Puts the family's look on an app (issue #4): <c>Brand.xaml</c> holds the styles and the light tokens; this swaps the tokens for the dark set or
/// for Windows' own colours, when Windows' theme or high contrast changes, so every brush the styles use follows. The styles use the tokens as
/// dynamic resources, so swapping the dictionary is all it takes.
/// </summary>
public static class BrandTheme
{
    private const string Base = "pack://application:,,,/Sgc.Shell;component/Design/";
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    [ThreadStatic]
    private static BrandMode? s_forced;

    private static readonly Lock s_lock = new();
    private static readonly List<Follower> s_followers = [];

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
    /// Gives an element the whole look in one set: the styles and that set's tokens, as its own resources (so a window, or a panel of a gallery, can wear
    /// a set of its own). Anything the element already holds is kept.
    /// </summary>
    /// <param name="scope">The element.</param>
    /// <param name="mode">The set.</param>
    public static void Use(FrameworkElement scope, BrandMode mode)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.Resources.MergedDictionaries.Add(Styles());
        scope.Resources.MergedDictionaries.Add(Tokens(mode));
    }

    /// <summary>
    /// Follows Windows for the life of the app: puts the right tokens in <paramref name="resources"/> now (they hold <c>Brand.xaml</c>, which starts with
    /// the light ones) and again each time Windows' theme or high contrast changes. Call it once, on the UI thread, when the app starts. A window that wants
    /// the same for a shorter time calls <see cref="Follow(Window)"/>; code that must let go calls <see cref="FollowWhile"/>.
    /// </summary>
    /// <param name="resources">The application's resources.</param>
    public static void Follow(ResourceDictionary resources) => _ = FollowWhile(resources);

    /// <summary>
    /// Follows Windows for as long as <paramref name="window"/> is open: its own resources (which hold the look, as <see cref="Use"/> puts it there) get the right
    /// tokens now and again each time Windows changes. It lets go of Windows' settings when the window closes, so a window that follows never outlives itself.
    /// </summary>
    /// <param name="window">The window.</param>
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

    /// <summary>How long after a report from Windows it is asked once more: the system's colours settle a moment after the message that says they changed (the tray icons wait the same, <c>LookWatcher</c>).</summary>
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
                // Windows reports a change of theme in several messages (colours, settings, theme), and the first report can reach this before WPF has brought its own
                // copy of the colours up to date: once the reports have stopped coming (each one starts the wait again), it is asked once more, so the set is not left holding the old theme's.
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
        /// Reads what Windows asks for and brings the tokens in line: a different set is swapped in; in high contrast the set is loaded again when the colours it takes are not the
        /// ones it was loaded with (Windows changing from one contrast theme to another moves those and not the answer to "which set"). A report that moves neither (Windows sends
        /// one for many settings, several for one change) leaves the dictionary, and so every open window, alone. The follower's callback is told after each report, and after a later
        /// look that reloaded, so a callback that reads the colours is not left with the old ones.
        /// </summary>
        /// <param name="always">True for the look that a report from Windows starts: the callback is told even when nothing moved.</param>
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
    /// Replaces whichever token set <paramref name="resources"/> holds with the set for <paramref name="mode"/>: the one held directly if there is one,
    /// else the first one found deeper; false if it holds none.
    /// </summary>
    /// <param name="resources">The resources.</param>
    /// <param name="mode">The set to put in.</param>
    public static bool Swap(ResourceDictionary resources, BrandMode mode)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return Replace(resources, mode, reread: false);
    }

    /// <summary>
    /// What a change of Windows' settings does to the token set a follower holds: the set for <paramref name="mode"/> goes in, and in high contrast it goes in as a new
    /// one even when it is the same set already there. The high contrast tokens are Windows' own colours, looked up when the dictionary is loaded; Windows changing from one
    /// high contrast theme to another changes those colours and not the answer to "which set", and a dictionary held by the application is not told that the colours under it
    /// moved (seen in a virtual machine: hcblack to hcwhite left every open window black; a probe with a real Application showed the same, and a new dictionary read the new colours).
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
    /// The token set <paramref name="resources"/> holds now (the one held directly if there is one, else the first one found deeper), or null for none. It is a new dictionary each time the
    /// follower reloads the set, so something that drew from it can tell that what it drew from was replaced.
    /// </summary>
    /// <param name="resources">The resources, or null.</param>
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
