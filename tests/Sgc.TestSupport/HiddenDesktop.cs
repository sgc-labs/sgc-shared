// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace Sgc.TestSupport;

/// <summary>
/// A Windows desktop that is never shown, for the threads that run window tests: however the tests are started, their windows
/// do not flash on the screen or take the keyboard. <c>SGC_VISIBLE_TESTS=1</c> leaves them on the desktop in view.
/// </summary>
public static class HiddenDesktop
{
    /// <summary>The environment variable that, set to 1, leaves the windows in view.</summary>
    public const string VisibleVariable = "SGC_VISIBLE_TESTS";

    // one for the whole test process; Windows removes it with the process
    private static readonly Lazy<IntPtr> Desktop = new(Create);

    /// <summary>False when the windows were asked for in view.</summary>
    public static bool Wanted => Environment.GetEnvironmentVariable(VisibleVariable) != "1";

    /// <summary>
    /// Runs <paramref name="work"/> on a new thread that is on the hidden desktop, and waits for it. The thread is made by Windows and not
    /// by .NET, which gives its own threads an apartment, and so a window, before any code of ours runs; <paramref name="work"/> chooses
    /// the apartment.
    /// </summary>
    public static void RunThread(Action work)
    {
        ExceptionDispatchInfo? failure = null;
        ThreadProc proc = _ =>
        {
            try
            {
                if (Wanted && !SetThreadDesktop(Desktop.Value))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "The test thread could not be put on the hidden desktop");
                }
                using IDisposable limits = ScreenLimits.Install();   // the size a window here can reach (ScreenLimits)
                work();
            }
            catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }   // nothing may leave a thread Windows made
            return 0;
        };
        const uint StackIsReservation = 0x00010000;
        IntPtr thread = CreateThread(IntPtr.Zero, 4 * 1024 * 1024, proc, IntPtr.Zero, StackIsReservation, out _);
        if (thread == IntPtr.Zero) { throw new Win32Exception(Marshal.GetLastPInvokeError(), "No thread for the window test"); }
        try
        {
            if (WaitForSingleObject(thread, uint.MaxValue) != 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The window test's thread could not be waited for");
            }
        }
        finally
        {
            CloseHandle(thread);
            GC.KeepAlive(proc);
        }
        failure?.Throw();
    }

    /// <summary>Whether the calling thread is on the hidden desktop.</summary>
    public static bool IsHere => Desktop.IsValueCreated && GetThreadDesktop(GetCurrentThreadId()) == Desktop.Value;

    private delegate uint ThreadProc(IntPtr parameter);

    private static IntPtr Create()
    {
        const uint GenericAll = 0x10000000;
        IntPtr desktop = CreateDesktopW("sgc-tests-" + Environment.ProcessId, null, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);
        return desktop != IntPtr.Zero
            ? desktop
            : throw new Win32Exception(Marshal.GetLastPInvokeError(), "No hidden desktop for the window tests");
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode,
        ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr CreateDesktopW(string name, string? device, IntPtr devmode, uint flags, uint access, IntPtr security);

    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadDesktop(IntPtr desktop);

    [DllImport("user32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetThreadDesktop(uint thread);

    [DllImport("kernel32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr CreateThread(IntPtr security, nuint stack, ThreadProc start, IntPtr parameter, uint flags, out uint id);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
