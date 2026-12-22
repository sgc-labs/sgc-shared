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
/// The look of a window's one action button, which changes with what the action does (<c>DESIGN_SYSTEM.md</c> section 5: one main button per window, and removal is never
/// the main button). An action that removes something wears the quiet-danger look, as a removal does wherever else it is offered (a question's "yes", setup's Remove,
/// Settings' removal buttons). An action that gives way, because the window shows a button the state asks for more (as in a window of an older copy), is the secondary button,
/// and that other button wears the main look. Every other action is the main, blue button. An app dresses its footer action with <see cref="Dress(Button, bool, bool, bool)"/>
/// each time the action or the other button changes, so a removal can never be given the filled style by a forgotten case, and the window never shows two.
/// </summary>
public static class ActionButton
{
    /// <summary>The style key of the main button, for an action that is the expected choice.</summary>
    public const string MainStyleKey = "Brand.Style.Button.Primary";

    /// <summary>The style key of a removal action: the quiet-danger button, never the filled main one.</summary>
    public const string RemovalStyleKey = "Brand.Style.Button.QuietDanger";

    /// <summary>The style key of an action that gives way to another main button in the same window: the secondary button.</summary>
    public const string GivesWayStyleKey = "Brand.Style.Button.Secondary";

    /// <summary>The style key an action wears.</summary>
    /// <param name="removes">True when the action removes or deletes something.</param>
    public static string StyleKey(bool removes) => StyleKey(removes, givesWay: false);

    /// <summary>The style key an action wears. A removal keeps the quiet-danger look whether or not it gives way.</summary>
    /// <param name="removes">True when the action removes or deletes something.</param>
    /// <param name="givesWay">True while the window shows another button as the main one.</param>
    public static string StyleKey(bool removes, bool givesWay) => removes ? RemovalStyleKey : givesWay ? GivesWayStyleKey : MainStyleKey;

    /// <summary>Gives a button the look of the action it now does (a resource reference, so it follows the theme).</summary>
    /// <param name="button">The footer action's button.</param>
    /// <param name="removes">True when the action removes or deletes something.</param>
    /// <param name="givesWay">True while the window shows another button as the main one.</param>
    /// <param name="asksForPermission">True when pressing the button always makes Windows ask for permission straight away (<see cref="Shield"/>).</param>
    public static void Dress(Button button, bool removes, bool givesWay = false, bool asksForPermission = false)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.SetResourceReference(FrameworkElement.StyleProperty, StyleKey(removes, givesWay));
        Shield(button, asksForPermission);
    }

    /// <summary>Gives the button the state asks for most the main look, or the secondary look while it is not that (a resource reference, so it follows the theme).</summary>
    /// <param name="button">A button outside the footer that can be the window's main one, such as an update's.</param>
    /// <param name="leads">True while it is the window's main button; the footer action is then dressed as giving way.</param>
    public static void Lead(Button button, bool leads)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.SetResourceReference(FrameworkElement.StyleProperty, leads ? MainStyleKey : GivesWayStyleKey);
    }

    /// <summary>
    /// Puts the UAC shield before the button's label, or takes it off (<c>DESIGN_SYSTEM.md</c> section 5, "Buttons that ask Windows for permission"). Only for an action that
    /// always ends in Windows' permission prompt, never one that asks only sometimes: the shield promises the prompt. The label stays the button's content and its spoken name.
    /// Where Windows gives no shield the button is left as it is.
    /// </summary>
    /// <param name="button">The button.</param>
    /// <param name="asksForPermission">True to wear the shield, false to take it off.</param>
    public static void Shield(Button button, bool asksForPermission)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.ContentTemplate = asksForPermission ? UacShield.CreateLabelTemplate() : null;
    }

    /// <summary>
    /// Gives a question's action its access key: Alt and its label's first letter, underlined while Alt is held (<c>DESIGN_SYSTEM.md</c> section 12). The label stays the
    /// button's content and its spoken name. The letter alone does nothing: going ahead is never one stray key.
    /// </summary>
    /// <param name="button">The button that goes ahead.</param>
    /// <param name="asksForPermission">True when it also wears the UAC shield (<see cref="Shield"/>).</param>
    internal static void WithAccessKey(Button button, bool asksForPermission)
    {
        button.ContentTemplate = (asksForPermission ? UacShield.CreateLabelTemplate(accessKey: true) : null) ?? new DataTemplate { VisualTree = CreateAccessKeyLabel() };
        AccessKeyManager.AddAccessKeyPressedHandler(button, (_, e) =>
        {
            // WPF takes the letter alone as well when no text box has the keyboard. Enter for the main button comes the same way, and so does the question which letter a
            // button has (no key), which is how a screen reader is told it: both are left alone
            if (e.Key is { } key && key != EnterKey && !AltIsHeld()) { e.Target = null; }
        });
    }

    /// <summary>What WPF gives as the access key when Enter is pressed: every button that <see cref="Button.IsDefault"/> is registered for it.</summary>
    internal static readonly string EnterKey = ((char)13).ToString();

    /// <summary>A label with its first letter as its access key, for a template.</summary>
    internal static FrameworkElementFactory CreateAccessKeyLabel()
    {
        FrameworkElementFactory label = new(typeof(AccessText));
        label.SetBinding(AccessText.TextProperty, new Binding { StringFormat = "_{0}" });
        return label;
    }

    /// <summary>Whether Alt is held now; a test sets its own.</summary>
    [field: ThreadStatic]
    internal static Func<bool>? AltHeldForTest { get; set; }

    private static bool AltIsHeld() => AltHeldForTest?.Invoke() ?? (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
}
