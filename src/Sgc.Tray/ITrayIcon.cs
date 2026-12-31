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
using System.Windows.Controls;
using Sgc.Shell;

namespace Sgc.Tray;

/// <summary>An app's icon by the clock, so that what an app does with it is tested without one. Use it on the UI thread.</summary>
public interface ITrayIcon : IDisposable
{
    /// <summary>A click on the icon, or Space or Enter; once for each press.</summary>
    event Action? Clicked;

    /// <summary>A click on what <see cref="Notify"/> said, while it is on the screen. Windows tells of no other.</summary>
    event Action? NotificationClicked;

    /// <summary>The icon has been missing for some time (<see cref="TrayIconKeeper.Missing"/>).</summary>
    event Action? Missing;

    /// <summary>
    /// Makes the menu, each time it opens. Give the menu and each entry its <c>Brand.Style</c> as a resource reference, call
    /// <see cref="BrandWindow.Prepare"/>, and name the menu for a screen reader. When it fails the last menu opens.
    /// </summary>
    Func<ContextMenu>? MakeMenu { get; set; }

    /// <summary>Makes the card, each time the pointer comes to rest on the icon. With null Windows shows the icon's name
    /// instead; while it gives null nothing shows.</summary>
    Func<FrameworkElement?>? MakeCard { get; set; }

    /// <summary>Whether it is by the clock.</summary>
    bool IsThere { get; }

    /// <summary>Whether its menu is on the screen.</summary>
    bool IsMenuOpen { get; }

    /// <summary>Puts it by the clock, or keeps trying while Windows does not take it.</summary>
    void Show();

    /// <summary>The state, in the icon's name. On Windows 11 the name is the app's alone.</summary>
    /// <param name="text">The app's name and the state.</param>
    void SetToolTip(string text);

    /// <summary>Changes the picture.</summary>
    /// <param name="icon">It stays the caller's to dispose of.</param>
    void SetIcon(System.Drawing.Icon icon);

    /// <summary>Makes the card again if it is open; call it when what the card says has changed.</summary>
    void RefreshCard();

    /// <summary>Shows a notification; an empty one takes the last away.</summary>
    /// <param name="text">What it says.</param>
    /// <param name="title">Its title, or ''.</param>
    /// <param name="sound">Whether Windows plays its sound with it.</param>
    /// <returns>False when Windows did not take it.</returns>
    bool Notify(string text, string title = "", bool sound = true);
}
