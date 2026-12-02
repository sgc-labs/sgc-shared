// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Midway.Core;

/// <summary>
/// What an app's progress window shows while the elevated helper works: the current sentence and how far along it is. The bar counts
/// finished steps (a step announced is not yet finished), reaches full only when the helper says it is done, and never goes backwards.
/// </summary>
public sealed class ElevatedProgressModel
{
    /// <summary>The sentence to show: the current step, or the final one.</summary>
    public string Say { get; private set; } = "Waiting for Windows' approval";

    /// <summary>How far along, from 0 to 1.</summary>
    public double Fraction { get; private set; }

    /// <summary>True once the run has ended, one way or the other.</summary>
    public bool Finished { get; private set; }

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
        if (result.Done)
        {
            Say = "Done";
            Fraction = 1;
        }
        else
        {
            Say = result.Reason ?? ElevatedLauncher.NoAnswer;   // the bar stays where it stopped
        }
    }
}