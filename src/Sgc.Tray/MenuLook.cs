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
using System.Windows.Threading;
using Sgc.Shell.Design;
using WindowsColours = (System.Windows.Media.Color, System.Windows.Media.Color, System.Windows.Media.Color, System.Windows.Media.Color, System.Windows.Media.Color, System.Windows.Media.Color);

namespace Sgc.Tray;

/// <summary>
/// Keeps an open tray menu in Windows' colours. The menu lives in its own popup, so the app's change of colours does not reach it: only
/// putting its styles on again rebuilds the brushes its templates use.
/// </summary>
internal sealed class MenuLook : IDisposable
{
    /// <summary>The app's own follower checks again one second after a report and may reload its set, so the menu looks after that.</summary>
    internal static readonly TimeSpan SettleAfter = TimeSpan.FromMilliseconds(1500);

    private readonly record struct Look(BrandMode Mode, WindowsColours Colours, ResourceDictionary? Tokens);

    private readonly Func<ContextMenu?> _open;
    private readonly IDisposable _following;
    private readonly DispatcherTimer _settle;
    private Look _lookedAt;

    /// <param name="open">The menu while it is on the screen, or null.</param>
    internal MenuLook(Func<ContextMenu?> open)
    {
        _open = open;
        _settle = new DispatcherTimer(SettleAfter, DispatcherPriority.Normal, (_, _) => RestyleIfMoved(BrandTheme.Current),
            Dispatcher.CurrentDispatcher) { IsEnabled = false };
        _lookedAt = LookNow(BrandTheme.Current);
        // told after the application's own follower, which was started first and has put the new set in by then
        _following = BrandTheme.FollowWhile(null, Changed);
    }

    /// <summary>Windows says that its theme or contrast changed.</summary>
    internal void Changed(BrandMode mode)
    {
        RestyleIfMoved(mode);
        _settle.Stop();
        _settle.Start();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _following.Dispose();
        _settle.Stop();
    }

    private static Look LookNow(BrandMode mode) =>
        new(mode, BrandTheme.Sample(), BrandTheme.TokenSetIn(Application.Current?.Resources));

    // a report that changes nothing is passed over: an open menu can flicker
    private void RestyleIfMoved(BrandMode mode)
    {
        _settle.Stop();
        Look now = LookNow(mode);
        if (now == _lookedAt) { return; }
        _lookedAt = now;
        if (_open() is { } menu) { Restyle(menu); }
    }

    private static void Restyle(ItemsControl list)
    {
        PutOnAgain(list);
        foreach (FrameworkElement entry in list.Items.OfType<FrameworkElement>())
        {
            if (entry is ItemsControl inner) { Restyle(inner); }
            else { PutOnAgain(entry); }
        }
    }

    private static void PutOnAgain(FrameworkElement element)
    {
        string key = element switch
        {
            ContextMenu => "Brand.Style.ContextMenu",
            MenuItem => "Brand.Style.MenuItem",
            _ => "Brand.Style.MenuSeparator",
        };
        if (element.ReadLocalValue(FrameworkElement.StyleProperty) == DependencyProperty.UnsetValue) { return; }
        Style? style = element.Style;
        element.ClearValue(FrameworkElement.StyleProperty);
        if (ReferenceEquals(element.TryFindResource(key), style)) { element.SetResourceReference(FrameworkElement.StyleProperty, key); }
        else { element.Style = style; }   // one of its own, as a TrayState has
    }
}
