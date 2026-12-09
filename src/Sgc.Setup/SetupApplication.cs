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
/// The family's setup program inside a WiX setup .exe (issue #42): Burn, WiX's engine, finds what is on the PC, installs and removes; this class answers it and
/// drives <see cref="SetupWindow"/>. The window is a face only: everything that changes the PC is in the app's MSI, so a quiet run (<c>/quiet</c>, as winget
/// uses) does the same as a run with the window.
/// <para>
/// Learned in the feasibility test (8 Dec 2026, issue #42): the program's <c>Main</c> must not be <c>[STAThread]</c> (Burn's thread is not one, and WPF on it
/// failed with RPC_E_CHANGED_MODE), so the window runs on a thread of its own; and Burn will not apply without a window handle, so the window is made, and
/// its handle taken, in a quiet run too, where it is never shown.
/// </para>
/// <para>
/// It fails closed (issue #64). Burn ends a run with the code this class gives it when it quits, and with 0, success, if this program ends without quitting, so:
/// every failure of the window's thread is caught on that thread, before WPF is touched; the run starts undecided and ends with a failure unless something
/// decided it; it always quits; and nothing waits on a window that is gone. A window that fails stops every job but a removal (<see cref="SetupFlow.GoesOnWithoutTheWindow"/>).
/// </para>
/// </summary>
public sealed class SetupApplication : BootstrapperApplication
{
    private const int Undecided = int.MinValue;   // no code a run ends with: Burn's are HRESULTs and Windows' error numbers, never this one
    private readonly SetupFacts _facts;
    private readonly TaskCompletionSource<bool> _uiReady = new(TaskCreationOptions.RunContinuationsAsynchronously);   // not an event: nothing to dispose; <bool>, the one form .NET Framework 4.8 has too
    private readonly TaskCompletionSource<bool> _over = new(TaskCreationOptions.RunContinuationsAsynchronously);   // the run is over: CloseWindow was called
    private volatile bool _decided;   // what detection found has been acted on
    private IBootstrapperCommand? _command;
    private Dispatcher? _ui;
    private SetupWindow? _window;
    private IntPtr _handle;
    private bool _quiet, _passive, _thisInstalled, _older, _newer, _started;
    private volatile bool _windowFailed;
    private volatile bool _cancel;
    private string _ourVersion = string.Empty;
    private SetupJob _job;
    private volatile int _exit = Undecided;

    private SetupApplication(SetupFacts facts) => _facts = facts;

    /// <summary>For the tests (tests/Sgc.Setup.Net48Run): the setup with a stand-in for Burn's engine and command line, run in this process.</summary>
    internal SetupApplication(SetupFacts facts, IEngine engine, IBootstrapperCommand command) : this(facts) => OnCreate(new CreateEventArgs(engine, command));   // as Burn starts it

    /// <summary>For the tests: called with a point's name (application, window, run, detect) where a failure is to be made; null in a real run.</summary>
    internal Action<string>? Fault { get; set; }

    /// <summary>How a person is told the window could not open: Windows' own message box, which needs nothing of WPF, since WPF may be what failed. For the tests, a stand-in.</summary>
    internal Action<string, string> Notice { get; set; } = (text, title) => _ = NativeMethods.MessageBoxW(IntPtr.Zero, text, title, NativeMethods.MessageBoxOkError);

    /// <summary>For the tests: runs the setup, as Burn's <c>Run</c> does.</summary>
    internal void RunHere() => Run();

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
            Log($"display {display}, action {_command?.Action}, version {_ourVersion}");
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
            // until the run is over (CloseWindow), or nothing more can happen: the window's thread is gone, what was found is decided, and nothing was started,
            // so nobody is left to press a button. A removal that goes on without the window started, and ends through Finish
            while (!_over.Task.Wait(250))
            {
                if (!ui.IsAlive && _decided && !_started) { TryLog("the window is gone and nothing was started"); break; }
            }
            _ = ui.Join(TimeSpan.FromSeconds(30));   // the window closing; the code to quit with is known either way
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("the run failed: " + e);
        }
        finally
        {
            // a run nothing decided failed: never success (issue #64)
            int exit = _exit != Undecided ? _exit : _windowFailed ? SetupFlow.WindowFailed : SetupFlow.InstallFailure;
            TryLog($"ends with {exit}");
            engine.Quit(exit);
        }
    }

    // every failure of the window's thread ends here, on that thread: an exception left on a thread would end this program, which Burn takes for success.
    // Nothing of WPF is named in this method, so WPF itself failing to load (when WindowThread is compiled) is caught here too
    private void GuardedWindowThread()
    {
#pragma warning disable CA1031   // every exception, out of memory too: the point is to fail closed, not to keep going
        try { WindowThread(); }
        catch (Exception e)
        {
            _windowFailed = true;
            TryLog("the window's thread failed: " + e);
        }
#pragma warning restore CA1031
        finally { _ = _uiReady.TrySetResult(true); }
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
                _window = new SetupWindow(_facts);
                _window.Pressed += OnPressed;
                _window.Closed += (_, _) =>
                {
                    bool byPerson = _window is not null;   // CloseWindow lets go of the window before it closes it
                    _window = null;
                    if (byPerson && !_started && _exit == Undecided) { _exit = SetupFlow.Cancelled; }
                    CloseWindow();
                };
                _handle = new WindowInteropHelper(_window).EnsureHandle();   // Burn applies only with a window, shown or not
                if (!_quiet) { _window.Show(); }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // the window could not be made: a removal goes on without it, so Windows' Apps list can still take the app off (issue #42, the crash case); any other
                // job a person asked for stops before it changes anything, since the window is where they see what it does and say yes (OnDetectComplete)
                TryLog("the window could not be made: " + e);
                _window = null;
                _windowFailed = true;
                _handle = PlainHandle();
            }
            _ = _uiReady.TrySetResult(true);
            Fault?.Invoke("run");
            app.Run();
        }
        finally { look?.Dispose(); }
    }

    // a window with no look at all, for its handle only
    private static IntPtr PlainHandle()
    {
        try { return new WindowInteropHelper(new Window { ShowInTaskbar = false, WindowStyle = WindowStyle.None }).EnsureHandle(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return IntPtr.Zero; }
    }

    // anything the window throws is written to Burn's log and the run goes on: a broken window must never stop a removal. A failure of the graphics driver turns
    // WPF's drawing to software, which every PC can do (UCEERR_RENDERTHREADFAILURE, 0x88980406)
    private void OnWindowFailure(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log("the window failed: " + e.Exception);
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

    // a failure in what Burn calls ends the run as a failure: nobody waits on a window, shown or not, that will never be told to close
    private void Guarded(Action act)
    {
        try { act(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("failed: " + e);
            if (_exit == Undecided) { _exit = SetupFlow.InstallFailure; }   // what was decided stands: an install that finished stays finished
            CloseWindow();
        }
    }

    private void Decide(int status)
    {
        Fault?.Invoke("detect");
        LaunchAction requested = _command?.Action ?? LaunchAction.Install;
        if (status < 0) { Finish(status, false); return; }
        if (requested is LaunchAction.Help or LaunchAction.Unknown) { _exit = 0; CloseWindow(); return; }
        if (requested is LaunchAction.Layout or LaunchAction.Cache) { _started = true; engine.Plan(requested, BundleScope.Default); return; }
        SetupDetection found = new(requested, _thisInstalled, _older, _newer, WindowsUpdates.MissingOnThisPc(), EarlierInstalls.AnyOnThisPc(_facts.EarlierUpgradeCodes));
        _job = SetupFlow.JobFor(found);
        SetupRefusal refusal = SetupFlow.RefusalFor(_job, found);
        Log($"job {_job}, refusal {refusal}");
        bool unseen = _quiet || _passive;
        if (_windowFailed && !unseen)
        {
            if (!SetupFlow.GoesOnWithoutTheWindow(_job))
            {
                _exit = SetupFlow.WindowFailed;
                Log("no window: stops, nothing changed");
                SetupPage say = _facts.Words.WindowFailed;
                try { Notice(say.Headline + Environment.NewLine + Environment.NewLine + say.Line, _facts.AppName); }
                finally { CloseWindow(); }
                return;
            }
            unseen = true;   // a removal, from Windows' list of installed apps: it goes on without the window
        }
        if (refusal != SetupRefusal.None)
        {
            _exit = SetupFlow.ExitCodeFor(refusal);
            if (unseen) { CloseWindow(); } else { OnWindow(w => w.Present(SetupScreens.For(SetupStep.Refused, _job, refusal, _facts.Words))); }
            return;
        }
        if (unseen) { Begin(); } else { OnWindow(w => w.Present(SetupScreens.For(SetupStep.Ready, _job, SetupRefusal.None, _facts.Words))); }
    }

    private void Begin()
    {
        _started = true;
        OnWindow(w => w.Present(SetupScreens.For(SetupStep.Working, _job, SetupRefusal.None, _facts.Words)));
        engine.Plan(SetupFlow.ActionFor(_job), BundleScope.Default);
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
            engine.Apply(_handle);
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
        OnWindow(w => w.Step(_facts.Words.Working[_job].Line));
    }

    /// <inheritdoc />
    protected override void OnCacheAcquireProgress(CacheAcquireProgressEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnCacheAcquireProgress(args);
        args.Cancel |= _cancel;
    }

    /// <inheritdoc />
    protected override void OnProgress(ProgressEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnProgress(args);
        int percent = args.OverallPercentage;
        OnWindow(w => w.Progress(percent));
        args.Cancel |= _cancel;
    }

    /// <inheritdoc />
    protected override void OnExecuteProgress(ExecuteProgressEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecuteProgress(args);
        int percent = args.OverallPercentage;
        OnWindow(w => w.Progress(percent));
        args.Cancel |= _cancel;
    }

    /// <summary>
    /// The app's own files are in use (the app is open while it is updated or removed): Windows' Restart Manager closes it, as WiX's own window does in a quiet run
    /// (IDOK), so no restart is needed. "Open" on the last page starts it again.
    /// </summary>
    protected override void OnExecuteFilesInUse(ExecuteFilesInUseEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecuteFilesInUse(args);
        Log($"files in use ({args.Source}): {string.Join(", ", args.Files)}; closing them");
        args.Result = Result.Ok;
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
        bool cancelled = SetupFlow.WasCancelled(status, _cancel);
        _exit = cancelled ? SetupFlow.Cancelled : SetupFlow.ExitCodeFor(status, restartRequired);
        Log($"finished: status 0x{status:X8}, restart {restartRequired}, cancelled {cancelled}");
        if (_quiet || _passive || _windowFailed || !_started && status >= 0) { CloseWindow(); return; }
        SetupStep step = cancelled ? SetupStep.Cancelled : status >= 0 ? SetupStep.Done : SetupStep.Failed;
        OnWindow(w => w.Present(SetupScreens.For(step, _job, SetupRefusal.None, _facts.Words, _exit)));
    }

    // the person's answer, on the window's thread
    private void OnPressed(SetupButton button)
    {
        switch (button)
        {
            case SetupButton.Go: Begin(); break;
            case SetupButton.AskRemove:
                _job = SetupJob.Remove;
                _window?.Present(SetupScreens.For(SetupStep.Ready, _job, SetupRefusal.None, _facts.Words));
                break;
            case SetupButton.Cancel when _window is { Screen.Step: SetupStep.Working }:
                _cancel = true;   // Burn is told at its next progress report, and rolls back what it did
                break;
            case SetupButton.Cancel:
                if (!_started) { _exit = SetupFlow.Cancelled; }
                CloseWindow();
                break;
            case SetupButton.Open:
                OpenApp();
                CloseWindow();
                break;
            case SetupButton.OpenAppsList:
                OpenAppsList();
                CloseWindow();
                break;
            default: CloseWindow(); break;
        }
    }

    // Windows' Apps & features page (Microsoft Learn, "Launch the Windows Settings app": ms-settings:appsfeatures), where the earlier install is removed
    private void OpenAppsList()
    {
        try { _ = Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log($"could not open the list of installed apps: {e.Message}");
        }
    }

    // the app that was just installed, started as the person who ran the setup (the window's process is never the elevated one)
    private void OpenApp()
    {
        string program = System.IO.Path.Combine(engine.FormatString("[ProgramFiles64Folder]"), _facts.ProgramPath);
        try { _ = Process.Start(new ProcessStartInfo(program) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.FileNotFoundException)
        {
            Log($"could not open {program}: {e.Message}");
        }
    }

    private void OnWindow(Action<SetupWindow> act)
    {
        if (_window is null || _ui is null) { return; }
        _ = _ui.BeginInvoke(() => { if (_window is { } w) { act(w); } });
    }

    // the end of the run, whatever ended it: Run quits after it
    private void CloseWindow()
    {
        _ = _over.TrySetResult(true);
        if (_ui is null) { return; }
        _ = _ui.BeginInvoke(() =>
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

    private static class NativeMethods
    {
        internal const uint MessageBoxOkError = 0x00000010;   // MB_OK | MB_ICONERROR (Microsoft Learn, "MessageBoxW function")

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);
    }
}
