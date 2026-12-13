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

    /// <summary>
    /// The most words the window shows of why a run did not finish. A longer reason sits behind a closed "Learn more" (see <see cref="Detail"/>) and a short line is on show in
    /// its place (see <see cref="OnShow"/>): the window's word budget (docs/design/puddle-jumper-design.md, section 10) holds with the headline, this and a button or two.
    /// Thirteen, so that "It could not be finished. Press the same button again to finish it." and "Windows' permission step did not finish, so nothing was changed. Try again." are on show whole (sgc-labs/PuddleJumper#17).
    /// </summary>
    public const int MostWordsOnShow = 13;

    /// <summary>
    /// What the window shows as the sentence: <see cref="Say"/> itself, or, for a reason too long for that, a short line of at most <see cref="MostWordsOnShow"/> words that says
    /// whether anything was changed and what to do next (sgc-labs/PuddleJumper#17): the refusal's own short line, or the consequence and the reason's next step. A reason the model does not know gets
    /// the consequence alone, which is true of every reason.
    /// </summary>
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
            // Another program answering Windows' permission step is not an ordinary refusal, and is never made to look like one: it is shown whole, however long (sgc-labs/PuddleJumper#17).
            if (Words(Say) <= MostWordsOnShow || Say == ElevatedLauncher.NotTheHelper)
            {
                OnShow = Say;
                return;
            }
            // What matters most: whether the PC was left as it was, then what to do next. The reason itself is one click away.
            OnShow = ShortLine(result, Say) ?? (result.Undone ? NothingChangedLine : PartDoneLine);
            Detail = Say;
        }
    }

    /// <summary>
    /// The short line for a long reason the model knows: a refusal's own (<see cref="ElevatedReasons.OnShow"/>), and for the runner's and the launcher's sentences the consequence
    /// and the next step they give. "If it happens again, save a record for troubleshooting from About" is advice for later and stays behind Learn more; "Try again" is on show.
    /// Null for a reason it does not know.
    /// </summary>
    private static string? ShortLine(ElevatedResult result, string reason)
    {
        if (result.Why != ElevatedWhy.None) { return result.Undone && ElevatedReasons.OnShow(result.Why) is { Length: > 0 } line ? line : null; }   // a refusal's line says nothing was changed: only when that is so
        string consequence = result.Undone ? NothingChangedLine : PartDoneLine;
        if (reason.EndsWith(" Try again; " + ElevatedRunner.TroubleshootingAdvice, StringComparison.Ordinal)) { return consequence + " Try again."; }
        return reason switch
        {
            ElevatedLauncher.LostTouch => consequence + $" Check {AppIdentity.Name}, then try again.",
            ElevatedLauncher.NeedsAdministrator => consequence + " Sign in to an administrator account, then try again.",
            ElevatedLauncher.AdministratorProtection => consequence + " This change cannot be made with Windows' Administrator protection on.",
            ElevatedLauncher.NotProtected => consequence + " Install the app with its installer first.",
            ElevatedLauncher.NotProtectedButInstalled => consequence + " Open the installed copy instead.",
            ElevatedLauncher.UnsupportedAccount => consequence + " Sign in to a local or Microsoft account.",
            ElevatedLauncher.RefusedAfterApproval => consequence + " The app could not make this change.",
            ElevatedLauncher.DidNotStart => consequence + " Try again.",
            _ => null,
        };
    }

    /// <summary>The short line for a long reason when every step taken was put back.</summary>
    public const string NothingChangedLine = "Nothing was changed.";

    /// <summary>The short line for a long reason when not every step taken was put back, or when it is not known how far the run got.</summary>
    public const string PartDoneLine = "It may be only part done.";

    /// <summary>
    /// The one short line for a run that did not finish, wherever it is said (the progress window, the main window's line, Settings' strip): the line the progress window shows for it
    /// (<see cref="OnShow"/>), or, when a place has room for fewer words than that (<paramref name="mostWords"/>), what is true of the PC alone (<see cref="NothingChangedLine"/> or
    /// <see cref="PartDoneLine"/>). A reason that is nothing but spaces is no reason: the line is then what is true of the PC.
    /// </summary>
    /// <param name="result">What the run came to.</param>
    /// <param name="mostWords">The most words the place has room for (<see cref="MostWordsOnShow"/> when it is the progress window's own room).</param>
    public static string FailureLine(ElevatedResult result, int mostWords = MostWordsOnShow)
    {
        ArgumentNullException.ThrowIfNull(result);
        string consequence = result.Undone ? NothingChangedLine : PartDoneLine;
        if (result.Done || string.IsNullOrWhiteSpace(result.Reason)) { return result.Done ? DoneSentence : consequence; }
        ElevatedProgressModel model = new();
        model.End(result with { Reason = result.Reason.Trim() });
        // the progress window's own line is never cut (another program answering Windows' permission step is shown whole, sgc-labs/PuddleJumper#17); a place with less room than that gets what is true of the PC
        return mostWords >= MostWordsOnShow || Words(model.OnShow) <= mostWords ? model.OnShow : consequence;
    }

    /// <summary>How many words a sentence has.</summary>
    /// <param name="text">The sentence.</param>
    public static int Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
    }
}