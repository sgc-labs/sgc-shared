// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// How big a test window can really become. Windows tells a window, in WM_GETMINMAXINFO, the biggest it may be: about the real screen and its frame (1460 pixels tall on a 1440 pixel screen, 788 on
/// the 768 pixel one of GitHub's runners). WPF's Window keeps that answer and clips every size it measures or sets to it, whatever the window's own MaxHeight says (<c>Window._trackMaxHeightDeviceUnits</c>,
/// read in <c>GetWindowMinMax</c>). The window tests make up a screen (<c>ScrollAccess.UseWorkArea</c>) of 1920 by 1040 or taller, or draw a window whole where nobody sees it, which is right on the big
/// monitors they were written on and cannot be reached on the runner's small one (run 47275847789: 20 tests failed with "788" and "the words ... are not drawn"). For every window of the test threads
/// (<see cref="HiddenDesktop.RunThread"/> installs this, on the thread the windows live on) the answer Windows gives is changed on its way into WPF:
/// <list type="number">
/// <item><description>A window on a made-up screen (<c>ScrollAccess.UseWorkArea</c>, <see cref="MadeUpScreenInUse"/>) or out of sight (<see cref="RoomyScreen"/>) may be as big as any screen can be
/// (<see cref="MadeUpTrack"/>), as on a real screen of that size: the library holds it to the made-up screen, as to a real one, and that screen is the only limit. The answer no longer depends on the
/// real screen of the PC the tests run on.</description></item>
/// <item><description>With <c>SGC_EMULATE_SMALL_SCREEN=1</c> the real screen is the runner's (1024 by 768 at 100%): the limit Windows gives a window is that of the screen (the runner's 788 was
/// read from the failures), and the usable area every window that is in sight is on is <see cref="RunnerWorkArea"/> (<see cref="ScreenOf"/>). It is the run that finds, on any PC, the tests whose
/// result depends on the screen they run on. <c>tests\check.ps1</c> runs the classes marked
/// <c>[Trait("Screen", "Size")]</c> a second time that way. The DPI, the fonts, the Text size and the pictures a test draws are the PC's own, so it is not the runner: the runner's taskbar (40 tall) and
/// DPI (96) were not read from a run.</description></item>
/// </list>
/// How it gets between Windows and WPF: WPF puts its own window procedure in front of any set before it is attached, at the end of a window's creation, so a hook for the thread (which sees every
/// message sent to a window of it, before the window) keeps ours in front of WPF's (<see cref="ThreadHook"/>), and ours changes the limits WPF is about to read.
/// </summary>
public static class ScreenLimits
{
    /// <summary>The environment variable that, set to 1, gives every test window the size limit of GitHub's runner (<see cref="RunnerScreen"/>).</summary>
    public const string EmulateVariable = "SGC_EMULATE_SMALL_SCREEN";

    /// <summary>The real screen of the GitHub runner, in pixels (read from the failures of run 47275847789: windows stopped at 788, which is 768 and the 20 of the frame).</summary>
    public static readonly Size RunnerScreen = new(1024, 768);

    /// <summary>The runner's usable area, in device-independent pixels: its screen less a taskbar of 48 (read from the diagnostic run 47307950667: the work area was 0,0,1024,720).</summary>
    public static readonly Rect RunnerWorkArea = new(0, 0, 1024, 720);

    /// <summary>How much more than the screen a window may be, in pixels at 96 DPI: the frame on both sides (Windows' own answer was 1460 for 1440 and 788 for 768).</summary>
    private const double Frame = 20;

    /// <summary>Whether the small screen is emulated for this run.</summary>
    public static bool Emulating => Environment.GetEnvironmentVariable(EmulateVariable) == "1";

    /// <summary>A screen that is roomy enough for a window drawn whole, in device-independent pixels: 4K at 100%, far from every real screen, around where a window out of sight is (-30000).</summary>
    public static readonly Rect RoomyScreen = new(-31000, -31000, 3840, 2160);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, object> OutOfSight = [];

    /// <summary>Says that a window is shown where nobody can see it (<c>Looks.ShowOutOfSight</c>): its screen is <see cref="RoomyScreen"/>, whatever the real screen of this PC is.</summary>
    /// <param name="window">The window.</param>
    public static void MarkOutOfSight(Window window) => OutOfSight.AddOrUpdate(window, window);

    /// <summary>The number of windows of this thread that are being shown out of sight just now: the window has no handle that WPF can say whose it is until it is made.</summary>
    [ThreadStatic]
    private static int s_showingOutOfSight;

    /// <summary>
    /// Says that the window being shown now on this thread is shown out of sight, until the returned object is disposed: Windows asks for the limits of a window while it is made, before it is known as
    /// the window of a handle, and WPF keeps the answer for its first size.
    /// </summary>
    public static IDisposable ShowingOutOfSight()
    {
        s_showingOutOfSight++;
        return new Leave();
    }

    private sealed class Leave : IDisposable
    {
        public void Dispose() => s_showingOutOfSight--;
    }

    /// <summary>
    /// The screen a window is on, where it is not the real one: the roomy one for a window out of sight, the runner's usable area for the others while its small screen is emulated, else null (the real
    /// screen). A test project gives this to <c>ScrollAccess.TestScreenOf</c> once, from its TestInit.
    /// </summary>
    /// <param name="window">The window.</param>
    public static Rect? ScreenOf(Window window) => OutOfSight.TryGetValue(window, out _) ? RoomyScreen : Emulating ? RunnerWorkArea : null;

    /// <summary>Whether a made-up screen is in use on the calling thread (<c>ScrollAccess.MadeUpWorkAreaInUse</c>). Set once by a test project, from its TestInit.</summary>
    public static Func<bool>? MadeUpScreenInUse { get; set; }

    /// <summary>The size a window may be, in pixels at 96 DPI, on a made-up screen: 8K and the frame, more than any made-up screen of the tests, which hold the window to their own.</summary>
    public static readonly Size MadeUpTrack = new(7680 + Frame, 4320 + Frame);

    /// <summary>
    /// The limit a window gets, in pixels: Windows' own, cut to the runner's screen when that is emulated, then raised to <see cref="MadeUpTrack"/> for a window on a made-up screen.
    /// </summary>
    /// <param name="windowLimit">What Windows (and WPF) said, in pixels.</param>
    /// <param name="dpi">The window's DPI.</param>
    /// <param name="madeUp">Whether the window is on a made-up screen (or out of sight).</param>
    /// <param name="emulating">Whether the runner's small screen is emulated.</param>
    public static (int Width, int Height) Limit((int Width, int Height) windowLimit, double dpi, bool madeUp, bool emulating)
    {
        double scale = dpi / 96.0;
        (int w, int h) = windowLimit;
        if (emulating)
        {
            w = Math.Min(w, (int)Math.Round((RunnerScreen.Width + Frame) * scale));
            h = Math.Min(h, (int)Math.Round((RunnerScreen.Height + Frame) * scale));
        }
        if (madeUp)
        {
            w = Math.Max(w, (int)Math.Round(MadeUpTrack.Width * scale));
            h = Math.Max(h, (int)Math.Round(MadeUpTrack.Height * scale));
        }
        return (w, h);
    }

    /// <summary>
    /// Starts the limits for the calling thread until the returned object is disposed. <see cref="HiddenDesktop.RunThread"/> does it for a window test's thread. If Windows will not take the hook
    /// the run goes on without it unless the small screen is emulated (then nothing would be emulated, and it throws): the tests of windows that do not depend on size keep running, and
    /// the ones that do fail with the size they could not reach (the runner's 788) instead of every window test failing here.
    /// </summary>
    internal static IDisposable Install()
    {
        try { return new ThreadHook(); }
        catch (Win32Exception) when (!Emulating) { return NoHook.Instance; }
    }

    private sealed class NoHook : IDisposable
    {
        internal static readonly NoHook Instance = new();

        public void Dispose() { }
    }

    private const int CallWndProc = 4;
    private const int WndProcIndex = -4;   // GWLP_WNDPROC
    private const uint GetMinMaxInfo = 0x0024;
    private const uint NcDestroy = 0x0082;

    private static readonly WndProc Thunk = OnMessage;   // one for the process, kept: Windows holds only the pointer
    private static readonly IntPtr ThunkPointer = Marshal.GetFunctionPointerForDelegate(Thunk);

    /// <summary>Whether each window of this thread is a WPF window (looked up once: a handle can come back when a window is gone, so its entry goes with the window).</summary>
    [ThreadStatic]
    private static Dictionary<IntPtr, bool>? s_wpfWindows;

    /// <summary>The window procedure behind ours, for each window we stand in front of.</summary>
    [ThreadStatic]
    private static Dictionary<IntPtr, IntPtr>? s_behind;

    /// <summary>The windows whose limits we are answering now, so that a procedure behind that calls back to ours cannot loop.</summary>
    [ThreadStatic]
    private static HashSet<IntPtr>? s_inside;

    private static Dictionary<IntPtr, bool> WpfWindows => s_wpfWindows ??= [];

    private static Dictionary<IntPtr, IntPtr> Behind => s_behind ??= [];

    private static HashSet<IntPtr> Inside => s_inside ??= [];

    private static bool IsWpfWindow(IntPtr window)
    {
        char[] name = new char[64];
        int length = GetClassNameW(window, name, name.Length);
        return length > 0 && new string(name, 0, length).StartsWith("HwndWrapper[", StringComparison.Ordinal);
    }

    private sealed class ThreadHook : IDisposable
    {
        private readonly HookProc _proc;   // kept: Windows holds only the pointer
        private readonly IntPtr _hook;

        internal ThreadHook()
        {
            _proc = Process;
            _hook = SetWindowsHookExW(CallWndProc, _proc, IntPtr.Zero, GetCurrentThreadId());
            if (_hook == IntPtr.Zero) { throw new Win32Exception(Marshal.GetLastPInvokeError(), "The screen limits of the test window could not be installed"); }
        }

        /// <summary>
        /// Keeps the window procedure of every WPF window of the thread in front of WPF's own, before each message is sent to it: WPF puts its own procedure in front of any that was set before it
        /// is attached, at the end of the window's creation, and the limits Windows gives are read, and kept, by WPF's. The limits are changed on their way in (<see cref="OnMessage"/>). (A hook that sees a
        /// message after the procedure changes a copy, which Windows does not read, and the hook cannot change what the procedure reads before it does.)
        /// </summary>
        private IntPtr Process(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                try
                {
                    CallWndProcStruct message = Marshal.PtrToStructure<CallWndProcStruct>(lParam);
                    IntPtr window = message.Window;
                    if (message.Message == NcDestroy) { WpfWindows.Remove(window); }
                    else
                    {
                        if (!WpfWindows.TryGetValue(window, out bool wpf)) { WpfWindows[window] = wpf = IsWpfWindow(window); }
                        if (wpf && GetWindowLongPtrW(window, WndProcIndex) is var current && current != ThunkPointer)
                        {
                            Behind[window] = current;
                            _ = SetWindowLongPtrW(window, WndProcIndex, ThunkPointer);
                        }
                    }
                }
                catch (Exception) { /* a hook must not throw into Windows; the window then keeps the limit it was given */ }
            }
            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }

        public void Dispose() => UnhookWindowsHookEx(_hook);
    }

    private static IntPtr OnMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (!Behind.TryGetValue(window, out IntPtr behind)) { return DefWindowProcW(window, message, wParam, lParam); }
        if (message == GetMinMaxInfo && Inside.Add(window))
        {
            // on the way in, where Windows' own limits are: WPF reads them there (it keeps them, clips the size it measures a window to them, and answers with them)
            try
            {
                try { Adjust(window, lParam); }
                catch (Exception) { /* the window keeps the limit it was given */ }
                return CallWindowProcW(behind, window, message, wParam, lParam);
            }
            finally { Inside.Remove(window); }
        }
        IntPtr result = CallWindowProcW(behind, window, message, wParam, lParam);
        if (message == NcDestroy) { Behind.Remove(window); }   // after the window's own procedure has seen it go
        return result;
    }

    private static void Adjust(IntPtr window, IntPtr info)
    {
        MinMaxInfo limits = Marshal.PtrToStructure<MinMaxInfo>(info);
        uint dpi = GetDpiForWindow(window);
        bool madeUp = MadeUpScreenInUse?.Invoke() == true || s_showingOutOfSight > 0 || (HwndSource.FromHwnd(window)?.RootVisual is Window wpf && OutOfSight.TryGetValue(wpf, out _));
        (int w, int h) = Limit((limits.MaxTrackX, limits.MaxTrackY), dpi == 0 ? 96 : dpi, madeUp, Emulating);
        if (w == limits.MaxTrackX && h == limits.MaxTrackY) { return; }
        limits.MaxTrackX = w;
        limits.MaxTrackY = h;
        Marshal.StructureToPtr(limits, info, false);
    }

    private delegate IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct CallWndProcStruct
    {
        public IntPtr LParam;
        public IntPtr WParam;
        public uint Message;
        public IntPtr Window;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public int ReservedX, ReservedY;
        public int MaxSizeX, MaxSizeY;
        public int MaxPositionX, MaxPositionY;
        public int MinTrackX, MinTrackY;
        public int MaxTrackX, MaxTrackY;
    }

    [DllImport("user32.dll", SetLastError = true, ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr SetWindowsHookExW(int hookType, HookProc proc, IntPtr module, uint thread);

    [DllImport("user32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetClassNameW(IntPtr window, [Out] char[] name, int max);

    [DllImport("user32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetWindowLongPtrW(IntPtr window, int index);

    [DllImport("user32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr window, int index, IntPtr value);

    [DllImport("user32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr CallWindowProcW(IntPtr proc, IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetDpiForWindow(IntPtr window);

    [DllImport("kernel32.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetCurrentThreadId();
}

/// <summary>
/// A test that asks Windows for the real screen and compares the answer with the code's: there is no real screen to ask while the runner's small one is emulated
/// (<see cref="ScreenLimits.EmulateVariable"/>), and the test is skipped then.
/// </summary>
public sealed class RealScreenFactAttribute : FactAttribute
{
    public RealScreenFactAttribute()
    {
        if (ScreenLimits.Emulating) { Skip = "compares the code's answer with Windows' real screen; the runner's small screen is emulated in this run"; }
    }
}

/// <summary>A test of the emulation itself: it applies only while the runner's small screen is emulated (<see cref="ScreenLimits.EmulateVariable"/>).</summary>
public sealed class EmulatedScreenFactAttribute : FactAttribute
{
    public EmulatedScreenFactAttribute()
    {
        if (!ScreenLimits.Emulating) { Skip = "checks the emulated small screen; set SGC_EMULATE_SMALL_SCREEN=1 (tests/check.ps1 does, for the classes marked Screen=Size)"; }
    }
}
