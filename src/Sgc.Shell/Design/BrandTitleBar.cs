// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sgc.Shell.Design;

/// <summary>
/// Colours a window's own title bar the brand's dark surface, so it and the <see cref="BrandHeader"/> under it read as one band (Windows 11, build
/// 22000 and later; on anything older, or in high contrast, nothing changes and the title bar is Windows' own). The title bar keeps Windows' buttons,
/// keyboard handling and screen reader behaviour: only its colours are set.
/// </summary>
public static class BrandTitleBar
{
    private const int UseImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;
    private const int TextColor = 36;
    private const int ColorDefault = -1;
    private const int FirstBuildWithCaptionColours = 22000;

    /// <summary>The title bar's colour, as the brand surface <c>#1E2227</c> in the order Windows wants (blue, green, red).</summary>
    internal const int Surface = 0x27221E;

    /// <summary>The title text's colour, <c>#F2F4F6</c>.</summary>
    internal const int Text = 0xF6F4F2;

    /// <summary>The window's edge, <c>#2B3037</c>.</summary>
    internal const int Edge = 0x37302B;

    /// <summary>Whether this Windows can colour a title bar.</summary>
    public static bool IsSupported => Environment.OSVersion.Version.Build >= FirstBuildWithCaptionColours;

    /// <summary>Colours the window's title bar now (or as soon as it has a handle), and again each time <see cref="BrandTheme"/> says the mode changed.</summary>
    /// <param name="window">The window.</param>
    /// <param name="mode">The set the window wears: high contrast gets Windows' own title bar.</param>
    /// <param name="hideTitle">True when the window's own <see cref="BrandHeader"/> already says the name, so the title bar's text is drawn in the bar's colour (the window keeps its Title for the taskbar and screen readers).</param>
    public static void Apply(Window window, BrandMode mode, bool hideTitle = false)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!IsSupported) { return; }
        void Set()
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) { return; }
            bool brand = mode != BrandMode.HighContrast;
            _ = Dwm(handle, UseImmersiveDarkMode, brand ? 1 : 0);
            _ = Dwm(handle, CaptionColor, brand ? Surface : ColorDefault);
            _ = Dwm(handle, TextColor, brand ? (hideTitle ? Surface : Text) : ColorDefault);
            _ = Dwm(handle, BorderColor, brand ? Edge : ColorDefault);
        }
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) { Set(); }
        else { window.SourceInitialized += (_, _) => Set(); }
    }

    private static int Dwm(IntPtr window, int attribute, int value) => NativeMethods.DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));

    private static class NativeMethods
    {
        [DllImport("dwmapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
