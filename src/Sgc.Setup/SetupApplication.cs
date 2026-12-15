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
/// drives <see cref="SetupWindow"/>. The window is a face only: everything that changes the PC is in the app's MSI, but for ending the app's open copies just
/// before it runs (<see cref="CloseTheApp"/>), which is done in every run, so a quiet run (<c>/quiet</c>, as winget uses) does the same as a run with the window.
/// <para>
/// Learned in the feasibility test (8 Dec 2026, issue #42): the program's <c>Main</c> must not be <c>[STAThread]</c> (Burn's thread is not one, and WPF on it
/// failed with RPC_E_CHANGED_MODE), so the window runs on a thread of its own; and Burn will not apply without a window handle (WiX 7.0.1,
/// <c>ExternalEngineApply</c>: "BA passed NULL hwndParent to Apply." and "BA passed invalid hwndParent to Apply."), so the window is made, and its handle
/// taken, in a quiet run too, where it is never shown; and when it could not be made, or is gone, a hidden plain window of Windows' own stands in (<see cref="HiddenOwner"/>).
/// </para>
/// <para>
/// It fails closed (issue #64). Burn ends a run with the code this class gives it when it quits, and with 0, success, if this program ends without quitting, so:
/// every failure of the window's thread is caught on that thread, before WPF is touched; the run starts undecided and ends with a failure unless something
/// decided it; it always quits; and whatever ends the window's thread, the run is ended too (<see cref="WindowGone"/>), so nothing waits on a window that is gone.
/// A window that fails stops every job but a removal (<see cref="SetupFlow.GoesOnWithoutTheWindow"/>). Once a job has started it ends only through
/// <see cref="Finish"/>, with what Burn says it did: closing the window asks Burn to cancel, and never quits under it.
/// </para>
/// </summary>
public sealed class SetupApplication : BootstrapperApplication
{
    private const int Undecided = int.MinValue;   // no code a run ends with: Burn's are HRESULTs and Windows' error numbers, never this one
    private readonly SetupFacts _facts;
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
    private volatile bool _withoutWindow;   // .NET Framework 4.8 is missing and the run is a removal: the window is never begun
    private string _ourVersion = string.Empty;
    private volatile SetupJob _job;
    private IReadOnlyList<bool>? _shown;   // the choices as the Options showed them; null when none were offered
    private SetupPicks? _wanted;   // SetupFacts.Choice: as the page showed it, and as it stood when the person said go
    private SetupJob _decidedJob;   // the job detection decided on, before any button changed it
    private volatile int _exit = Undecided;

    private SetupApplication(SetupFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        SetupScreens.CheckMidJobWords(facts.Words);   // a missing page would otherwise fail later, on the window's thread, and leave the progress page on show
        facts.Options?.Check();
        _facts = facts;
    }

    /// <summary>For the tests (tests/Sgc.Setup.Net48Run): the setup with a stand-in for Burn's engine and command line, run in this process.</summary>
    internal SetupApplication(SetupFacts facts, IEngine engine, IBootstrapperCommand command) : this(facts) => OnCreate(new CreateEventArgs(engine, command));   // as Burn starts it

    /// <summary>
    /// For the tests: called at named points (application, window, run, detect on their threads; ready, working and done on the window's thread, as those screens are
    /// shown) where a test makes something happen; null in a real run.
    /// </summary>
    internal Action<string>? Fault { get; set; }

    /// <summary>How a person is told the window could not open: Windows' own message box, which needs nothing of WPF, since WPF may be what failed. For the tests, a stand-in.</summary>
    internal Action<string, string> Notice { get; set; } = (text, title) => _ = NativeMethods.MessageBoxW(IntPtr.Zero, text, title, NativeMethods.MessageBoxOkError);

    /// <summary>
    /// The PC's .NET Framework <c>Release</c> value, or null when there is none (<see cref="FrameworkCheck.ReadRelease"/>). For the tests, a stand-in, so a PC without
    /// .NET Framework 4.8 can be played on one that has it.
    /// </summary>
    internal Func<int?> FrameworkRelease { get; set; } = FrameworkCheck.ReadRelease;

    /// <summary>
    /// How a person is asked a yes-or-no question before the window can be made: Windows' own message box, with Yes and No, which needs nothing of WPF. True for yes.
    /// For the tests, a stand-in.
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
    /// at most 10 seconds in all). For the tests, a stand-in.
    /// </summary>
    internal Func<string, int> EndApp { get; set; } = path => new Sgc.Core.InstalledAppEnder(new Sgc.Core.WindowsProcessTable()).EndRunning(path, TimeSpan.FromSeconds(10));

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
            Log($"display {display}, action {_command?.Action}, version {_ourVersion}");
            // before the window's thread is begun: the window is built for .NET Framework 4.8, so without it the window is not begun (sgc-labs/PuddleJumper#130). A removal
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
            // a run nothing decided failed: never success (issue #64)
            int exit = _exit != Undecided ? _exit : _windowFailed ? SetupFlow.WindowFailed : SetupFlow.InstallFailure;
            TryLog($"ends with {exit}");
            engine.Quit(exit);
        }
    }

    // every end of the window's thread comes here, on that thread: an exception left on a thread would end this program, which Burn takes for success.
    // Nothing of WPF is named in this method, so WPF itself failing to load (when WindowThread is compiled) is caught here too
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
                window.PrivacyPressed += OpenPrivacy;
                window.Closed += (_, _) => OnClosed();
                _handle = new WindowInteropHelper(window).EnsureHandle();   // Burn applies only with a window, shown or not
                _window = window;
                BeforeShow?.Invoke(window);
                if (!_quiet) { window.Show(); }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // the window could not be made: a removal goes on without it, so Windows' Apps list can still take the app off (issue #42, the crash case); any other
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

    // the window closed. By CloseWindow, which lets go of it first: nothing more to do. By the person or by Windows (the session ending closes it over
    // OnClosing's no): before a job starts, the run ends, cancelled; once one has started, Burn is asked to cancel and the run ends through Finish
    private void OnClosed()
    {
        if (_window is null) { return; }
        _window = null;
        CancelOrClose();
    }

    // Cancel, the close box or Windows closing the window: before a job starts, the run ends, cancelled (or with the refusal on show); while one runs, Burn is
    // asked to cancel, at its next progress report, and rolls back what it did, and the run ends through Finish; after it finished, its code stands. Under _gate
    // with Begin, so a job is never started after the run was cancelled, and a cancel never quits under a job that has started. While what follows a job is still
    // being done (Finish), there is nothing left to cancel and the run is not yet over: the press is let go
    private void CancelOrClose()
    {
        bool close = true;
        lock (_gate)
        {
            if (!_started) { if (_exit == Undecided) { _exit = SetupFlow.Cancelled; } }
            else if (_exit == Undecided) { _cancel = true; close = false; }
            else { close = !_finishing; }
        }
        if (close) { CloseWindow(); }
    }

    // the window's thread has ended, for whatever reason: failed, shut down by Windows, or after CloseWindow. Whatever the run was waiting on the window for
    // is decided here, so nothing waits on it. Under _gate, so that Decide and Finish, on Burn's thread, see either the window or its end, never neither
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

    // anything the window throws is written to Burn's log and the run goes on: a broken window must never stop a removal. A failure of the graphics driver turns
    // WPF's drawing to software, which every PC can do (UCEERR_RENDERTHREADFAILURE, 0x88980406)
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
        if (status < 0) { Finish(status, false); return; }   // Finish keeps a cancel that came first
        if (requested is LaunchAction.Help or LaunchAction.Unknown)
        {
            lock (_gate) { if (_exit == Undecided) { _exit = 0; } }
            CloseWindow();
            return;
        }
        if (requested is LaunchAction.Layout or LaunchAction.Cache)
        {
            // copying the setup's files for later: the window's screens are about installing, so none is shown; Burn's own code ends the run
            lock (_gate)
            {
                if (_over.Task.IsCompleted || _exit != Undecided) { return; }
                _noScreens = true;
                _started = true;
            }
            OnWindow(w => { w.MayClose = true; w.Hide(); });
            TryLog($"{requested}: no screens, Burn's code ends the run");
            engine.Plan(requested, BundleScope.Default);
            return;
        }
        SetupDetection found = new(requested, _thisInstalled, _older, _newer, WindowsUpdates.MissingOnThisPc(), EarlierInstalls.AnyOnThisPc(_facts.EarlierUpgradeCodes),
            WindowsUpdates.TooOldOnThisPc());
        _job = SetupFlow.JobFor(found);
        SetupRefusal refusal = SetupFlow.RefusalFor(_job, found);
        Log($"job {_job}, refusal {refusal}");
        bool unseen = _quiet || _passive, failed;
        lock (_gate)
        {
            if (_over.Task.IsCompleted || _exit != Undecided) { return; }   // cancelled while this was being worked out: the cancel stands
            failed = _windowFailed;   // from here on WindowGone sees this decision, and acts on the window's end itself
            _decidedWithoutWindow = failed;
            _decidedJob = _job;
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
            if (unseen) { CloseWindow(); } else { OnWindow(w => w.Present(SetupScreens.For(SetupStep.Refused, _job, refusal, _facts.Words))); }
            return;
        }
        if (unseen) { Begin(); }
        else
        {
            _shown = StandingChoices();
            OnWindow(w =>
            {
                w.Offer(_shown);
                w.Present(SetupScreens.For(SetupStep.Ready, _job, SetupRefusal.None, _facts.Words));
                Fault?.Invoke("ready");
            });
        }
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

    // the privacy policy, in the person's own browser; the window stays, and shows the address when Windows would not open it
    private void OpenPrivacy()
    {
        if (_facts.Options?.PrivacyPage is not { Length: > 0 } page || _window is not { } window || _ui is not { } ui) { return; }
        window.PrivacyOpening(true);
        _ = Task.Run(() =>
        {
            Sgc.Core.ShellStartResult result = Opened(page);
            _ = ui.BeginInvoke(() =>
            {
                if (_window is not { } w) { return; }
                w.PrivacyOpening(false);
                if (!result.Started) { w.ShowPrivacyAddress(); }
            });
        });
    }

    // whether the run was ended (cancelled, or over) before a job started
    private bool Ended()
    {
        lock (_gate) { return _over.Task.IsCompleted || !_started && _exit != Undecided; }
    }

    // the PC lacks .NET Framework 4.8: the person is told so in Windows' own message, and a yes opens Microsoft's page for it. Whatever happens here, the run
    // ends with FrameworkMissing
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

    // wanted: the tick boxes of SetupFacts.Options as they stood when the person said go; kept only by the go that starts the job
    private void Begin(SetupPicks? wanted = null)
    {
        lock (_gate)
        {
            if (_started) { return; }   // started already
            if (_over.Task.IsCompleted || _exit != Undecided) { TryLog("the run was ended first: nothing is started"); return; }
            _started = true;
            _wanted = wanted;
        }
        OnWindow(w =>
        {
            w.Present(SetupScreens.For(SetupStep.Working, _job, SetupRefusal.None, _facts.Words));
            Fault?.Invoke("working");
        });
        SetAdditions(wanted);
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

    // the window Burn applies under: the setup window while it is there, else a hidden one of Windows' own (a quiet removal after WPF failed, or after the window's
    // thread ended), since Burn refuses no window and a window that is gone
    private IntPtr Owner()
    {
        if (!_windowFailed && _window is not null && NativeMethods.IsWindow(_handle)) { return _handle; }
        IntPtr owner = HiddenOwner.Get();
        TryLog($"applies under a hidden window of its own: {(owner == IntPtr.Zero ? "it could not be made" : "made")}");
        return owner;
    }

    /// <inheritdoc />
    protected override void OnApplyBegin(ApplyBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnApplyBegin(args);
        args.Cancel |= _cancel;
    }

    /// <summary>Before Windows' administrator prompt: a cancel already asked for is passed on, so the prompt is not shown for a job the person stopped.</summary>
    protected override void OnElevateBegin(ElevateBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnElevateBegin(args);
        args.Cancel |= _cancel;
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

    /// <summary>
    /// Burn begins running a package (or rolling one back): from here Windows is changing the PC. Before a package runs, the setup ends the copies of the app
    /// that are open from where it is installed (<see cref="CloseTheApp"/>), and the app's MSI may close what is left (util:CloseApplication runs inside the
    /// MSI). A no to Windows' permission prompt, or a cancel while the files are made ready, comes before this, so then nothing was closed (sgc-labs/sgc-shared#72).
    /// </summary>
    protected override void OnExecutePackageBegin(ExecutePackageBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecutePackageBegin(args);
        // a cancel already asked for stops the package before it runs, so then nothing has begun; a rollback follows a package that ran, and is never
        // cancelled: answering it with a cancel would skip the rollback and leave the PC half-changed
        if (args.ShouldExecute) { args.Cancel |= _cancel; }
        if (!args.Cancel || !args.ShouldExecute) { _changeBegan = true; }
        TryLog($"package {args.PackageId}: {(args.Cancel && args.ShouldExecute ? "cancelled before it runs" : args.ShouldExecute ? "runs" : "rolls back")} ({args.Action})");
        if (args.ShouldExecute && !args.Cancel) { CloseTheApp(); }
    }

    /// <summary>
    /// Ends the app's open copies before its package runs (sgc-labs/PuddleJumper#147). An update from an earlier release removes that release's files inside
    /// Windows Installer's RemoveExistingProducts, which a major upgrade scheduled after InstallInitialize runs at once, before any step of the new MSI's own
    /// script (deferred, as util:CloseApplication's ending step is): only something that runs before the package can close the app before the earlier
    /// program is removed. So it is done here, for every job, by the app's exact path (<see cref="Sgc.Core.InstalledAppEnder"/>): every copy this process
    /// may end, which is every copy in a quiet run as the system, and the person's own copies otherwise; a copy it may not end (another account's) is left
    /// to the app's MSI. Its windows are not asked to close first: the copy is ended in any case, and an ask would add nothing (a WPF app that does not
    /// cancel <c>SessionEnding</c> shuts down at Windows' request to close for an installer, WM_QUERYENDSESSION with ENDSESSION_CLOSEAPP, as the app's MSI
    /// relies on: dotnet/wpf, <c>Application.WmQueryEndSession</c>, read 13 Dec 2026). Nothing here fails the job.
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
        args.Cancel |= _cancel;
    }

    /// <inheritdoc />
    protected override void OnProgress(ProgressEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnProgress(args);
        int percent = args.OverallPercentage;
        OnWindow(w => w.Progress(percent));
        // during a rollback Burn itself ignores this cancel, and that of the execute progress and files-in-use answers below (WiX 7.0.1, src/burn/engine:
        // bacallback.cpp FilterExecuteResult logs MSG_APPLY_CANCEL_IGNORED_DURING_ROLLBACK; apply.cpp passes the execute answers through
        // BootstrapperApplicationCheckExecuteResult, which turns a cancel in rollback into no action), so a rollback always runs to its end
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
    /// Files the MSI must replace or remove are in use, most often because the app is open while it is updated, repaired or removed. The window closes nothing
    /// and asks nothing: it answers Ignore, go on, to both of Windows Installer's messages, or Cancel once Cancel was pressed (<see cref="SetupFlow.FilesInUseAnswer"/>).
    /// The setup has already ended the copies it may end (<see cref="CloseTheApp"/>); an answer here could not end a copy in another session either, so the
    /// app's MSI closes what is left itself (WiX's util:CloseApplication), after this message; in a major upgrade, after the previous release's removal. One
    /// app's MSI does today, and every app's MSI is to (docs/decisions.md, 11 Dec 2026). "Open" on the last page starts the app again: when the job is done, when a removal was stopped or failed, and when an update or a repair was
    /// cancelled or failed once it began and the app's program is there (sgc-labs/sgc-shared#72).
    /// </summary>
    protected override void OnExecuteFilesInUse(ExecuteFilesInUseEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnExecuteFilesInUse(args);
        Result answer = SetupFlow.FilesInUseAnswer(args.Source, _cancel);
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
        bool cancelled = SetupFlow.WasCancelled(status, _cancel);
        bool close;
        lock (_gate)
        {
            // with the window's end: WindowGone after this sees the code and ends the run; before this, the window is known to be gone here
            bool kept = !_started && _exit != Undecided;   // a cancel on Checking before detection failed: it stands
            if (!kept) { _exit = cancelled ? SetupFlow.Cancelled : SetupFlow.ExitCodeFor(status, restartRequired); }
            // a passive run shows its progress and closes itself when its job is done. It stays open on what did not go as asked: a cancel (someone pressed
            // Cancel or said no to Windows' permission prompt, Burn's ERROR_INSTALL_USEREXIT, so someone is there) and a failure, which a window that just
            // closed would leave the person taking for done: an app that starts its own removal passive would end with no word that it is still installed.
            // It stays open too on a job that needs a restart to finish (SetupFlow.PassiveCloses)
            close = kept || _quiet || _passive && SetupFlow.PassiveCloses(cancelled, status, restartRequired) || _noScreens || _windowFailed || _window is null || !_started && status >= 0;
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
            // where the person's windows were left goes with the app; not when a newer version's setup runs this one to take the old version away (issue #58)
            if (_started && !_noScreens && !cancelled && status >= 0 && _job == SetupJob.Remove && _command?.Relation is not RelationType.Upgrade && _facts.WindowPlacesApp is { } places)
            {
                RemovePlaces(places, TryLog);
            }
            // saved before the last page is shown, so that closing it cannot end the setup with the choice unsaved, and so that the page can say when it was not
            if (_started && !_noScreens && !cancelled && status >= 0 && _job != SetupJob.Remove && ToSave() is { Count: > 0 } saves)
            {
                OnWindow(w => w.Step(_facts.Options!.Saving));   // the bar is full and a save can take some seconds: the line under it says it is not stuck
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
        if (close) { CloseWindow(); return; }
        SetupStep step = cancelled ? SetupStep.Cancelled : status >= 0 ? SetupStep.Done : SetupStep.Failed;
        int exit = _exit;
        // once Windows began changing the PC, an update or a repair may have closed the app: its page offers to open it again when its program is there
        // (sgc-labs/sgc-shared#72), and so does a stopped or failed removal's; looked for after Windows put back what was there
        bool begun = _changeBegan;
        SetupJob job = _job;
        bool programThere = step != SetupStep.Done && (job == SetupJob.Remove || begun && job is (SetupJob.Update or SetupJob.Repair)) && ProgramThere(ProgramFile);
        TryLog($"Windows began changing the PC: {begun}; the program is there to open: {programThere}");
        // where the app is, said on the page after an install, an update or a repair (sgc-labs/PuddleJumper#160): the folder Windows gives the setup, not one typed into the words
        string installFolder = step == SetupStep.Done && job != SetupJob.Remove ? InstallFolder : string.Empty;
        OnWindow(w =>
        {
            w.Waiting(false);
            w.Present(SetupScreens.For(step, job, SetupRefusal.None, _facts.Words, exit, begun, programThere, installFolder, restartRequired));
            if (notSaved.Count > 0) { w.SayNotSaved(notSaved); }
            Fault?.Invoke("done");
        });
    }

    /// <summary>For the tests: the privacy link pressed, on the window's thread.</summary>
    internal void PressPrivacy() => OpenPrivacy();

    // the person's answer, on the window's thread
    private void OnPressed(SetupButton button)
    {
        switch (button)
        {
            case SetupButton.Go:
                SetupPicks? wanted = _window?.Picks;
                Guarded(() => Begin(wanted));   // Burn refusing the plan ends the run, never leaves it on Working
                break;
            case SetupButton.AskRemove:
                _job = SetupJob.Remove;
                _window?.Present(SetupScreens.For(SetupStep.Ready, _job, SetupRefusal.None, _facts.Words));
                break;
            case SetupButton.Cancel: CancelOrClose(); break;
            // the app that was just installed: the window's process is elevated when the setup .exe was started as administrator, so it is started as the person
            // signed in (UnelevatedShell), never with the setup's rights
            case SetupButton.Open: OpenThenClose(ProgramFile, _facts.AppName); break;
            case SetupButton.OpenAppsList: OpenThenClose(AppsListPage, _facts.Words.SettingsName); break;
            case SetupButton.OpenWindowsUpdate: OpenThenClose(WindowsUpdates.SettingsPage, _facts.Words.SettingsName); break;
            default: CloseWindow(); break;
        }
    }

    // Windows' Apps & features page (Microsoft Learn, "Launch the Windows Settings app": ms-settings:appsfeatures), where the earlier install is removed
    private const string AppsListPage = "ms-settings:appsfeatures";

    // Opens it off the window's thread, which keeps answering while the buttons wait, and closes the window only once it has started. When it could not be
    // opened, or Windows had not answered in time, the window stays and says so, with Close: a window that closed would leave the person waiting for nothing
    private void OpenThenClose(string target, string name)
    {
        if (_window is not { } window || _ui is not { } ui) { CloseWindow(); return; }
        window.Waiting(true);
        _ = Task.Run(() =>
        {
            Sgc.Core.ShellStartResult result = Opened(target);
            _ = ui.BeginInvoke(() =>
            {
                if (_window is not { } w) { return; }   // closed while it waited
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

    // where the app's program is installed
    private string ProgramFile => System.IO.Path.Combine(engine.FormatString("[ProgramFiles64Folder]"), _facts.ProgramPath);

    // the folder the app is installed in, in the same Program Files folder
    private string InstallFolder => _facts.InstallFolderIn(engine.FormatString("[ProgramFiles64Folder]"));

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
