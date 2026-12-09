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
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Sgc.Shell;

/// <summary>
/// What the tray icon has to be drawn for: the taskbar's theme, high contrast, and how many pixels Windows shows a tray icon
/// at (16 at 100% scaling, 20 at 125%, 24 at 150%, 32 at 200%). When any of them changes the icons are drawn again.
/// </summary>
/// <param name="LightTaskbar">The taskbar is light (Windows' system theme is light).</param>
/// <param name="HighContrast">A high contrast theme is on: the mark is the system's text colour on its window colour.</param>
/// <param name="Text">The system's text colour, used in high contrast.</param>
/// <param name="Window">The system's window colour, used in high contrast.</param>
/// <param name="Size">The icon's width and height in pixels.</param>
public readonly record struct TrayLook(bool LightTaskbar, bool HighContrast, Color Text, Color Window, int Size)
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>The same look at another size.</summary>
    public TrayLook At(int size) => this with { Size = size };

    /// <summary>The look now: asks Windows. Safe from any thread.</summary>
    public static TrayLook Current() =>
        new(IsLightTaskbar(), SystemParameters.HighContrast, SystemColors.WindowTextColor, SystemColors.WindowColor, TrayIconSize.Current());

    /// <summary>True when Windows' system theme is light, which is the taskbar's (the value is missing on old Windows: dark).</summary>
    public static bool IsLightTaskbar()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("SystemUsesLightTheme") is int light && light == 1;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}

/// <summary>How big Windows wants a tray icon.</summary>
public static class TrayIconSize
{
    private const int SmallIconWidth = 49;   // SM_CXSMICON

    /// <summary>The width of a small icon at <paramref name="dpi"/> dots an inch: 16 at 96, 20 at 120, 24 at 144, 32 at 192.</summary>
    public static int ForDpi(uint dpi)
    {
        int size = NativeMethods.GetSystemMetricsForDpi(SmallIconWidth, dpi);
        return size is >= 8 and <= 256 ? size : 16;
    }

    /// <summary>The size for this PC's scaling now (the system's, which is where the taskbar is for nearly everyone).</summary>
    public static int Current()
    {
        uint dpi = NativeMethods.GetDpiForSystem();
        return ForDpi(dpi == 0 ? 96 : dpi);
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetSystemMetricsForDpi(int index, uint dpi);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetDpiForSystem();
    }
}
