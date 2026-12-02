// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Midway.Core;

/// <summary>
/// What an app's progress window shows while the elevated helper works: the current sentence and how far along it is. The bar counts
/// finished steps (a step announced is not yet finished), reaches full only when the helper says it is done, and never goes backwards.
/// </summary>
public sealed class ElevatedProgressModel
{
    /// <summary>What the window says when the helper has done everything. One rule for all the words in this window: a line that says what is happening now has no full stop; what a run came to is a sentence and has one.</summary>
    public const string DoneSentence = "Done.";

    /// <summary>The sentence to show: the current step (no full stop), or the final one (with).</summary>
    public string Say { get; private set; } = "Waiting for Windows' approval";

    /// <summary>How far along, from 0 to 1.</summary>
    public double Fraction { get; private set; }

    /// <summary>True once the run has ended, one way or the other.</summary>
    public bool Finished { get; private set; }

    /// <summary>True once the run ended with everything done.</summary>
    public bool Succeeded { get; private set; }

    /// <summary>A step was announced.</summary>
    public void Step(ElevatedProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (Finished) { return; }
        Say = progress.Say;
        Fraction = Math.Max(Fraction, (progress.Step - 1) / (double)progress.Of);
    }

    /// <summary>The run ended.</summary>
    public void End(ElevatedResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Finished = true;
        Succeeded = result.Done;
        if (result.Done)
        {
            Say = DoneSentence;
            Fraction = 1;
        }
        else
        {
            Say = result.Reason ?? ElevatedLauncher.NoAnswer;   // the bar stays where it stopped
        }
    }
}