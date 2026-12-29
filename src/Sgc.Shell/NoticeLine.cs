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
/// Draws an <see cref="INotice"/> (<c>DESIGN_SYSTEM.md</c> section 6): one sentence with its small buttons after it, centred, and below it
/// where they do not fit. News is said to a screen reader once as it comes, or, where it came before the window did, once the window is up
/// and has said its state. Collapsed while there is nothing to say; the place it stands in, its background and its edges, belongs to the
/// window.
/// </summary>
public sealed class NoticeLine : ContentControl
{
    private const double LinkHeight = 32;   // Brand.Style.Button.Small and .Link
    private readonly TextBlock _text = new() { TextAlignment = TextAlignment.Center };
    private readonly Button _first = new(), _second = new();
    private readonly ButtonRow _links = new() { Gap = 8, Centred = true };
    private INotice? _notice;
    private NoticeWords? _said;

    /// <summary>An empty line; <see cref="Follow"/> gives it something to say.</summary>
    public NoticeLine()
    {
        IsTabStop = false;
        Focusable = false;
        _text.SetResourceReference(StyleProperty, "Brand.Style.Text.Secondary");
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        Design.BrandParts.PressOnce(this);
        ButtonRow all = new() { Gap = 12, Centred = true, VerticalAlignment = VerticalAlignment.Center };
        // so a sentence without links is as high as one with them beside it, and the window does not move under the pointer
        MinHeight = LinkHeight;
        foreach (Button link in new[] { _first, _second })
        {
            // the sentence's own, so its letters and the links' stand on one line
            link.SetResourceReference(TextScale.LineHeightProperty, "Brand.Line.Secondary");
            TextBlock.SetLineStackingStrategy(link, LineStackingStrategy.BlockLineHeight);
            link.Click += (_, _) => { if (link.Tag is NoticeLink pressed) { _notice?.Press(pressed); } };
            _ = _links.Children.Add(link);
        }
        _ = all.Children.Add(_text);
        _ = all.Children.Add(_links);
        Content = all;
        Visibility = Visibility.Collapsed;
        Loaded += (_, _) => FollowWindow();
        IsEnabledChanged += (_, e) =>
        {
            if (!(bool)e.NewValue || !_heldBack) { return; }
            _heldBack = false;
            if (_said is not null && IsVisible) { Say(); }
        };
    }

    /// <summary>
    /// Raised when the link that had the keyboard is gone and there is no other: the window gives the keyboard a place, not on a button
    /// that an Enter still held down must not press.
    /// </summary>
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
        // or its gap would push the sentence off the middle
        _links.Visibility = now is { First: null, Second: null } ? Visibility.Collapsed : Visibility.Visible;
        Visibility = now is null ? Visibility.Collapsed : Visibility.Visible;
        _text.Text = Kept(now?.Text ?? string.Empty);
        if (now is null) { _heard = null; }   // the same one, come back, is news again
        if (now?.News != before?.News || now?.Again != before?.Again)
        {
            // another window is over this one, and may be saying the same: it waits until that has closed
            _heldBack = now is not null && ModalOwner.IsHeld(_window);
            // before its window is up nobody could find it: that is said as the window opens
            if (now is not null && !_heldBack && IsVisible) { Say(); }
        }
        if (hadKeyboard && (now?.First != before?.First || now?.Second != before?.Second)) { MoveKeyboard(); }
    }

    private void Say()
    {
        _text.UpdateLayout();   // it may have been collapsed until now, and a screen reader finds only what has a place
        LiveRegion.Announce(_text);
        if (IsVisible && LiveRegion.SomebodyListens) { _heard = _said?.News; }
    }

    private Window? _window;
    private bool _opening;
    private string? _heard;   // the news a screen reader has been told
    private bool _heldBack;   // news that came while another window was over this one

    /// <summary>
    /// A notice that came before the window did, as at a start in the tray, was said to nobody: it is said once the window is up, after the
    /// window's state.
    /// </summary>
    private void FollowWindow()
    {
        if (Window.GetWindow(this) is not { } window || ReferenceEquals(window, _window)) { return; }
        if (_window is not null) { _window.IsVisibleChanged -= WindowShown; }
        _window = window;
        window.IsVisibleChanged += WindowShown;
        if (window.IsVisible) { Open(window); }
    }

    private void WindowShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue) { Open((Window)sender); }
    }

    private void Open(Window window)
    {
        if (_opening) { return; }
        _opening = true;
        LiveRegion.WhenOpened(window, heard => _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
        {
            _opening = false;
            if (!heard || _said is null || _said.News == _heard || !IsVisible) { return; }
            if (ModalOwner.IsHeld(_window)) { _heldBack = true; }
            else { Say(); }
        }));
    }

    // the window's own memory of who has the keyboard, which holds while another window is used too
    private bool HasKeyboard() =>
        FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this)) is { } at
        && (ReferenceEquals(at, _first) || ReferenceEquals(at, _second));

    /// <summary>
    /// Gives the keyboard to what the notice asks for, or to the way out. While another window is used it waits for this one to be used
    /// again: giving an element the keyboard makes its window the active one, and so does <see cref="FocusManager.SetFocusedElement"/>
    /// while no window of the program has it.
    /// </summary>
    private void MoveKeyboard()
    {
        if (Window.GetWindow(this) is { IsActive: false } window)
        {
            window.Activated -= OnActivated;
            window.Activated += OnActivated;
            return;
        }
        Button? to = _said?.First is not null ? _first : _said?.Second is not null ? _second : null;
        if (to is null)
        {
            KeyboardLeft?.Invoke(this, EventArgs.Empty);
            return;
        }
        _ = to.Focus();
    }

    private void OnActivated(object? sender, EventArgs e)
    {
        if (sender is Window window) { window.Activated -= OnActivated; }
        if (HasKeyboard()) { MoveKeyboard(); }
    }

    /// <summary>The last two words stay together, so no word stands alone on a second line.</summary>
    private static string Kept(string text) =>
        text.LastIndexOf(' ') is > 0 and int at ? string.Concat(text.AsSpan(0, at), "\u00A0", text.AsSpan(at + 1)) : text;

    private static void Dress(Button button, NoticeLink? link)
    {
        button.Tag = link;
        button.Visibility = link is null ? Visibility.Collapsed : Visibility.Visible;
        if (link is null) { return; }
        button.SetResourceReference(StyleProperty, link.Outside ? "Brand.Style.Button.Link" : "Brand.Style.Button.Small");
        Design.LinkSign.SetKind(button, link.Outside ? Design.LinkSignKind.OpensOutside : Design.LinkSignKind.None);
        button.Content = link.Label;
        AutomationProperties.SetName(button, link.Name);
        AutomationProperties.SetHelpText(button, link.Help);
    }
}
