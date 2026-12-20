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
/// The progress window's current sentence and bar while the elevated helper works.
/// The bar counts finished steps, not announced ones, fills only when the helper says it is done, and never goes back.
/// </summary>
public sealed class ElevatedProgressModel
{
    /// <summary>Shown until Windows' permission step is answered.</summary>
    public const string WaitingLine = "Waiting for Windows' approval…";

    /// <summary>Shown when the helper is done. In this window, a line about what is happening now ends in an ellipsis (<see cref="ProgressLine"/>); an outcome sentence ends in a full stop.</summary>
    public const string DoneSentence = "Done.";

    /// <summary>The sentence to show: the current step (ending in an ellipsis), or the final one (with a full stop).</summary>
    public string Say { get; private set; } = WaitingLine;

    /// <summary>
    /// The most words the window shows of why a run did not finish. A longer reason sits behind a closed "Learn more" (see <see cref="Detail"/>) and a short line is on show in
    /// its place (see <see cref="OnShow"/>): the window's word budget (docs/design/puddle-jumper-design.md, section 10) holds with the headline, this and a button or two.
    /// Thirteen, so that "It could not be finished. Press the same button again to finish it." and "The changes were undone. Press the same button to try again." are on show whole.
    /// </summary>
    public const int MostWordsOnShow = 13;

    /// <summary>
    /// The sentence the window shows: <see cref="Say"/>, or for a reason too long, a line of at most <see cref="MostWordsOnShow"/> words saying whether anything changed
    /// and what to do next (a refusal's own short line, or the consequence plus the next step). An unknown reason gets the consequence alone, which is always true.
    /// </summary>
    public string OnShow { get; private set; } = WaitingLine;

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
        Say = ProgressLine.Ongoing(progress.Say);
        OnShow = Say;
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
            // What matters most: whether the PC was left as it was, then what to do next. The reason itself is one click away.
            OnShow = ShortLine(result, Say) ?? (result.Undone ? NothingChangedLine : PartDoneLine);
            Detail = Say;
        }
    }

    /// <summary>
    /// Short line for a long known reason: a refusal's own (<see cref="ElevatedReasons.OnShow"/>), or the consequence plus the next step for the runner's
    /// and launcher's sentences; null for an unknown reason. <see cref="TryAgain"/> is shown; the troubleshooting-record advice is for later and stays behind Learn more.
    /// </summary>
    private static string? ShortLine(ElevatedResult result, string reason)
    {
        if (result.Why != ElevatedWhy.None) { return result.Undone && ElevatedReasons.OnShow(result.Why) is { Length: > 0 } line ? line : null; }   // a refusal's line says nothing was changed: only when that is so
        string consequence = result.Undone ? NothingChangedLine : PartDoneLine;
        if (reason.EndsWith(" " + TryAgain + "; " + ElevatedRunner.TroubleshootingAdvice, StringComparison.Ordinal)) { return consequence + " " + TryAgain + "."; }
        return reason switch
        {
            ElevatedLauncher.LostTouch => consequence + $" Check {AppIdentity.Name}, then try again.",
            ElevatedLauncher.NeedsAdministrator => consequence + " Sign in to an administrator account, then try again.",
            ElevatedLauncher.AdministratorProtection => consequence + " This change cannot be made with Windows' Administrator protection on.",
            ElevatedLauncher.NotProtected => consequence + " Install the app with its installer first.",
            ElevatedLauncher.NotProtectedButInstalled => consequence + " Open the installed copy instead.",
            ElevatedLauncher.UnsupportedAccount => consequence + " Sign in to a local or Microsoft account.",
            ElevatedLauncher.RefusedAfterApproval => consequence + " The app could not make this change.",
            ElevatedLauncher.DidNotStart or ElevatedLauncher.NoAnswer => consequence + " " + TryAgain + ".",
            ElevatedLauncher.NotTheHelper => NotTheHelperLine,   // another program answered: never the calm line, the cause stays on show
            _ => null,
        };
    }

    /// <summary>
    /// The next step after a run that a second press may finish. The window that shows it offers only Close, so a bare "Try again" would point at nothing: this names the
    /// button that started the run (every helper run in the family is started by a button; the tray's Start sharing does what the window's button does).
    /// </summary>
    public const string TryAgain = "Press the same button to try again";

    /// <summary>The short line when something other than the app's own helper answered Windows' permission step: it keeps the cause on show (the whole sentence, with "nothing was changed", is behind Learn more).</summary>
    public const string NotTheHelperLine = "Windows' permission step went wrong. " + TryAgain + ".";

    /// <summary>The short line for a long reason when every step taken was put back.</summary>
    public const string NothingChangedLine = "Nothing was changed.";

    /// <summary>The short line for a long reason when not every step taken was put back, or when it is not known how far the run got.</summary>
    public const string PartDoneLine = "It may be only part done.";

    /// <summary>
    /// The one short line for an unfinished run, used by the progress window, the main window and Settings' strip: <see cref="OnShow"/>, or what is true of the PC
    /// (<see cref="NothingChangedLine"/> or <see cref="PartDoneLine"/>) when the place has room for fewer words than that, or when the reason is blank.
    /// </summary>
    /// <param name="mostWords">The most words the place has room for; <see cref="MostWordsOnShow"/> for the progress window.</param>
    public static string FailureLine(ElevatedResult result, int mostWords = MostWordsOnShow)
    {
        ArgumentNullException.ThrowIfNull(result);
        string consequence = result.Undone ? NothingChangedLine : PartDoneLine;
        if (result.Done || string.IsNullOrWhiteSpace(result.Reason)) { return result.Done ? DoneSentence : consequence; }
        ElevatedProgressModel model = new();
        model.End(result with { Reason = result.Reason.Trim() });
        // the progress window's own line is never cut; a place with less room than that gets what is true of the PC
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