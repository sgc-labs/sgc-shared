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

/// <summary>The window's own thread: how it is made, what its end means for the run, and how the run closes it.</summary>
public sealed partial class SetupApplication
{
    // An exception that escapes would end the program, which Burn takes as success. Nothing of WPF is named here, so WPF failing to load is
    // caught too
    private void GuardedWindowThread()
    {
#pragma warning disable CA1031   // every exception, out of memory too: the point is to fail closed, not to keep going
        try
        {
            // ends as a window that failed: a removal goes on under a hidden window of Windows' own
            if (_withoutWindow) { TryLog("no window: .NET Framework 4.8 is missing"); }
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

    [MethodImpl(MethodImplOptions.NoInlining)]   // or WPF would load outside GuardedWindowThread's try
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
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml")
                });
                TextScale.Watch();
                look = BrandTheme.FollowWhile(app.Resources);
                Fault?.Invoke("window");
                SetupWindow window = new(_facts);
                window.Pressed += OnPressed;
                window.LinkPressed += OpenPage;
                window.Closed += (_, _) =>
                {
                    _question?.End();
                    OnClosed();
                };
                _handle = new WindowInteropHelper(window).EnsureHandle();   // Burn applies only with a window, shown or not
                _window = window;
                if (_second) { PresentQuestion(window); }
                BeforeShow?.Invoke(window);
                if (!_quiet && !_noScreens) { window.Show(); }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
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

    // CloseWindow lets go of the window first, so there this does nothing. Windows closes it at a session end despite OnClosing's no
    private void OnClosed()
    {
        if (_window is null) { return; }
        _window = null;
        CancelOrClose();
    }

    // Cancel, the close box or Windows closing the window. Before a job starts the run ends; while one runs Burn is asked to cancel and
    // rolls back. Under _gate with Begin, so no job starts after a cancel
    private void CancelOrClose()
    {
        bool close = true, late = false;
        lock (_gate)
        {
            if (!_started) { if (_exit == Undecided) { _exit = SetupFlow.Cancelled; } }
            else if (_exit == Undecided)
            {
                late = _tooLate;
                _cancel |= !late;
                close = false;
            }
            else { close = !_finishing; }
        }
        if (late) { TryLog("Cancel, or the close box, came too late to stop the job: it goes on to its end"); }
        if (close) { CloseWindow(); }
        // Burn may take some seconds to stop: say that the press was heard
        else { OnWindow(w => { if (_exit == Undecided && (!_tooLate || _cancelPassedOn)) { w.Cancelling(); } }); }
    }

    // The window's thread ended: settle whatever the run waited on it for. Under _gate, so Decide and Finish see either the window or its
    // end
    private void WindowGone()
    {
        _window = null;
        bool goOn = false, stop = false, close = false;
        lock (_gate)
        {
            if (_over.Task.IsCompleted) { return; }   // the run is over: that is no failure
            _windowFailed = true;
            // Decide acts itself, or the window was never asked for
            if (!_decisionMade || _decidedWithoutWindow || _quiet || _passive || _noScreens) { return; }
            if (_started) { close = _exit != Undecided && !_finishing; }   // a job still at work ends through Finish
            else if (_exit != Undecided) { close = true; }   // a refusal on show: its code stands
            // a removal, as Decide would have done without the window
            else if (_job == _decidedJob && SetupFlow.GoesOnWithoutTheWindow(_job)) { goOn = true; }
            else { stop = true; }
        }
        if (close) { CloseWindow(); }
        else if (goOn)
        {
            TryLog("the window is gone: the removal goes on without it");
            Guarded(() => Begin());
        }
        else if (stop) { Guarded(StopWithoutTheWindow); }
    }

    // A broken window must never stop a removal, so it goes on. After a graphics driver failure (UCEERR_RENDERTHREADFAILURE, 0x88980406)
    // WPF draws in software, which every PC can do
    private void OnWindowFailure(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TryLog("the window failed: " + e.Exception);
        if (e.Exception is COMException { HResult: unchecked((int)0x88980406) })
        {
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }
        e.Handled = true;
    }

    // nothing is changed, and the person is told so in Windows' own message
    private void StopWithoutTheWindow()
    {
        _exit = SetupFlow.WindowFailed;
        TryLog("no window: stops, nothing changed");
        SetupPage say = _facts.Words.WindowFailed;
        try { Notice(say.Headline + Environment.NewLine + Environment.NewLine + say.Line, _facts.AppName); }
        finally { CloseWindow(); }
    }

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
}
