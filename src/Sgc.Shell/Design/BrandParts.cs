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
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;

namespace Sgc.Shell.Design;

/// <summary>
/// The styles of the small windows' parts, from <c>BrandParts.xaml</c> or a file of their own. A part sets its own when it is made, so it looks the same wherever it stands; the colours and
/// sizes inside are looked up in the window it stands in.
/// </summary>
internal static class BrandParts
{
    [ThreadStatic]
    private static Dictionary<string, ResourceDictionary>? t_files;

    /// <summary>Set on an element whose window is waited for (<see cref="Give"/>), so it is waited for once.</summary>
    private static readonly DependencyProperty WaitsProperty = DependencyProperty.RegisterAttached("Waits", typeof(bool), typeof(BrandParts), new PropertyMetadata(false));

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
            if (link.IsFocused && kept is not null) { Give(link, () => Array.Find(links, l => l.Link != link && l.Link.Visibility == Visibility.Visible).Link); }
            else if (link.IsFocused) { PassOn(link); }
            link.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// Gives the keyboard of something that goes to what stays, in a window that is not brought forward by it. By way of the scope, WPF leaves the keyboard where it is while another
    /// window of the program has it; while none has it, WPF would make this window the active one, so that waits until the person comes back to it.
    /// </summary>
    /// <param name="gone">What has the window's keyboard.</param>
    /// <param name="stays">What is to have it, asked for when it is given; null when there is none.</param>
    internal static void Give(UIElement gone, Func<UIElement?> stays)
    {
        if ((bool)gone.GetValue(WaitsProperty)) { return; }
        if (Keyboard.FocusedElement is null && Window.GetWindow(gone) is { IsActive: false } window)
        {
            gone.SetValue(WaitsProperty, true);
            window.Activated += Back;
            return;
        }
        if (stays() is { } to) { FocusManager.SetFocusedElement(FocusManager.GetFocusScope(gone), to); }

        void Back(object? sender, EventArgs e)
        {
            ((Window)sender!).Activated -= Back;
            gone.ClearValue(WaitsProperty);
            if (gone.IsFocused && gone.Visibility != Visibility.Visible) { Give(gone, stays); }
        }
    }

    /// <summary>
    /// A key held down presses once: what it pressed may go, or open or close a window, and what has the keyboard next must not be pressed by it too. That is every key that
    /// presses a button (Enter, Space, Esc, and Alt with a letter) and, in a menu, a letter alone. Typing in a text box goes on.
    /// </summary>
    internal static void PressOnce(UIElement part) => part.PreviewKeyDown += static (_, e) => e.Handled |= Presses(e) && StillHeld(e);

    private static bool Presses(KeyEventArgs e) => e.Key switch
    {
        Key.Enter => e.OriginalSource is not TextBoxBase { AcceptsReturn: true, IsReadOnly: false },
        Key.Space => e.OriginalSource is not (TextBoxBase or PasswordBox),
        Key.Escape => true,
        Key.System => e.SystemKey is Key.Enter or (>= Key.A and <= Key.Z),
        >= Key.A and <= Key.Z => e.OriginalSource is MenuBase or MenuItem,
        _ => false,
    };

    /// <summary>
    /// Whether a key was down already. WPF's <see cref="KeyEventArgs.IsRepeat"/> says so whenever it saw no release, also when the key was let go in another program's window (one that
    /// the key opened), and the next press would be lost. Windows knows: it is bit 30 of the message (WM_KEYDOWN, WM_SYSKEYDOWN). A key with no message of its own has WPF's word only.
    /// </summary>
    internal static bool StillHeld(KeyEventArgs e)
    {
        MSG message = ComponentDispatcher.CurrentKeyboardMessage;
        bool itsOwn = message.message is 0x0100 or 0x0104 && message.wParam.ToInt64() == KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key);
        return itsOwn ? (message.lParam.ToInt64() & (1L << 30)) != 0 : e.IsRepeat;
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
