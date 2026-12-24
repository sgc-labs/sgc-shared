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

/// <summary>The job itself, from the plan to its last package: what the window shows, and until when Cancel stops it.</summary>
public sealed partial class SetupApplication
{
    // removeToo: what they decided on the Remove page; no when it had nothing to ask, null when nobody was there
    private void Begin(SetupPicks? wanted = null, bool? removeToo = null)
    {
        lock (_gate)
        {
            if (_started) { return; }
            if (_over.Task.IsCompleted || _exit != Undecided)
            {
                TryLog("the run was ended first: nothing is started");
                return;
            }
            _started = true;
            _wanted = wanted;
            _removeToo = removeToo;
        }
        OnWindow(w =>
        {
            w.Present(SetupScreens.For(SetupStep.Working, _job, SetupRefusal.None, _facts.Words));
            Fault?.Invoke("working");
        });
        SetAdditions(wanted);
        if (_job == SetupJob.Remove && _facts.Removal is { Variable.Length: > 0 } removal && removeToo is { } goes)
        {
            engine.SetVariableString(removal.Variable, goes ? "1" : "0", false);
            TryLog($"to be removed too: {removal.Variable} {(goes ? "yes" : "no")}");
        }
        engine.Plan(SetupFlow.ActionFor(_job), BundleScope.Default);
    }

    // only what is ticked is set: the bundle declares each variable empty
    private void SetAdditions(SetupPicks? wanted)
    {
        if (_job != SetupJob.Install || _facts.Options is not { } options || wanted is null) { return; }
        for (int i = 0; i < options.Additions.Count; i++)
        {
            if (!wanted.Additions[i]) { continue; }
            engine.SetVariableString(options.Additions[i].Variable, "1", false);
            TryLog($"to be added: {options.Additions[i].Variable}");
        }
    }

    /// <inheritdoc />
    protected override void OnPlanComplete(PlanCompleteEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnPlanComplete(args);
        int status = args.Status;
        Guarded(() =>
        {
            if (status < 0)
            {
                Finish(status, false);
                return;
            }
            if (_cancel)
            {
                TryLog("cancelled before the job was applied");
                Finish(SetupFlow.CancelledStatus, false);
                return;
            }
            engine.Apply(Owner());
        });
    }

    // Burn refuses no window and a window that is gone, so a removal whose window failed gets a hidden one
    private IntPtr Owner()
    {
        if (!_windowFailed && _window is not null && NativeMethods.IsWindow(_handle)) { return _handle; }
        IntPtr owner = HiddenOwner.Get();
        TryLog($"applies under a hidden window of its own: {(owner == IntPtr.Zero ? "it could not be made" : "made")}");
        return owner;
    }

    // a yes is always given to Burn
    private bool CancelsNow(bool askedByPackage = false)
    {
        bool cancels = SetupFlow.CancelsNow(_cancel, _changeBegan, _tooLate, askedByPackage);
        if (cancels) { _cancelPassedOn = true; }
        return cancels;
    }

    // from here the job can only be finished
    private void TooLateToCancel(string why)
    {
        bool dropped;
        lock (_gate)
        {
            if (_tooLate) { return; }
            _tooLate = true;
            dropped = _cancel && !_cancelPassedOn;
        }
        TryLog("from here Cancel does nothing: " + why + (dropped ? "; a press just before it was not passed on" : string.Empty));
        OnWindow(w => w.TooLateToCancel(dropped));
    }

    /// <inheritdoc />
    protected override void OnApplyBegin(ApplyBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnApplyBegin(args);
        args.Cancel |= CancelsNow();
    }

    private WindowsQuestion? _question;   // the window's thread only

    /// <summary>Passes on a cancel, so Windows' administrator prompt is not shown for a job the person stopped.</summary>
    protected override void OnElevateBegin(ElevateBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnElevateBegin(args);
        args.Cancel |= CancelsNow();
        if (args.Cancel) { return; }
        OnWindow(window => _question = new WindowsQuestion(_handle, away => window.Away = away, TryLog, DesktopOnShow));
    }

    /// <summary>
    /// Comes after either answer, once Windows' prompt is gone (<c>src/burn/engine/elevation.cpp</c>). The prompt can leave the window
    /// without the keyboard, and a screen reader hears only the window in front.
    /// </summary>
    protected override void OnElevateComplete(ElevateCompleteEventArgs args)
    {
        base.OnElevateComplete(args);
        OnWindow(window =>
        {
            _question?.End();
            if (!window.IsVisible) { return; }   // IsActive does not tell: a focused button makes it true with another program in front
            TryLog("after Windows' prompt the window " + (ComeForward(window) ? "came to the front" : "stayed behind"));
        });
    }

    /// <inheritdoc />
    protected override void OnCacheBegin(CacheBeginEventArgs args)
    {
        base.OnCacheBegin(args);
        OnWindow(w => w.Step(_facts.Words.Preparing));
    }

    /// <inheritdoc />
    protected override void OnExecuteBegin(ExecuteBeginEventArgs args)
    {
        base.OnExecuteBegin(args);
        OnWindow(w => w.Step(_removeToo == true && _facts.Removal is { Working.Length: > 0 } removal
            ? removal.Working
            : _facts.Words.Working[_job].Line));
    }

    /// <summary>
    /// From here Windows changes the PC. A no to the permission prompt, or a cancel while files are made ready, comes earlier, so then
    /// nothing was closed.
    /// </summary>
    protected override void OnExecutePackageBegin(ExecutePackageBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecutePackageBegin(args);
        // never cancel a rollback: that would skip it and leave the PC half-changed
        if (args.ShouldExecute) { args.Cancel |= CancelsNow(); }
        if (!args.Cancel || !args.ShouldExecute) { _changeBegan = true; }
        string does = !args.ShouldExecute ? "rolls back" : args.Cancel ? "cancelled before it runs" : "runs";
        TryLog($"package {args.PackageId}: {does} ({args.Action})");
        if (args.ShouldExecute && !args.Cancel)
        {
            // what an app's removal deletes Windows Installer does not put back, so stopping half-way would bring the app back without it
            if (_job == SetupJob.Remove) { TooLateToCancel("what a removal deletes is not put back"); }
            CloseTheApp();
            WaitForHeldFiles();
        }
    }

    /// <inheritdoc />
    protected override void OnExecutePackageComplete(ExecutePackageCompleteEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecutePackageComplete(args);
        TryLog($"package {args.PackageId} ended: 0x{args.Status:X8}");
        TooLateToCancel("the package ended");
    }

    /// <summary>
    /// Cancel ends when <c>InstallFinalize</c> starts: that step commits, nothing tells when, and a cancel passed on after the commit has
    /// Burn uninstall what was just installed (<see cref="SetupFlow.CancelsNow"/>). The first field of an action's start is its name
    /// (Microsoft Learn, "Sending Messages to Windows Installer Using MsiProcessMessage").
    /// </summary>
    protected override void OnExecuteMsiMessage(ExecuteMsiMessageEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecuteMsiMessage(args);
        if (args.MessageType == InstallMessage.ActionStart && args.Data is { Count: > 0 } data && data[0] == "InstallFinalize")
        {
            TooLateToCancel("Windows Installer began its closing step");
        }
    }

    /// <summary>
    /// Ends the app's open copies before its package runs. In an update RemoveExistingProducts takes the earlier release away before any
    /// deferred step of the new MSI, so only something before the package can close the app in time.
    /// <para>The copy in this session is asked first through <see cref="SetupFacts.OneCopyName"/>, so its tray icon goes too; Windows'
    /// WM_CLOSE would only hide its window to the tray. Another account's copy is left to the app's MSI. No error here fails the
    /// job.</para>
    /// </summary>
    private void CloseTheApp()
    {
        try
        {
            string program = ProgramFile;
            int ended = EndApp(program);
            TryLog($"ended {ended} open {(ended == 1 ? "copy" : "copies")} of {program} before the package runs");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("ending the open app before the package runs failed: " + e);
        }
    }

    /// <summary>
    /// Gives other programs a short time to let the app's files go: one that Windows Installer cannot take away needs a restart.
    /// </summary>
    private void WaitForHeldFiles()
    {
        void Say(string what, IReadOnlyList<string> files) => TryLog(what + ": " + string.Join(", ", files));
        try
        {
            IReadOnlyList<string> held = HeldFiles.Wait(AppFolder, TimeSpan.FromSeconds(5), files => Say("held by another program", files));
            if (held.Count > 0)
            {
                Say("still held when the package runs", held);
            }
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            TryLog("could not look for held files: " + e);
        }
    }

    /// <inheritdoc />
    protected override void OnCacheAcquireProgress(CacheAcquireProgressEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnCacheAcquireProgress(args);
        args.Cancel |= CancelsNow();
    }

    /// <inheritdoc />
    protected override void OnProgress(ProgressEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnProgress(args);
        int percent = args.OverallPercentage;
        OnWindow(w => w.Progress(percent));
        // During a rollback Burn itself ignores a cancel here and in the execute progress, but passes the files-in-use answer on as it is
        // (WiX 7.0.1, src/burn/engine: bacallback.cpp, apply.cpp)
        args.Cancel |= CancelsNow();
    }

    /// <inheritdoc />
    protected override void OnExecuteProgress(ExecuteProgressEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecuteProgress(args);
        int percent = args.OverallPercentage;
        OnWindow(w => w.Progress(percent));
        if (!CancelsNow(askedByPackage: true)) { return; }
        args.Cancel = true;
        if (!_cancelSaid)
        {
            _cancelSaid = true;
            TryLog($"cancel passed on while package {args.PackageId} runs, at {args.ProgressPercentage}%");
        }
    }

    /// <summary>
    /// Files the MSI must replace or remove are in use, usually because the app is open. The answer is Ignore, or Cancel after a press in
    /// time (<see cref="SetupFlow.FilesInUseAnswer"/>): <see cref="CloseTheApp"/> ended what it may, and no answer here could end a copy in
    /// another session. The app's MSI closes the rest after this message (util:CloseApplication).
    /// </summary>
    protected override void OnExecuteFilesInUse(ExecuteFilesInUseEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecuteFilesInUse(args);
        Result answer = SetupFlow.FilesInUseAnswer(args.Source, CancelsNow(askedByPackage: true));
        Log($"files in use ({args.Source}): {string.Join(", ", args.Files)}; answered {answer}, the MSI closes the app itself");
        args.Result = answer;
    }
}
