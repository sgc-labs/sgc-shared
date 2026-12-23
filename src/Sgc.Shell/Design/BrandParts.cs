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
using System.Windows.Input;

namespace Sgc.Shell.Design;

/// <summary>
/// The styles of the small windows' parts, from <c>BrandParts.xaml</c> or a file of their own. A part sets its own when it is made, so it looks the same wherever it stands; the colours and
/// sizes inside are looked up in the window it stands in.
/// </summary>
internal static class BrandParts
{
    [ThreadStatic]
    private static Dictionary<string, ResourceDictionary>? t_files;

    /// <summary>The style named <c>Brand.Style.</c><paramref name="name"/> in <paramref name="file"/>.</summary>
    internal static Style Style(string name, string file = "BrandParts.xaml")
    {
        _ = Application.Current;   // makes the pack: address work in a program with no Application of its own (a test)
        t_files ??= [];
        if (!t_files.TryGetValue(file, out ResourceDictionary? styles))
        {
            styles = new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/" + file, UriKind.Absolute) };
            t_files.Add(file, styles);
        }
        return (Style)styles["Brand.Style." + name];
    }

    /// <summary>For a property of words: none given is the same as empty.</summary>
    internal static object Words(DependencyObject d, object? value) => value ?? string.Empty;

    /// <summary>
    /// Shows each link that is on and takes the others away. The keyboard never stays on a link that is gone: it goes to one still shown, else on to what comes next in
    /// the window.
    /// </summary>
    internal static void Show(params (UIElement Link, bool On)[] links)
    {
        foreach ((UIElement link, bool on) in links)
        {
            if (on) { link.Visibility = Visibility.Visible; }
        }
        UIElement? kept = links.FirstOrDefault(l => l.On).Link;
        foreach ((UIElement link, bool on) in links)
        {
            if (on) { continue; }
            // by way of the scope, so a window behind another of the same program does not come forward
            if (link.IsFocused && kept is not null) { FocusManager.SetFocusedElement(FocusManager.GetFocusScope(link), kept); }
            else if (link.IsFocused) { PassOn(link); }
            link.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// Takes the keyboard off something about to go: on to what comes next, or, in a window behind another or with nothing else to stop at, to the window itself, so
    /// it is not waiting on a thing that is gone.
    /// </summary>
    internal static void PassOn(UIElement gone)
    {
        DependencyObject scope = FocusManager.GetFocusScope(gone);
        if (gone.IsKeyboardFocused) { _ = gone.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); }
        if (FocusManager.GetFocusedElement(scope) == gone) { FocusManager.SetFocusedElement(scope, null); }
    }
}
