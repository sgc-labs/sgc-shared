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

/// <summary>
/// The setup program inside the WiX setup .exe: it answers Burn, WiX's engine, and drives <see cref="SetupWindow"/>.
/// <para>The window has its own thread, as WPF on Burn's fails with RPC_E_CHANGED_MODE; so <c>Main</c> must not be <c>[STAThread]</c>. Burn
/// applies only with a window handle, so a quiet run makes the window too and never shows it.</para>
/// <para>Burn takes a program that ends without quitting as success. So every failure is caught, the run ends as failed unless something
/// else was decided, and it always quits.</para>
/// <para>This file holds the run's state, what a test stands in for, and the run from its start to the code it quits with. The others are
/// named for what they do: the window's thread, its buttons, the check of the PC, the job and its end.</para>
/// </summary>
public sealed partial class SetupApplication : BootstrapperApplication
{
    private const int Undecided = int.MinValue;   // Burn's codes are HRESULTs and Windows' error numbers, never this one
    private volatile SetupFacts _facts;   // its words are put in again by LookAgain
    // .NET Framework 4.8 has only the form with a type
    private readonly TaskCompletionSource<bool> _uiReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _over = new(TaskCreationOptions.RunContinuationsAsynchronously);   // CloseWindow was called
    private readonly object _gate = new();   // orders the window's end (WindowGone) against what Burn's thread decides (Decide, Finish)
    private IBootstrapperCommand? _command;
    private volatile Dispatcher? _ui;
    private volatile SetupWindow? _window;
    private IntPtr _handle;
    private bool _quiet, _passive, _thisInstalled, _older, _newer;
    private bool _decisionMade;   // Decide has read the window's state, so the window's end is WindowGone's to act on (under _gate)
    private volatile bool _noScreens;   // a layout or cache run: the window's screens are about installing, so none is shown
    private bool _decidedWithoutWindow;   // Decide read that the window had already failed, and acts on that itself (under _gate)
    private volatile bool _decided;   // anything Decide started is started
    private volatile bool _started;   // a job was asked of Burn: from now on the run ends through Finish
    private volatile bool _windowFailed;   // the window could not be made, or its thread has ended (under _gate)
    private volatile bool _cancel;
    private volatile bool _finishing;   // the job is over and what follows it is being done: nothing ends the run until it is (under _gate)
    private volatile bool _changeBegan;   // Windows began changing the PC, and an app's MSI may have closed the app
    private volatile bool _seenPassive;   // a passive run the app started: somebody is there to see its last page
    private volatile bool _byTheApp;   // the person has already chosen to install (SetupFlow.ByTheApp)
    private volatile bool _tooLate;   // from then on Cancel does nothing (under _gate)
    private volatile bool _cancelPassedOn;   // a late press is not passed on, and stops nothing
    private volatile TaskCompletionSource<bool>? _quit;   // made as the run quits, done once Burn has answered (OnShutdown)
    private volatile bool _shuttingDown;   // Burn shuts down
    private bool _cancelSaid;   // the log has its line on a cancel passed on while the package runs (Burn's thread only)
    private volatile bool _withoutWindow;   // .NET Framework 4.8 is missing and the run is a removal: the window is never begun
    private string _ourVersion = string.Empty;
    private volatile SetupJob _job;
    private IReadOnlyList<bool>? _shown;   // the choices as the Options showed them
    private bool? _removeToo;   // SetupFacts.Removal: what the person decided on the Remove page; null when nobody was asked
    private SetupPicks? _wanted;   // SetupFacts.Choice: as the page showed it, and as it stood when the person said go
    private SetupJob _decidedJob;   // the job detection decided on, before any button changed it
    private volatile int _exit = Undecided;
    private volatile bool _retrying;   // the person has said go already, so Decide starts the same job by itself
    private bool _jobKnown;   // a check of the PC has said which job this is (under _gate)
    private SetupJob _retryJob;   // the job the page that offered Try again was about

    private SetupApplication(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        SetupScreens.CheckEarlier(facts);
        // a missing page would otherwise fail later, on the window's thread, and leave the progress page on show
        SetupScreens.CheckMidJobWords(facts.Words);
        facts.Options?.Check();
        facts.Removal?.Check();
        facts.CheckPages();
        facts.CheckProgram();
        _facts = facts;
        EndApp = path => EnderFor(facts, new Sgc.Core.WindowsProcessTable()).EndRunning(path, TimeSpan.FromSeconds(10));
    }

    /// <summary>With a stand-in for Burn's engine and command line, run in this process (tests/Sgc.Setup.Net48Run).</summary>
    internal SetupApplication(SetupFacts facts, IEngine engine, IBootstrapperCommand command) : this(facts) =>
        OnCreate(new CreateEventArgs(engine, command));

    /// <summary>Called at named points, where a test makes something happen; null in a real run.</summary>
    internal Action<string>? Fault { get; set; }

    /// <summary>Windows' own message box, which needs nothing of WPF, since WPF may be what failed. A test's stand-in.</summary>
    internal Action<string, string> Notice { get; set; } = (text, title) =>
        _ = NativeMethods.MessageBoxW(IntPtr.Zero, text, title, NativeMethods.MessageBoxOkError);

    /// <summary>The same for something that is no fault: the options <c>/?</c> asks for. A test's stand-in.</summary>
    internal Action<string, string> Tell { get; set; } = (text, title) =>
        _ = NativeMethods.MessageBoxW(IntPtr.Zero, text, title, NativeMethods.MessageBoxOkInformation);

    /// <summary>The PC's .NET Framework <c>Release</c> value, or null when there is none. A test's stand-in.</summary>
    internal Func<int?> FrameworkRelease { get; set; } = FrameworkCheck.ReadRelease;

    /// <summary>A yes-or-no question before the window exists, in Windows' own message box. True for Yes. A test's stand-in.</summary>
    internal Func<string, string, bool> Ask { get; set; } = (text, title) =>
        NativeMethods.MessageBoxW(IntPtr.Zero, text, title, NativeMethods.MessageBoxYesNoWarningNoFirst) == NativeMethods.IdYes;

    /// <summary>
    /// Starts a program or opens a page as the person signed in, never with the setup's own rights. It waits at most
    /// <see cref="Sgc.Core.UnelevatedShell.Wait"/>. A test's stand-in.
    /// </summary>
    internal Func<string, Sgc.Core.ShellStartResult> OpenAsThePerson { get; set; } = target => Sgc.Core.UnelevatedShell.Open(target);

    /// <summary>Whether the app's program is there to open once a job ends. A test's stand-in.</summary>
    internal Func<string, bool> ProgramThere { get; set; } = System.IO.File.Exists;

    /// <summary>Whether files in the app's folder wait for a restart. A test's stand-in.</summary>
    internal Func<string, bool> RestartWaits { get; set; } = PendingRestart.WaitsForFilesIn;

    /// <summary>Whether the restart takes files out of the app's folder. A test's stand-in.</summary>
    internal Func<string, bool> RestartTakesFiles { get; set; } = PendingRestart.LosesFilesIn;

    /// <summary>
    /// Deletes the person's file of window places, by the app's name. A test's stand-in, so that no real profile is touched.
    /// </summary>
    internal Action<string, Action<string>> RemovePlaces { get; set; } = Sgc.Core.WindowPlacesFile.RemoveForThisPerson;

    /// <summary>
    /// Ends every running copy of the program at the path that this process may end, in at most 10 seconds, and says how many. A test's
    /// stand-in.
    /// </summary>
    internal Func<string, int> EndApp { get; set; }

    /// <summary>With <see cref="SetupFacts.OneCopyName"/>, the app's copy in this session is asked to close first.</summary>
    internal static Sgc.Core.InstalledAppEnder EnderFor(SetupFacts facts, Sgc.Core.IProcessTable processes) =>
        new(processes, closeSignal: facts.OneCopyName is { Length: > 0 } name ? new Sgc.Core.AppCloseSignal(name) : null);

    /// <summary>The person's choice as it stands, or null when Windows will not say. A test's stand-in.</summary>
    internal Func<SetupChoice, bool?> ReadChoice { get; set; } = PersonChoice.Read;

    /// <summary>The choice, what the person chose, the installed program and whether a restart is needed. A test's stand-in.</summary>
    internal Func<SetupChoice, bool, string, bool, ChoiceSave> SaveChoice { get; set; } = PersonChoice.Save;

    /// <summary>Given the window before it is shown, so that a test run can keep it off every screen.</summary>
    internal Action<SetupWindow>? BeforeShow { get; set; }

    /// <summary>Whether the window's desktop is the one on show. Null asks Windows; a test run has its own answer.</summary>
    internal Func<bool>? DesktopOnShow { get; set; }

    /// <summary>Brings the window to the front, where Windows allows it.</summary>
    internal Func<SetupWindow, bool> ComeForward { get; set; } = window => window.Activate();

    /// <summary>For the tests.</summary>
    internal void RunHere() => Run();

    /// <summary>For the tests, on the window's thread.</summary>
    internal void Press(SetupButton button) => OnPressed(button);

    /// <summary>The whole of an app's setup program's <c>Main</c>, which must not be <c>[STAThread]</c>.</summary>
    /// <param name="facts">The app's name, mark and words.</param>
    public static void Run(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ManagedBootstrapperApplication.Run(new SetupApplication(facts));
    }

    /// <inheritdoc />
    protected override void OnCreate(CreateEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnCreate(args);
        _command = args.Command;
    }

    /// <inheritdoc />
    protected override void Run()
    {
        try
        {
            Display display = _command?.Display ?? Display.Full;
            _quiet = display is not (Display.Full or Display.Passive);
            _passive = display == Display.Passive;
            _ourVersion = engine.GetVariableVersion("WixBundleVersion");
            // Burn takes up an unfinished run by itself at the next sign-in, with the same command line, and nobody has just pressed Update
            // then
            bool appStarted = _command?.Resume is ResumeType.None or ResumeType.Arp
                && Sgc.Core.SetupStart.IsByTheApp(_command?.CommandLine);
            _byTheApp = display == Display.Full && appStarted;
            _seenPassive = _passive && appStarted;
            Log($"display {display}, action {_command?.Action}, version {_ourVersion}{(_byTheApp ? ", started by the app" : "")}");
            if (SecondSetup.IsSecond(_command?.CommandLine))
            {
                _second = true;
                RunSecond();
                return;   // the run quits with 0 (finally)
            }
            if (_command?.Action == LaunchAction.Help)
            {
                // /?, /h or /help: nothing is looked at or changed
                _exit = 0;
                if (!_quiet) { Tell(_facts.Words.Switches, _facts.AppName); }
                return;   // the run quits with 0 (finally)
            }
            // copying the setup's files: the screens are about installing, so none is shown
            _noScreens = _command?.Action is LaunchAction.Layout or LaunchAction.Cache;
            // Without 4.8 there can be no window. A removal goes on, so the app can always be taken off; anything else stops. Only a run
            // with the window says what is missing, so nothing can hold a quiet or passive run open
            int? release = FrameworkRelease();
            if (FrameworkCheck.IsMissing(release))
            {
                string value = release is int r ? r.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none";
                if (_command?.Action is LaunchAction.Uninstall or LaunchAction.UnsafeUninstall)
                {
                    Log($".NET Framework 4.8 is missing (Release {value}): removes without the window");
                    _withoutWindow = true;
                }
                else
                {
                    _exit = SetupFlow.FrameworkMissing;
                    Log($".NET Framework 4.8 is missing (Release {value}): stops, nothing changed");
                    if (display == Display.Full) { AskForFramework(); }
                    return;   // the run quits with FrameworkMissing (finally)
                }
            }
            Thread ui = new(GuardedWindowThread) { Name = "Setup window", IsBackground = false };
            ui.SetApartmentState(ApartmentState.STA);
            ui.Start();
            _uiReady.Task.Wait();
            try { engine.Detect(); }
            catch
            {
                CloseWindow();   // the window's thread ends, so this program can end after it quits
                throw;
            }
            // a last guard, as every way a run can end calls CloseWindow: with the window gone and nothing left to do, nobody else would
            // end it
            while (!_over.Task.Wait(250))
            {
                if (!ui.IsAlive && _decided && !_finishing && (!_started || _exit != Undecided))
                {
                    TryLog("the window is gone and nothing is left to wait for");
                    break;
                }
            }
            _ = ui.Join(TimeSpan.FromSeconds(30));   // the window closing; the code to quit with is known either way
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("the run failed: " + e);
        }
        finally
        {
            // a run nothing decided failed
            int exit = _exit != Undecided ? _exit : _windowFailed ? SetupFlow.WindowFailed : SetupFlow.InstallFailure;
            TryLog($"ends with {exit}");
            TaskCompletionSource<bool> quit = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _quit = quit;
            try { engine.Quit(exit); }
            catch (Exception e) when (_shuttingDown && e is not OutOfMemoryException) { }   // Burn shuts down: only its answer was lost
            finally { _ = quit.TrySetResult(true); }
        }
    }

    /// <summary>
    /// Holds Burn's shutdown until its answer to <c>Quit</c> is here. Burn (WiX 7.0.1, <c>baengine.cpp</c>,
    /// <c>bootstrapperapplication.cpp</c>) shuts down on another thread and then closes the pipe the answer goes through: closed too early,
    /// the setup program or Burn can crash after a job that went well.
    /// </summary>
    protected override void OnShutdown(ShutdownEventArgs args)
    {
        _shuttingDown = true;
        _ = _quit?.Task.Wait(TimeSpan.FromSeconds(5));
        base.OnShutdown(args);
        // the engine's own clean-up looks at the PC and may start a removal
        if (_second) { args.Action = BOOTSTRAPPER_SHUTDOWN_ACTION.SkipCleanup; }
    }

    // nobody waits on a window that will never be told to close
    private void Guarded(Action act)
    {
#pragma warning disable CA1031   // every exception ends the run; out of memory is thrown on after
        try { act(); }
        catch (Exception e)
        {
            TryLog("failed: " + e);
            if (_exit == Undecided) { _exit = _cancel ? SetupFlow.Cancelled : SetupFlow.InstallFailure; }   // what was decided stands
            CloseWindow();
            if (e is OutOfMemoryException) { throw; }
        }
#pragma warning restore CA1031
    }

    private string ProgramFile => System.IO.Path.Combine(engine.FormatString("[ProgramFiles64Folder]"), _facts.ProgramPath);

    private string AppFolder =>
        System.IO.Path.Combine(engine.FormatString("[ProgramFiles64Folder]"), _facts.ProgramPath.Split('\\')[0]);

    private void Log(string message) => engine.Log(LogLevel.Standard, "Setup window: " + message);

    // for what is written while something is failing: a log that fails too must not turn that into an exception nobody catches
    private void TryLog(string message)
    {
#pragma warning disable CA1031   // nothing a failed log line could do is worth more than the failure being handled
        try { Log(message); }
        catch (Exception) { }
#pragma warning restore CA1031
    }
}
