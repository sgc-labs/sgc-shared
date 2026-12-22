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
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Core;

namespace Sgc.Shell;

/// <summary>
/// Draws an <see cref="INotice"/> (<c>DESIGN_SYSTEM.md</c> section 6): one sentence with its links after it, centred, and below it where they do not fit. The words and
/// what a press does are the notice's own. News is said to a screen reader as it comes, without taking the keyboard. Collapsed while there is nothing to say;
/// the place it stands in, its background and its edges, belongs to the window.
/// </summary>
public sealed class NoticeLine : ContentControl
{
    private const double LinkHeight = 32;   // Brand.Style.Button.Link
    private readonly TextBlock _text = new() { TextAlignment = TextAlignment.Center };
    private readonly Button _first = new(), _second = new();
    private INotice? _notice;
    private NoticeWords? _said;

    /// <summary>An empty line; <see cref="Follow"/> gives it something to say.</summary>
    public NoticeLine()
    {
        IsTabStop = false;
        Focusable = false;
        _text.SetResourceReference(StyleProperty, "Brand.Style.Text.Secondary");
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        PreviewKeyDown += (_, e) => e.Handled = e.IsRepeat && (e.Key is Key.Enter or Key.Space);   // a key held down presses once
        ButtonRow links = new() { Gap = 16, Centred = true, ClosedUp = true }, all = new() { Gap = 16, Centred = true, ClosedUp = true };
        all.VerticalAlignment = VerticalAlignment.Center;
        MinHeight = LinkHeight;   // the same with links and without, so the window does not move under the pointer as the steps go by
        foreach (Button link in new[] { _first, _second })
        {
            link.SetResourceReference(StyleProperty, "Brand.Style.Button.Link");
            link.Click += (_, _) => { if (link.Tag is NoticeLink pressed) { _notice?.Press(pressed); } };
            _ = links.Children.Add(link);
        }
        _ = all.Children.Add(_text);
        _ = all.Children.Add(links);
        Content = all;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Raised when the link that had the keyboard is gone and there is no other: the window gives the keyboard a place.</summary>
    public event EventHandler? KeyboardLeft;

    /// <summary>What the line says now.</summary>
    internal TextBlock Text => _text;

    /// <summary>What the notice asks for.</summary>
    internal Button First => _first;

    /// <summary>The way out.</summary>
    internal Button Second => _second;

    /// <summary>Shows a notice from now on, in place of the one before.</summary>
    /// <param name="notice">The notice; null for none, as when the window closes.</param>
    public void Follow(INotice? notice)
    {
        if (ReferenceEquals(notice, _notice)) { return; }
        if (_notice is not null) { _notice.Changed -= OnChanged; }
        _notice = notice;
        if (notice is not null) { notice.Changed += OnChanged; }
        Show();
    }

    private void OnChanged(object? sender, EventArgs e) => Show();

    private void Show()
    {
        NoticeWords? before = _said, now = _notice?.Words;
        _said = now;
        bool hadKeyboard = HasKeyboard();
        Dress(_first, now?.First);
        Dress(_second, now?.Second);
        Visibility = now is null ? Visibility.Collapsed : Visibility.Visible;
        _text.Text = Kept(now?.Text ?? string.Empty);
        if (now is not null && now.News != before?.News) { LiveRegion.Announce(_text); }
        if (hadKeyboard && (now?.First != before?.First || now?.Second != before?.Second)) { MoveKeyboard(); }
    }

    // the window's own memory of who has the keyboard, which holds while another window is in front too
    private bool HasKeyboard() => FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this)) is { } at && (ReferenceEquals(at, _first) || ReferenceEquals(at, _second));

    /// <summary>Gives the keyboard to what the notice asks for, or to the way out. Never brings the window to the front.</summary>
    private void MoveKeyboard()
    {
        Button? to = _said?.First is not null ? _first : _said?.Second is not null ? _second : null;
        if (to is null)
        {
            KeyboardLeft?.Invoke(this, EventArgs.Empty);
            return;
        }
        FocusManager.SetFocusedElement(FocusManager.GetFocusScope(this), to);
        if (Window.GetWindow(this) is { IsActive: true }) { _ = to.Focus(); }
    }

    /// <summary>The last two words stay together, so no word stands alone on a second line.</summary>
    private static string Kept(string text) => text.LastIndexOf(' ') is > 0 and int at ? string.Concat(text.AsSpan(0, at), "\u00A0", text.AsSpan(at + 1)) : text;

    private static void Dress(Button button, NoticeLink? link)
    {
        button.Tag = link;
        button.Visibility = link is null ? Visibility.Collapsed : Visibility.Visible;
        if (link is null) { return; }
        button.Content = link.Label;
        AutomationProperties.SetName(button, link.Name);
        AutomationProperties.SetHelpText(button, link.Help);
    }
}
