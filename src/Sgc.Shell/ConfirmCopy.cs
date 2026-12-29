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
/// The words of one confirmation (<c>DESIGN_SYSTEM.md</c> section 5, "Question / progress"): the question, one line that says what happens,
/// "Learn more" for the rest, and two buttons that say what they do. Nothing a person must know before agreeing is behind Learn more alone.
/// The words belong to the app that asks.
/// </summary>
/// <param name="Question">The question, in the one title.</param>
/// <param name="Line">What happens, in a sentence or two; empty for none.</param>
/// <param name="More">What is behind Learn more; empty for no Learn more.</param>
/// <param name="Yes">What the button that goes ahead says it does.</param>
/// <param name="No">What the button that changes nothing says.</param>
/// <param name="NoHelp">What a screen reader says the "no" button does, when that is not "Changes nothing." (a button that keeps something
/// while the rest still goes ahead).</param>
/// <param name="Removes">True when going ahead removes or deletes something: its button is then the quiet-danger one.</param>
/// <param name="GoesAheadIsMain"> True for a question whose "yes" is the safe, expected action (an update, a put-back, a save): the action
/// is then the main button, with the keyboard, and Esc presses the way out. Never with <paramref name="Removes"/>. </param>
/// <param name="AsksForPermission"> True when going ahead always ends in Windows' permission prompt: its button then wears the UAC shield
/// (<see cref="UacShield"/>). Not for a question whose permission prompt comes only sometimes. </param>
/// <param name="EscapeGoesBack">True when both buttons do something: Esc and the title bar's Close then press neither and leave things as they
/// were (<see cref="ConfirmWindow.Declined"/> tells "no" from them).</param>
public sealed record ConfirmCopy(string Question, string Line, string More, string Yes, string No, string? NoHelp = null,
    bool Removes = false, bool GoesAheadIsMain = false, bool AsksForPermission = false, bool EscapeGoesBack = false)
{
    /// <summary>An address under the line, which a person can select and copy; empty for none.</summary>
    public string Address { get; init; } = string.Empty;

    /// <summary>
    /// The window's description and the question's name for a screen reader: the question, its line and its address, so that all are heard
    /// before a button is pressed.
    /// </summary>
    public string Spoken => string.Join(" ", new[] { Question, Line, Address }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
