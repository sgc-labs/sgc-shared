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
namespace Sgc.Shell;

/// <summary>
/// A theme on trial in every open window, while the window that offers the choice is open. Disposed, it puts back the theme from before, or
/// the last one kept. The app itself saves the choice.
/// </summary>
public sealed class ThemeTrial : IDisposable
{
    private ThemeChoice _kept = AppLook.Theme;
    private bool _over;

    /// <summary>Shows a theme at once.</summary>
    /// <param name="choice">The theme.</param>
    public void Show(ThemeChoice choice)
    {
        if (!_over) { AppLook.UseTheme(choice); }
    }

    /// <summary>A choice was saved: it is the one that stays, whatever is on trial.</summary>
    /// <param name="choice">The theme as saved.</param>
    public void Keep(ThemeChoice choice) => _kept = choice;

    /// <inheritdoc />
    public void Dispose()
    {
        _over = true;
        AppLook.UseTheme(_kept);
    }
}
