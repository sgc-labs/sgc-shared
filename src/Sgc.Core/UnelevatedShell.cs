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
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Sgc.Core;

/// <summary>What became of a start asked of <see cref="UnelevatedShell"/>.</summary>
public enum ShellStartOutcome
{
    /// <summary>Windows was asked to start it, as the person signed in, and did not refuse.</summary>
    Started,

    /// <summary>The process has administrator rights and there is no desktop shell to ask (Explorer is not running in this session): nothing was started.</summary>
    NoDesktopShell,

    /// <summary>The shell, or Windows, refused or failed: nothing was started.</summary>
    Refused,

    /// <summary>Nothing had been handed over when <see cref="UnelevatedShell.Wait"/> ended, and nothing will be: nothing was started.</summary>
    NoAnswer,

    /// <summary>
    /// The start had been handed over, but had not come back when <see cref="UnelevatedShell.Wait"/> ended: it is not known whether it worked, and it may
    /// still happen afterwards.
    /// </summary>
    TimedOut,
}

/// <summary>What became of a start asked of <see cref="UnelevatedShell"/>, and in words for a log, why.</summary>
/// <param name="Outcome">What became of it.</param>
/// <param name="Detail">For a log: what was started, or why not. Never shown to a person.</param>
public sealed record ShellStartResult(ShellStartOutcome Outcome, string Detail)
{
    /// <summary>True when Windows was asked to start it and did not refuse.</summary>
    public bool Started => Outcome == ShellStartOutcome.Started;
}

/// <summary>
/// Starts a program, or opens a page or a Settings page, as the person signed in, never with the caller's administrator rights: the family's one way to do
/// that, used by the setup window (whose process is elevated when the setup .exe was started as administrator) and by an app that finds itself elevated.
/// Compiled into the setup's .NET Framework 4.8 build as source, so it holds no tuple.
/// <para>
/// When this process's token is not elevated (<see cref="ProcessToken"/>), the start is an ordinary shell start, which gives the new process this process's
/// own, unelevated token. When it is elevated, or Windows will not say, the start is handed to the desktop's own shell (Explorer, which runs as the person,
/// unelevated) through its <c>Shell.Application</c> object, found from the desktop window: ShellWindows.FindWindowSW (CSIDL_DESKTOP, SWC_DESKTOP,
/// SWFO_NEEDDISPATCH), IServiceProvider.QueryService (SID_STopLevelBrowser), IShellBrowser.QueryActiveShellView, IShellView.GetItemObject (SVGIO_BACKGROUND),
/// the view's <c>Application</c>, and its <c>IShellDispatch2.ShellExecute</c>. That is the pattern of Raymond Chen's "How can I launch an unelevated process
/// from my elevated process and vice versa?" (The Old New Thing, 2013) and of WiX's own <c>ShelExecUnelevated</c> (dutil, shelutil.cpp). Before the start,
/// this process's right to bring a window to the front is passed to Explorer (CoAllowSetForegroundWindow, on the shell object's proxy, as Microsoft Learn
/// says it is to be called), so the new window is not left behind others. If that route cannot be taken, nothing is started: it never falls back to a start
/// with this process's rights.
/// </para>
/// <para>
/// Either way the start runs on a single-threaded worker of its own, as the shell's objects and ShellExecuteEx expect, and the caller waits no longer than
/// <see cref="Wait"/> for it. A program, given by its full path, starts in its own folder.
/// </para>
/// </summary>
public static class UnelevatedShell
{
    /// <summary>How long a caller waits for a start before it goes on without knowing (<see cref="ShellStartOutcome.TimedOut"/>, <see cref="ShellStartOutcome.NoAnswer"/>).</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Starts <paramref name="target"/> (a program by its full path, a web address or a Settings page) as the person signed in. Blocks for up to
    /// <see cref="Wait"/> when this process is elevated and the shell is slow: a window that shows it is waiting calls it
    /// from another thread. Never throws for a start that could not be done: the result says so.
    /// </summary>
    /// <param name="target">What to start or open.</param>
    /// <param name="arguments">For a program, its command line after its name, already quoted.</param>
    public static ShellStartResult Open(string target, string arguments = "") =>
        Start(target, arguments, null, MustUseDesktop(ProcessToken.OfThisProcess()), DesktopShell.Instance, PlainStart, Wait);

    /// <summary>
    /// Starts <paramref name="program"/> through the desktop's shell whatever this process's token is: for a caller that has already read its token and
    /// decided. Blocks for up to <see cref="Wait"/>.
    /// </summary>
    /// <param name="program">The program, by its full path.</param>
    /// <param name="arguments">Its command line after its name, already quoted.</param>
    /// <param name="directory">The folder it starts in; empty for the program's own folder.</param>
    public static ShellStartResult ThroughDesktop(string program, string arguments, string directory) =>
        Start(program, arguments, directory, true, DesktopShell.Instance, PlainStart, Wait);

    /// <summary>
    /// As <see cref="ThroughDesktop"/>, for a program that is to show nothing: it is asked to start with no window, and this process keeps its right to be
    /// in front, so the window that asked stays there.
    /// </summary>
    /// <param name="program">The program, by its full path.</param>
    /// <param name="arguments">Its command line after its name, already quoted.</param>
    public static ShellStartResult ThroughDesktopUnseen(string program, string arguments) =>
        Start(program, arguments, null, true, DesktopShell.Instance, PlainStart, Wait, unseen: true);

    /// <summary>The rule: the desktop's shell is used unless the token is known not to be elevated.</summary>
    internal static bool MustUseDesktop(ProcessToken? token) => token is not { Elevated: false };

    /// <summary>
    /// The folder a start runs in: <paramref name="directory"/> when given; else, for a program by its full path, the program's own folder; else empty (a web
    /// address or a Settings page, which have none).
    /// </summary>
    internal static string DirectoryFor(string target, string? directory)
    {
        if (!string.IsNullOrEmpty(directory)) { return directory!; }
        if (string.IsNullOrEmpty(target) || !Path.IsPathFullyQualified(target)) { return string.Empty; }
        try { return Path.GetDirectoryName(target) ?? string.Empty; }
        catch (ArgumentException) { return string.Empty; }   // .NET Framework refuses some characters in a path
    }

    /// <summary>The start itself, with its parts given, for the tests.</summary>
    internal static ShellStartResult Start(string target, string arguments, string? directory, bool elevated, IDesktopShell desktop,
        Action<string, string, string> plain, TimeSpan wait, bool unseen = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(desktop);
        ArgumentNullException.ThrowIfNull(plain);
        if (unseen && !elevated) { throw new ArgumentException("A start with no window goes through the desktop's shell.", nameof(unseen)); }
        string folder = DirectoryFor(target, directory);
        Request request = new();
        Thread worker = new(() => request.Finish(Run(target, arguments, folder, elevated, desktop, plain, request, unseen)))
        {
            IsBackground = true,   // a start that never comes back never keeps the process alive
            Name = "Sgc.Core.UnelevatedShell",
        };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        if (request.Done.Wait(wait)) { return request.Done.Result; }
        // too late: a start not yet handed over never will be; one that was may still happen
        return request.Abandon()
            ? new ShellStartResult(ShellStartOutcome.NoAnswer, $"nothing was started for {target}: no answer within {wait.TotalSeconds:0} seconds")
            : new ShellStartResult(ShellStartOutcome.TimedOut, $"{target} was handed over, with no answer within {wait.TotalSeconds:0} seconds; it may still start");
    }

    // on the worker
    private static ShellStartResult Run(string target, string arguments, string folder, bool elevated, IDesktopShell desktop, Action<string, string, string> plain,
        Request request, bool unseen)
    {
        try
        {
            if (!elevated)
            {
                if (!request.HandOver()) { return Late(target); }
                plain(target, arguments, folder);
                return new ShellStartResult(ShellStartOutcome.Started, $"started {target} as this process (not elevated)");
            }
            if (desktop.Find() is not { } shell) { return new ShellStartResult(ShellStartOutcome.NoDesktopShell, $"did not start {target}: no desktop shell to start it"); }
            try
            {
                if (!unseen) { desktop.AllowForeground(shell); }
                if (!request.HandOver()) { return Late(target); }
                desktop.Execute(shell, target, arguments, folder, unseen);
                return new ShellStartResult(ShellStartOutcome.Started, $"started {target} through the desktop's shell");
            }
            finally { desktop.Release(shell); }
        }
#pragma warning disable CA1031   // on a thread of its own, an exception nobody catches would end the process: every no becomes the result
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // COM's own errors, what a late-bound call throws for a member or argument the shell does not take, and a plain start's Win32Exception,
            // InvalidOperationException or FileNotFoundException: whatever form a no takes, nothing was started
            return new ShellStartResult(ShellStartOutcome.Refused, $"did not start {target}: {e.GetType().Name}: {e.Message}");
        }
#pragma warning restore CA1031
    }

    private static ShellStartResult Late(string target) => new(ShellStartOutcome.NoAnswer, $"did not start {target}: the caller had stopped waiting");

    // an ordinary shell start, with this process's own token: only when that token is not elevated
    private static void PlainStart(string target, string arguments, string folder) =>
        Process.Start(new ProcessStartInfo(target, arguments) { UseShellExecute = true, WorkingDirectory = folder })?.Dispose();

    // one start's state, shared by the caller and the worker: whether the start was handed over (and so may happen), or the caller stopped waiting first
    private sealed class Request
    {
        private const int Waiting = 0, HandedOver = 1, Abandoned = 2;
        private int _state = Waiting;
        private readonly TaskCompletionSource<ShellStartResult> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<ShellStartResult> Done => _done.Task;

        public void Finish(ShellStartResult result) => _ = _done.TrySetResult(result);

        // the worker, just before the start: false when the caller has stopped waiting, so nothing is started after it was told nothing would be
        public bool HandOver() => Interlocked.CompareExchange(ref _state, HandedOver, Waiting) == Waiting;

        // the caller, when the wait ends: true when nothing had been handed over, and now never will be
        public bool Abandon() => Interlocked.CompareExchange(ref _state, Abandoned, Waiting) == Waiting;
    }
}

/// <summary>The desktop's shell, as <see cref="UnelevatedShell"/> uses it; every call is made on its single-threaded worker. For the tests, a stand-in.</summary>
internal interface IDesktopShell
{
    /// <summary>The desktop shell's <c>Shell.Application</c> object, or null when there is no desktop shell.</summary>
    object? Find();

    /// <summary>Lets the shell bring the window it starts to the front. Its answer is not needed.</summary>
    void AllowForeground(object shell);

    /// <summary>Asks the shell to start <paramref name="file"/>, with no window when <paramref name="unseen"/>. Throws when it refuses.</summary>
    void Execute(object shell, string file, string arguments, string directory, bool unseen);

    /// <summary>Lets go of the shell object.</summary>
    void Release(object shell);
}

/// <summary>The real <see cref="IDesktopShell"/>: Explorer's, found from the desktop window.</summary>
internal sealed class DesktopShell : IDesktopShell
{
    /// <summary>The one instance.</summary>
    public static readonly DesktopShell Instance = new();

    private const int ShowNormal = 1, Hidden = 0;   // SW_SHOWNORMAL, SW_HIDE

    /// <inheritdoc />
    public object? Find()
    {
        Type? type = Type.GetTypeFromCLSID(ShellWindowsClsid, throwOnError: false);
        if (type is null || Activator.CreateInstance(type) is not IShellWindows windows) { return null; }
        object? found = null, browser = null, view = null, background = null;
        try
        {
            object? location = CsidlDesktop, root = null;   // a VT_I4 CSIDL_DESKTOP, and an empty VARIANT
            found = windows.FindWindowSW(ref location, ref root, SwcDesktop, out _, SwfoNeedDispatch);
            if (found is not IServiceProvider services) { return null; }
            Guid service = SidSTopLevelBrowser, browserId = typeof(IShellBrowser).GUID;
            if (services.QueryService(ref service, ref browserId, out browser) < 0 || browser is not IShellBrowser shellBrowser) { return null; }
            if (shellBrowser.QueryActiveShellView(out view) < 0 || view is not IShellView shellView) { return null; }
            Guid dispatch = IidIDispatch;
            if (shellView.GetItemObject(SvgioBackground, ref dispatch, out background) < 0 || background is null) { return null; }
            return background.GetType().InvokeMember("Application", BindingFlags.GetProperty, null, background, null, CultureInfo.InvariantCulture);
        }
        finally
        {
            foreach (object? o in new[] { background, view, browser, found, windows }) { ReleaseIfCom(o); }
        }
    }

    /// <inheritdoc />
    public void AllowForeground(object shell) => _ = CoAllowSetForegroundWindow(shell, IntPtr.Zero);

    /// <inheritdoc />
    public void Execute(object shell, string file, string arguments, string directory, bool unseen) =>
        // IShellDispatch2.ShellExecute(File, Arguments, Directory, Operation, Show) (Microsoft Learn, "Shell.ShellExecute method"), bound early so that its
        // HRESULT is seen
        ThrowUnlessStarted(((IShellDispatch2)shell).ShellExecute(file, arguments, directory, "open", unseen ? Hidden : ShowNormal));

    /// <summary>
    /// Throws unless the shell's answer is <c>S_OK</c>. It answers <c>S_FALSE</c> for a start it did not make, which WiX's <c>ShelExecUnelevated</c>
    /// (dutil, shelutil.cpp) reads as a failure, and which a late-bound call would take for success.
    /// </summary>
    internal static void ThrowUnlessStarted(int hresult)
    {
        if (hresult != 0) { throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture, "the shell did not start it (0x{0:X8})", hresult)); }
    }

    /// <inheritdoc />
    public void Release(object shell) => ReleaseIfCom(shell);

    private static void ReleaseIfCom(object? o)
    {
        if (o is not null && Marshal.IsComObject(o)) { _ = Marshal.ReleaseComObject(o); }
    }

    private static readonly Guid ShellWindowsClsid = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid SidSTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidIDispatch = new("00020400-0000-0000-C000-000000000046");
    private const int CsidlDesktop = 0;
    private const int SwcDesktop = 8;
    private const int SwfoNeedDispatch = 1;
    private const uint SvgioBackground = 0;

    // ole32: passes this process's right to bring a window to the front to the COM server behind the proxy (Microsoft Learn, CoAllowSetForegroundWindow)
    [DllImport("ole32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CoAllowSetForegroundWindow([MarshalAs(UnmanagedType.IUnknown)] object unknown, IntPtr reserved);

    // shldisp.h: IShellDispatch2 (dual), which begins with IShellDispatch's methods. Only ShellExecute is called.
    [ComImport, Guid("A4C6892C-3BA9-11D2-9DEA-00C04FB16162"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    internal interface IShellDispatch2
    {
        void Application();
        void Parent();
        void NameSpace();
        void BrowseForFolder();
        void Windows();
        void Open();
        void Explore();
        void MinimizeAll();
        void UndoMinimizeAll();
        void FileRun();
        void CascadeWindows();
        void TileVertically();
        void TileHorizontally();
        void ShutdownWindows();
        void Suspend();
        void EjectPC();
        void SetTime();
        void TrayProperties();
        void Help();
        void FindFiles();
        void FindComputer();
        void RefreshMenu();
        void ControlPanelItem();
        void IsRestricted();

        [PreserveSig]
        int ShellExecute([MarshalAs(UnmanagedType.BStr)] string file, [MarshalAs(UnmanagedType.Struct)] object arguments,
            [MarshalAs(UnmanagedType.Struct)] object directory, [MarshalAs(UnmanagedType.Struct)] object operation, [MarshalAs(UnmanagedType.Struct)] object show);
    }

    // exdisp.h: IShellWindows (dual). Only FindWindowSW is called; the slots before it hold its place in the table.
    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IShellWindows
    {
        void Count();
        void Item();
        void NewEnum();
        void Register();
        void RegisterPending();
        void Revoke();
        void OnNavigate();
        void OnActivated();

        [return: MarshalAs(UnmanagedType.IDispatch)]
        object? FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object? pvarLoc, [MarshalAs(UnmanagedType.Struct)] ref object? pvarLocRoot, int swClass,
            out int phwnd, int swfwOptions);
    }

    // servprov.h
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object? ppvObject);
    }

    // shobjidl_core.h: IShellBrowser, after IOleWindow's two. Only QueryActiveShellView is called.
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        void GetWindow();
        void ContextSensitiveHelp();
        void InsertMenusSB();
        void SetMenuSB();
        void RemoveMenusSB();
        void SetStatusTextSB();
        void EnableModelessSB();
        void TranslateAcceleratorSB();
        void BrowseObject();
        void GetViewStateStream();
        void GetControlWindow();
        void SendControlMsg();

        [PreserveSig]
        int QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out object? ppshv);
    }

    // shobjidl_core.h: IShellView, after IOleWindow's two. Only GetItemObject is called.
    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        void GetWindow();
        void ContextSensitiveHelp();
        void TranslateAccelerator();
        void EnableModeless();
        void UIActivate();
        void Refresh();
        void CreateViewWindow();
        void DestroyViewWindow();
        void GetCurrentInfo();
        void AddPropertySheetPages();
        void SaveViewState();
        void SelectItem();

        [PreserveSig]
        int GetItemObject(uint uItem, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object? ppv);
    }
}
