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
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace Sgc.Shell.Design;

/// <summary>
/// A switch that acts as it is turned (<c>Brand.Style.Switch</c>). A stock check box turned by a screen reader changes its look and raises no
/// <see cref="System.Windows.Controls.Primitives.ButtonBase.Click"/>, so nothing would come of it; this one is clicked.
/// </summary>
public sealed class Switch : CheckBox
{
    /// <summary>Turns it as a click does; nothing while it cannot be used.</summary>
    public void Press()
    {
        if (IsEnabled) { OnClick(); }
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new SwitchPeer(this);

    private sealed class SwitchPeer(Switch owner) : CheckBoxAutomationPeer(owner), IToggleProvider
    {
        ToggleState IToggleProvider.ToggleState => owner.IsChecked == true ? ToggleState.On : ToggleState.Off;

        void IToggleProvider.Toggle()
        {
            if (!owner.IsEnabled) { throw new ElementNotEnabledException(); }
            owner.OnClick();
        }
    }
}
