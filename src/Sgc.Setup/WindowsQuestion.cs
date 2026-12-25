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

namespace Sgc.Setup;

/// <summary>
/// Windows disables the setup window while it asks for permission, and for about a second after the answer. A window must be enabled
/// before it can be activated, so the front would go to another program
/// (https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-enablewindow).
/// This enables it, once, while another desktop is on show: the question's own, or the lock screen's.
/// </summary>
internal sealed class WindowsQuestion
{
    private readonly IntPtr _window;
    private readonly Action<bool> _away;
    private readonly Action<string> _log;
    private readonly Func<bool> _onShow;
    private readonly NativeMethods.WinEventProc _switched;   // Windows keeps only its address
    private IntPtr _hook;
    private bool _enabled, _done;

    /// <summary>Make it, and end it, on the window's own thread: Windows calls that one, and lets no other take the call off.</summary>
    /// <param name="away">Given true when the window is enabled behind another desktop, and false when its own is back.</param>
    /// <param name="onShow">Whether the window's desktop is the one on show. A test's stand-in.</param>
    internal WindowsQuestion(IntPtr window, Action<bool> away, Action<string> log, Func<bool>? onShow = null)
    {
        _window = window;
        _away = away;
        _log = log;
        _onShow = onShow ?? OurDesktopIsOnShow;
        _switched = (_, _, _, _, _, _, _) => Look();
        _hook = NativeMethods.SetWinEventHook(NativeMethods.DesktopSwitch, NativeMethods.DesktopSwitch, IntPtr.Zero, _switched, 0, 0,
            NativeMethods.OutOfContext);
        if (_hook == IntPtr.Zero)
        {
            _done = true;
            _log("Windows does not tell of its question's desktop: the window may stay behind");
            return;
        }
        Look();   // the question may be there already
    }

    internal bool Listens => _hook != IntPtr.Zero;

    /// <summary>What a switch to another desktop calls.</summary>
    internal void Look()
    {
        if (_done) { return; }
        bool onShow = _onShow();
        if (_enabled && onShow) { End(); }
        if (_enabled || onShow || NativeMethods.IsWindowEnabled(_window)) { return; }
        _enabled = true;
        _away(true);
        _ = NativeMethods.EnableWindow(_window, true);
        _log("the window is enabled while Windows asks, so that it can have the front afterwards");
    }

    /// <summary>The question is over, or the window is closed: from now on another desktop changes nothing.</summary>
    internal void End()
    {
        if (_done) { return; }
        _done = true;
        _ = NativeMethods.UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
        if (_enabled) { _away(false); }
    }

    // yes when Windows will not say: then nothing is enabled
    private static bool OurDesktopIsOnShow()
    {
        IntPtr desktop = NativeMethods.GetThreadDesktop(NativeMethods.GetCurrentThreadId());
        bool told = NativeMethods.GetUserObjectInformationW(desktop, NativeMethods.HasTheInput, out int input, sizeof(int), out _);
        return !told || input != 0;
    }

    private static class NativeMethods
    {
        internal const uint DesktopSwitch = 0x0020;   // EVENT_SYSTEM_DESKTOPSWITCH (Microsoft Learn, "Event Constants")
        internal const uint OutOfContext = 0;   // WINEVENT_OUTOFCONTEXT (Microsoft Learn, "SetWinEventHook function")
        internal const int HasTheInput = 6;   // UOI_IO (Microsoft Learn, "GetUserObjectInformationW function")

        internal delegate void WinEventProc(IntPtr hook, uint what, IntPtr window, int part, int child, uint thread, uint time);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventProc pfnWinEventProc,
            uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowEnabled(IntPtr hWnd);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnableWindow(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool bEnable);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetThreadDesktop(uint dwThreadId);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetCurrentThreadId();

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetUserObjectInformationW(IntPtr hObj, int nIndex, out int pvInfo, int nLength,
            out int lpnLengthNeeded);
    }
}
