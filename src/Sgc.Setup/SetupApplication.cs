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

/// <summary>The setup program inside the WiX setup .exe: it answers Burn, WiX's engine, which detects, installs and removes, and drives <see cref="SetupWindow"/>.
/// Only the app's MSI changes the PC, except <see cref="CloseTheApp"/>, which runs in every run, so a quiet run (<c>/quiet</c>, as winget uses) does the same as one with the window.
/// <para>The window runs on its own thread: <c>Main</c> must not be <c>[STAThread]</c> (WPF on Burn's thread fails with RPC_E_CHANGED_MODE). Burn (WiX 7.0.1, <c>ExternalEngineApply</c>)
/// refuses to apply without a valid window handle, so the window is made even in a quiet run, never shown; failing that, <see cref="HiddenOwner"/> stands in.</para>
/// <para>It fails closed, since Burn takes a program that ends without quitting as success (0): window-thread failures are caught before WPF is touched, the run
/// ends as a failure unless decided, it always quits, and the window's end ends the run (<see cref="WindowGone"/>). A failed window stops every job but a removal
/// (<see cref="SetupFlow.GoesOnWithoutTheWindow"/>). A started job ends only through <see cref="Finish"/>; closing the window asks Burn to cancel.</para></summary>
public sealed class SetupApplication : BootstrapperApplication
{
    private const int Undecided = int.MinValue;   // no code a run ends with: Burn's are HRESULTs and Windows' error numbers, never this one
    private volatile SetupFacts _facts;   // its words are put in again by LookAgain
    private readonly TaskCompletionSource<bool> _uiReady = new(TaskCreationOptions.RunContinuationsAsynchronously);   // not an event: nothing to dispose; <bool>, the one form .NET Framework 4.8 has too
    private readonly TaskCompletionSource<bool> _over = new(TaskCreationOptions.RunContinuationsAsynchronously);   // the run is over: CloseWindow was called
    private readonly object _gate = new();   // orders the window's end (WindowGone) against what Burn's thread decides (Decide, Finish)
    private IBootstrapperCommand? _command;
    private volatile Dispatcher? _ui;
    private volatile SetupWindow? _window;
    private IntPtr _handle;
    private bool _quiet, _passive, _thisInstalled, _older, _newer;
    private bool _decisionMade;   // Decide has read the window's state, so the window's end is WindowGone's to act on (under _gate)
    private volatile bool _noScreens;   // a layout or cache run: the window's screens are about installing, so none is shown
    private bool _decidedWithoutWindow;   // Decide read that the window had already failed, and acts on that itself (under _gate)
    private volatile bool _decided;   // Decide has finished: anything it started is started
    private volatile bool _started;   // a job was asked of Burn: from now on the run ends through Finish
    private volatile bool _windowFailed;   // the window could not be made, or its thread has ended (under _gate)
    private volatile bool _cancel;
    private volatile bool _finishing;   // the job is over and what follows it is being done: nothing ends the run until it is (under _gate)
    private volatile bool _changeBegan;   // Burn began running a package: Windows began changing the PC, and an app's MSI may have closed the app
    private volatile bool _seenPassive;   // a passive run the app started: somebody is there to see its last page
    private volatile bool _byTheApp;   // the app started this run and its window is on show: the person has already chosen to install (SetupFlow.ByTheApp)
    private volatile bool _tooLate;   // Windows Installer began its closing step, the package ended, or a removal's package began: from then on Cancel does nothing (under _gate)
    private volatile bool _cancelPassedOn;   // Burn or Windows Installer was told to cancel: pressed is not enough, a late press stops nothing
    private volatile TaskCompletionSource<bool>? _quit;   // made as the run quits, done once Burn has answered (OnShutdown)
    private volatile bool _shuttingDown;   // Burn shuts down
    private bool _cancelSaid;   // the log has its line on a cancel passed on while the package runs (Burn's thread only)
    private volatile bool _withoutWindow;   // .NET Framework 4.8 is missing and the run is a removal: the window is never begun
    private string _ourVersion = string.Empty;
    private volatile SetupJob _job;
    private IReadOnlyList<bool>? _shown;   // the choices as the Options showed them; null when none were offered
    private bool? _removeToo;   // SetupFacts.Removal: what the person decided on the Remove page; null when nobody was asked
    private SetupPicks? _wanted;   // SetupFacts.Choice: as the page showed it, and as it stood when the person said go
    private SetupJob _decidedJob;   // the job detection decided on, before any button changed it
    private volatile int _exit = Undecided;
    private volatile bool _retrying;   // Try again was pressed: when the check that follows finds the same job and nothing against it, Decide starts it, as the person has said go already
    private bool _jobKnown;   // a check of the PC has said which job this is (under _gate)
    private SetupJob _retryJob;   // the job the page that offered Try again was about

    private SetupApplication(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        SetupScreens.CheckEarlier(facts);
        SetupScreens.CheckMidJobWords(facts.Words);   // a missing page would otherwise fail later, on the window's thread, and leave the progress page on show
        facts.Options?.Check();
        facts.Removal?.Check();
        facts.CheckPages();
        _facts = facts;
        EndApp = path => EnderFor(facts, new Sgc.Core.WindowsProcessTable()).EndRunning(path, TimeSpan.FromSeconds(10));
    }

    /// <summary>For the tests (tests/Sgc.Setup.Net48Run): the setup with a stand-in for Burn's engine and command line, run in this process.</summary>
    internal SetupApplication(SetupFacts facts, IEngine engine, IBootstrapperCommand command) : this(facts) => OnCreate(new CreateEventArgs(engine, command));   // as Burn starts it

    /// <summary>
    /// For the tests: called at named points (application, window, run, detect on their threads; ready, refused, working and done on the window's thread, as those screens are
    /// shown) where a test makes something happen; null in a real run.
    /// </summary>
    internal Action<string>? Fault { get; set; }

    /// <summary>How a person is told the window could not open: Windows' own message box, which needs nothing of WPF, since WPF may be what failed. For the tests, a stand-in.</summary>
    internal Action<string, string> Notice { get; set; } = (text, title) => _ = NativeMethods.MessageBoxW(IntPtr.Zero, text, title, NativeMethods.MessageBoxOkError);

    /// <summary>How a person is told something that is no fault (the options <c>/?</c> asks for): Windows' own message box, with the information mark. For the tests, a stand-in.</summary>
    internal Action<string, string> Tell { get; set; } = (text, title) => _ = NativeMethods.MessageBoxW(IntPtr.Zero, text, title, NativeMethods.MessageBoxOkInformation);

    /// <summary>
    /// The PC's .NET Framework <c>Release</c> value, or null when there is none (<see cref="FrameworkCheck.ReadRelease"/>). For the tests, a stand-in, so a PC without
    /// .NET Framework 4.8 can be played on one that has it.
    /// </summary>
    internal Func<int?> FrameworkRelease { get; set; } = FrameworkCheck.ReadRelease;

    /// <summary>
    /// Asks a yes-or-no question before the window exists, using Windows' own Yes/No message box,
    /// which needs nothing of WPF. Returns true for Yes. Tests swap in a stand-in.
    /// </summary>
    internal Func<string, string, bool> Ask { get; set; } = (text, title) => NativeMethods.MessageBoxW(IntPtr.Zero, text, title, NativeMethods.MessageBoxYesNoWarningNoFirst) == NativeMethods.IdYes;

    /// <summary>
    /// Starts a program, or opens a web page or a Settings page, as the person signed in, never with the setup's own rights, and says what became of it
    /// (<see cref="Sgc.Core.UnelevatedShell.Open"/>, which waits at most <see cref="Sgc.Core.UnelevatedShell.Wait"/>). For the tests, a stand-in.
    /// </summary>
    internal Func<string, Sgc.Core.ShellStartResult> OpenAsThePerson { get; set; } = target => Sgc.Core.UnelevatedShell.Open(target);

    /// <summary>Whether a file is there: whether the app's program is there to open once a job ends (<see cref="System.IO.File.Exists"/>). For the tests, a stand-in.</summary>
    internal Func<string, bool> ProgramThere { get; set; } = System.IO.File.Exists;

    /// <summary>Deletes the person's file of window places, by the app's name; the tests give their own, so that none touches the profile of whoever runs them.</summary>
    internal Action<string, Action<string>> RemovePlaces { get; set; } = Sgc.Core.WindowPlacesFile.RemoveForThisPerson;

    /// <summary>
    /// Ends every running copy of the program at the given path that this process may end, and says how many it ended (<see cref="Sgc.Core.InstalledAppEnder"/>,
    /// at most 10 seconds in all). The copy in this session is asked to close first when the app names its one-copy lock (<see cref="SetupFacts.OneCopyName"/>).
    /// For the tests, a stand-in.
    /// </summary>
    internal Func<string, int> EndApp { get; set; }

    /// <summary>The family's ender for <paramref name="facts"/>' app: it asks the app's copy in this session to close first when the app names its one-copy lock.</summary>
    internal static Sgc.Core.InstalledAppEnder EnderFor(SetupFacts facts, Sgc.Core.IProcessTable processes) =>
        new(processes, closeSignal: facts.OneCopyName is { Length: > 0 } name ? new Sgc.Core.AppCloseSignal(name) : null);

    /// <summary>The person's <see cref="SetupChoice"/> as it stands, or null when Windows will not say (<see cref="PersonChoice.Read(SetupChoice)"/>). For the tests, a stand-in.</summary>
    internal Func<SetupChoice, bool?> ReadChoice { get; set; } = PersonChoice.Read;

    /// <summary>
    /// Saves the person's <see cref="SetupChoice"/>: the choice, what they chose, the installed program and whether a restart is needed; answers whether it was
    /// saved, with words for the log (<see cref="PersonChoice.Save"/>). For the tests, a stand-in.
    /// </summary>
    internal Func<SetupChoice, bool, string, bool, ChoiceSave> SaveChoice { get; set; } = PersonChoice.Save;

    /// <summary>For the tests: given the window once it is made and before it is shown, so that a test run can keep it off every screen.</summary>
    internal Action<SetupWindow>? BeforeShow { get; set; }

    /// <summary>For the tests: runs the setup, as Burn's <c>Run</c> does.</summary>
    internal void RunHere() => Run();

    /// <summary>For the tests: a button pressed, on the window's thread.</summary>
    internal void Press(SetupButton button) => OnPressed(button);

    /// <summary>Runs the setup for an app: the whole of its setup program's <c>Main</c>, which must not be <c>[STAThread]</c>.</summary>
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
            // Burn passes on what it does not know itself. A quiet or passive run shows no page to skip and opens no app, so it goes on as if the switch were not there.
            // Nor does it count while an earlier run is unfinished: Burn takes that up by itself at the next sign-in, with the same command line, and nobody has just pressed
            // Update. A person who has pressed it then sees the page, one press more
            bool appStarted = _command?.Resume is ResumeType.None or ResumeType.Arp && Sgc.Core.SetupStart.IsByTheApp(_command?.CommandLine);
            _byTheApp = display == Display.Full && appStarted;
            _seenPassive = _passive && appStarted;
            Log($"display {display}, action {_command?.Action}, version {_ourVersion}{(_byTheApp ? ", started by the app" : "")}");
            if (_command?.Action == LaunchAction.Help)
            {
                // /?, /h or /help: the options, in Windows' own message box, and nothing else; no window is begun and nothing is looked at or changed
                _exit = 0;
                if (!_quiet) { Tell(_facts.Words.Switches, _facts.AppName); }
                return;   // the run quits with 0 (finally)
            }
            // copying the setup's files (layout; cache, which only another program asks for): the window's screens are about installing, so it is never shown.
            // It is still made, since Burn applies only with a window (WindowThread)
            _noScreens = _command?.Action is LaunchAction.Layout or LaunchAction.Cache;
            // before the window's thread is begun: the window is built for .NET Framework 4.8, so without it the window is not begun. A removal
            // goes on without it, as it does when its window fails (SetupFlow.GoesOnWithoutTheWindow), so the app can always be taken off. Anything else stops,
            // changing nothing: a quiet or passive run asks nothing, so nothing can hold it open, and only a run with the window says what is missing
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
            // until the run is over: every way it can end calls CloseWindow, the window's own end included (WindowGone). As a last guard, a run whose window is gone
            // and whose result is known, or that has nothing started, is over too: nobody is left to end it
            while (!_over.Task.Wait(250))
            {
                if (!ui.IsAlive && _decided && !_finishing && (!_started || _exit != Undecided)) { TryLog("the window is gone and nothing is left to wait for"); break; }
            }
            _ = ui.Join(TimeSpan.FromSeconds(30));   // the window closing; the code to quit with is known either way
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("the run failed: " + e);
        }
        finally
        {
            // a run nothing decided failed: never success
            int exit = _exit != Undecided ? _exit : _windowFailed ? SetupFlow.WindowFailed : SetupFlow.InstallFailure;
            TryLog($"ends with {exit}");
            TaskCompletionSource<bool> quit = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _quit = quit;
            try { engine.Quit(exit); }
            catch (Exception e) when (_shuttingDown && e is not OutOfMemoryException) { }   // Burn shuts down: only its answer was lost, and its result no longer depends on this program
            finally { _ = quit.TrySetResult(true); }
        }
    }

    /// <summary>
    /// Holds Burn's shutdown until its answer to <c>Quit</c> is here, for at most 5 seconds. Burn (WiX 7.0.1, <c>baengine.cpp</c>, <c>bootstrapperapplication.cpp</c>)
    /// answers on one thread and shuts down on another, which closes the pipe the answer goes through soon after this returns: closed too early, the setup
    /// program or Burn itself can crash after a job that went well.
    /// </summary>
    protected override void OnShutdown(ShutdownEventArgs args)
    {
        _shuttingDown = true;
        _ = _quit?.Task.Wait(TimeSpan.FromSeconds(5));
        base.OnShutdown(args);
    }

    // an exception escaping the window's thread would end the program, which Burn takes as success. Nothing of WPF is named here,
    // so WPF failing to load (when WindowThread is compiled) is caught too
    private void GuardedWindowThread()
    {
#pragma warning disable CA1031   // every exception, out of memory too: the point is to fail closed, not to keep going
        try
        {
            if (_withoutWindow) { TryLog("no window: .NET Framework 4.8 is missing"); }   // ends as a window that failed: a removal goes on under a hidden window of Windows' own
            else { WindowThread(); }
        }
        catch (Exception e) { TryLog("the window's thread failed: " + e); }
        finally
        {
            _ = _uiReady.TrySetResult(true);
            try { WindowGone(); }
            catch (Exception e)
            {
                TryLog("ending the run without its window failed: " + e);
                _ = _over.TrySetResult(true);
            }
        }
#pragma warning restore CA1031
    }

    [MethodImpl(MethodImplOptions.NoInlining)]   // compiled on its own, inside GuardedWindowThread's try
    private void WindowThread()
    {
        Fault?.Invoke("application");
        Application app = new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _ui = Dispatcher.CurrentDispatcher;
        app.DispatcherUnhandledException += OnWindowFailure;
        IDisposable? look = null;
        try
        {
            try
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml") });
                TextScale.Watch();
                look = BrandTheme.FollowWhile(app.Resources);
                Fault?.Invoke("window");
                SetupWindow window = new(_facts);
                window.Pressed += OnPressed;
                window.LinkPressed += OpenPage;
                window.Closed += (_, _) => OnClosed();
                _handle = new WindowInteropHelper(window).EnsureHandle();   // Burn applies only with a window, shown or not
                _window = window;
                BeforeShow?.Invoke(window);
                if (!_quiet && !_noScreens) { window.Show(); }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // the window could not be made: a removal goes on without it, so Windows' Apps list can still take the app off (the crash case); any other
                // job a person asked for stops before it changes anything, since the window is where they see what it does and say yes (Decide)
                TryLog("the window could not be made: " + e);
                _window = null;
                lock (_gate) { _windowFailed = true; }
            }
            _ = _uiReady.TrySetResult(true);
            Fault?.Invoke("run");
            app.Run();
        }
        finally { look?.Dispose(); }
    }

    // closed by CloseWindow, which lets go of the window first: nothing to do. Closed by the person or by Windows (a session end closes it
    // despite OnClosing's no): cancel or end the run (CancelOrClose)
    private void OnClosed()
    {
        if (_window is null) { return; }
        _window = null;
        CancelOrClose();
    }

    // Cancel, the close box or Windows closing the window. Before a job starts: the run ends cancelled (or with the refusal on show). While one runs:
    // Burn is asked to cancel at its next progress report, rolls back, and the run ends through Finish; once Windows Installer has begun its closing
    // step, or a removal's package has begun, the press is let go and the job is finished (TooLateToCancel). After it finished, its code stands; while Finish
    // is still working there is nothing to cancel, so the press is let go. Under _gate with Begin, so no job starts after a cancel and a cancel
    // never quits under a started job
    private void CancelOrClose()
    {
        bool close = true, late = false;
        lock (_gate)
        {
            if (!_started) { if (_exit == Undecided) { _exit = SetupFlow.Cancelled; } }
            else if (_exit == Undecided) { late = _tooLate; _cancel |= !late; close = false; }
            else { close = !_finishing; }
        }
        if (late) { TryLog("Cancel, or the close box, came too late to stop the job: it goes on to its end"); }
        if (close) { CloseWindow(); }
        else { OnWindow(w => { if (_exit == Undecided && (!_tooLate || _cancelPassedOn)) { w.Cancelling(); } }); }   // Burn may take some seconds to stop: say that the press was heard, unless it stops nothing or the job is over by now
    }

    // the window's thread ended (failed, shut down by Windows, or after CloseWindow): settle whatever the run waited on the window for.
    // Under _gate, so Decide and Finish on Burn's thread see either the window or its end, never neither
    private void WindowGone()
    {
        _window = null;
        bool goOn = false, stop = false, close = false;
        lock (_gate)
        {
            if (_over.Task.IsCompleted) { return; }   // the run is over, and the window closed with it: that is no failure
            _windowFailed = true;
            if (!_decisionMade || _decidedWithoutWindow || _quiet || _passive || _noScreens) { return; }   // Decide still to come, or it knew and acts itself; or the window was never asked for
            if (_started) { close = _exit != Undecided && !_finishing; }   // a job that finished ends now with its code; one still running, or finishing, ends through Finish
            else if (_exit != Undecided) { close = true; }   // a refusal on show: its code stands
            else if (_job == _decidedJob && SetupFlow.GoesOnWithoutTheWindow(_job)) { goOn = true; }   // a removal, as Decide would have done without the window
            else { stop = true; }
        }
        if (close) { CloseWindow(); }
        else if (goOn) { TryLog("the window is gone: the removal goes on without it"); Guarded(() => Begin()); }
        else if (stop) { Guarded(StopWithoutTheWindow); }
    }

    // log what the window throws and go on: a broken window must never stop a removal. A graphics driver failure
    // (UCEERR_RENDERTHREADFAILURE, 0x88980406) switches WPF to software drawing, which every PC can do
    private void OnWindowFailure(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TryLog("the window failed: " + e.Exception);
        if (e.Exception is COMException { HResult: unchecked((int)0x88980406) }) { RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; }
        e.Handled = true;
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
        Log($"found {args.ProductCode} {args.Version} ({args.Operation}, {(args.PerMachine ? "for the whole PC" : "for one person")}){(earlier ? ": an earlier version this replaces" : "")}");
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

    // a failure in what Burn calls ends the run as a failure: nobody waits on a window, shown or not, that will never be told to close. Out of memory too, which
    // is then passed on
    private void Guarded(Action act)
    {
#pragma warning disable CA1031   // every exception ends the run; out of memory is thrown on after
        try { act(); }
        catch (Exception e)
        {
            TryLog("failed: " + e);
            if (_exit == Undecided) { _exit = _cancel ? SetupFlow.Cancelled : SetupFlow.InstallFailure; }   // what was decided stands: an install that finished stays finished; a cancel stays one
            CloseWindow();
            if (e is OutOfMemoryException) { throw; }
        }
#pragma warning restore CA1031
    }

    private void Decide(int status)
    {
        Fault?.Invoke("detect");
        if (Ended()) { TryLog("the run was ended while checking: nothing more is done"); return; }   // cancelled on Checking, before Burn finished
        LaunchAction requested = _command?.Action ?? LaunchAction.Install;
        if (status < 0)
        {
            // the PC could not be looked at: the page that says so is about what was asked for, or, after Try again, the job it was
            lock (_gate) { if (!_jobKnown) { _job = SetupFlow.JobFor(new SetupDetection(requested, false, false, false, false)); } }
            Finish(status, false);   // keeps a cancel that came first
            return;
        }
        if (requested is LaunchAction.Help or LaunchAction.Unknown)
        {
            // Help ended in Run; Burn gives no Unknown (with no action asked, it asks for an install), but should one come, nothing is done
            lock (_gate) { if (_exit == Undecided) { _exit = 0; } }
            CloseWindow();
            return;
        }
        if (requested is LaunchAction.Layout or LaunchAction.Cache)
        {
            // copying the setup's files for later: the window was never shown (Run); Burn's own code ends the run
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
        SetupDetection found = new(requested, _thisInstalled, _older, _newer, WindowsUpdates.MissingOnThisPc(), EarlierInstalls.AnyOnThisPc(_facts.EarlierUpgradeCodes),
            WindowsUpdates.TooOldOnThisPc());
        _job = SetupFlow.JobFor(found);
        if (_retrying && _retryJob == SetupJob.Remove && _thisInstalled) { _job = SetupJob.Remove; }   // a removal asked for on the repair page is tried again as one
        SetupRefusal refusal = SetupFlow.RefusalFor(_job, found);
        Log($"job {_job}, refusal {refusal}");
        bool unseen = _quiet || _passive, failed;
        lock (_gate)
        {
            if (_over.Task.IsCompleted || _exit != Undecided) { return; }   // cancelled while this was being worked out: the cancel stands
            failed = _windowFailed;   // from here on WindowGone sees this decision, and acts on the window's end itself
            _decidedWithoutWindow = failed;
            _decidedJob = _job;
            _jobKnown = true;
            if (refusal != SetupRefusal.None) { _exit = SetupFlow.ExitCodeFor(refusal); }
            _decisionMade = true;
        }
        if (failed && !unseen)
        {
            if (!SetupFlow.GoesOnWithoutTheWindow(_job)) { StopWithoutTheWindow(); return; }
            unseen = true;   // a removal, from Windows' list of installed apps: it goes on without the window
        }
        if (refusal != SetupRefusal.None)
        {
            if (unseen) { CloseWindow(); return; }
            OnWindow(w =>
            {
                w.Present(SetupScreens.For(SetupStep.Refused, _job, refusal, _facts.Words, programThere: refusal == SetupRefusal.NewerInstalled && ProgramThere(ProgramFile)));
                Fault?.Invoke("refused");
            });
            return;
        }
        bool again = _retrying && _job == _retryJob;
        _retrying = false;
        StartedByApp byTheApp = _byTheApp && !unseen ? SetupFlow.ByTheApp(found, ProgramThere(ProgramFile)) : StartedByApp.Ask;
        if (byTheApp == StartedByApp.OpenTheApp) { AlreadyInstalled(); return; }
        if (unseen || byTheApp == StartedByApp.Update) { Begin(); }
        else if (again && (_job != SetupJob.Remove || _facts.Removal is null)) { Begin(_wanted, _removeToo); }   // the person said go before: the same job is started again with what they chose
        else
        {
            _shown = StandingChoices();
            OnWindow(w =>
            {
                w.Offer(_shown);
                w.OfferRemoval(WhatMayStay(), again ? _removeToo != false : true);   // asked again after a failure: what they chose may be what failed
                w.Present(SetupScreens.For(SetupStep.Ready, _job, SetupRefusal.None, _facts.Words));
                Fault?.Invoke("ready");
            });
        }
    }

    // started by the app to update to this version, which is installed already (the person started the update twice, say): nothing is changed. The page
    // of a finished update is true of it, and stays only if the app does not open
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

    // the person's choices as they stand, to show under Options before the job; null when there is nothing to offer. A choice that cannot be read never stops a
    // setup: then nothing is offered at all
    private List<bool>? StandingChoices()
    {
        if (_facts.Options is not { } options || _job != SetupJob.Install) { return null; }   // asked once: an update or a repair leaves it all alone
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

    private sealed record ChoiceToSave(SetupChoice Choice, bool On);

    // what to save: what the person changed, and what the program has to do itself and stands ticked. Every quiet or passive run offers nothing, so saves nothing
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

    // the lines of the choices that could not be saved: where to set each instead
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

    // the licence or the privacy policy, in the person's own browser; the window stays, and shows the address when Windows would not open it
    private void OpenPage(SetupLink link)
    {
        if (_facts.PageOf(link) is not { Length: > 0 } page || _window is not { } window || _ui is not { } ui) { return; }
        window.PageOpening(true);
        _ = Task.Run(() =>
        {
            Sgc.Core.ShellStartResult result = Opened(page);
            _ = ui.BeginInvoke(() =>
            {
                if (_window is not { } w) { return; }
                w.PageOpening(false);
                if (!result.Started) { w.ShowAddress(link); }
            });
        });
    }

    // whether the run was ended (cancelled, or over) before a job started
    private bool Ended()
    {
        lock (_gate) { return _over.Task.IsCompleted || !_started && _exit != Undecided; }
    }

    // no .NET Framework 4.8: tell the person in Windows' own message box; yes opens Microsoft's page for it. The run ends with FrameworkMissing either way
    private void AskForFramework()
    {
        try
        {
            SetupPage say = _facts.Words.FrameworkNeeded;
            if (Ask(say.Headline + Environment.NewLine + Environment.NewLine + say.Line, _facts.AppName)) { _ = Opened(FrameworkCheck.DownloadPage); }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("the message about .NET Framework 4.8 failed: " + e);
        }
    }

    // a job the person was to see, without the window to see it in: nothing is changed, and they are told so in Windows' own message
    private void StopWithoutTheWindow()
    {
        _exit = SetupFlow.WindowFailed;
        TryLog("no window: stops, nothing changed");
        SetupPage say = _facts.Words.WindowFailed;
        try { Notice(say.Headline + Environment.NewLine + Environment.NewLine + say.Line, _facts.AppName); }
        finally { CloseWindow(); }
    }

    // Try again: what the failed or stopped run left is forgotten and the PC is looked at afresh, as Burn requires before another plan (src/burn/engine/core.cpp, CoreDetect
    // resets the detected and planned state; CorePlan refuses to plan after an apply without a new detect), then the same job is started. The PC may have changed meanwhile
    // (an install that rolled back is now nothing, one that did not is now a repair): when the check finds another job, or a refusal, its own page is shown instead
    private void TryAgain()
    {
        lock (_gate)
        {
            if (_finishing || _over.Task.IsCompleted || _exit == Undecided) { return; }   // only a run that has ended, with its page on show
            _retryJob = _job;
            _retrying = _retrying || _started;   // only a job the person said go to starts again by itself, also after a check that failed in between; one never offered is offered now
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
#pragma warning disable CA1031   // whatever the app's look does wrong
        try { return removal.KeptLine(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("could not look for what may go with the app, so it is not asked about and stays: " + e);
            return null;
        }
#pragma warning restore CA1031
    }

    // wanted: the tick boxes of SetupFacts.Options as they stood when the person said go; kept only by the go that starts the job. removeToo: what they decided on
    // the Remove page, no when it had nothing to ask; null when nobody was there to say go
    private void Begin(SetupPicks? wanted = null, bool? removeToo = null)
    {
        lock (_gate)
        {
            if (_started) { return; }   // started already
            if (_over.Task.IsCompleted || _exit != Undecided) { TryLog("the run was ended first: nothing is started"); return; }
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
        if (_job == SetupJob.Remove && _facts.Removal is { } removal && removeToo is { } goes)
        {
            engine.SetVariableString(removal.Variable, goes ? "1" : "0", false);
            TryLog($"to be removed too: {removal.Variable} {(goes ? "yes" : "no")}");
        }
        engine.Plan(SetupFlow.ActionFor(_job), BundleScope.Default);
    }

    // what the person ticked to add, for the bundle to pass to the app's installer. Only what is ticked is set: the bundle declares each variable empty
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
            if (status < 0) { Finish(status, false); return; }
            if (_cancel) { TryLog("cancelled before the job was applied"); Finish(SetupFlow.CancelledStatus, false); return; }
            engine.Apply(Owner());
        });
    }

    // the setup window while it is there, else a hidden one of Windows' own (a quiet removal after WPF failed, or after the window's thread ended):
    // Burn refuses no window and a window that is gone
    private IntPtr Owner()
    {
        if (!_windowFailed && _window is not null && NativeMethods.IsWindow(_handle)) { return _handle; }
        IntPtr owner = HiddenOwner.Get();
        TryLog($"applies under a hidden window of its own: {(owner == IntPtr.Zero ? "it could not be made" : "made")}");
        return owner;
    }

    // whether to cancel at the question being answered; a yes is always given to Burn
    private bool CancelsNow(bool askedByPackage = false)
    {
        bool cancels = SetupFlow.CancelsNow(_cancel, _changeBegan, _tooLate, askedByPackage);
        if (cancels) { _cancelPassedOn = true; }
        return cancels;
    }

    // from here the job can only be finished, so Cancel does nothing and shows as unavailable (the close box and Alt+F4 ask for the same Cancel)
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

    /// <summary>Before Windows' administrator prompt: a cancel already asked for is passed on, so the prompt is not shown for a job the person stopped.</summary>
    protected override void OnElevateBegin(ElevateBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnElevateBegin(args);
        args.Cancel |= CancelsNow();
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
        OnWindow(w => w.Step(_removeToo == true && _facts.Removal is { Working.Length: > 0 } removal ? removal.Working : _facts.Words.Working[_job].Line));
    }

    /// <summary>
    /// Burn begins running or rolling back a package; from here Windows changes the PC. Before a package runs, the app's open copies are ended (<see cref="CloseTheApp"/>),
    /// and the MSI's util:CloseApplication may close the rest. A no to the permission prompt, or a cancel while files are made ready, comes earlier, so then nothing was closed.
    /// </summary>
    protected override void OnExecutePackageBegin(ExecutePackageBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecutePackageBegin(args);
        // a cancel already asked for stops the package before it runs, so nothing has begun. Never cancel a rollback: that would skip it
        // and leave the PC half-changed
        if (args.ShouldExecute) { args.Cancel |= CancelsNow(); }
        if (!args.Cancel || !args.ShouldExecute) { _changeBegan = true; }
        TryLog($"package {args.PackageId}: {(args.Cancel && args.ShouldExecute ? "cancelled before it runs" : args.ShouldExecute ? "runs" : "rolls back")} ({args.Action})");
        if (args.ShouldExecute && !args.Cancel)
        {
            // an app's own removal steps delete what Windows Installer does not put back, so stopping one half-way would bring the app back without it
            if (_job == SetupJob.Remove) { TooLateToCancel("what a removal deletes is not put back"); }
            CloseTheApp();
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
    /// Watches for Windows Installer's closing step, <c>InstallFinalize</c>, which makes the changes and then commits them: a cancel passed on after the commit has Burn
    /// uninstall what was just installed (<see cref="SetupFlow.CancelsNow"/>). Nothing tells of the commit itself, so Cancel ends as that step starts. The first field of
    /// an action's start is its name (Microsoft Learn, "Sending Messages to Windows Installer Using MsiProcessMessage"). An update's earlier release, removed inside the new one's package, sends its own first.
    /// </summary>
    protected override void OnExecuteMsiMessage(ExecuteMsiMessageEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecuteMsiMessage(args);
        if (args.MessageType == InstallMessage.ActionStart && args.Data is { Count: > 0 } data && data[0] == "InstallFinalize") { TooLateToCancel("Windows Installer began its closing step"); }
    }

    /// <summary>
    /// Ends the app's open copies before its package runs, for every job, by exact path (<see cref="Sgc.Core.InstalledAppEnder"/>). In a major upgrade, RemoveExistingProducts
    /// after InstallInitialize removes the earlier release before any deferred step of the new MSI (such as util:CloseApplication's ending step), so only something
    /// that runs before the package can close the app in time. It ends every copy this process may end: all of them in a quiet run as the system, else the person's own;
    /// another account's copy is left to the app's MSI. The copy in this session is first asked to close through the app's own close signal (<see cref="SetupFacts.OneCopyName"/>),
    /// as Close in its tray menu does, so its tray icon goes too, and is ended only if still open after a short wait; Windows' WM_CLOSE would only hide a family app's window
    /// to the tray. No error in this step fails the job.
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
        // during a rollback Burn itself ignores a cancel here and in the execute progress (WiX 7.0.1, src/burn/engine: bacallback.cpp FilterExecuteResult logs
        // MSG_APPLY_CANCEL_IGNORED_DURING_ROLLBACK; apply.cpp passes the answers through BootstrapperApplicationCheckExecuteResult, which turns a cancel in rollback
        // into no action). It passes the files-in-use answer on as it is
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
        if (!_cancelSaid) { _cancelSaid = true; TryLog($"cancel passed on while package {args.PackageId} runs, at {args.ProgressPercentage}%"); }
    }

    /// <summary>
    /// Files the MSI must replace or remove are in use, usually because the app is open. Answers Ignore to both Windows Installer messages, or Cancel once Cancel was
    /// pressed in time (<see cref="SetupFlow.FilesInUseAnswer"/>); it closes and asks nothing. <see cref="CloseTheApp"/> already ended what it may, and an answer here could not end
    /// a copy in another session, so the app's MSI closes the rest (util:CloseApplication) after this message; in a major upgrade, after the previous release's removal.
    /// One app's MSI does so today; every app's is to (docs/decisions.md). "Open" on the last page starts the app again: when the job is done, when a removal stopped
    /// or failed, and when an update or repair was cancelled or failed after it began and the app's program is there.
    /// </summary>
    protected override void OnExecuteFilesInUse(ExecuteFilesInUseEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecuteFilesInUse(args);
        Result answer = SetupFlow.FilesInUseAnswer(args.Source, CancelsNow(askedByPackage: true));
        Log($"files in use ({args.Source}): {string.Join(", ", args.Files)}; answered {answer}, the MSI closes the app itself");
        args.Result = answer;
    }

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
        bool close, passive = _passive && SetupFlow.PassiveCloses(cancelled, status, restartRequired);
        lock (_gate)
        {
            // with the window's end: WindowGone after this sees the code and ends the run; before this, the window is known to be gone here
            bool kept = !_started && _exit != Undecided;   // a cancel on Checking before detection failed: it stands
            if (!kept) { _exit = cancelled ? SetupFlow.Cancelled : SetupFlow.ExitCodeFor(status, restartRequired); }
            // a passive run shows progress and closes itself when done (SetupFlow.PassiveCloses). It stays open on a cancel (Cancel pressed, or a no to the permission
            // prompt, Burn's ERROR_INSTALL_USEREXIT, so someone is there); on a failure, which a closing window would leave looking done (an app that starts its own
            // removal passive would end with no word it is still installed); and on a job that needs a restart
            close = kept || _quiet || _noScreens || _windowFailed || _window is null || !_started && status >= 0;
            _finishing = true;
        }
        TryLog($"finished: status 0x{status:X8}, restart {restartRequired}, cancelled {cancelled}");
        // the job is done, so its page's buttons wait too: a save can take some seconds, and there is nothing left to cancel
        OnWindow(w => w.Waiting(true));
        List<string> notSaved = [];
        try
        {
            // what an earlier Velopack release left in the person's own profile, once a job has changed the PC as asked (never as SYSTEM or elevated: VelopackLeftovers)
            if (_started && !_noScreens && !cancelled && status >= 0 && _facts.EarlierVelopackAppId is { } velopackId) { _ = Sgc.Core.VelopackLeftovers.RemoveForThisPerson(velopackId, TryLog); }
            // where the person's windows were left goes with the app; not when a newer version's setup runs this one to take the old version away
            if (_started && !_noScreens && !cancelled && status >= 0 && _job == SetupJob.Remove && _command?.Relation is not RelationType.Upgrade && _facts.WindowPlacesApp is { } places)
            {
                RemovePlaces(places, TryLog);
            }
            if (_started && !_noScreens && !cancelled && status >= 0 && _job == SetupJob.Remove && _removeToo is null && _command?.Relation is not RelationType.Upgrade && Left() is { } left)
            {
                TryLog("left by the removal: " + left.Said);
                lock (_gate) { if (_exit == 0) { _exit = left.ExitCode; } }
            }
            // saved before the last page is shown, so that closing it cannot end the setup with the choice unsaved, and so that the page can say when it was not
            if (_started && !_noScreens && !cancelled && status >= 0 && _job != SetupJob.Remove && ToSave() is { Count: > 0 } saves)
            {
                OnWindow(w => w.Step(_facts.Options!.Saving));   // the bar is full and a save can take some seconds: the line over it says it is not stuck
                notSaved = Save(saves, restartRequired);
            }
        }
        finally
        {
            lock (_gate)
            {
                _finishing = false;
                close |= _windowFailed || _window is null;   // a window that went while the run finished has no page to show
            }
        }
        SetupStep step = cancelled ? SetupStep.Cancelled : status >= 0 ? SetupStep.Done : SetupStep.Failed;
        int exit = _exit;
        // once Windows began changing the PC, an update or a repair may have closed the app: its page offers to open it again when its program is there, and so does a stopped or failed removal's; looked for after Windows put back what was there
        bool begun = _changeBegan;
        SetupJob job = _job;
        bool programThere = step != SetupStep.Done && (job == SetupJob.Remove || begun && job is (SetupJob.Update or SetupJob.Repair)) && ProgramThere(ProgramFile);
        TryLog($"Windows began changing the PC: {begun}; the program is there to open: {programThere}");
        SetupFacts? seen = null;   // the look that decided that a passive run's page stays, so that page says what was seen then
        if (close || passive)
        {
            seen = Looked(_ => { });
            SetupWords words = (seen ?? _facts).Words;
            SetupScreen Unseen() => SetupScreens.For(step, job, SetupRefusal.None, words, exit, begun, programThere, restartRequired);
            // a passive run closes by itself: only one the app started has somebody there to see the page
            if (close || _command?.Relation is RelationType.Upgrade || !(_seenPassive && _started && step == SetupStep.Done && words.Done.TryGetValue(job, out SetupPage? page) && page.Stays))
            {
                // nobody sees a last page, so the log has its words; not those of an earlier version's setup that a newer one runs to take it off, as the app stays
                if (_started && !_noScreens && _command?.Relation is not RelationType.Upgrade) { LogPage(Unseen); }
                CloseWindow();
                return;
            }
        }
        // an app that started its own update is opened again: updated, and the window closes; or as it was, and the page that says why stays
        bool bringBack = _byTheApp && SetupFlow.BringsTheAppBack(job, step == SetupStep.Done, begun, restartRequired) && ProgramThere(ProgramFile);
        OnWindow(w =>
        {
            w.Waiting(false);
            if (seen is null) { LookAgain(); }   // the job may have changed what the words are about
            else
            {
                w.Use(seen.Words);
                _facts = seen;
            }
            SetupScreen last = SetupScreens.For(step, job, SetupRefusal.None, _facts.Words, exit, begun, programThere, restartRequired);
            w.Present(last);
            LogPage(() => last);
            if (notSaved.Count > 0) { w.SayNotSaved(notSaved); }
            Fault?.Invoke("done");
            if (bringBack) { OpenThenClose(ProgramFile, _facts.AppName, stays: step != SetupStep.Done); }
        });
    }

    private SetupLeft? Left()
    {
#pragma warning disable CA1031   // whatever the app's look does wrong: the removal itself went well
        try { return _facts.LeftByRemoval?.Invoke(); }
        catch (Exception e) when (e is not OutOfMemoryException) { TryLog("could not look for what the removal left: " + e); return null; }
#pragma warning restore CA1031
    }

    /// <summary>For the tests: a link pressed, on the window's thread.</summary>
    internal void PressLink(SetupLink link) => OpenPage(link);

    // the person's answer, on the window's thread
    private void OnPressed(SetupButton button)
    {
        switch (button)
        {
            case SetupButton.Go:
                SetupPicks? wanted = _window?.Picks;
                bool removeToo = _window?.RemovalPicked == true;
                Guarded(() => Begin(wanted, removeToo));   // Burn refusing the plan ends the run, never leaves it on Working
                break;
            case SetupButton.TryAgain: Guarded(TryAgain); break;
            case SetupButton.AskRemove:
                LookAgain();
                _job = SetupJob.Remove;
                _window?.OfferRemoval(WhatMayStay());
                _window?.Present(SetupScreens.For(SetupStep.Ready, _job, SetupRefusal.None, _facts.Words));
                break;
            case SetupButton.Cancel: CancelOrClose(); break;
            // started as the signed-in person (UnelevatedShell): the window's process is elevated when the setup .exe ran as administrator
            case SetupButton.Open: OpenThenClose(ProgramFile, _facts.AppName); break;
            case SetupButton.OpenAppsList: OpenThenClose(AppsListPage, _facts.Words.SettingsName); break;
            case SetupButton.OpenWindowsUpdate: OpenThenClose(WindowsUpdates.SettingsPage, _facts.Words.SettingsName); break;
            default: CloseWindow(); break;
        }
    }

    // Windows' Apps & features page (Microsoft Learn, "Launch the Windows Settings app": ms-settings:appsfeatures), where the earlier install is removed
    private const string AppsListPage = "ms-settings:appsfeatures";

    // Opens it off the window's thread, which keeps answering while the buttons wait, and closes the window only once it has started. When it could not be
    // opened, or Windows had not answered in time, the window stays and says so, with Close: a window that closed would leave the person waiting for nothing.
    // stays: the page is one to read (why the update failed), so it stays as it is whatever became of the start; it offers to open the app itself
    private void OpenThenClose(string target, string name, bool stays = false)
    {
        if (_window is not { } window || _ui is not { } ui) { CloseWindow(); return; }
        window.Waiting(true);
        _ = Task.Run(() =>
        {
            Sgc.Core.ShellStartResult result = Opened(target);
            _ = ui.BeginInvoke(() =>
            {
                if (_window is not { } w) { return; }   // closed while it waited
                if (stays)
                {
                    w.Waiting(false);
                    Fault?.Invoke("opened-again");
                    return;
                }
                if (result.Started) { CloseWindow(); return; }
                w.Present(SetupScreens.NotOpened(w.Screen, name, result.Outcome == Sgc.Core.ShellStartOutcome.TimedOut, _facts.Words));
                w.Waiting(false);
                Fault?.Invoke("not-opened");
            });
        });
    }

    // starts it as the person signed in, and writes what became of it in the log; never throws
    private Sgc.Core.ShellStartResult Opened(string target)
    {
        Sgc.Core.ShellStartResult result;
#pragma warning disable CA1031   // a stand-in that fails is a start that did not happen, never an exception on a thread nobody waits on
        try { result = OpenAsThePerson(target); }
        catch (Exception e) when (e is not OutOfMemoryException) { result = new(Sgc.Core.ShellStartOutcome.Refused, $"did not start {target}: {e.GetType().Name}: {e.Message}"); }
#pragma warning restore CA1031
        TryLog($"open as the person signed in: {result.Outcome}: {result.Detail}");
        return result;
    }

    // the app's words, asked for again as a page of them is about to open (SetupFacts.WordsNow). They are only words: whatever becomes of the look, the page opens
    private void LookAgain()
    {
        if (Looked(words => _window?.Use(words)) is { } next) { _facts = next; }
    }

    // the facts with the app's words as they are now; null when it gives none, when they break the rules or when the look failed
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

    // the words of a run's last page, on one line of the log; never throws
    private void LogPage(Func<SetupScreen> screen)
    {
#pragma warning disable CA1031   // the job is over: a log line that cannot be made changes nothing
        try
        {
            SetupPage page = screen().Page;
            TryLog("last page: " + string.Join(" | ", new[] { page.Headline, page.Line }.Concat(page.Facts).Where(words => words.Length > 0)));
        }
        catch (Exception e) when (e is not OutOfMemoryException) { TryLog("the last page's words could not be written here: " + e.GetType().Name); }
#pragma warning restore CA1031
    }

    // where the app's program is installed
    private string ProgramFile => System.IO.Path.Combine(engine.FormatString("[ProgramFiles64Folder]"), _facts.ProgramPath);

    private void OnWindow(Action<SetupWindow> act)
    {
        if (_window is null || _ui is not { } ui) { return; }
        _ = ui.BeginInvoke(() => { if (_window is { } w) { act(w); } });
    }

    // the end of the run, whatever ended it: Run quits after it
    private void CloseWindow()
    {
        _ = _over.TrySetResult(true);
        if (_ui is not { } ui) { return; }
        _ = ui.BeginInvoke(() =>
        {
            if (_window is { } w)
            {
                _window = null;
                w.MayClose = true;
                w.Close();
            }
            Application.Current?.Shutdown();
        });
    }

    private void Log(string message) => engine.Log(LogLevel.Standard, "Setup window: " + message);

    // for what is written while something is failing: a log that fails too must not turn a failure into an exception nobody catches
    private void TryLog(string message)
    {
#pragma warning disable CA1031   // nothing a failed log line could do is worth more than the failure being handled
        try { Log(message); }
        catch (Exception) { }
#pragma warning restore CA1031
    }

    /// <summary>
    /// A hidden window of Windows' own (its built-in STATIC class: nothing of WPF, nothing to register), for Burn to apply under when the setup window is not
    /// there. It is made once, on a background thread that answers its messages for as long as the program runs (Microsoft Learn, "CreateWindowExW function",
    /// "Using Messages and Message Queues").
    /// </summary>
    private static class HiddenOwner
    {
        private static readonly object s_gate = new();
        private static IntPtr s_handle;

        internal static IntPtr Get()
        {
            lock (s_gate)
            {
                if (s_handle != IntPtr.Zero && NativeMethods.IsWindow(s_handle)) { return s_handle; }
                TaskCompletionSource<IntPtr> made = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Thread thread = new(() =>
                {
                    IntPtr window = NativeMethods.CreateWindowExW(0, "STATIC", string.Empty, NativeMethods.WsPopup, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    _ = made.TrySetResult(window);
                    if (window == IntPtr.Zero) { return; }
                    while (NativeMethods.GetMessageW(out NativeMethods.Msg message, IntPtr.Zero, 0, 0) > 0)
                    {
                        _ = NativeMethods.TranslateMessage(ref message);
                        _ = NativeMethods.DispatchMessageW(ref message);
                    }
                }) { IsBackground = true, Name = "Setup's hidden owner window" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                s_handle = made.Task.Wait(TimeSpan.FromSeconds(10)) ? made.Task.Result : IntPtr.Zero;
                return s_handle;
            }
        }
    }

    private static class NativeMethods
    {
        internal const uint MessageBoxOkError = 0x00000010;   // MB_OK | MB_ICONERROR (Microsoft Learn, "MessageBoxW function")
        internal const uint MessageBoxOkInformation = 0x00000040;   // MB_OK | MB_ICONINFORMATION (the same page)
        internal const uint MessageBoxYesNoWarningNoFirst = 0x00000134;   // MB_YESNO | MB_ICONWARNING | MB_DEFBUTTON2: No is the default, the safe choice (the same page)
        internal const int IdYes = 6;   // IDYES, what MessageBoxW returns for Yes (the same page)
        internal const uint WsPopup = 0x80000000;   // WS_POPUP, without WS_VISIBLE: never shown (Microsoft Learn, "Window Styles")

        [StructLayout(LayoutKind.Sequential)]
        internal struct Msg
        {
            public IntPtr Hwnd;
            public uint Message;
            public IntPtr WParam;
            public IntPtr LParam;
            public uint Time;
            public int X;
            public int Y;
            public uint Private;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr CreateWindowExW(uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle, int x, int y, int nWidth, int nHeight,
            IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetMessageW(out Msg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TranslateMessage(ref Msg lpMsg);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr DispatchMessageW(ref Msg lpMsg);
    }
}
