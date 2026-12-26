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

namespace Sgc.Shell.Design;

/// <summary>
/// The band at the top of About: the app's mark, its name and what stands under them. The library holds no app's mark, so the app gives it
/// (<see cref="Mark"/>). Style: <c>Brand.Style.Banner</c>.
/// </summary>
public sealed class BrandHeader : Control
{
    /// <summary>The app's mark (a <see cref="MarkView"/> with its own accessible name).</summary>
    public static readonly DependencyProperty MarkProperty =
        DependencyProperty.Register(nameof(Mark), typeof(object), typeof(BrandHeader));

    /// <summary>The app's name, set under the mark.</summary>
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(BrandHeader), new PropertyMetadata(string.Empty));

    /// <summary>What stands under the name: the version and what it says of an update.</summary>
    public static readonly DependencyProperty ActionsProperty =
        DependencyProperty.Register(nameof(Actions), typeof(object), typeof(BrandHeader));

    /// <summary>
    /// Whether the band draws the app's name. It does by default (DESIGN_SYSTEM section 5), and the window asks
    /// <see cref="BrandTitleBar.Apply(Window, BrandMode, bool)"/> to hide its title, so the name is said once.
    /// </summary>
    public static readonly DependencyProperty ShowNameProperty =
        DependencyProperty.Register(nameof(ShowName), typeof(bool), typeof(BrandHeader), new PropertyMetadata(true));

    /// <summary>Whether the band draws the app's name.</summary>
    public bool ShowName
    {
        get => (bool)GetValue(ShowNameProperty);
        set => SetValue(ShowNameProperty, value);
    }

    /// <summary>The app's mark.</summary>
    public object? Mark
    {
        get => GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    /// <summary>The app's name.</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The buttons at the end of the band.</summary>
    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }
}
