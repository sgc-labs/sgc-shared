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
using System.Windows.Data;
using System.Windows.Input;

namespace Sgc.Shell;

/// <summary>
/// The look of a window's one action button, by what the action does (DESIGN_SYSTEM.md, section 5). Call
/// <see cref="Dress(Button, bool, bool, bool)"/> each time the action or the window's other button changes, so there are never two main
/// buttons.
/// </summary>
public static class ActionButton
{
    public const string MainStyleKey = "Brand.Style.Button.Primary";

    /// <summary>For a removal, which is never the filled main button.</summary>
    public const string RemovalStyleKey = "Brand.Style.Button.QuietDanger";

    /// <summary>For an action that gives way to another main button in the same window.</summary>
    public const string GivesWayStyleKey = "Brand.Style.Button.Secondary";

    public static string StyleKey(bool removes) => StyleKey(removes, givesWay: false);

    /// <summary>A removal keeps its look whether or not it gives way.</summary>
    public static string StyleKey(bool removes, bool givesWay) => removes ? RemovalStyleKey : givesWay ? GivesWayStyleKey : MainStyleKey;

    /// <param name="button">The footer action's button.</param>
    /// <param name="removes">The action removes or deletes something.</param>
    /// <param name="givesWay">The window shows another button as the main one.</param>
    /// <param name="asksForPermission">Pressing it always makes Windows ask for permission straight away (<see cref="Shield"/>).</param>
    public static void Dress(Button button, bool removes, bool givesWay = false, bool asksForPermission = false)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.SetResourceReference(FrameworkElement.StyleProperty, StyleKey(removes, givesWay));
        Shield(button, asksForPermission);
    }

    /// <summary>For a button outside the footer, such as an update's. While it leads, the footer action gives way.</summary>
    public static void Lead(Button button, bool leads)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.SetResourceReference(FrameworkElement.StyleProperty, leads ? MainStyleKey : GivesWayStyleKey);
    }

    /// <summary>
    /// Puts the UAC shield before the label, or takes it off (DESIGN_SYSTEM.md, section 6). Only for an action that always ends in Windows'
    /// permission prompt: the shield promises it. Where Windows gives no shield the button is left as it is.
    /// </summary>
    public static void Shield(Button button, bool asksForPermission)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.ContentTemplate = asksForPermission ? UacShield.CreateLabelTemplate() : null;
    }

    /// <summary>
    /// Gives a question's action Alt and its label's first letter. The letter alone does nothing: going ahead is never one stray key.
    /// </summary>
    internal static void WithAccessKey(Button button, bool asksForPermission)
    {
        button.ContentTemplate = (asksForPermission ? UacShield.CreateLabelTemplate(accessKey: true) : null)
            ?? new DataTemplate { VisualTree = CreateAccessKeyLabel() };
        AccessKeyManager.AddAccessKeyPressedHandler(button, (_, e) =>
        {
            // WPF takes the letter alone as well when no text box has the keyboard. Enter for the main button comes the same way, and so
            // does the question which letter a button has (no key), which is how a screen reader is told it: both are left alone
            if (e.Key is { } key && key != EnterKey && !AltIsHeld()) { e.Target = null; }
        });
    }

    /// <summary>WPF gives this as the access key for Enter, and registers every <see cref="Button.IsDefault"/> button for it.</summary>
    internal static readonly string EnterKey = ((char)13).ToString();

    internal static FrameworkElementFactory CreateAccessKeyLabel()
    {
        FrameworkElementFactory label = new(typeof(AccessText));
        label.SetBinding(AccessText.TextProperty, new Binding { StringFormat = "_{0}" });
        return label;
    }

    /// <summary>A test's own answer.</summary>
    [field: ThreadStatic]
    internal static Func<bool>? AltHeldForTest { get; set; }

    private static bool AltIsHeld() => AltHeldForTest?.Invoke() ?? (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
}
