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

/// <summary>The words of one question (DESIGN_SYSTEM.md, section 5). Nothing a person must know first is behind Learn more alone.</summary>
/// <param name="Line">What happens, in a sentence or two; empty for none.</param>
/// <param name="More">What is behind Learn more; empty for no Learn more.</param>
/// <param name="NoHelp">What a screen reader says the "no" button does, when that is not "Changes nothing."</param>
/// <param name="Removes">Going ahead removes or deletes something: its button is the quiet-danger one.</param>
/// <param name="GoesAheadIsMain">Going ahead is the safe, expected action: it is the main button, with the keyboard, and Esc presses the
/// way out. Never with <paramref name="Removes"/>.</param>
/// <param name="AsksForPermission">Going ahead always, not only sometimes, ends in Windows' permission prompt: its button wears the UAC
/// shield.</param>
/// <param name="EscapeGoesBack">Both buttons do something: Esc and Close press neither (<see cref="ConfirmWindow.Declined"/>).</param>
public sealed record ConfirmCopy(string Question, string Line, string More, string Yes, string No, string? NoHelp = null,
    bool Removes = false, bool GoesAheadIsMain = false, bool AsksForPermission = false, bool EscapeGoesBack = false)
{
    /// <summary>An address under the line, which a person can select and copy; empty for none.</summary>
    public string Address { get; init; } = string.Empty;

    /// <summary>For a screen reader: all of it is heard before a button is pressed.</summary>
    public string Spoken => string.Join(" ", new[] { Question, Line, Address }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
