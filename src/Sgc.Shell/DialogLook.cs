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
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Sgc.Shell;

/// <summary>The title bar of the notice and question dialogs, and the text styles of lines built in code.</summary>
public static class DialogLook
{
    /// <summary>Colours the title bar now and at each high contrast change, until the dialog closes.</summary>
    /// <param name="hideTitle">The dialog has a band that shows the name.</param>
    /// <param name="refresh">One more redraw, such as of the band's mark, whose rim follows high contrast.</param>
    public static void Follow(Window window, bool hideTitle, Action? refresh = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        BrandWindow.ColourTitleBar(window, hideTitle);
        PropertyChangedEventHandler look = (_, e) =>
        {
            if (!Contrast.IsHighContrastSetting(e)) { return; }
            _ = window.Dispatcher.InvokeAsync(() =>
            {
                BrandWindow.ColourTitleBar(window, hideTitle);
                refresh?.Invoke();
            });
        };
        window.SourceInitialized += (_, _) => SystemParameters.StaticPropertyChanged += look;
        window.Closed += (_, _) => SystemParameters.StaticPropertyChanged -= look;
    }

    /// <summary>A line of the app's own words in a family text style, such as <c>Brand.Style.Text.Body</c>.</summary>
    public static TextBlock Line(FrameworkElement owner, string style, string text, double top)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return new TextBlock { Style = (Style)owner.FindResource(style), Text = text, Margin = new Thickness(0, top, 0, 0) };
    }
}
