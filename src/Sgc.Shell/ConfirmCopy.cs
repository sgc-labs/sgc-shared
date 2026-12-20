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
/// The words of one confirmation, in the shape the design gives every one (<c>DESIGN_SYSTEM.md</c> section 5, "Question / progress"): the question, one line
/// that says what happens, "Learn more" for the rest, and two buttons that say what they do. Nothing a person must know before agreeing is behind Learn more
/// alone: who is disconnected, what is deleted and what else is saved is on the line, and what is behind it is the reason, the detail and what Windows asks.
/// The windows that ask hand a <see cref="ConfirmCopy"/> to the dialog (<see cref="ConfirmWindow"/>), so the words a test holds are the words on screen, button labels included;
/// nothing is recognised from a long sentence. The words themselves belong to the app that asks.
/// </summary>
/// <param name="Question">The question, in the one title.</param>
/// <param name="Line">What happens, in a sentence or two; empty for none.</param>
/// <param name="More">What is behind Learn more; empty for no Learn more.</param>
/// <param name="Yes">What the button that goes ahead says it does.</param>
/// <param name="No">What the button that changes nothing says.</param>
/// <param name="NoHelp">What a screen reader says the "no" button does, when that is not "Changes nothing." (a button that keeps something while the rest still goes ahead).</param>
/// <param name="Removes">True when going ahead removes or deletes something: the button that goes ahead is then the quiet-danger one, as a removal button is wherever
/// else it is offered (<c>DESIGN_SYSTEM.md</c> section 2, <c>DangerText</c>: removal buttons).</param>
/// <param name="GoesAheadIsMain">True for a question whose "yes" is the safe, expected action (an update, a put-back, a save): the action is then the one main button, rightmost,
/// with the keyboard, and the way out ("Not now", "Do not save") is the quiet button beside it that Esc presses (<c>DESIGN_SYSTEM.md</c> section 5, "Question / progress").
/// Never with <paramref name="Removes"/>: a removal is never the main button.</param>
/// <param name="AsksForPermission">True when going ahead always ends in Windows' permission prompt (a removal, an update or a save that needs rights): the button that goes ahead
/// then wears the UAC shield, as Windows' guideline asks (<see cref="UacShield"/>). Not for a question whose permission prompt comes only sometimes.</param>
public sealed record ConfirmCopy(string Question, string Line, string More, string Yes, string No, string? NoHelp = null, bool Removes = false, bool GoesAheadIsMain = false, bool AsksForPermission = false)
{
    /// <summary>What a screen reader is given as the window's description, and the question's name: the question and its line, so that what is being agreed to is heard before a button is pressed.</summary>
    public string Spoken => string.Join(" ", new[] { Question, Line }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
