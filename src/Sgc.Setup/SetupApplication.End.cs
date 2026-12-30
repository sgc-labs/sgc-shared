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
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.Shell;
using Sgc.Shell.Design;
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup;

/// <summary>The end of the job: the code to quit with, what is saved or tidied, and the last page.</summary>
public sealed partial class SetupApplication
{
    /// <inheritdoc />
    protected override void OnApplyComplete(ApplyCompleteEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnApplyComplete(args);
        int status = args.Status;
        bool restart = args.Restart == ApplyRestart.RestartRequired;
        Guarded(() => Finish(status, restart));
    }

    private void Finish(int status, bool restartRequired)
    {
        bool cancelled = SetupFlow.WasCancelled(status, _cancelPassedOn);
        bool filesLost = _started && _changeBegan && _job != SetupJob.Remove && RestartTakesFiles(AppFolder);
        bool close, passive = _passive && !filesLost && SetupFlow.PassiveCloses(cancelled, status, restartRequired);
        lock (_gate)
        {
            // with the window's end: WindowGone after this sees the code and ends the run
            bool kept = !_started && _exit != Undecided;   // a cancel on Checking before detection failed: it stands
            if (!kept) { _exit = cancelled ? SetupFlow.Cancelled : SetupFlow.ExitCodeFor(status, restartRequired); }
            if (!kept && filesLost) { _exit = SetupFlow.FailedRestartRequired; }
            // A passive run closes itself when done. It stays open on a cancel, as someone is there; on a failure, which a closing window
            // would leave looking done; and on a job that needs a restart
            close = kept || _quiet || _noScreens || _windowFailed || _window is null || !_started && status >= 0;
            _finishing = true;
        }
        TryLog($"finished: status 0x{status:X8}, restart {restartRequired}, cancelled {cancelled}, files lost at the restart {filesLost}");
        // a save can take some seconds, and there is nothing left to cancel
        OnWindow(w => w.Waiting(true));
        List<string> notSaved = [];
        try
        {
            // what an earlier Velopack release left in the person's own profile
            if (_started && !_noScreens && !cancelled && status >= 0 && _facts.EarlierVelopackAppId is { } velopackId)
            {
                _ = Sgc.Core.VelopackLeftovers.RemoveForThisPerson(velopackId, TryLog);
            }
            // not when a newer version's setup runs this one to take the old version away
            if (_started && !_noScreens && !cancelled && status >= 0 && _job == SetupJob.Remove
                && _command?.Relation is not RelationType.Upgrade && _facts.WindowPlacesApp is { } places)
            {
                RemovePlaces(places, TryLog);
            }
            bool another = !_thisInstalled && (_older || _newer);   // another version is installed, which Uninstall of this one leaves
            if (_started && !_noScreens && !cancelled && status >= 0 && _job == SetupJob.Remove && !another
                && _command?.Relation is not RelationType.Upgrade && _facts.AfterRemoval is { } after)
            {
                _ = AfterRemoval(after, _removeToo == true);
            }
            if (_started && !_noScreens && !cancelled && status >= 0 && _job == SetupJob.Remove && _removeToo is null
                && _command?.Relation is not RelationType.Upgrade && Left() is { } left)
            {
                TryLog("left by the removal: " + left.Said);
                lock (_gate) { if (_exit == 0) { _exit = left.ExitCode; } }
            }
            // before the last page, so that closing it cannot leave the choice unsaved, and the page can say when it was not saved
            if (_started && !_noScreens && !cancelled && status >= 0 && _job != SetupJob.Remove && ToSave() is { Count: > 0 } saves)
            {
                OnWindow(w => w.Step(_facts.Options!.Saving));   // the bar is full: the line over it says it is not stuck
                notSaved = Save(saves, restartRequired);
            }
            // only once the removal is known to have ended well, with nothing left for a restart; a window closed meanwhile ends nothing
            if (!cancelled && status >= 0 && !restartRequired && _exit == 0 && SecondTookOver()) { close = true; }
        }
        finally
        {
            lock (_gate)
            {
                _finishing = false;
                close |= _windowFailed || _window is null;   // a window that went while the run finished has no page to show
            }
        }
        SetupStep step = filesLost ? SetupStep.Failed : cancelled ? SetupStep.Cancelled : status >= 0 ? SetupStep.Done : SetupStep.Failed;
        int exit = _exit;
        // The app may have been closed, so the page offers to open it again when its program is there. Looked for after Windows put back
        // what was there
        bool begun = _changeBegan;
        SetupJob job = _job;
        bool programThere = step != SetupStep.Done
            && (job == SetupJob.Remove || begun && job is (SetupJob.Update or SetupJob.Repair))
            && ProgramThere(ProgramFile);
        TryLog($"Windows began changing the PC: {begun}; the program is there to open: {programThere}");
        SetupFacts? seen = null;   // what decided that a passive run's page stays, so the page says what was seen then
        if (close || passive)
        {
            seen = Looked(_ => { });
            SetupWords words = (seen ?? _facts).Words;
            SetupScreen Unseen() =>
                SetupScreens.For(step, job, SetupRefusal.None, words, exit, begun, programThere, restartRequired, filesLost);
            // a passive run closes by itself: only one the app started has somebody there to see the page
            if (close
                || _command?.Relation is RelationType.Upgrade
                || !(_seenPassive && _started && step == SetupStep.Done && words.Done.TryGetValue(job, out SetupPage? page) && page.Stays))
            {
                // not the words of an earlier version's setup that a newer one runs to take it off, as the app stays
                if (_started && !_noScreens && _command?.Relation is not RelationType.Upgrade) { LogPage(Unseen); }
                CloseWindow();
                return;
            }
        }
        // an app that started its own update is opened again: updated, and the window closes; or as it was, and the page that says why
        // stays
        bool bringBack = _byTheApp
            && !filesLost
            && SetupFlow.BringsTheAppBack(job, step == SetupStep.Done, begun, restartRequired)
            && ProgramThere(ProgramFile);
        OnWindow(w =>
        {
            w.Waiting(false);
            if (seen is null) { LookAgain(); }   // the job may have changed what the words are about
            else
            {
                w.Use(seen.Words);
                _facts = seen;
            }
            SetupScreen last = SetupScreens.For(step, job, SetupRefusal.None, _facts.Words, exit, begun,
                programThere, restartRequired, filesLost);
            last = WithWhatStays(last, restartRequired);
            w.Present(last);
            LogPage(() => last);
            if (notSaved.Count > 0) { w.SayNotSaved(notSaved); }
            Fault?.Invoke("done");
            if (bringBack) { OpenThenClose(ProgramFile, _facts.AppName, stays: step != SetupStep.Done); }
        });
    }

    private bool AfterRemoval(Action<bool, Action<string>> after, bool goes)
    {
#pragma warning disable CA1031   // whatever the app's own work does wrong: the removal itself went well
        try
        {
            after(goes, TryLog);
            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("could not finish what follows the removal: " + e);
            return false;
        }
#pragma warning restore CA1031
    }

    private SetupLeft? Left()
    {
#pragma warning disable CA1031   // whatever the app's look does wrong: the removal itself went well
        try { return _facts.LeftByRemoval?.Invoke(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("could not look for what the removal left: " + e);
            return null;
        }
#pragma warning restore CA1031
    }

    private sealed record ChoiceToSave(SetupChoice Choice, bool On);

    // what the person changed, and what stands ticked and the program has to do itself
    private List<ChoiceToSave> ToSave()
    {
        List<ChoiceToSave> saves = [];
        if (_facts.Options is not { } options || _shown is not { } shown || _wanted is not { } wanted) { return saves; }
        for (int i = 0; i < options.Choices.Count; i++)
        {
            SetupChoice choice = options.Choices[i];
            bool on = wanted.Choices[i];
            if (on != shown[i] || on && choice.DoneByProgram) { saves.Add(new ChoiceToSave(choice, on)); }
        }
        return saves;
    }

    // a line for each choice that could not be saved: where to set it instead
    private List<string> Save(List<ChoiceToSave> saves, bool restartRequired)
    {
        List<string> notSaved = [];
        foreach (ChoiceToSave one in saves)
        {
            SetupChoice choice = one.Choice;
            bool on = one.On;
            try
            {
                ChoiceSave save = SaveChoice(choice, on, ProgramFile, restartRequired);
                TryLog($"{choice.Value} to be {(on ? "on" : "off")}: {save.Said}");
                if (!save.Saved) { notSaved.Add(choice.NotSaved); }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                TryLog($"{choice.Value} could not be saved: {e}");
                notSaved.Add(choice.NotSaved);
            }
        }
        return notSaved;
    }

    // never throws
    private void LogPage(Func<SetupScreen> screen)
    {
#pragma warning disable CA1031   // the job is over: a log line that cannot be made changes nothing
        try
        {
            SetupPage page = screen().Page;
            TryLog("last page: "
                + string.Join(" | ", new[] { page.Headline, page.Line }.Concat(page.Facts).Where(words => words.Length > 0)));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("the last page's words could not be written here: " + e.GetType().Name);
        }
#pragma warning restore CA1031
    }
}
