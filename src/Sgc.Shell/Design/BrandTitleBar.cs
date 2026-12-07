// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sgc.Shell.Design;

/// <summary>
/// Colours a window's own title bar the brand's dark surface, so it and the <see cref="BrandHeader"/> under it read as one band (Windows 11, build
/// 22000 and later). Windows 10 from version 2004 (build 19041) cannot take those colours but has Windows' own dark title bar, which is used instead, in
/// light and dark mode alike as the band is dark in both (sgc-labs/sgc-shared#40); older Windows is left as it is. In high contrast the title bar is
/// Windows' own. The title bar keeps Windows' buttons, keyboard handling and screen reader behaviour: only its colours are set, and for a window whose band shows the mark, its small icon and title are not drawn.
/// </summary>
public static class BrandTitleBar
{
    private const int UseImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;
    private const int TextColor = 36;
    private const int ColorDefault = -1;
    private const int NonClient = 1;      // WTA_NONCLIENT
    private const int NoDrawCaption = 1;  // WTNCA_NODRAWCAPTION
    private const int NoDrawIcon = 2;     // WTNCA_NODRAWICON
    private const int FirstBuildWithCaptionColours = 22000;
    private const int FirstBuildWithDarkTitleBar = 19041;   // Windows 10 version 2004: attribute 20 (earlier builds used 19, and are long out of support)

    /// <summary>The title bar's colour, as the brand surface <c>#1E2227</c> in the order Windows wants (blue, green, red).</summary>
    internal const int Surface = 0x27221E;

    /// <summary>The title text's colour, <c>#F2F4F6</c>.</summary>
    internal const int Text = 0xF6F4F2;

    /// <summary>The window's edge, <c>#2B3037</c>.</summary>
    internal const int Edge = 0x37302B;

    /// <summary>Whether this Windows can colour a title bar.</summary>
    public static bool IsSupported => Build >= FirstBuildWithCaptionColours;

    /// <summary>Whether this Windows can at least give a window its own dark title bar (Windows 10 version 2004 and later).</summary>
    internal static bool CanDarken => Build >= FirstBuildWithDarkTitleBar;

    private static int Build => s_build ?? Environment.OSVersion.Version.Build;

    /// <summary>For the tests: the Windows build this thread is taken to run on, whatever the real one.</summary>
    [ThreadStatic]
    private static int? s_build;

    [ThreadStatic]
    private static List<(IntPtr Window, int Attribute, int Value, int Result)>? s_set;

    /// <summary>Records every title bar attribute set on this thread, and takes the title bar as colourable on any build, until the returned object is disposed.</summary>
    internal static IDisposable Watch(List<(IntPtr Window, int Attribute, int Value, int Result)> into) => Pretend(FirstBuildWithCaptionColours, into);

    /// <summary>For the tests: takes this Windows as Windows 10 22H2 (build 19045), which cannot colour a title bar but can darken it, on this thread, until the returned object is disposed.</summary>
    internal static IDisposable PretendOlderWindows(List<(IntPtr Window, int Attribute, int Value, int Result)>? into = null) => Pretend(19045, into);

    /// <summary>For the tests: takes this Windows as the given build, and records what is set into <paramref name="into"/> when one is given, on this thread, until the returned object is disposed.</summary>
    internal static IDisposable Pretend(int build, List<(IntPtr Window, int Attribute, int Value, int Result)>? into = null)
    {
        (int? was, List<(IntPtr, int, int, int)>? set) = (s_build, s_set);
        (s_build, s_set) = (build, into ?? s_set);
        return new Undo(() => (s_build, s_set) = (was, set));
    }

    internal const int AttributeUseImmersiveDarkMode = UseImmersiveDarkMode;

    internal const int AttributeBorderColor = BorderColor;

    internal const int AttributeCaptionColor = CaptionColor;

    internal const int AttributeTextColor = TextColor;

    /// <summary>Not a DWM attribute: how the tests' record names the theme's non-client flags (<c>SetWindowThemeAttribute</c>, <c>WTA_NONCLIENT</c>), whose value is the flags set.</summary>
    internal const int AttributeNonClientFlags = -1;

    /// <summary>The non-client flags that leave out the caption's text and icon (<c>WTNCA_NODRAWCAPTION | WTNCA_NODRAWICON</c>).</summary>
    internal const int NoCaptionNoIcon = NoDrawCaption | NoDrawIcon;

    /// <summary>The colour Windows is told to use for "its own" (high contrast).</summary>
    internal const int Default = ColorDefault;

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>Colours the window's title bar now (or as soon as it has a handle). It does this once: a window that stays open while high contrast is switched on or off calls it again (About and the progress window do).</summary>
    /// <param name="window">The window.</param>
    /// <param name="mode">The set the window wears: high contrast gets Windows' own title bar.</param>
    /// <param name="hideTitle">True when the window's own <see cref="BrandHeader"/> already says the name and shows the mark, so the title bar's text is drawn in the bar's colour and neither it nor
    /// the small icon is drawn (sgc-labs/PuddleJumper#104: two marks one above the other); the window keeps its Title and icon for the taskbar, Alt+Tab, the system menu and screen readers.
    /// In high contrast, where Windows draws the title bar and its title, the band leaves its name out instead, and shows it again when the brand's bar comes back.</param>
    public static void Apply(Window window, BrandMode mode, bool hideTitle = false) => Apply(window, () => mode, hideTitle);

    /// <summary>
    /// Colours the window's title bar in the set <paramref name="mode"/> gives at the moment it is coloured: now, or when the window gets its handle. A window made in one
    /// set and shown after Windows switched high contrast on or off is coloured in the set Windows asks for when it is shown, not the one it was made in (sgc-labs/Chappaai#241).
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="mode">What gives the set the window wears: high contrast gets Windows' own title bar.</param>
    /// <param name="hideTitle">As in the other overload.</param>
    public static void Apply(Window window, Func<BrandMode> mode, bool hideTitle = false)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(mode);
        bool colours = IsSupported;
        if (!colours && !CanDarken) { return; }
        void Set()
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) { return; }
            bool brand = mode() != BrandMode.HighContrast;
            _ = Dwm(handle, UseImmersiveDarkMode, brand ? 1 : 0);
            if (!colours) { return; }   // Windows 10: Windows' own dark title bar, which shows the title (the band leaves the name to it, see BrandHeader.ShowName)
            _ = Dwm(handle, CaptionColor, brand ? Surface : ColorDefault);
            _ = Dwm(handle, TextColor, brand ? (hideTitle ? Surface : Text) : ColorDefault);
            _ = Dwm(handle, BorderColor, brand ? Edge : ColorDefault);
            if (hideTitle)
            {
                _ = NoCaption(handle, brand ? NoCaptionNoIcon : 0);   // in high contrast Windows draws its own title bar, title and icon included
                window.SetValue(WindowsSaysNameProperty, !brand);
            }
        }
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) { Set(); }
        else { window.SourceInitialized += (_, _) => Set(); }
    }

    /// <summary>
    /// True on a window that asked to hide its title while its title bar is Windows' own (high contrast), where Windows shows the title, which is the name. It is
    /// inherited, so every <see cref="BrandHeader"/> in the window leaves its name out, one added later or made by a template too, until the brand's bar comes back
    /// (sgc-shared#1, as sgc-labs/Chappaai#249 did before Windows 11). The window keeps its Title for the taskbar and screen readers.
    /// </summary>
    internal static readonly DependencyProperty WindowsSaysNameProperty = DependencyProperty.RegisterAttached(
        "WindowsSaysName", typeof(bool), typeof(BrandTitleBar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, (d, _) => (d as BrandHeader)?.CoerceValue(BrandHeader.ShowNameProperty)));

    /// <summary>Whether Windows' own title bar already shows the name of the window <paramref name="element"/> is in.</summary>
    internal static bool GetWindowsSaysName(DependencyObject element) => (bool)element.GetValue(WindowsSaysNameProperty);

    private static int Dwm(IntPtr window, int attribute, int value)
    {
        int asked = value;
        int result = NativeMethods.DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));
        s_set?.Add((window, attribute, asked, result));
        return result;
    }

    private static int NoCaption(IntPtr window, int flags)
    {
        NativeMethods.NonClientOptions options = new() { Flags = flags, Mask = NoCaptionNoIcon };
        int result = NativeMethods.SetWindowThemeAttribute(window, NonClient, ref options, Marshal.SizeOf<NativeMethods.NonClientOptions>());
        s_set?.Add((window, AttributeNonClientFlags, flags, result));
        return result;
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct NonClientOptions
        {
            public int Flags;
            public int Mask;
        }

        [DllImport("uxtheme.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int SetWindowThemeAttribute(IntPtr window, int attribute, ref NonClientOptions options, int size);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
