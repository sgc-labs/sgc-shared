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
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace Sgc.Setup;

/// <summary>
/// Opens a page, a program or a Settings page for the person who is signed in, never with the setup program's own rights. The setup window's process is
/// normally not elevated (Burn elevates a separate engine process of its own), but it is when the setup .exe itself was started as administrator, from an
/// elevated prompt or by a tool that runs elevated; then a plain start would give the browser, the app or Settings the administrator's rights.
/// <para>
/// When the process is elevated, the start is handed to the desktop's own shell (Explorer, which runs as the person, unelevated) through its
/// <c>Shell.Application</c> object, found from the desktop window: the pattern WiX's own <c>ShelExecUnelevated</c> and Raymond Chen ("How can I launch an
/// unelevated process from my elevated process and vice versa?", The Old New Thing, 2013) use. If that cannot be done (no desktop shell, Explorer not
/// answering in time), nothing is opened and the reason is logged: it never falls back to a start with the setup's rights.
/// </para>
/// </summary>
internal static class ShellOpen
{
    /// <summary>How long the desktop's shell is given to take the start before the setup goes on without it.</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Opens <paramref name="target"/> as the person who is signed in. <paramref name="log"/> is told when it could not be opened.
    /// </summary>
    internal static void Start(string target, Action<string> log) => Start(target, log, IsElevated(), Plain, AsTheDesktop);

    /// <summary>The choice itself, with its parts given, for the tests.</summary>
    internal static void Start(string target, Action<string> log, bool elevated, Action<string> plain, Func<string, string?> asTheDesktop)
    {
        if (!elevated)
        {
            try { plain(target); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.FileNotFoundException)
            {
                log($"could not open {target}: {e.Message}");
            }
            return;
        }
        if (asTheDesktop(target) is { } why) { log($"did not open {target}: {why}"); }
    }

    /// <summary>
    /// True when this process runs with an administrator's full rights. With User Account Control on, a person in Administrators runs unelevated with that
    /// group as deny-only, and this is false (Microsoft Learn, WindowsPrincipal.IsInRole).
    /// </summary>
    internal static bool IsElevated()
    {
        using WindowsIdentity me = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static void Plain(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    // On its own single-threaded thread, as the shell's objects expect, and never longer than Wait: a desktop that does not answer leaves the setup as it was.
    // Null when the start was handed over; otherwise why not.
    private static string? AsTheDesktop(string target)
    {
        string? why = "the desktop did not answer in time";
        Thread worker = new(() =>
        {
            try
            {
                if (DesktopShell() is not { } shell) { why = "no desktop shell to start it"; return; }
                try
                {
                    // IShellDispatch2.ShellExecute(File, Arguments, Directory, Operation, Show): SW_SHOWNORMAL (Microsoft Learn, "Shell.ShellExecute method")
                    _ = shell.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, shell, [target, string.Empty, string.Empty, "open", 1],
                        CultureInfo.InvariantCulture);
                    why = null;
                }
                finally { _ = Marshal.ReleaseComObject(shell); }
            }
            catch (Exception e) when (e is COMException or TargetInvocationException or InvalidCastException or MissingMethodException)
            {
                why = e.Message;
            }
        })
        { IsBackground = true, Name = "Sgc.Setup.ShellOpen" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return worker.Join(Wait) ? why : "the desktop did not answer in time";
    }

    /// <summary>
    /// The desktop shell's <c>Shell.Application</c> object, which starts things as the person signed in, or null when there is no desktop shell (Explorer not
    /// running in this session). The desktop's folder view is found through ShellWindows.FindWindowSW (CSIDL_DESKTOP, SWC_DESKTOP, SWFO_NEEDDISPATCH), its
    /// top-level browser through IServiceProvider, its active view through IShellBrowser.QueryActiveShellView, and the view's background dispatch through
    /// IShellView.GetItemObject(SVGIO_BACKGROUND); that dispatch's Application property is the shell object. Must run on a single-threaded thread.
    /// </summary>
    internal static object? DesktopShell()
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
            foreach (object? o in new[] { background, view, browser, found, windows })
            {
                if (o is not null && Marshal.IsComObject(o)) { _ = Marshal.ReleaseComObject(o); }
            }
        }
    }

    private static readonly Guid ShellWindowsClsid = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid SidSTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidIDispatch = new("00020400-0000-0000-C000-000000000046");
    private const int CsidlDesktop = 0;
    private const int SwcDesktop = 8;
    private const int SwfoNeedDispatch = 1;
    private const uint SvgioBackground = 0;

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
