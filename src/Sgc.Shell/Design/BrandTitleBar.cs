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
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sgc.Shell.Design;

/// <summary>
/// Colours a window's title bar as what is under it, so the two read as one (Windows 11, build 22000 and later): dark over a <see cref="BrandHeader"/> and in the dark set, light otherwise.
/// Windows 10 version 2004 (build 19041) and later gets Windows' own dark title bar instead, in light and dark mode, as the band is dark in both.
/// Older Windows is left alone, and high contrast keeps Windows' own title bar. Only colours change: buttons, keyboard and screen reader behaviour stay.
/// When the band shows the mark and name, the title bar's icon and title are not drawn, on every Windows and in every set.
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

    /// <summary>Brand surface <c>#1E2227</c> in the order Windows wants (blue, green, red).</summary>
    internal const int Surface = 0x27221E;

    /// <summary>The title text's colour, <c>#F2F4F6</c>.</summary>
    internal const int Text = 0xF6F4F2;

    /// <summary>The window's edge, <c>#2B3037</c>.</summary>
    internal const int Edge = 0x37302B;

    /// <summary>The page in the light set, <c>#F3F5F8</c>.</summary>
    internal const int LightPage = 0xF8F5F3;

    /// <summary>The picture's sky in the light set, <c>#E1E9F3</c>.</summary>
    internal const int LightSky = 0xF3E9E1;

    /// <summary>The title text's colour on both, <c>#14181D</c>.</summary>
    internal const int LightText = 0x1D1814;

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

    /// <summary>For tests: acts as Windows 10 22H2 (build 19045), which can darken but not colour a title bar, on this thread until the result is disposed.</summary>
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

    /// <summary>Colours the window's title bar now, or once it has a handle. It runs once, so a window that stays open across a high contrast switch calls it again (About and the progress window do).</summary>
    /// <param name="mode">The window's set; high contrast gets Windows' own title bar.</param>
    /// <param name="hideTitle">True when the window's <see cref="BrandHeader"/> shows the name and mark: the title text takes the bar's colour and neither it nor the icon is drawn,
    /// on every Windows and in high contrast. The window keeps its Title and icon for the taskbar, Alt+Tab, the system menu and screen readers.</param>
    public static void Apply(Window window, BrandMode mode, bool hideTitle = false) => Apply(window, () => mode, hideTitle);

    /// <summary>
    /// Colours the window's title bar in the set <paramref name="mode"/> returns at colouring time: now, or when the window gets its handle.
    /// A window shown after high contrast was switched gets the current set, not the one it was made in.
    /// </summary>
    /// <param name="mode">Gives the window's set; high contrast gets Windows' own title bar.</param>
    /// <param name="hideTitle">As in the other overload.</param>
    public static void Apply(Window window, Func<BrandMode> mode, bool hideTitle = false) => Apply(window, mode, hideTitle, hideTitle ? BarOver.Band : BarOver.Page);

    /// <summary>The same for a title bar over <paramref name="over"/>. The light set leaves the window's edge to Windows.</summary>
    internal static void Apply(Window window, Func<BrandMode> mode, bool hideTitle, BarOver over)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(mode);
        bool colours = IsSupported;
        bool darken = CanDarken;
        if (!colours && !darken && !hideTitle) { return; }
        void Set()
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) { return; }
            BrandMode now = mode();
            bool brand = now != BrandMode.HighContrast, dark = brand && (now == BrandMode.Dark || over == BarOver.Band);
            int surface = dark ? Surface : over == BarOver.Picture ? LightSky : LightPage;
            if (darken) { _ = Dwm(handle, UseImmersiveDarkMode, dark ? 1 : 0); }
            if (colours)
            {
                _ = Dwm(handle, CaptionColor, brand ? surface : ColorDefault);
                _ = Dwm(handle, TextColor, !brand ? ColorDefault : hideTitle ? surface : dark ? Text : LightText);
                _ = Dwm(handle, BorderColor, dark ? Edge : ColorDefault);
            }

            // The band shows the name and mark, so the title bar shows neither, on Windows 10 and in high contrast too.
            // Buttons stay; the window keeps its Title and icon for the taskbar, Alt+Tab, the system menu and screen readers.
            if (hideTitle) { _ = NoCaption(handle, NoCaptionNoIcon); }
        }
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) { Set(); }
        else { window.SourceInitialized += (_, _) => Set(); }
    }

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
