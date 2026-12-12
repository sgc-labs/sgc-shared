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
/// Ends the installed app that a silent removal finds still open (issue sgc-labs/PuddleJumper#25), and the copies the setup window ends before the app's
/// package runs (sgc-labs/PuddleJumper#147; compiled into its .NET Framework 4.8 build as source).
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

    /// <summary>Ends the process at once, through the open handle. True when Windows accepted that.</summary>
    bool Terminate();

    /// <summary>Waits for the process to be gone, for at most <paramref name="span"/>. True when it is gone.</summary>
    bool WaitForExit(TimeSpan span);
}

/// <summary>The processes of this PC (replaceable in tests).</summary>
public interface IProcessTable
{
    /// <summary>The ids of the processes whose program file is named <paramref name="imageName"/> (without the extension), in every session. A guess at who to look at, never the proof: each is checked through its own handle.</summary>
    IReadOnlyList<int> IdsNamed(string imageName);

    /// <summary>Opens the process with this id for looking at and ending it, or null when it is gone or may not be opened.</summary>
    IOpenedProcess? Open(int id);
}

/// <summary>
/// Ends the installed app a silent removal finds open (issue sgc-labs/PuddleJumper#25): with Windows Installer's quiet removal nobody is asked to close it, and an app
/// left running keeps running without its files. Only a process whose full image path is exactly <c>appPath</c> is ended (compared with no regard to
/// capitals, after both are made full paths), so a copy of the app in another folder, another program with the same file name and every other process are
/// left alone. The path is read from the process's own handle, and that same handle ends it, so a process id handed on to another program between
/// the look and the end cannot be the one ended. No request to close a window is sent first: a window in another person's session cannot be reached
/// from the account Windows Installer runs this as, and the app is being removed in any case; a removal by hand has already been offered the choice
/// to close it by Windows Installer, and finds nothing here. Everything is bounded by a limit and nothing it meets fails the removal.
/// </summary>
public sealed class InstalledAppEnder(IProcessTable processes, Func<TimeSpan>? elapsed = null) : IInstalledAppEnder
{
    private readonly Func<TimeSpan> _elapsed = elapsed ?? StopwatchClock();

    /// <inheritdoc />
    public int EndRunning(string appPath, TimeSpan limit)
    {
        int ended = 0;
        try
        {
            if (string.IsNullOrWhiteSpace(appPath) || !Path.IsPathFullyQualified(appPath)) { return 0; }
            string wanted = Path.GetFullPath(appPath);
            TimeSpan start = _elapsed();
            foreach (int id in processes.IdsNamed(Path.GetFileNameWithoutExtension(wanted)))
            {
                if (_elapsed() - start >= limit) { break; }
                try
                {
                    using IOpenedProcess? process = processes.Open(id);
                    if (process is null) { continue; }
                    string? path = process.ImagePath;
                    if (path is null || !Path.IsPathFullyQualified(path) || !string.Equals(Path.GetFullPath(path), wanted, StringComparison.OrdinalIgnoreCase)) { continue; }
                    if (!process.Terminate()) { continue; }
                    TimeSpan left = limit - (_elapsed() - start);
                    if (left < TimeSpan.Zero) { left = TimeSpan.Zero; }
                    _ = process.WaitForExit(left);
                    ended++;
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // this one could not be looked at or ended: the others still are, and the removal goes on
                }
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // the list of processes could not be made: nothing more can be done, and nothing here may fail the removal
        }
        return ended;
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
        return new Opened(handle);
    }

    private sealed class Opened(SafeProcessHandle handle) : IOpenedProcess
    {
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
    }
}
