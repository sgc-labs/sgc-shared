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
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup.Net48Run;

/// <summary>
/// Stands in for Burn so <see cref="SetupApplication"/> runs in this process. Like Burn, it calls the setup back one call at a time
/// on its own thread through <see cref="IBootstrapperApplication"/> and refuses to apply with no window or a destroyed one; every other
/// step succeeds. It changes nothing on the PC and records the plan, the window handle passed to Apply, and the exit code.
/// <c>otherVersion</c> is another installed version: an earlier one makes the run an update, a newer one has it refused.
/// </summary>
internal sealed class StandInEngine(bool installed, string? otherVersion = null) : IEngine, IDisposable
{
    public void Dispose()
    {
        _calls.CompleteAdding();
        Accepted.Dispose();
        _quit.Dispose();
    }

    /// <summary>Whether the setup asked to apply under no window, or one that was gone, which Burn refuses.</summary>
    public bool Refused { get; private set; }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    private readonly ManualResetEventSlim _quit = new(false);
    private IBootstrapperApplication? _setup;

    /// <summary>The look at the PC fails, as when Burn cannot read what is installed.</summary>
    public bool DetectFails { get; set; }

    /// <summary>What happens just before Windows' permission prompt opens.</summary>
    public Action? BeforeWindowsAsks { get; set; }

    /// <summary>What happens while Windows' permission prompt is open.</summary>
    public Action? WhileWindowsAsks { get; set; }

    /// <summary>Whether Windows needs a restart to finish the job.</summary>
    public bool NeedsRestart { get; set; }

    /// <summary>What the setup asked to be planned, or null.</summary>
    public LaunchAction? Planned { get; private set; }

    /// <summary>The window handle the setup applied with, or null when it did not apply.</summary>
    public IntPtr? AppliedWith { get; private set; }

    /// <summary>The code the setup quit with, or null.</summary>
    public int? QuitWith { get; private set; }

    /// <summary>The bundle variables the setup set, with their values.</summary>
    public SortedDictionary<string, string> Variables { get; } = new(StringComparer.Ordinal);

    /// <summary>What the setup wrote to the log.</summary>
    public List<string> Log { get; } = [];

    /// <summary>The setup the engine calls back.</summary>
    public void Serve(IBootstrapperApplication setup) => _setup = setup;

    /// <summary>Waits for the setup to quit, for at most this long; false when it did not.</summary>
    public bool WaitForQuit(TimeSpan limit) => _quit.Wait(limit);

    private readonly BlockingCollection<Action<IBootstrapperApplication>> _calls = [];
    private Thread? _pump;

    // Burn's callbacks come one at a time, in order, on its own thread, never on the thread that asked
    private void Later(Action<IBootstrapperApplication> call)
    {
        IBootstrapperApplication setup = _setup ?? throw new InvalidOperationException("No setup to call back.");
        lock (_calls)
        {
            _pump ??= StartPump(setup);
        }
        _calls.Add(call);
    }

    private Thread StartPump(IBootstrapperApplication setup)
    {
        Thread pump = new(() =>
        {
            foreach (Action<IBootstrapperApplication> call in _calls.GetConsumingEnumerable()) { call(setup); }
        }) { IsBackground = true, Name = "Stand-in engine" };
        pump.Start();
        return pump;
    }

    private bool _planned;

    public void Detect() => Detect(IntPtr.Zero);

    public void Detect(IntPtr hwndParent) => Later(s =>
    {
        Detected = true;
        _planned = false;   // a second try plans anew
        bool cancel = false;
        if (DetectFails)
        {
            _ = s.OnDetectComplete(unchecked((int)0x80004005), false);
            return;
        }
        _ = s.OnDetectBegin(false, installed ? RegistrationType.Full : RegistrationType.None, 1, ref cancel);
        if (otherVersion is { } other)
        {
            _ = s.OnDetectRelatedBundle("{00000000-0000-0000-0000-000000000000}", RelationType.Upgrade, "", true, other, false, ref cancel);
        }
        _ = s.OnDetectComplete(0, false);
    });

    public void Plan(LaunchAction action, BundleScope plannedScope)
    {
        if (PlanFails)
        {
#pragma warning disable CA2201   // what the COM interop throws for Burn's failed HRESULT: the stand-in throws the same
            throw new COMException("The plan was made to fail.", unchecked((int)0x80004005));
#pragma warning restore CA2201
        }
        Planned = action;
        _planned = true;
        Later(s =>
        {
            _ = PlanHold?.Wait(TimeSpan.FromSeconds(30));
            _ = s.OnPlanComplete(0);
        });
    }

    // as Burn 7.0.1 does (src/burn/engine/externalengine.cpp, ExternalEngineApply): no window, or one that is gone, is refused with
    // E_INVALIDARG, which the managed interface throws
    public void Apply(IntPtr hwndParent)
    {
        if (hwndParent == IntPtr.Zero || !IsWindow(hwndParent))
        {
            Refused = true;
#pragma warning disable CA2201   // what the COM interop throws for Burn's failed HRESULT: the stand-in throws the same
            throw new COMException(hwndParent == IntPtr.Zero
                ? "BA passed NULL hwndParent to Apply."
                : "BA passed invalid hwndParent to Apply.", unchecked((int)0x80070057));
#pragma warning restore CA2201
        }
        AppliedWith = hwndParent;
        _ = Interlocked.Increment(ref _applying);
        Accepted.Set();
        Later(s =>
        {
            // Burn asks at the start of the job, and at each progress report, whether to cancel:
            // then it rolls back and ends with ERROR_CANCELLED
            _ = ApplyHold?.Wait(TimeSpan.FromSeconds(30));
            bool cancel = false;
            _ = s.OnApplyBegin(1, ref cancel);
            // as ElevationElevate does: the end is reported after a no too, and after a cancel that kept the prompt away
            if (!cancel)
            {
                BeforeWindowsAsks?.Invoke();
                _ = s.OnElevateBegin(ref cancel);
                if (!cancel) { WhileWindowsAsks?.Invoke(); }
                _ = s.OnElevateComplete(cancel || RefuseElevation ? unchecked((int)0x80070642) : 0);
            }
            if (!cancel && !RefuseElevation) { _ = s.OnProgress(50, 50, ref cancel); }
            if (!cancel && !RefuseElevation && PackageWorks) { PlayPackage(s, ref cancel); }
            if (!cancel && !RefuseElevation && JobEnds is not null)
            {
                // the package runs, then Windows Installer stops it (the person's Cancel: ERROR_INSTALL_USEREXIT; a failure:
                // ERROR_INSTALL_FAILURE) and rolls it back; a package cancelled as it begins is not run, so nothing is rolled back
                BeforePackage?.Invoke();
                _ = s.OnExecutePackageBegin("SamplePackage", true, ActionState.Repair, INSTALLUILEVEL.None, false, ref cancel);
                if (!cancel)
                {
                    BeforeRollback?.Invoke();
                    bool rollbackCancel = false;
                    _ = s.OnExecutePackageBegin("SamplePackage", false, ActionState.Repair, INSTALLUILEVEL.None, false, ref rollbackCancel);
                    RollbackCancelled = rollbackCancel;
                }
            }
            // Burn 7.0.1 takes the setup's own entry off last, and keeps it when the job did not go well
            if (Planned == LaunchAction.Uninstall && !RefuseElevation)
            {
                RegistrationType stays = cancel || JobEnds is not null ? RegistrationType.Full : RegistrationType.None, now = stays;
                _ = s.OnUnregisterBegin(stays, ref now);
            }
            BOOTSTRAPPER_APPLYCOMPLETE_ACTION action = BOOTSTRAPPER_APPLYCOMPLETE_ACTION.None;
            _ = Interlocked.Decrement(ref _applying);   // the job is over once Burn reports it: a quit from here on is in order
            // Burn 7.0.1 turns a refused permission prompt into ERROR_INSTALL_USEREXIT (src/burn/engine/elevation.cpp, ElevationElevate)
            int status = RefuseElevation || JobEnds == "cancelled" ? unchecked((int)0x80070642)
                : JobEnds == "failed" ? unchecked((int)0x80070643)
                : cancel ? unchecked((int)0x800704C7) : 0;
            _ = s.OnApplyComplete(status, NeedsRestart ? ApplyRestart.RestartRequired : ApplyRestart.None,
                BOOTSTRAPPER_APPLYCOMPLETE_ACTION.None, ref action);
        });
    }

    // A package that does its work, then the earlier setup's entry taken off, in the order Burn 7.0.1 reports them
    // (src/burn/engine/apply.cpp, ExecuteMsiPackage and ExecuteRelatedBundle), with the starts of two of Windows Installer's actions. As
    // there, a cancel at any of the package's questions, or at the report after it, fails the job
    private void PlayPackage(IBootstrapperApplication s, ref bool cancel)
    {
        string at = "package-begins";
        _ = s.OnExecutePackageBegin("SamplePackage", true, ActionState.Install, INSTALLUILEVEL.None, false, ref cancel);
        ActionStart(s, "InstallFiles");
        WhilePackageWorks?.Invoke();
        if (!cancel)
        {
            at = "package-works";
            _ = s.OnExecuteProgress("SamplePackage", 60, 60, ref cancel);
        }
        if (!cancel)
        {
            AsPackageCloses?.Invoke();
            if (!ClosingUnsaid) { ActionStart(s, "InstallFinalize"); }
            OncePackageCommitted?.Invoke();
            at = "package-closes";
            _ = s.OnExecuteProgress("SamplePackage", 95, 75, ref cancel);
        }
        if (!cancel)
        {
            AsPackageEnds?.Invoke();
            at = "package-done";
            _ = s.OnProgress(80, 80, ref cancel);
        }
        PackageEnd(s, "SamplePackage", cancel);
        if (!cancel)
        {
            at = "entry-begins";
            _ = s.OnExecutePackageBegin("EarlierSetup", true, ActionState.Uninstall, INSTALLUILEVEL.None, false, ref cancel);
        }
        if (!cancel)
        {
            at = "entry-works";
            _ = s.OnExecuteProgress("EarlierSetup", 50, 90, ref cancel);
        }
        if (!cancel)
        {
            at = "entry-done";
            _ = s.OnProgress(100, 100, ref cancel);
        }
        if (at.StartsWith("entry", StringComparison.Ordinal)) { PackageEnd(s, "EarlierSetup", cancel); }
        CancelledAt = cancel ? at : null;
    }

    private static void ActionStart(IBootstrapperApplication s, string action)
    {
        Result result = Result.None;
        _ = s.OnExecuteMsiMessage("SamplePackage", InstallMessage.ActionStart, 0, "Action 0:00:00: " + action + ". ", 3,
            [action, string.Empty, string.Empty], Result.None, ref result);
        if (result != Result.None) { throw new InvalidOperationException("the setup answered an action's start with " + result); }
    }

    private static void PackageEnd(IBootstrapperApplication s, string package, bool cancelled)
    {
        BOOTSTRAPPER_EXECUTEPACKAGECOMPLETE_ACTION action = BOOTSTRAPPER_EXECUTEPACKAGECOMPLETE_ACTION.None;
        _ = s.OnExecutePackageComplete(package, cancelled ? unchecked((int)0x80070642) : 0, ApplyRestart.None,
            BOOTSTRAPPER_EXECUTEPACKAGECOMPLETE_ACTION.None, ref action);
    }

    private int _applying;

    /// <summary>Set once a job is accepted, so a test can act while it is known to be running.</summary>
    public ManualResetEventSlim Accepted { get; } = new(false);

    /// <summary>When set, the job waits for it before it reports progress, as a long one does, so a test can act while it runs.</summary>
    public ManualResetEventSlim? ApplyHold { get; set; }

    /// <summary>When set, the plan waits for it before it is reported complete,
    /// so a test can act between the start and the apply.</summary>
    public ManualResetEventSlim? PlanHold { get; set; }

    /// <summary>Whether Burn refuses to plan, as when its pipe has failed.</summary>
    public bool PlanFails { get; set; }

    /// <summary>Whether the person says no to Windows' permission prompt when the job begins, so the job ends with nothing done.</summary>
    public bool RefuseElevation { get; set; }

    /// <summary>"cancelled" or "failed": the job's package begins to run, so Windows has begun changing the PC,
    /// and then ends that way and is rolled back.</summary>
    public string? JobEnds { get; set; }

    /// <summary>Run just before Burn begins the package, as the person's Cancel can land while the files are made ready.</summary>
    public Action? BeforePackage { get; set; }

    /// <summary>Run just before Burn rolls the package back, as the person's Cancel can land at any time during the job.</summary>
    public Action? BeforeRollback { get; set; }

    /// <summary>Whether the job plays a package that does its work, then the removal of the earlier setup's entry.</summary>
    public bool PackageWorks { get; set; }

    /// <summary>Whether that package never says that its closing step starts, so only its end tells the setup.</summary>
    public bool ClosingUnsaid { get; set; }

    /// <summary>Run while that package works, as the person's Cancel can land then.</summary>
    public Action? WhilePackageWorks { get; set; }

    /// <summary>Run just before Windows Installer starts that package's closing step.</summary>
    public Action? AsPackageCloses { get; set; }

    /// <summary>Run once Windows Installer's closing step has begun, while the package still reports progress;
    /// the setup cannot tell when in it the commit falls.</summary>
    public Action? OncePackageCommitted { get; set; }

    /// <summary>Run once that package has done its work, before Burn's next question.</summary>
    public Action? AsPackageEnds { get; set; }

    /// <summary>The question of that job the setup answered with a cancel, or null:
    /// after the package has done its work there must be none.</summary>
    public string? CancelledAt { get; private set; }

    /// <summary>What the setup answered when Burn asked, as it rolled the package back, whether to cancel: a rollback must never be
    /// cancelled, or the PC is left half-changed.</summary>
    public bool? RollbackCancelled { get; private set; }

    /// <summary>Whether the setup quit while a job Burn had accepted was still running: a setup must never do that.</summary>
    public bool QuitUnderJob { get; private set; }

    public void Quit(int exitCode)
    {
        QuitWith = exitCode;
        QuitUnderJob = Volatile.Read(ref _applying) > 0;
        if (Answer is { } answer)
        {
            // as Burn does: it shuts down on another thread while this one still owes the setup its answer, or just after
            bool answered = false;
            TaskCompletionSource<bool> down = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Later(s =>
            {
                if (answer == TimeSpan.Zero) { Thread.Sleep(500); }
                BOOTSTRAPPER_SHUTDOWN_ACTION action = default;
                Stopwatch took = Stopwatch.StartNew();
                _ = s.OnShutdown(ref action);
                ShutDownAction = action;
                ShutDown = (Volatile.Read(ref answered) ? "after-answer" : "before-answer")
                    + (took.Elapsed < TimeSpan.FromSeconds(4) ? " freed" : " held");
                _ = down.TrySetResult(true);
                if (!Volatile.Read(ref answered)) { Thread.Sleep(2000); }   // a setup that falls over the lost answer has the time to
                _quit.Set();
            });
            // the pipe is closed (ERROR_BROKEN_PIPE)
            if (down.Task.Wait(answer)) { Marshal.ThrowExceptionForHR(unchecked((int)0x8007006D)); }
            Volatile.Write(ref answered, true);
            return;
        }
        _quit.Set();
    }

    /// <summary>How long Burn takes to answer <c>Quit</c> while it already shuts down (nothing: it shuts down after the answer); a shutdown
    /// that ends first loses the answer. Null for no shutdown.</summary>
    public TimeSpan? Answer { get; set; }

    /// <summary>Whether the setup let the shutdown go on after it had its answer to <c>Quit</c> or before, and at once (freed) or only
    /// after 4 seconds or more (held), or null.</summary>
    public string? ShutDown { get; private set; }


    void IEngine.Log(LogLevel level, string message)
    {
        lock (Log) { Log.Add(message); }
    }

    public string GetVariableVersion(string name) => name == "WixBundleVersion" ? "1.0.0" : string.Empty;

    public int CompareVersions(string version1, string version2) => string.CompareOrdinal(version1, version2);

    // Burn's folder variables end with a backslash; the stand-in's is the usual one,
    // never looked at on this PC (the setup's look at it is a stand-in too)
    public string FormatString(string format) => format.Replace("[ProgramFiles64Folder]", @"C:\Program Files\");

    public bool ContainsVariable(string name) => false;

    // nothing else is asked of Burn by the setup; a call to one of these is a change the stand-in does not know, and says so
    public void CloseSplashScreen() => throw Unknown();
    public bool Elevate(IntPtr hwndParent) => throw Unknown();
    public int PackageCount => 1;
    public string EscapeString(string input) => throw Unknown();
    public bool EvaluateCondition(string condition) => throw Unknown();
    public long GetVariableNumeric(string name) => throw Unknown();
    public SecureString GetVariableSecureString(string name) => throw Unknown();
    // only a removal that starts a second setup, or that second setup, asks for these two
    public string GetVariableString(string name) => name switch
    {
        "WixBundleProviderKey" when ProviderKey is { } key => key,
        "WixBundleSourceProcessPath" when StartedFrom is { } file => file,
        _ => throw Unknown(),
    };

    /// <summary>The bundle's provider key, or null when the setup must not ask for it.</summary>
    public string? ProviderKey { get; set; }

    /// <summary>The file the setup was started from, or null when the setup must not ask for it.</summary>
    public string? StartedFrom { get; set; }

    /// <summary>Whether the setup asked for a look at the PC.</summary>
    public bool Detected { get; private set; }

    /// <summary>What the setup answered to Burn's shutdown.</summary>
    public BOOTSTRAPPER_SHUTDOWN_ACTION? ShutDownAction { get; private set; }
    public string GetRelatedBundleVariable(string bundleId, string name) => throw Unknown();
    public void LaunchApprovedExe(IntPtr hwndParent, string approvedExeForElevationId, string arguments) => throw Unknown();
    public void LaunchApprovedExe(IntPtr hwndParent, string approvedExeForElevationId, string arguments, int waitForInputIdleTimeout) =>
        throw Unknown();
    public void SetUpdate(string localSource, string downloadSource, long size, UpdateHashType hashType, string hash,
        string updatePackageId) => throw Unknown();
    public void SetUpdateSource(string url, string authorizationHeader) => throw Unknown();
    public void SetLocalSource(string packageOrContainerId, string payloadId, string path) => throw Unknown();
    public void SetDownloadSource(string packageOrContainerId, string payloadId, string url, string user, string password,
        string authorizationHeader) => throw Unknown();
    public void SetVariableNumeric(string name, long value) => throw Unknown();
    public void SetVariableString(string name, SecureString value, bool formatted) => throw Unknown();
    public void SetVariableString(string name, string value, bool formatted)
    {
        // an addition is set before the plan reads the variables, and is never a formatted string
        if (_planned || formatted) { throw new InvalidOperationException("set too late, or formatted: " + name); }
        Variables[name] = value;
    }

    public void SetVariableVersion(string name, string value) => throw Unknown();
    public int SendEmbeddedError(int errorCode, string message, int uiHint) => throw Unknown();
    public int SendEmbeddedProgress(int progressPercentage, int overallPercentage) => throw Unknown();

    private static NotSupportedException Unknown() => new("The stand-in engine does not do this; the setup asked for something new.");
}

/// <summary>The command line Burn gives the setup: the action and how much is shown.</summary>
internal sealed class StandInCommand(LaunchAction action, Display display, RelationType relation = RelationType.None,
    string commandLine = "", ResumeType resume = ResumeType.None) : IBootstrapperCommand
{
    public LaunchAction Action => action;
    public Display Display => display;
    public BundleScope Scope => BundleScope.Default;
    public string CommandLine => commandLine;
    public int CmdShow => 1;   // SW_SHOWNORMAL
    public ResumeType Resume => resume;
    public IntPtr SplashScreen => IntPtr.Zero;
    public RelationType Relation => relation;
    public bool Passthrough => false;
    public string LayoutDirectory => string.Empty;
    public string BootstrapperWorkingFolder => string.Empty;
    public string BootstrapperApplicationDataPath => string.Empty;
    public IMbaCommand ParseCommandLine() => throw new NotSupportedException("The setup does not read its command line.");
}
