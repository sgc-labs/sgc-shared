// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests.Design;

/// <summary>A window with a <see cref="ChoiceButton"/> on it, and the keys and the mouse for its menu.</summary>
internal static class ChoiceButtons
{
    internal const string Long = "Intel(R) Wi-Fi 6E AX211 160MHz network_adapter #2";
    internal static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    internal static readonly double[] Scales = [1.0, 1.5];
    internal static readonly string[] Units = ["Automatic", "Mbps", "MB/s"], Corners = ["Top left", "Top right"];

    /// <summary>A button for a unit, which says what was chosen last.</summary>
    internal static ChoiceButton Unit(string chosen = "Mbps")
    {
        ChoiceButton button = new() { Label = "Unit", Words = chosen };
        button.Choices = () => [.. Units.Select(unit => new Choice(unit, unit == button.Words, () => button.Words = unit))];
        return button;
    }

    internal static Window Open(FrameworkElement content, BrandMode mode = BrandMode.Light, Point? at = null, bool mouse = true)
    {
        Border page = new() { Child = content, Padding = new Thickness(24) };
        page.SetResourceReference(Border.BackgroundProperty, "Brand.Card");
        Window window = new()
        {
            Content = page,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };
        BrandTheme.Use(window, mode);
        if (mouse && content is ChoiceButton button) { LetItsMenuHoldTheMouse(button); }
        if (at is { } place)
        {
            (window.WindowStartupLocation, window.Left, window.Top, window.ShowActivated) = (WindowStartupLocation.Manual,
                place.X, place.Y, false);
            window.Show();
        }
        else { Looks.ShowOutOfSight(window); }
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, on: true); }
        Looks.Settle(window);
        return window;
    }

    /// <summary>
    /// WPF gives the keyboard to an open menu, and takes it back, only when the menu could take the mouse. For a window the mouse was never
    /// over it asks Windows for the pointer first (HwndMouseInputProvider.CaptureMouse), and Windows gives it only on the desktop in use
    /// (GetCursorPos), never on the hidden one. So the menu's window is told that the mouse was over it.
    /// </summary>
    internal static void LetItsMenuHoldTheMouse(ChoiceButton button) => PresentationSource.AddSourceChangedHandler(MenuOf(button), (_, e) =>
    {
        if (e.NewSource is { } source) { SayItHasTheMouse(source, true); }
    });

    internal static void SayItHasTheMouse(PresentationSource source, bool has)
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        object? mouse = typeof(PresentationSource).GetMethod("GetInputProvider", Hidden)?.Invoke(source, [typeof(MouseDevice)]);
        FieldInfo active = mouse?.GetType().GetField("_active", Hidden)
            ?? throw new InvalidOperationException("The mouse's part of a window is not as it was in this version of WPF");
        active.SetValue(mouse, has);
    }

    internal static ContextMenu MenuOf(ChoiceButton button) => button.ContextMenu!;

    internal static List<MenuItem> Rows(ChoiceButton button) => [.. MenuOf(button).Items.Cast<MenuItem>()];

    internal static void Mark(KeyEventArgs args, string method, params object[] with)
    {
        MethodInfo mark = typeof(KeyEventArgs).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException(method + " is not in this version of WPF");
        _ = mark.Invoke(args, with);
    }

    /// <summary>Presses and lets go of a key on what has the keyboard; with Alt it arrives as Windows sends it, as a system key.</summary>
    internal static void Press(IInputElement on, Key key, bool alt = false)
    {
        PresentationSource source = PresentationSource.FromDependencyObject((DependencyObject)on)!;
        foreach ((RoutedEvent tunnel,
            RoutedEvent bubble) in new[] { (Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent),
                (Keyboard.PreviewKeyUpEvent, Keyboard.KeyUpEvent) })
        {
            KeyEventArgs args = new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = tunnel };
            if (alt)
            {
                Mark(args, "MarkSystem");
                Assert.Equal((Key.System, key), (args.Key, args.SystemKey));
            }
            on.RaiseEvent(args);
            if (args.Handled) { continue; }
            args.RoutedEvent = bubble;
            on.RaiseEvent(args);
        }
    }

    internal static IExpandCollapseProvider Opener(ChoiceButton button) =>
        (IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.ExpandCollapse);
}
