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
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Sgc.Shell;

/// <summary>
/// Windows logging off or shutting down. Windows first asks every program (WM_QUERYENDSESSION), and only then says whether the session
/// ends (WM_ENDSESSION): another program or the person can still stop it. WPF ends the application at the question
/// (Application.SessionEnding), so after a shutdown that was cancelled the app would be gone. This answers the question itself, and the app
/// ends when the session does.
/// </summary>
public sealed class SessionEnd : IDisposable
{
    private const int Ending = 0x0016;   // WM_ENDSESSION
    private const int Hidden = unchecked((int)0x80000000);   // WS_POPUP, and never shown

    private readonly Action _save;
    private readonly Action _end;
    private readonly HwndSource _window;
    private bool _ended;

    /// <summary>Starts listening, on the thread of the application.</summary>
    /// <param name="save">Saves what is not saved yet. The app may go on after it.</param>
    /// <param name="end">Ends the app: the session is ending, and Windows waits only a few seconds.</param>
    public SessionEnd(Action save, Action end)
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(end);
        (_save, _end) = (save, end);
        // at the top level: a message-only window is not told
        _window = new HwndSource(new HwndSourceParameters("Session end", 0, 0) { WindowStyle = Hidden });
        _window.AddHook(OnMessage);
    }

    /// <summary>
    /// For Application.OnSessionEnding: tells Windows that the session may end, and saves. True when Windows has the answer: the caller then
    /// sets Cancel, which only keeps WPF from ending the app now. False when there was no question to answer, and WPF is to go on as it does.
    /// </summary>
    public bool Asked()
    {
        bool answered = NativeMethods.ReplyMessage(1);   // first: Windows is to have it at once
        _save();
        return answered;
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        if (_ended) { return; }   // from inside the message
        _window.RemoveHook(OnMessage);
        _window.Dispose();
    }

    private nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message != Ending || w == 0 || _ended) { return 0; }
        _ended = handled = true;
        _end();
        return 0;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ReplyMessage(nint result);
    }
}
