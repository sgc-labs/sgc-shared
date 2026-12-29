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
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>One process, held open: what was looked at is what is ended.</summary>
public interface IServiceProcess : IDisposable
{
    /// <summary>Its number, no other process's for as long as this is held.</summary>
    int Id { get; }

    /// <summary>The full path of its program file, or null when Windows does not say.</summary>
    string? ImagePath { get; }

    /// <summary>Whether it has ended.</summary>
    bool HasEnded { get; }

    /// <summary>
    /// Whether the service's identity <paramref name="sid"/> is in its token, also where it only denies. Null when it cannot be read.
    /// </summary>
    bool? Carries(string sid);
}

/// <summary>This PC's processes, with the right to open another account's on until this is disposed (replaceable in tests).</summary>
public interface IServiceProcesses : IDisposable
{
    /// <summary>The ids of every process.</summary>
    IReadOnlyList<int> Ids();

    /// <summary>
    /// Opens a process to look at it, or with <paramref name="toEnd"/> to end it too. Null when it is gone or Windows refuses.
    /// </summary>
    IServiceProcess? Open(int id, bool toEnd);

    /// <summary>Ends all of them together, so that none can start another in time.</summary>
    void EndAll(IReadOnlyList<IServiceProcess> found);
}

/// <summary>
/// Ends what a stopped service left running: every process with the service's own identity (its SID, which Windows puts in the token of all
/// it starts), whatever its program. The SID is read again from the handle that ends the process. The service's own process is known by its
/// number and needs no SID, as it can close its token to others. Any other whose token cannot be read is never ended, and counts as left
/// only when it runs a program from the service's own folder.
/// </summary>
/// <param name="open">Opens the processes for one look.</param>
/// <param name="elapsed">The time since any fixed moment.</param>
/// <param name="pause">Waits between two looks.</param>
public sealed class ServiceProcessEnder(Func<IServiceProcesses> open, Func<TimeSpan> elapsed, Action<TimeSpan> pause)
{
    /// <summary>How long one that is on its way out has before it is ended.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

    /// <summary>The time after which nothing more is tried.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private const int HoldTries = 3;

    private static readonly TimeSpan BetweenLooks = TimeSpan.FromMilliseconds(250);

    /// <summary>For the real processes of this PC.</summary>
    public ServiceProcessEnder() : this(() => new WindowsServiceProcesses(), () => Stopwatch.GetElapsedTime(0), Thread.Sleep) { }

    /// <summary>
    /// Opens the service's own process, to be asked for before the service is told to stop: from then on Windows does not vouch for its
    /// number. Null when there is none. One that Windows does not let be opened is watched by its number, and never ended.
    /// </summary>
    /// <param name="number">Asks Windows for the number; 0 in any state in which Windows does not vouch for it.</param>
    /// <param name="mayEnd">False to watch it only: it is not certain that the process is the service's alone.</param>
    public IServiceProcess? Hold(Func<int> number, bool mayEnd = true)
    {
        ArgumentNullException.ThrowIfNull(number);
        for (int attempt = 0; attempt < HoldTries; attempt++)
        {
            int id = number();
            if (id <= 0 || id == ProcessIds.Own) { return null; }
            IServiceProcess? held;
            using (IServiceProcesses processes = open()) { held = processes.Open(id, toEnd: false); }
            // still the service's number while the process is held: no other can have had it
            if (number() == id) { return held is not null && mayEnd ? held : new Watched(open, id, held); }
            held?.Dispose();
        }
        return null;
    }

    /// <summary>True when two looks in a row found nothing left.</summary>
    /// <param name="serviceSid">The service's SID (<c>S-1-5-80-…</c>); no other kind is taken.</param>
    /// <param name="folder">The service's own folder.</param>
    /// <param name="writable">The folder in it that the service can write, where a program proves nothing; null for none.</param>
    /// <param name="own">The service's own process (<see cref="Hold"/>), which must be seen to end; null when it is not known.</param>
    public bool End(string serviceSid, string folder, string? writable = null, IServiceProcess? own = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        // a group that other programs carry would end them too, as S-1-5-80-0 (every service) would
        if (serviceSid?.Split('-') is not ["S", "1", "5", "80", _, _, _, _, _])
        {
            throw new ArgumentException("Not a service's SID.", nameof(serviceSid));
        }
        string inside = Inside(folder);
        string? besides = writable is null ? null : Inside(writable);
        TimeSpan start = elapsed();
        for (bool cleanBefore = false; ;)
        {
            TimeSpan passed = elapsed() - start;
            bool clean = NothingLeft(serviceSid, inside, besides, own, toEnd: passed >= Grace);
            if (clean && cleanBefore) { return true; }
            if (passed >= Limit) { return false; }
            cleanBefore = clean;
            pause(BetweenLooks);
        }
    }

    private static string Inside(string folder) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;

    private static bool RunsFrom(IServiceProcess process, string inside, string? besides) =>
        process.ImagePath is { } path && path.StartsWith(inside, StringComparison.OrdinalIgnoreCase)
        && (besides is null || !path.StartsWith(besides, StringComparison.OrdinalIgnoreCase));

    private bool NothingLeft(string sid, string inside, string? besides, IServiceProcess? own, bool toEnd)
    {
        List<IServiceProcess> found = [];
        bool clean = true;
        bool ownRuns = own?.HasEnded == false;   // before the look: it may need one of its own
        using IServiceProcesses processes = open();
        try
        {
            if (ownRuns)
            {
                clean = false;
                // No identity is read here: a program can close its token to others, and Windows itself gave the number, which stays this
                // process's while it is held.
                if (toEnd && own is not Watched && processes.Open(own!.Id, toEnd: true) is { } itself) { found.Add(itself); }
            }
            foreach (int id in processes.Ids())
            {
                if (id == own?.Id) { continue; }
                // held while the same id is opened again, so it cannot become another process's
                using IServiceProcess? seen = processes.Open(id, toEnd: false);
                if (seen is null) { continue; }
                bool? carries = seen.Carries(sid);
                if (carries is null && RunsFrom(seen, inside, besides)) { clean = false; }
                if (carries != true) { continue; }
                clean = false;
                if (!toEnd || processes.Open(id, toEnd: true) is not { } held) { continue; }
                found.Add(held);
                if (held.Carries(sid) == true) { continue; }
                _ = found.Remove(held);
                held.Dispose();
            }
            if (found.Count != 0) { processes.EndAll(found); }
            return clean;
        }
        finally
        {
            foreach (IServiceProcess held in found) { held.Dispose(); }
        }
    }

    /// <summary>The service's process that is never ended here. One that could not be opened has ended once its number is gone.</summary>
    private sealed class Watched(Func<IServiceProcesses> open, int id, IServiceProcess? held) : IServiceProcess
    {
        public int Id => id;

        public string? ImagePath => held?.ImagePath;

        public bool HasEnded
        {
            get
            {
                if (held is not null) { return held.HasEnded; }
                using IServiceProcesses processes = open();
                return !processes.Ids().Contains(id);
            }
        }

        public bool? Carries(string sid) => held?.Carries(sid);

        public void Dispose() => held?.Dispose();
    }
}

/// <summary>
/// The real processes, looked at with the debug right on (<see cref="DebugRight"/>).
/// </summary>
internal sealed class WindowsServiceProcesses : IServiceProcesses
{
    private const uint Terminate = 0x0001, SetQuota = 0x0100, QueryLimited = 0x1000, Synchronize = 0x00100000;
    private const uint TokenQuery = 0x0008;
    private const int TokenGroups = 2, MostPath = 32768;

    private readonly DebugRight _right = new();

    public void Dispose() => _right.Dispose();

    public IReadOnlyList<int> Ids() => ProcessIds.Others();

    public IServiceProcess? Open(int id, bool toEnd)
    {
        uint access = QueryLimited | Synchronize | (toEnd ? Terminate | SetQuota : 0);
        SafeProcessHandle handle = NativeMethods.OpenProcess(access, false, (uint)id);
        if (!handle.IsInvalid) { return new Opened(handle, id); }
        handle.Dispose();
        return null;
    }

    public void EndAll(IReadOnlyList<IServiceProcess> found)
    {
        using SafeFileHandle job = NativeMethods.CreateJobObjectW(IntPtr.Zero, null);
        List<SafeProcessHandle> alone = [];
        foreach (Opened process in found.Cast<Opened>())
        {
            if (job.IsInvalid || !NativeMethods.AssignProcessToJobObject(job, process.Handle)) { alone.Add(process.Handle); }
        }
        if (!job.IsInvalid) { _ = NativeMethods.TerminateJobObject(job, 1); }
        // one whose own job forbids another
        foreach (SafeProcessHandle process in alone) { _ = NativeMethods.TerminateProcess(process, 1); }
    }

    private sealed class Opened(SafeProcessHandle handle, int id) : IServiceProcess
    {
        public int Id => id;

        internal SafeProcessHandle Handle => handle;

        public string? ImagePath
        {
            get
            {
                char[] path = new char[MostPath];
                uint size = MostPath;
                return NativeMethods.QueryFullProcessImageNameW(handle, 0, path, ref size) ? new string(path, 0, (int)size) : null;
            }
        }

        public bool HasEnded => NativeMethods.WaitForSingleObject(handle, 0) == 0;

        public bool? Carries(string sid)
        {
            if (!NativeMethods.OpenProcessToken(handle, TokenQuery, out SafeAccessTokenHandle token)) { return null; }
            using (token)
            {
                _ = NativeMethods.GetTokenInformation(token, TokenGroups, IntPtr.Zero, 0, out int size);
                if (size <= 0) { return null; }
                IntPtr groups = Marshal.AllocHGlobal(size);
                try
                {
                    if (!NativeMethods.GetTokenInformation(token, TokenGroups, groups, size, out _)) { return null; }
                    // TOKEN_GROUPS: a count, then pairs of a pointer to the SID and its attributes, which do not matter here
                    SecurityIdentifier wanted = new(sid);
                    int count = Marshal.ReadInt32(groups);
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr one = Marshal.ReadIntPtr(groups, IntPtr.Size + (i * 2 * IntPtr.Size));
                        if (wanted.Equals(new SecurityIdentifier(one))) { return true; }
                    }
                    return false;
                }
                finally { Marshal.FreeHGlobal(groups); }
            }
        }

        public void Dispose() => handle.Dispose();
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetTokenInformation(SafeAccessTokenHandle token, int information, IntPtr buffer, int length,
            out int needed);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, [Out] char[] name, ref uint size);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeFileHandle CreateJobObjectW(IntPtr security, string? name);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateJobObject(SafeFileHandle job, uint exitCode);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TerminateProcess(SafeProcessHandle process, uint exitCode);
    }
}
