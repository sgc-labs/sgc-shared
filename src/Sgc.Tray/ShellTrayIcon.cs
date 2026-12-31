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
using System.Windows.Input;
using System.Windows.Threading;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Tray;

/// <summary>The real icon.</summary>
public sealed class ShellTrayIcon : ITrayIcon
{
    private readonly TaskbarIcon _icon = new();
    private readonly ToolTip _card = new()   // the card alone: its edge and colours are its own
    {
        Style = null,
        OverridesDefaultStyle = true,
        HasDropShadow = false,
        Template = new ControlTemplate(typeof(ToolTip)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) },
    };
    private readonly string _name;
    private readonly Action<string, Exception> _logError;
    private readonly TrayKeys _keys;
    private readonly TrayIconKeeper _keeper;
    private readonly MenuLook _look;
    private Func<FrameworkElement?>? _makeCard;
    private ContextMenu? _last;
    private string _tip;
    private bool _noticed;
    private bool _gone;

    /// <summary>Makes the icon; <see cref="Show"/> puts it by the clock.</summary>
    /// <param name="appName">The app's name, which is the icon's name too.</param>
    /// <param name="logError">Writes what failed to the app's error log.</param>
    public ShellTrayIcon(string appName, Action<string, Exception> logError)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);
        ArgumentNullException.ThrowIfNull(logError);
        (_name, _tip, _logError) = (appName, appName, logError);
        _keeper = new TrayIconKeeper(Add, () => _icon.IsCreated, e => _logError("adding the icon by the clock", e));
        _icon.TrayIcon.MessageWindow.TaskbarCreated += (_, _) => TaskbarStarted();
        _keys = new TrayKeys(Click, () => _icon.TrayIcon.Id, _icon.ShowContextMenu, () => _icon.ContextMenu);
        _icon.TrayLeftMouseUp += (_, _) => _keys.Click();
        _icon.TrayKeyboardKeySelect += (_, _) => _keys.Select();
        _icon.TrayKeyboardContextMenu += (_, _) => _keys.Menu();
        _icon.TrayBalloonTipClicked += (_, _) => _keys.Notice(() => Try("a click on the notification", () => NotificationClicked?.Invoke()));
        _icon.TrayToolTip = _card;
        _icon.TrayIcon.UpdateToolTip(_name);   // or the package calls it "ToolTip" when a new taskbar comes before the first add
        // the package shows no card over a menu it takes for open; the pointer moves on the icon before it rests there
        _icon.TrayMouseMove += (_, _) =>
        {
            if (_icon.ContextMenu is { IsOpen: true } && !IsMenuOpen) { _icon.ContextMenu = null; }
        };
        _icon.PreviewTrayToolTipOpen += (_, e) =>
        {
            e.Handled = IsMenuOpen || !FillCard();
            if (!e.Handled) { TrayCardPlace.ClearOf(_icon.TrayIcon.Id, _card); }
        };
        _icon.PreviewTrayContextMenuOpen += (_, e) =>
        {
            e.Handled = !_keys.MenuOpens();
            if (e.Handled) { return; }
            HideCard();
            // off the menu (Microsoft Learn, NOTIFYICONDATA)
            if (_noticed && EmptyTakesNoticesOff) { _noticed = !Send(string.Empty, string.Empty, sound: false); }
            ContextMenu? menu = _last;   // when none can be made: it still has the way to close the app
            bool made = Try("making the menu", () => menu = MakeMenu?.Invoke());
            e.Handled = Gone || (!made && menu is null);   // making it can close the app
            if (e.Handled) { return; }
            (_icon.ContextMenu, _last) = (menu, menu);
            if (menu is null) { return; }
            menu.PreviewKeyDown -= MenuKey;   // it can be the last one again
            menu.PreviewKeyDown += MenuKey;
        };
        // otherwise a notice goes with the icon; not before the menu is up, as the icon can have the keyboard
        _icon.TrayContextMenuOpen += (_, _) =>
        {
            if (_noticed) { AddAgain(); }
        };
        _look = new MenuLook(() => IsMenuOpen ? _icon.ContextMenu : null);
    }

    /// <inheritdoc/>
    public event Action? Clicked;

    /// <inheritdoc/>
    public event Action? NotificationClicked;

    /// <inheritdoc/>
    public event Action? Missing
    {
        add => _keeper.Missing += value;
        remove => _keeper.Missing -= value;
    }

    /// <inheritdoc/>
    public Func<ContextMenu>? MakeMenu { get; set; }

    /// <inheritdoc/>
    public Func<FrameworkElement?>? MakeCard
    {
        get => _makeCard;
        set
        {
            _makeCard = value;
            bool plain = value is null;
            if (Gone || _icon.TrayIcon.UseStandardTooltip == plain) { return; }
            _icon.TrayIcon.UseStandardTooltip = plain;   // both would lie over each other
            if (IsThere) { AddAgain(); }
        }
    }

    /// <inheritdoc/>
    public bool IsThere => _keeper.IsThere;

    /// <inheritdoc/>
    /// <remarks>A menu can go and leave IsOpen true.</remarks>
    public bool IsMenuOpen => _icon.ContextMenu is { IsOpen: true } menu && PresentationSource.FromVisual(menu) is not null;

    /// <summary>The package's icon, for the tests to raise its events on.</summary>
    internal TaskbarIcon Taskbar => _icon;

    /// <summary>What puts the icon back, for the tests to give a clock.</summary>
    internal TrayIconKeeper Keeper => _keeper;

    /// <summary>What makes one press one click, for the tests to give a clock.</summary>
    internal TrayKeys Keys => _keys;

    /// <summary>Adds the icon; a test looks at it first.</summary>
    internal Action<TaskbarIcon> AddToTray { get; set; } = static icon => icon.ForceCreate(enablesEfficiencyMode: false);

    /// <summary>Windows 11 names the icon by its tip when it is added or moved, and never again: a state would grow old there.</summary>
    internal bool TipIsTheNameAlone { get; init; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>Windows 10 can keep a notice after an empty one (seen in the test machines).</summary>
    internal bool EmptyTakesNoticesOff { get; init; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    // the package takes its icon away by itself when the application ends
    private bool Gone => _gone || _icon.IsDisposed;

    /// <inheritdoc/>
    public void Show()
    {
        if (Gone) { return; }
        MessageWindow messages = _icon.TrayIcon.MessageWindow;
        if (!messages.IsCreated) { messages.Create(); }   // it hears of a new taskbar, also before the first add
        _keeper.Put();
    }

    /// <inheritdoc/>
    public void SetToolTip(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _tip = TipIsTheNameAlone ? _name : text;
        if (!IsThere) { return; }   // the add gives it the words it has by then
        try { _icon.ToolTipText = _tip; }
        catch (InvalidOperationException) { AddAgain(); }
    }

    /// <inheritdoc/>
    public void SetIcon(System.Drawing.Icon icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        if (Gone) { return; }
        System.Drawing.Icon? before = _icon.Icon;
        _icon.Icon = (System.Drawing.Icon)icon.Clone();
        if (IsThere && _icon.TrayIcon.Icon != _icon.Icon.Handle) { AddAgain(); }   // Windows did not take it, and the package says nothing
        before?.Dispose();
    }

    /// <inheritdoc/>
    public void RefreshCard()
    {
        if (_card.IsOpen && !FillCard()) { HideCard(); }
    }

    /// <inheritdoc/>
    public bool Notify(string text, string title = "", bool sound = true)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(title);
        if (!IsThere) { return false; }
        if (text.Length == 0 && !EmptyTakesNoticesOff)
        {
            if (_noticed) { AddAgain(); }   // it goes with the icon
            return IsThere;
        }
        if (!Send(text, title, sound))
        {
            AddAgain();
            return false;
        }
        _noticed = text.Length > 0;
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_gone) { return; }
        _gone = true;
        (Clicked, NotificationClicked, MakeMenu, _makeCard) = (null, null, null, null);   // one of them can be what closes the app
        HideCard();
        if (IsMenuOpen) { _icon.ContextMenu.IsOpen = false; }
        _look.Dispose();
        _keeper.Dispose();
        System.Drawing.Icon? last = _icon.Icon;
        _icon.Dispose();
        last?.Dispose();
    }

    // the package has added the icon by itself, with its words, or failed and said nothing
    internal void TaskbarStarted()
    {
        HideCard();
        AddAgain();
    }

    // Windows 11 leaves it open after a click, and no Windows takes it away with a taskbar that is gone
    private void HideCard() => _card.IsOpen = false;

    private bool FillCard()
    {
        FrameworkElement? card = null;
        if (!Try("making the card", () => card = MakeCard?.Invoke()) || card is null || Gone) { return false; }
        _card.Content = card;
        return true;
    }

    private void AddAgain()
    {
        _noticed = false;
        _ = _icon.TrayIcon.TryRemove();
        _keeper.Put();
    }

    private void Add()
    {
        _ = _icon.TrayIcon.TryRemove();      // the package adds nothing while it has the icon in a taskbar that is gone
        _icon.TrayIcon.UpdateToolTip(_name);
        _ = _icon.UpdateIcon(_icon.Icon);    // it can still hold a picture that was disposed of
        AddToTray(_icon);
        _icon.ToolTipText = _tip;
        _icon.TrayIcon.UpdateToolTip(_tip);  // the property does not send the same words twice
    }

    private void Click()
    {
        HideCard();
        _ = Try("a click on the icon", () => Clicked?.Invoke());
    }

    private bool Send(string text, string title, bool sound)
    {
        try { _icon.ShowNotification(title, text, NotificationIcon.None, sound: sound, respectQuietTime: true); }
        catch (InvalidOperationException e)
        {
            _logError("showing a notification", e);
            return false;
        }
        return true;
    }

    // Esc gives the keyboard back to the icons (Microsoft Learn, NIM_SETFOCUS); in a submenu it closes only that, so the menu is asked after
    private void MenuKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) { return; }
        ContextMenu menu = (ContextMenu)sender;
        _ = menu.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (menu.IsOpen || !IsThere) { return; }
            try { _icon.TrayIcon.SetFocus(); }
            catch (InvalidOperationException e) { _logError("giving the keyboard back to the icons", e); }
        });
    }

    // these run inside the package's window procedure, where the application's own handler does not see an error
    private bool Try(string what, Action act)
    {
        try { act(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _logError(what, e);
            return false;
        }
        return true;
    }
}
