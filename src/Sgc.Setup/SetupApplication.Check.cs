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

/// <summary>What Burn finds on the PC, and what this run then does about it. Try again starts here too.</summary>
public sealed partial class SetupApplication
{
    // The run ends with FrameworkMissing either way
    private void AskForFramework()
    {
        try
        {
            SetupPage say = _facts.Words.FrameworkNeeded;
            if (Ask(say.Headline + Environment.NewLine + Environment.NewLine + say.Line, _facts.AppName))
            {
                _ = Opened(FrameworkCheck.DownloadPage);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("the message about .NET Framework 4.8 failed: " + e);
        }
    }

    /// <inheritdoc />
    protected override void OnDetectBegin(DetectBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnDetectBegin(args);
        _thisInstalled = args.RegistrationType == RegistrationType.Full;
    }

    /// <inheritdoc />
    protected override void OnDetectRelatedBundle(DetectRelatedBundleEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnDetectRelatedBundle(args);
        if (args.RelationType != RelationType.Upgrade) { return; }
        int order = engine.CompareVersions(_ourVersion, args.Version);
        if (order < 0) { _newer = true; } else if (order > 0) { _older = true; }
        Log($"found version {args.Version} installed ({(order < 0 ? "newer" : order > 0 ? "older" : "the same")})");
    }

    /// <inheritdoc />
    protected override void OnDetectRelatedMsiPackage(DetectRelatedMsiPackageEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnDetectRelatedMsiPackage(args);
        bool earlier = SetupFlow.ReplacesEarlier(args.Operation, args.PerMachine);
        if (earlier) { _older = true; }
        Log($"found {args.ProductCode} {args.Version} ({args.Operation}, {(args.PerMachine ? "for the whole PC" : "for one person")})"
            + $"{(earlier ? ": an earlier version this replaces" : "")}");
    }

    /// <inheritdoc />
    protected override void OnDetectComplete(DetectCompleteEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnDetectComplete(args);
        Guarded(() =>
        {
            try { Decide(args.Status); }
            finally { _decided = true; }
        });
    }

    private void Decide(int status)
    {
        Fault?.Invoke("detect");
        // cancelled before Burn finished
        if (Ended())
        {
            TryLog("the run was ended while checking: nothing more is done");
            return;
        }
        LaunchAction requested = _command?.Action ?? LaunchAction.Install;
        if (status < 0)
        {
            // the page that says so is about what was asked for, or, after Try again, the job it was
            lock (_gate) { if (!_jobKnown) { _job = SetupFlow.JobFor(new SetupDetection(requested, false, false, false, false)); } }
            Finish(status, false);   // keeps a cancel that came first
            return;
        }
        if (requested is LaunchAction.Help or LaunchAction.Unknown)
        {
            // Help ended in Run, and Burn gives no Unknown
            lock (_gate) { if (_exit == Undecided) { _exit = 0; } }
            CloseWindow();
            return;
        }
        if (requested is LaunchAction.Layout or LaunchAction.Cache)
        {
            lock (_gate)
            {
                if (_over.Task.IsCompleted || _exit != Undecided) { return; }
                _started = true;
            }
            OnWindow(w => w.MayClose = true);
            TryLog($"{requested}: no screens, Burn's code ends the run");
            engine.Plan(requested, BundleScope.Default);
            return;
        }
        SetupDetection found = new(requested, _thisInstalled, _older, _newer, WindowsUpdates.MissingOnThisPc(),
            EarlierInstalls.AnyOnThisPc(_facts.EarlierUpgradeCodes),
            WindowsUpdates.TooOldOnThisPc(), RestartWaits(AppFolder));
        _job = SetupFlow.JobFor(found);
        // a removal asked for on the repair page is tried again as one
        if (_retrying && _retryJob == SetupJob.Remove && _thisInstalled) { _job = SetupJob.Remove; }
        SetupRefusal refusal = SetupFlow.RefusalFor(_job, found);
        Log($"job {_job}, refusal {refusal}");
        bool unseen = _quiet || _passive, failed;
        lock (_gate)
        {
            if (_over.Task.IsCompleted || _exit != Undecided) { return; }   // the cancel stands
            failed = _windowFailed;   // from here on WindowGone sees this decision, and acts on the window's end itself
            _decidedWithoutWindow = failed;
            _decidedJob = _job;
            _jobKnown = true;
            if (refusal != SetupRefusal.None) { _exit = SetupFlow.ExitCodeFor(refusal); }
            _decisionMade = true;
        }
        if (failed && !unseen)
        {
            if (!SetupFlow.GoesOnWithoutTheWindow(_job))
            {
                StopWithoutTheWindow();
                return;
            }
            unseen = true;   // a removal, from Windows' list of installed apps: it goes on without the window
        }
        if (refusal != SetupRefusal.None)
        {
            if (unseen)
            {
                CloseWindow();
                return;
            }
            OnWindow(w =>
            {
                w.Present(SetupScreens.For(SetupStep.Refused, _job, refusal, _facts.Words,
                    programThere: refusal == SetupRefusal.NewerInstalled && ProgramThere(ProgramFile)));
                Fault?.Invoke("refused");
            });
            return;
        }
        bool again = _retrying && _job == _retryJob;
        _retrying = false;
        StartedByApp byTheApp = _byTheApp && !unseen ? SetupFlow.ByTheApp(found, ProgramThere(ProgramFile)) : StartedByApp.Ask;
        if (byTheApp == StartedByApp.OpenTheApp)
        {
            AlreadyInstalled();
            return;
        }
        if (unseen || byTheApp == StartedByApp.Update) { Begin(); }
        else if (again && (_job != SetupJob.Remove || _facts.Removal is null)) { Begin(_wanted, _removeToo); }   // with what they chose
        else
        {
            _shown = StandingChoices();
            OnWindow(w =>
            {
                w.Offer(_shown);
                // asked again after a failure: what they chose may be what failed
                w.OfferRemoval(WhatMayStay(), again ? _removeToo : null);
                w.Present(SetupScreens.For(SetupStep.Ready, _job, SetupRefusal.None, _facts.Words));
                Fault?.Invoke("ready");
            });
        }
    }

    // The app started setup for a version that is installed already: the person started the update twice, say
    private void AlreadyInstalled()
    {
        lock (_gate)
        {
            if (_over.Task.IsCompleted || _exit != Undecided) { return; }
            _exit = 0;
        }
        TryLog("this version is installed already: nothing is changed");
        OnWindow(w =>
        {
            w.Present(SetupScreens.For(SetupStep.Done, SetupJob.Update, SetupRefusal.None, _facts.Words));
            Fault?.Invoke("done");
            OpenThenClose(ProgramFile, _facts.AppName);
        });
    }

    // The choices as they stand; null when there is nothing to offer. One that cannot be read never stops a setup: then none is offered
    private List<bool>? StandingChoices()
    {
        // an update or a repair leaves the choices alone
        if (_facts.Options is not { } options || _job != SetupJob.Install) { return null; }
        List<bool> standing = [];
        try
        {
            foreach (SetupChoice choice in options.Choices)
            {
                if (ReadChoice(choice) is not { } on) { return null; }
                standing.Add(on);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("the person's choices could not be read, so none are offered: " + e);
            return null;
        }
        return standing;
    }

    private bool Ended()
    {
        lock (_gate) { return _over.Task.IsCompleted || !_started && _exit != Undecided; }
    }

    // Burn plans again only after a new detect (WiX 7.0.1, src/burn/engine/core.cpp). The PC may have changed: when the check finds another
    // job, or a refusal, that page is shown instead
    private void TryAgain()
    {
        lock (_gate)
        {
            // only a run that has ended, with its page on show
            if (_finishing || _over.Task.IsCompleted || _exit == Undecided) { return; }
            _retryJob = _job;
            _retrying = _retrying || _started;   // a job never offered is offered now
            _started = false;
            _cancel = false;
            _changeBegan = false;
            _tooLate = false;
            _cancelPassedOn = false;
            _cancelSaid = false;
            _thisInstalled = _older = _newer = false;
            _decisionMade = false;
            _decidedWithoutWindow = false;
            _decided = false;
            _exit = Undecided;
        }
        LookAgain();
        OnWindow(w => w.Present(SetupScreens.For(SetupStep.Checking, _retryJob, SetupRefusal.None, _facts.Words)));
        // off the window's thread, as Burn's other calls are not made there while it waits on a button
        _ = Task.Run(() => Guarded(() => engine.Detect()));
    }

    // A look that fails never stops a removal: nothing is asked then, and the thing stays.
    private string? WhatMayStay()
    {
        if (_job != SetupJob.Remove || _facts.Removal is not { } removal) { return null; }
        if (removal.Afterwards is not null && !_second && MoreThanThePerson()) { return null; }   // asked afterwards, as the person
#pragma warning disable CA1031   // whatever the app's look does wrong
        try { return removal.KeptLine(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("could not look for what may go with the app, so it is not asked about and stays: " + e);
            return null;
        }
#pragma warning restore CA1031
    }

    // Whatever becomes of the look, the page opens
    private void LookAgain()
    {
        if (Looked(words => _window?.Use(words)) is { } next) { _facts = next; }
    }

    // null when the app gives no words, when they break the rules or when the look failed
    private SetupFacts? Looked(Action<SetupWords> use)
    {
        if (_facts.WordsNow is not { } look) { return null; }
#pragma warning disable CA1031   // a look that fails must never stop a removal
        try
        {
            SetupFacts next = _facts with { Words = look() };
            SetupScreens.CheckEarlier(next);   // what the constructor asks of them too
            SetupScreens.CheckMidJobWords(next.Words);
            use(next.Words);
            return next;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("the words could not be asked for again, so the ones from the start stay: " + e);
            return null;
        }
#pragma warning restore CA1031
    }
}
