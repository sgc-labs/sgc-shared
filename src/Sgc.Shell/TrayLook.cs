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

/// <summary>What the tray icon has to be drawn for.</summary>
/// <param name="LightTaskbar">Windows' system theme is light.</param>
/// <param name="HighContrast">The mark is then the system's text colour on its window colour.</param>
/// <param name="Text">Used in high contrast.</param>
/// <param name="Window">Used in high contrast.</param>
/// <param name="Size">In pixels: 16 at 100% scaling, 32 at 200%.</param>
public readonly record struct TrayLook(bool LightTaskbar, bool HighContrast, Color Text, Color Window, int Size)
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public TrayLook At(int size) => this with { Size = size };

    /// <summary>Asks Windows. Safe from any thread.</summary>
    public static TrayLook Current() =>
        new(IsLightTaskbar(), SystemParameters.HighContrast, SystemColors.WindowTextColor,
            SystemColors.WindowColor, TrayIconSize.Current());

    /// <summary>Windows' system theme is the taskbar's. Old Windows has no such value: dark.</summary>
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

public static class TrayIconSize
{
    private const int SmallIconWidth = 49;   // SM_CXSMICON

    /// <summary>16 pixels at 96 dots an inch, 20 at 120, 24 at 144, 32 at 192.</summary>
    public static int ForDpi(uint dpi)
    {
        int size = NativeMethods.GetSystemMetricsForDpi(SmallIconWidth, dpi);
        return size is >= 8 and <= 256 ? size : 16;
    }

    /// <summary>For the system's scaling, which is the taskbar's for nearly everyone.</summary>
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
