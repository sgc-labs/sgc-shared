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
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>
/// Ends the installed app that a silent removal finds still open, and the copies the setup window ends before the app's
/// package runs (compiled into its .NET Framework 4.8 build as source).
/// </summary>
public interface IInstalledAppEnder
{
    /// <summary>
    /// Ends every running copy of exactly the program at <paramref name="appPath"/> (and nothing else), in any session, taking no longer than
    /// <paramref name="limit"/> in all. Never throws. Returns how many were ended.
    /// </summary>
    int EndRunning(string appPath, TimeSpan limit);
}

/// <summary>A process this run holds open: what it is, and the ability to end it. It is one handle, so what was looked at is what is ended.</summary>
public interface IOpenedProcess : IDisposable
{
    /// <summary>The full path of the program file this process runs (asked of the open handle), or null when Windows does not say.</summary>
    string? ImagePath { get; }

    /// <summary>True when the process runs in the same Windows session as this one, where the app's close signal reaches it (<see cref="AppCloseSignal"/>).</summary>
    bool InThisSession { get; }

    /// <summary>Ends the process at once, through the open handle. True when Windows accepted that.</summary>
    bool Terminate();

    /// <summary>Waits for the process to be gone, for at most <paramref name="span"/>. True when it is gone.</summary>
    bool WaitForExit(TimeSpan span);
}

/// <summary>The processes of this PC (replaceable in tests).</summary>
public interface IProcessTable
{
    /// <summary>Ids of processes in any session whose program file is named <paramref name="imageName"/> (no extension). Only a guess, never proof: each process is checked through its own handle.</summary>
    IReadOnlyList<int> IdsNamed(string imageName);

    /// <summary>Opens the process with this id for looking at and ending it, or null when it is gone or may not be opened.</summary>
    IOpenedProcess? Open(int id);
}

/// <summary>Asks the app's copy in this Windows session to close itself, as Close in its tray menu does (replaceable in tests).</summary>
public interface IAppCloseSignal
{
    /// <summary>Sends the request. Returns what withdraws it again once disposed, or null when no copy in this session listens for it.</summary>
    IDisposable? Send();
}

/// <summary>
/// The family's close request, by the app's one-copy name (<c>Sgc.Shell.SingleInstance</c>): a named event in this session's own namespace
/// (<c>Local\</c>), which the app's first copy listens on and answers by closing as Close in its tray menu does, tray icon and all. Only this session
/// is reached (Windows gives each session its own <c>Local\</c> names), and only a process that may already end the app may set it.
/// </summary>
public sealed class AppCloseSignal(string oneCopyName) : IAppCloseSignal
{
    /// <summary>The event's full name for the app whose one-copy lock is named <paramref name="oneCopyName"/>.</summary>
    public static string EventName(string oneCopyName) => @"Local\" + oneCopyName + ".Close";

    /// <inheritdoc />
    public IDisposable? Send()
    {
        if (string.IsNullOrEmpty(oneCopyName) || !EventWaitHandle.TryOpenExisting(EventName(oneCopyName), out EventWaitHandle? signal)) { return null; }
        try
        {
            _ = signal.Set();
            return new Withdraw(signal);
        }
        catch
        {
            signal.Dispose();
            throw;
        }
    }

    /// <summary>Clears the request before letting go of it, so none is left for a copy that starts later.</summary>
    private sealed class Withdraw(EventWaitHandle signal) : IDisposable
    {
        public void Dispose()
        {
            try { _ = signal.Reset(); }
            catch (ObjectDisposedException) { }
            signal.Dispose();
        }
    }
}

/// <summary>
/// Ends the installed app's open copies. Setup calls it just before the app's package runs, and a quiet Windows Installer
/// removal calls it for what is left. An app left running keeps running without its files.
/// Only processes whose full image path equals <c>appPath</c> (case-insensitive, both made full paths) are ended.
/// The path is read from the process's own handle and that handle ends it, so a reused process id is never ended.
/// Given the app's close signal, it first asks the copy in this session to close as Close in its tray menu does, so its tray icon goes with it,
/// and waits up to <c>closeWait</c> (3 seconds unless given) for it. Restart Manager does the same: it asks first and ends only what does not close
/// (learn.microsoft.com/windows/win32/rstmgr/guidelines-for-applications). A copy in another session is not reached by the signal
/// (Windows Installer's account cannot reach a window there either), so it is ended at once. All work is bounded by the limit and nothing it meets fails the job.
/// </summary>
public sealed class InstalledAppEnder(IProcessTable processes, Func<TimeSpan>? elapsed = null, IAppCloseSignal? closeSignal = null, TimeSpan? closeWait = null) : IInstalledAppEnder
{
    /// <summary>How long a copy asked to close is given before it is ended, unless another time is given.</summary>
    public static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(3);

    private readonly Func<TimeSpan> _elapsed = elapsed ?? StopwatchClock();
    private readonly TimeSpan _closeWait = closeWait ?? CloseWait;

    /// <summary>
    /// The same path, or another spelling of it: a program started by a short 8.3 name is reported by that name. Then both are opened, following no link,
    /// and are the same file only if Windows gives them the same id.
    /// </summary>
    internal static bool IsSameFile(string path, string wanted)
    {
        if (string.Equals(SafeFs.FullPath(path), wanted, StringComparison.OrdinalIgnoreCase)) { return true; }
        if (!path.Contains('~')) { return false; }
        using SafeNode one = SafeFs.OpenRoot(path, directory: false);
        using SafeNode other = SafeFs.OpenRoot(wanted, directory: false);
        return one.FileId == other.FileId;
    }

    /// <inheritdoc />
    public int EndRunning(string appPath, TimeSpan limit)
    {
        int ended = 0;
        List<IOpenedProcess> found = [];
        try
        {
            if (string.IsNullOrWhiteSpace(appPath) || !Path.IsPathFullyQualified(appPath)) { return 0; }
            string wanted = Path.GetFullPath(appPath);
            TimeSpan start = _elapsed();
            TimeSpan Left()
            {
                TimeSpan left = limit - (_elapsed() - start);
                return left < TimeSpan.Zero ? TimeSpan.Zero : left;
            }
            foreach (int id in processes.IdsNamed(Path.GetFileNameWithoutExtension(wanted)))
            {
                if (Left() <= TimeSpan.Zero) { break; }
                IOpenedProcess? process = null;
                try
                {
                    process = processes.Open(id);
                    if (process is null) { continue; }
                    string? path = process.ImagePath;
                    if (path is not null && Path.IsPathFullyQualified(path) && IsSameFile(path, wanted))
                    {
                        found.Add(process);
                        process = null;   // held until the end, so the process waited on and ended is the one looked at
                    }
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // this one could not be looked at: the others still are, and the removal goes on
                }
                finally
                {
                    process?.Dispose();
                }
            }
            List<IOpenedProcess> left = AskToClose(found, Left, ref ended);
            foreach (IOpenedProcess process in left)
            {
                try
                {
                    if (!process.Terminate()) { continue; }
                    _ = process.WaitForExit(Left());
                    ended++;
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // this one could not be ended: the others still are, and the removal goes on
                }
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // the list of processes could not be made: nothing more can be done, and nothing here may fail the removal
        }
        finally
        {
            foreach (IOpenedProcess process in found)
            {
                try { process.Dispose(); }
                catch (Exception e) when (e is not OutOfMemoryException) { /* nothing more to do with it */ }
            }
        }
        return ended;
    }

    /// <summary>
    /// Asks the copy in this session to close, when one of those found runs here and the app listens, and waits for it, no longer than the close wait
    /// and what is left of the limit. Counts those that closed, and returns the rest. The request is withdrawn before this returns.
    /// </summary>
    private List<IOpenedProcess> AskToClose(List<IOpenedProcess> found, Func<TimeSpan> left, ref int ended)
    {
        List<IOpenedProcess> rest = [.. found];
        if (closeSignal is null || found.Count == 0) { return rest; }
        List<IOpenedProcess> here = found.Where(InThisSession).ToList();
        if (here.Count == 0 || left() <= TimeSpan.Zero) { return rest; }
        IDisposable? sent;
        try { sent = closeSignal.Send(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return rest; }   // not asked: each is ended as before
        if (sent is null) { return rest; }
        try
        {
            TimeSpan start = _elapsed();
            foreach (IOpenedProcess process in here)
            {
                TimeSpan wait = _closeWait - (_elapsed() - start);
                TimeSpan most = left();
                if (most < wait) { wait = most; }
                if (wait < TimeSpan.Zero) { wait = TimeSpan.Zero; }
                try
                {
                    if (process.WaitForExit(wait))
                    {
                        _ = rest.Remove(process);
                        ended++;
                    }
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // not known to be gone: it is ended with the rest
                }
            }
        }
        finally
        {
            try { sent.Dispose(); }
            catch (Exception e) when (e is not OutOfMemoryException) { /* the request lasts only while it is held open */ }
        }
        return rest;
    }

    private static bool InThisSession(IOpenedProcess process)
    {
        try { return process.InThisSession; }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }
    }

    private static Func<TimeSpan> StopwatchClock()
    {
        Stopwatch clock = Stopwatch.StartNew();
        return () => clock.Elapsed;
    }
}

/// <summary>The real processes of this PC.</summary>
public sealed class WindowsProcessTable : IProcessTable
{
    private const uint Terminate = 0x0001;
    private const uint Synchronize = 0x00100000;
    private const uint QueryLimitedInformation = 0x1000;
    private const int MostPath = 32768;

    /// <inheritdoc />
    public IReadOnlyList<int> IdsNamed(string imageName)
    {
        List<int> ids = [];
        foreach (Process p in Process.GetProcessesByName(imageName))
        {
            using (p) { ids.Add(p.Id); }
        }
        return ids;
    }

    /// <inheritdoc />
    public IOpenedProcess? Open(int id)
    {
        if (id <= 0) { return null; }
        SafeProcessHandle handle = NativeMethods.OpenProcess(QueryLimitedInformation | Terminate | Synchronize, false, (uint)id);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }
        return new Opened(handle, (uint)id);
    }

    /// <summary>The session this process runs in.</summary>
    private static readonly int s_session = CurrentSession();

    private static int CurrentSession()
    {
        using Process self = Process.GetCurrentProcess();
        return self.SessionId;
    }

    /// <param name="handle">The open handle, which also keeps the id from being given to another process while it is held.</param>
    /// <param name="id">The process's id.</param>
    private sealed class Opened(SafeProcessHandle handle, uint id) : IOpenedProcess
    {
        // ProcessIdToSessionId opens the process again by id and needs PROCESS_QUERY_INFORMATION; where Windows refuses that, the copy counts as elsewhere
        // and is ended without being asked, as it was before the close signal
        public bool InThisSession => NativeMethods.ProcessIdToSessionId(id, out uint session) && session == (uint)s_session;

        public string? ImagePath
        {
            get
            {
                char[] path = new char[MostPath];
                uint size = (uint)path.Length;
                return NativeMethods.QueryFullProcessImageNameW(handle, 0, path, ref size) && size > 0 && size <= MostPath ? new string(path, 0, (int)size) : null;
            }
        }

        public bool Terminate() => NativeMethods.TerminateProcess(handle, 1);

        public bool WaitForExit(TimeSpan span)
        {
            double ms = Math.Min(Math.Max(span.TotalMilliseconds, 0), 60_000);
            return NativeMethods.WaitForSingleObject(handle, (uint)ms) == 0;
        }

        public void Dispose() => handle.Dispose();
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, [Out] char[] name, ref uint size);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
    }
}
