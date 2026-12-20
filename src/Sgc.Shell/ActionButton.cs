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

namespace Sgc.Shell;

/// <summary>
/// The look of a window's one action button, which changes with what the action does (<c>DESIGN_SYSTEM.md</c> section 5: one main button per window, and removal is never
/// the main button). An action that removes something wears the quiet-danger look, as a removal does wherever else it is offered (a question's "yes", setup's Remove,
/// Settings' removal buttons); every other action is the main, blue button. An app dresses its footer action with <see cref="Dress"/> each time the action changes,
/// so a removal can never be given the filled style by a forgotten case.
/// </summary>
public static class ActionButton
{
    /// <summary>The style key of the main button, for an action that is the expected choice.</summary>
    public const string MainStyleKey = "Brand.Style.Button.Primary";

    /// <summary>The style key of a removal action: the quiet-danger button, never the filled main one.</summary>
    public const string RemovalStyleKey = "Brand.Style.Button.QuietDanger";

    /// <summary>The style key an action wears.</summary>
    /// <param name="removes">True when the action removes or deletes something.</param>
    public static string StyleKey(bool removes) => removes ? RemovalStyleKey : MainStyleKey;

    /// <summary>Gives a button the look of the action it now does (a resource reference, so it follows the theme).</summary>
    /// <param name="button">The footer action's button.</param>
    /// <param name="removes">True when the action removes or deletes something.</param>
    /// <param name="asksForPermission">True when pressing the button always makes Windows ask for permission straight away (<see cref="Shield"/>).</param>
    public static void Dress(Button button, bool removes, bool asksForPermission = false)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.SetResourceReference(FrameworkElement.StyleProperty, StyleKey(removes));
        Shield(button, asksForPermission);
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
}
