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

/// <summary>
/// What the two small dialogs (a notice and the questions) share to wear the family's look (issue sgc-labs/PuddleJumper#24): the title bar in the brand's surface,
/// kept right when Windows' high contrast is switched on or off while the dialog is open, and the text styles the code-built lines use.
/// </summary>
public static class DialogLook
{
    /// <summary>
    /// Colours the dialog's title bar now and again whenever high contrast changes while it is open (the subscription ends when the dialog closes).
    /// </summary>
    /// <param name="window">The dialog.</param>
    /// <param name="hideTitle">True when the dialog has a band that says the name.</param>
    /// <param name="refresh">What else to draw again then, if anything (the band's mark, whose rim follows high contrast).</param>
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

    /// <summary>A line of text in one of the family's text styles (the dialog's lines are built from the words the app gives, such as a <see cref="ConfirmCopy"/>).</summary>
    /// <param name="owner">The element whose resources hold the styles.</param>
    /// <param name="style">The key of the text style, such as <c>Brand.Style.Text.Body</c>.</param>
    /// <param name="text">The words.</param>
    /// <param name="top">The space above it.</param>
    public static TextBlock Line(FrameworkElement owner, string style, string text, double top)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return new TextBlock { Style = (Style)owner.FindResource(style), Text = text, Margin = new Thickness(0, top, 0, 0) };
    }
}
