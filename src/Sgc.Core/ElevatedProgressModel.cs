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

    /// <summary>
    /// Shown under <see cref="WaitingLine"/> once the wait has gone on for <see cref="WaitingHintAfter"/> with no answer. Windows holds its question back as a shield on the
    /// taskbar when another program has the foreground (Microsoft Learn, SetForegroundWindow: Windows flashes the taskbar button instead), so this says where to look.
    /// Not "flashing": the button stops flashing after a set number of times and stays lit.
    /// </summary>
    public const string WaitingHint = "Not seeing Windows' question? Click the shield on the taskbar.";

    /// <summary>
    /// How long the window waits for Windows' question to be answered before it shows <see cref="WaitingHint"/>. The question normally comes up within a second or two
    /// (Windows checks the file and switches to the secure desktop); eight seconds leaves room for a slow PC or a virus scan of the helper, and tells someone who is stuck
    /// where to look before they would give up. Once the question is answered the hint never shows, so reading it slowly never brings it up.
    /// </summary>
    public static readonly TimeSpan WaitingHintAfter = TimeSpan.FromSeconds(8);

    /// <summary><see cref="WaitingHint"/> while it is on show; otherwise null.</summary>
    public string? Hint { get; private set; }

    /// <summary>True while Windows' question has not been answered: not approved, no step and not ended.</summary>
    public bool Waiting => !_approved && !_stepped && !Finished;

    private bool _approved;
    private bool _stepped;

    /// <summary>The wait has gone on for <see cref="WaitingHintAfter"/>: the hint shows, only while still <see cref="Waiting"/>.</summary>
    public void WaitedLong()
    {
        if (Waiting) { Hint = WaitingHint; }
    }

    /// <summary>Windows' question was answered yes (<see cref="ElevatedProgress.Approved"/>): the hint goes and never comes back. The line and bar are unchanged.</summary>
    public void Approved()
    {
        _approved = true;
        Hint = null;
    }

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
    /// and what to do next (the consequence plus the next step). A refusal on the list always shows its own line, however short its reason (<see cref="ElevatedReasons.OnShow"/>). An unknown reason gets the consequence alone, which is always true.
    /// </summary>
    public string OnShow { get; private set; } = WaitingLine;

    /// <summary>The whole reason, when <see cref="OnShow"/> is a shorter line that says less; otherwise null.</summary>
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
        if (progress.IsApproval)
        {
            Approved();   // not a step: nothing to say, and the bar does not move
            return;
        }
        if (Finished) { return; }
        _stepped = true;
        Hint = null;
        Say = ProgressLine.Ongoing(progress.Say);
        OnShow = Say;
        Fraction = Math.Max(Fraction, (progress.Step - 1) / (double)progress.Of);
    }

    /// <summary>What is still to be looked at after a run that did everything (<see cref="ElevatedOutcome.Note"/>), or null.</summary>
    public string? Note { get; private set; }

    /// <summary>The run ended.</summary>
    /// <param name="result">How.</param>
    /// <param name="note">What the app found still to be looked at; only taken of a run that did everything, as the reason says it of any other.</param>
    public void End(ElevatedResult result, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        Note = result.Done && !string.IsNullOrWhiteSpace(note) ? note : null;
        Finished = true;
        Hint = null;
        Succeeded = result.Done;
        if (result.Done)
        {
            Say = DoneSentence;
            OnShow = DoneSentence;
            Fraction = 1;
        }
        else
        {
            Say = result.Reason ?? (result.Undone ? ElevatedRunner.CouldNotGoAhead : ElevatedLauncher.LostTouch);   // the bar stays where it stopped
            if (result.Undone && result.Why != ElevatedWhy.None && Say == ElevatedReasons.Say(result.Why))
            {
                // A refusal in the library's own words, short or long: its line always has the next step or the reason.
                // An app that put its own sentence in place of it is shown that sentence, as any other reason is.
                OnShow = ElevatedReasons.OnShow(result.Why);
                Detail = ElevatedReasons.SaysMoreThanItsLine(result.Why) ? Say : null;
                return;
            }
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
        if (reason.EndsWith(" " + TryAgain + "; " + ElevatedRunner.TroubleshootingAdvice, StringComparison.Ordinal)) { return consequence + " " + TryAgainLine; }
        return reason switch
        {
            ElevatedLauncher.LostTouch => consequence + $" Check whether {AppIdentity.Name} shows the change.",
            ElevatedLauncher.NeedsAdministrator => consequence + " Sign in to an administrator account, then try\u00A0again.",
            ElevatedLauncher.AdministratorProtection => consequence + " This change cannot be made with Windows' Administrator protection on.",
            ElevatedLauncher.NotProtected => consequence + " Install the app with its installer first.",
            ElevatedLauncher.NotProtectedButInstalled => consequence + " Open the installed copy instead.",
            ElevatedLauncher.UnsupportedAccount => consequence + " Sign in to a local or Microsoft account.",
            ElevatedLauncher.RefusedAfterApproval => consequence + " The app could not make this change.",
            ElevatedLauncher.ApprovedByAnother => consequence + " Press the same button, then use your own account.",
            ElevatedLauncher.DidNotStart or ElevatedLauncher.CouldNotStart => consequence + " " + TryAgainLine,
            ElevatedLauncher.NotTheHelper => NotTheHelperLine,   // another program answered: never the calm line, the cause stays on show
            _ => null,
        };
    }

    /// <summary>
    /// The next step after a run that a second press may finish. The window that shows it offers only Close, so a bare "Try again" would point at nothing: this names the
    /// button that started the run (every helper run in the family is started by a button; the tray's Start sharing does what the window's button does).
    /// </summary>
    public const string TryAgain = "Press the same button to try again";

    /// <summary>
    /// <see cref="TryAgain"/> as the end of a line, with its full stop. "try again." is held together by a no-break space, so the window never ends a line on one word
    /// alone at any width or text size (sgc-labs/sgc-shared#202). <see cref="TryAgain"/> keeps a plain space: it runs on into the advice ("try again; if it happens again").
    /// </summary>
    public const string TryAgainLine = "Press the same button to try\u00A0again.";

    /// <summary>The short line when something other than the app's own helper answered Windows' permission step: it keeps the cause on show (the whole sentence, with "nothing was changed", is behind Learn more).</summary>
    public const string NotTheHelperLine = "Windows' permission step went wrong. " + TryAgainLine;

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
        return text.Split([' ', '\u00A0'], StringSplitOptions.RemoveEmptyEntries).Length;   // "try again." is two words, though a no-break space holds them together
    }
}