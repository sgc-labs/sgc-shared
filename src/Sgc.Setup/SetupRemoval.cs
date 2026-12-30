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
namespace Sgc.Setup;

/// <summary>
/// Something the app made on this PC that its removal may take too: a box on the Remove page (DESIGN_SYSTEM.md section 10). The answer goes
/// to <see cref="SetupFacts.AfterRemoval"/> and to the bundle's variable, "1" or "0", which stays empty when nobody was asked.
/// </summary>
public sealed record SetupRemoval
{
    /// <summary>The tick box's words.</summary>
    public required string Label { get; init; }

    /// <summary>What goes with it, under the words while the box is ticked.</summary>
    public required string Line { get; init; }

    /// <summary>
    /// What the page says while the box is not ticked; null when the thing is not on this PC, and then nothing is asked. Read each time the
    /// page is shown, on the window's thread, so it answers at once. A look that fails shows no box.
    /// </summary>
    public required Func<string?> KeptLine { get; init; }

    /// <summary>How the box stands at first. Unticked for what a person made and would miss, such as their history.</summary>
    public bool Ticked { get; init; } = true;

    /// <summary>One more sentence at the end of Learn more while the box is ticked; empty for none.</summary>
    public string More { get; init; } = string.Empty;

    /// <summary>The step while the job runs with the box ticked, in the place of the app's own line; empty for that one.</summary>
    public string Working { get; init; } = string.Empty;

    /// <summary>The bundle's variable, declared there with an empty value; empty when the answer is not for the MSI.</summary>
    public string Variable { get; init; } = string.Empty;

    /// <summary>
    /// For a removal with an administrator's rights, which leaves the person's files alone and shows no box: the window that asks
    /// afterwards (<see cref="SecondSetup"/>). Null asks nothing.
    /// </summary>
    public SetupAfterwards? Afterwards { get; init; }

    internal void Check()
    {
        Afterwards?.Check();
        if (string.IsNullOrWhiteSpace(Label) || string.IsNullOrWhiteSpace(Line) || KeptLine is null || More is null || Working is null
            || Variable is null || Variable.Length > 0 && string.IsNullOrWhiteSpace(Variable))
        {
            throw new InvalidOperationException("SetupRemoval has a blank part.");
        }
    }
}

/// <summary>
/// The words of the window that asks about the person's own files after a removal. <see cref="SetupRemoval.KeptLine"/> says whether there
/// are any, and <see cref="SetupFacts.AfterRemoval"/> deletes them.
/// </summary>
public sealed record SetupAfterwards
{
    public required SetupPage Question { get; init; }

    /// <summary>Everything went.</summary>
    public required SetupPage Deleted { get; init; }

    /// <summary>Something could not be deleted.</summary>
    public required SetupPage SomeLeft { get; init; }

    /// <summary>The line of the removal's own last page when the question could not be asked.</summary>
    public required string NotAsked { get; init; }

    public string KeepButton { get; init; } = "Keep";

    public string DeleteButton { get; init; } = "Delete";

    internal void Check()
    {
        string[] needed =
            [Question.Headline, Question.Line, Deleted.Headline, SomeLeft.Headline, SomeLeft.Line, NotAsked, KeepButton, DeleteButton];
        if (needed.Any(string.IsNullOrWhiteSpace)) { throw new InvalidOperationException("SetupAfterwards has a blank part."); }
    }
}

/// <summary>
/// What a removal nobody was asked about could not do, found once it has ended well (<see cref="SetupFacts.LeftByRemoval"/>).
/// </summary>
/// <param name="ExitCode">What the setup ends with in the place of 0: one of Windows' error numbers.</param>
/// <param name="Said">One line for the setup's log.</param>
public sealed record SetupLeft(int ExitCode, string Said);
