// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core;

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

    /// <summary>The most words the window shows of why a run did not finish. A longer reason sits behind a closed "Learn more" (see <see cref="Detail"/>): the window's word budget (docs/design/puddle-jumper-design.md, section 10) holds with the headline, this and a button or two.</summary>
    public const int MostWordsOnShow = 11;

    /// <summary>What the window shows as the sentence: <see cref="Say"/> itself, or, for a reason too long for that, one short line that is true of every such reason.</summary>
    public string OnShow { get; private set; } = "Waiting for Windows' approval";

    /// <summary>The whole reason, when it is too long to be on show and <see cref="OnShow"/> is the short line instead; otherwise null.</summary>
    public string? Detail { get; private set; }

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
        OnShow = progress.Say;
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
            OnShow = DoneSentence;
            Fraction = 1;
        }
        else
        {
            Say = result.Reason ?? ElevatedLauncher.NoAnswer;   // the bar stays where it stopped
            if (Words(Say) <= MostWordsOnShow)
            {
                OnShow = Say;
                return;
            }
            // What matters most, and is true of every reason: whether the PC was left as it was. The reason itself, and what to do, are one click away.
            OnShow = result.Undone ? NothingChangedLine : PartDoneLine;
            Detail = Say;
        }
    }

    /// <summary>The short line for a long reason when every step taken was put back.</summary>
    public const string NothingChangedLine = "Nothing was changed.";

    /// <summary>The short line for a long reason when not every step taken was put back, or when it is not known how far the run got.</summary>
    public const string PartDoneLine = "It may be only part done.";

    /// <summary>How many words a sentence has.</summary>
    /// <param name="text">The sentence.</param>
    public static int Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
    }
}