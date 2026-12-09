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
using Sgc.Shell.Design;

namespace Sgc.Shell;

/// <summary>
/// What each window of an app does to wear the family's look (issue sgc-labs/PuddleJumper#24). In the running app the look is the application's: <c>App.xaml</c> merges
/// <c>Brand.xaml</c> and <c>BrandTheme.Follow</c> swaps its colours when Windows changes theme, so a window only names its style
/// (<c>Style="{DynamicResource Brand.Style.Window}"</c>, and dynamic references for every style it uses) and colours its title bar. A window built with no
/// application look (a test, which has no <c>App.xaml</c>) is given the styles and one set of colours of its own, by <see cref="Prepare"/>, so the same XAML draws the same.
/// </summary>
public static class BrandWindow
{
    /// <summary>The key of the window style.</summary>
    public const string WindowStyle = "Brand.Style.Window";

    /// <summary>True when the running application holds the family's look (the app always does; a test has no application).</summary>
    public static bool AppHasLook => Application.Current?.TryFindResource(WindowStyle) is not null;

    /// <summary>The colour set Windows asks for now: high contrast, else the theme's light or dark.</summary>
    public static BrandMode Mode => Contrast.IsHigh ? BrandMode.HighContrast : BrandTheme.Current;

    /// <summary>Call before <c>InitializeComponent</c>: a window with no application look gets the styles and the current colours as its own resources.</summary>
    /// <param name="window">The window being built.</param>
    public static void Prepare(FrameworkElement window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!AppHasLook) { BrandTheme.Use(window, Mode); }
    }

    /// <summary>
    /// Colours the window's own title bar in the brand's surface (Windows 11; the title bar's buttons and behaviour stay Windows'). <paramref name="hideTitle"/> is for a window
    /// whose band already says the name. Call again when high contrast is switched on or off while the window is open.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="hideTitle">True when the window has its own band or banner with the name in it.</param>
    public static void ColourTitleBar(Window window, bool hideTitle)
    {
        ArgumentNullException.ThrowIfNull(window);
        BrandTitleBar.Apply(window, () => Mode, hideTitle);   // the set asked for when it is coloured: a window made before high contrast was switched and shown after it gets the right one
    }
}
