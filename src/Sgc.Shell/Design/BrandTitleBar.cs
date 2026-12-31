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
/// Colours a window's title bar as what is under it (Windows 11, build 22000 and later). Windows 10 version 2004 and later gets Windows'
/// own title bar, dark in the dark theme. Older Windows is left alone; in high contrast the colours are set back to Windows' own.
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
    // Windows 10 version 2004: attribute 20 (earlier builds used 19, and are long out of support)
    private const int FirstBuildWithDarkTitleBar = 19041;

    /// <summary>Brand surface <c>#1E2227</c>, in the order Windows wants: blue, green, red.</summary>
    internal const int Surface = 0x27221E;

    /// <summary><c>#F2F4F6</c></summary>
    internal const int Text = 0xF6F4F2;

    /// <summary>The window's edge, <c>#2B3037</c>.</summary>
    internal const int Edge = 0x37302B;

    /// <summary><c>#F3F5F8</c></summary>
    internal const int LightPage = 0xF8F5F3;

    /// <summary>The picture's sky and About's band, <c>#E1E9F3</c>.</summary>
    internal const int LightSky = 0xF3E9E1;

    /// <summary>The notice strip, white.</summary>
    internal const int LightNotice = 0xFFFFFF;

    /// <summary><c>#14181D</c>, on all three.</summary>
    internal const int LightText = 0x1D1814;

    public static bool IsSupported => Build >= FirstBuildWithCaptionColours;

    /// <summary>Whether this Windows has a dark title bar of its own.</summary>
    internal static bool CanDarken => Build >= FirstBuildWithDarkTitleBar;

    private static int Build => s_build ?? Environment.OSVersion.Version.Build;

    /// <summary>For the tests: the build this thread is taken to run on.</summary>
    [ThreadStatic]
    private static int? s_build;

    [ThreadStatic]
    private static List<(IntPtr Window, int Attribute, int Value, int Result)>? s_set;

    /// <summary>
    /// For the tests: records every title bar attribute set on this thread, on a Windows that can colour, until disposed.
    /// </summary>
    internal static IDisposable Watch(List<(IntPtr Window, int Attribute, int Value, int Result)> into) =>
        Pretend(FirstBuildWithCaptionColours, into);

    /// <summary>The same as on Windows 10 22H2, which can darken a title bar but not colour it.</summary>
    internal static IDisposable PretendOlderWindows(List<(IntPtr Window, int Attribute, int Value, int Result)>? into = null) =>
        Pretend(19045, into);

    /// <summary>The same as on the given build.</summary>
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

    /// <summary>
    /// Not a DWM attribute: in the tests' record, the theme's non-client flags (<c>SetWindowThemeAttribute</c>, <c>WTA_NONCLIENT</c>).
    /// </summary>
    internal const int AttributeNonClientFlags = -1;

    /// <summary>Leaves out the caption's text and icon.</summary>
    internal const int NoCaptionNoIcon = NoDrawCaption | NoDrawIcon;

    /// <summary>Windows' own colour, for high contrast.</summary>
    internal const int Default = ColorDefault;

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>
    /// Colours the title bar once: now, or when the window has a handle. A window that stays open across a high contrast switch calls it
    /// again.
    /// </summary>
    /// <param name="mode">High contrast gets Windows' own title bar.</param>
    /// <param name="hideTitle">The window's <see cref="BrandHeader"/> shows the name and mark, so the title bar draws neither, in high
    /// contrast too. The window keeps its Title and icon for the taskbar, Alt+Tab, the system menu and screen readers.</param>
    public static void Apply(Window window, BrandMode mode, bool hideTitle = false) => Apply(window, () => mode, hideTitle);

    /// <summary>
    /// The same, with <paramref name="mode"/> asked at colouring time, so a window shown after a high contrast switch gets the current set.
    /// </summary>
    public static void Apply(Window window, Func<BrandMode> mode, bool hideTitle = false) =>
        Apply(window, mode, hideTitle, hideTitle ? BarOver.Band : BarOver.Page);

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
            bool brand = now != BrandMode.HighContrast, dark = now == BrandMode.Dark;
            int surface = dark ? Surface : over switch
            {
                BarOver.Page => LightPage,
                BarOver.Notice => LightNotice,
                _ => LightSky,
            };
            if (darken) { _ = Dwm(handle, UseImmersiveDarkMode, dark ? 1 : 0); }
            if (colours)
            {
                _ = Dwm(handle, CaptionColor, brand ? surface : ColorDefault);
                _ = Dwm(handle, TextColor, !brand ? ColorDefault : hideTitle ? surface : dark ? Text : LightText);
                _ = Dwm(handle, BorderColor, dark ? Edge : ColorDefault);
            }

            // on Windows 10 and in high contrast too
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
        int result = NativeMethods.SetWindowThemeAttribute(window, NonClient, ref options,
            Marshal.SizeOf<NativeMethods.NonClientOptions>());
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
