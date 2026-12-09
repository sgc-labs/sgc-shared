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
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

/// <summary>Starts the elevated helper. The real one asks Windows for administrator approval; a test starts the helper in-process.</summary>
public interface IHelperStarter
{
    /// <summary>Starts the helper at <paramref name="exePath"/> for an operation on a pipe. Returns once it is started (not finished).</summary>
    /// <returns>False when the person said no to Windows' approval prompt.</returns>
    Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel);

    /// <summary>
    /// The process id of the helper that <see cref="StartAsync"/> started, when Windows gave it (null otherwise, and by default). With it the app
    /// knows exactly which process may connect to the pipe, whatever else Windows will or will not say about it; without it no request is sent.
    /// </summary>
    int? StartedProcessId => null;
}

/// <summary>Starts the helper with Windows' administrator prompt (runas), by full path, with only a pipe name and an operation name on its command line (and <c>--support-log off</c> when the person keeps no logs).</summary>
/// <param name="keepSupportLog">False when the helper must write no support log this run (the person turned logs off in Settings, issue sgc-labs/Chappaai#202).</param>
public sealed class RunAsHelperStarter(bool keepSupportLog = true) : IHelperStarter, IDisposable
{
    /// <summary>The only rights the app keeps on the started process: query-limited information (what its checks of the helper read) and synchronise (sgc-labs/Chappaai#291).</summary>
    internal const uint HeldRights = 0x1000 | 0x100000;

    private SafeProcessHandle? _held;

    /// <inheritdoc />
    public int? StartedProcessId { get; private set; }

    /// <summary>The app's own handle to the started process, with <see cref="HeldRights"/> alone; null when there is none.</summary>
    internal SafeProcessHandle? Held => _held;

    /// <inheritdoc />
    public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
    {
        ProcessStartInfo start = StartInfo(exePath, pipeName, operation, keepSupportLog);
        // Off the calling thread: Windows' approval prompt (a secure desktop) holds the call until the person answers, and an app's window must not freeze meanwhile.
        return Task.Run(() =>
        {
            try
            {
                Process? process = Process.Start(start);
                bool started = process is not null;
                Hold(process);
                return started;
            }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223)   // ERROR_CANCELLED: the person said no
            {
                return false;
            }
        }, CancellationToken.None);
    }

    /// <summary>
    /// Keeps the started process open, so its id cannot be given to another program until the run is over, but only with <see cref="HeldRights"/>:
    /// any program of the person's can copy a handle the app holds, and the one Windows gave may carry rights to end the process or write into it.
    /// The id is read from the narrowed handle. When narrowing fails there is no id, and the app answers nobody (it fails closed). The process given
    /// is disposed either way; this is the seam a test starts a harmless process through.
    /// </summary>
    internal void Hold(Process? process)
    {
        using (process)
        {
            _held?.Dispose();
            _held = null;
            StartedProcessId = null;
            if (process is null) { return; }
            try
            {
                if (!NativeMethods.DuplicateHandle(NativeMethods.GetCurrentProcess(), process.SafeHandle, NativeMethods.GetCurrentProcess(), out SafeProcessHandle held, HeldRights, false, 0))
                {
                    held.Dispose();
                    return;
                }
                int id = NativeMethods.GetProcessId(held);
                if (id <= 0) { held.Dispose(); return; }   // Windows gave no id: nothing is sent to whoever connects
                _held = held;
                StartedProcessId = id;
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException) { }   // Windows gave no handle .NET can use: no id
        }
    }

    /// <summary>Lets go of the process (the helper itself is not touched).</summary>
    public void Dispose()
    {
        _held?.Dispose();
        _held = null;
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DuplicateHandle(IntPtr sourceProcess, SafeProcessHandle source, IntPtr targetProcess, out SafeProcessHandle target, uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint options);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetProcessId(SafeProcessHandle process);
    }

    /// <summary>
    /// How the helper is started: the "runas" verb (Windows' approval prompt), the helper's file by full path, no window, and its own folder
    /// (administrator-only) as the current folder, never whatever folder the app happens to be in. Its command line is exactly the pipe's
    /// name and the operation's name, and, when the person keeps no logs, the two words <c>--support-log off</c> (never a path).
    /// </summary>
    internal static ProcessStartInfo StartInfo(string exePath, string pipeName, string operation, bool keepSupportLog = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        if (!Path.IsPathFullyQualified(exePath)) { throw new ArgumentException("The helper is started by its full path.", nameof(exePath)); }
        ProcessStartInfo start = new(exePath) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty };
        start.ArgumentList.Add("--pipe");
        start.ArgumentList.Add(pipeName);
        start.ArgumentList.Add("--op");
        start.ArgumentList.Add(operation);
        if (!keepSupportLog)
        {
            start.ArgumentList.Add(SupportLogOption.Name);
            start.ArgumentList.Add(SupportLogOption.Off);
        }
        return start;
    }
}

/// <summary>How a run of the elevated helper ended, from the app's side.</summary>
/// <param name="Result">The result to show: what happened in one plain sentence when it did not work.</param>
/// <param name="Declined">True when the person said no to Windows' approval prompt (not an error: nothing was changed).</param>
/// <param name="Fix">A button that fixes what was refused, when there is one (otherwise null).</param>
public sealed record ElevatedOutcome(ElevatedResult Result, bool Declined, ElevatedFix? Fix = null);

/// <summary>
/// The app's side of the elevated helper (docs/elevated-helper.md): check the helper's folder is protected, make the pipe, start
/// the helper, send one request, pass its progress on, and read its result. Every way this can fail is a plain sentence.
/// </summary>
public static class ElevatedLauncher
{
    /// <summary>Said when the person declines the approval prompt.</summary>
    public const string NothingChanged = "Nothing was changed.";

    /// <summary>Said when the app is not in a folder only administrators can change (a copy run from Downloads, a zip or a build folder) and no installed copy was found: it needs its installer (the button, when there is one, opens the download page).</summary>
    public const string NotProtected = "This copy of the app is running from a folder that is not safe for making changes to your PC, such as Downloads. It needs to be installed with its installer first. Nothing was changed.";

    /// <summary>Said in the same case when the app is also installed on this PC: the button opens that copy.</summary>
    public const string NotProtectedButInstalled = "This copy of the app is running from a folder that is not safe for making changes to your PC, such as Downloads. The app is also installed on this PC, so open that copy instead. Nothing was changed.";

    /// <summary>Said when the account the app runs as cannot give administrator approval itself (a standard account).</summary>
    public const string NeedsAdministrator = "This Windows account is not an administrator, so it cannot approve this. Sign in to an administrator account and try again. Nothing was changed.";

    /// <summary>
    /// Said when Windows' administrator protection is on (sgc-labs/PuddleJumper#5): approval would run the change as a separate account Windows keeps for it, which the app
    /// refuses, so the person would type their password for nothing. It does not send anyone to turn a security setting off, and it says that only this change is refused
    /// (what already runs, such as sharing, carries on). "Administrator protection" is the name Windows Security gives it, capital A and all, so it reads as a setting and can be looked up.
    /// </summary>
    public const string AdministratorProtection = "This app cannot make this change on a PC where Windows' Administrator protection setting is on. Nothing was changed, and anything already running keeps running.";

    /// <summary>Said when the part of the app that makes changes did not connect or answer.</summary>
    public const string NoAnswer = "Windows' permission step did not finish, so nothing was changed. Try again.";

    /// <summary>Said when something other than the app's own helper connected to the pipe.</summary>
    public const string NotTheHelper = "A program that is not part of this app answered Windows' permission step, so nothing was changed. Try again.";

    /// <summary>Said when the helper stopped answering after it had begun: what it changed before then is not known.</summary>
    public const string LostTouch = "The change stopped part-way and the app could not tell how far it got. Look at the app's state, then try again.";

    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(30);

    /// <summary>The longest the helper may be silent between two messages. A step can take minutes (stopping a service waits for it), but not ten.</summary>
    public static readonly TimeSpan SilentWithin = TimeSpan.FromMinutes(10);

    /// <summary>Runs one operation in the helper.</summary>
    /// <param name="helperExe">The helper's full path (in the admin-only install folder).</param>
    /// <param name="operation">The operation's name.</param>
    /// <param name="args">Its arguments.</param>
    /// <param name="starter">How to start the helper (<see cref="RunAsHelperStarter"/> in the app). One that is <see cref="IDisposable"/> is disposed when the run is over.</param>
    /// <param name="progress">Called for each progress message, on a pool thread.</param>
    /// <param name="cancel">Cancelled when the app is closing.</param>
    /// <param name="checkFolder">Returns a reason when the helper's folder is not protected, or null; defaults to <see cref="AdminOnly.CheckInstall"/> (the helper, every folder above it and everything in its own folder).</param>
    /// <param name="silentWithin">The longest the helper may say nothing; defaults to <see cref="SilentWithin"/>.</param>
    /// <param name="peers">Who connected to the pipe; defaults to Windows' own answer. Only the program the app started is sent a request.</param>
    /// <param name="canApproveItself">False when the app's account cannot give administrator approval itself (a standard account); defaults to <see cref="WindowsElevation.CanApproveItself()"/>.</param>
    /// <param name="administratorProtection">True when Windows' administrator protection is on; defaults to <see cref="WindowsElevation.AdministratorProtectionOn()"/>.</param>
    /// <param name="findFix">Given the refused helper's path, the button to offer with the refusal for a folder that is not protected (or null for none); by default none. Runs off the caller's thread.</param>
    /// <param name="installAgain">The button to offer with a refusal that only installing the app again fixes (<see cref="ElevatedReasons.FixedByInstallingAgain"/>), such as the page the installer is downloaded from; by default none.</param>
    public static async Task<ElevatedOutcome> RunAsync(string helperExe, string operation, IReadOnlyDictionary<string, JsonElement> args,
        IHelperStarter starter, Action<ElevatedProgress> progress, CancellationToken cancel, Func<string, string?>? checkFolder = null, IPipePeers? peers = null, TimeSpan? silentWithin = null,
        Func<bool>? canApproveItself = null, Func<string, ElevatedFix?>? findFix = null, ElevatedFix? installAgain = null, Func<bool>? administratorProtection = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(helperExe);
        ArgumentNullException.ThrowIfNull(starter);
        ArgumentNullException.ThrowIfNull(progress);
        try
        {
            // Reading permissions through a tree of files and the account's token is disk work: off the window's thread (the caller is on it).
            Func<string, string?> check = checkFolder ?? AdminOnly.CheckInstall;
            Func<bool> approves = canApproveItself ?? WindowsElevation.CanApproveItself;
            Func<bool> shadowAccount = administratorProtection ?? WindowsElevation.AdministratorProtectionOn;
            (bool protectedFolder, bool mayApprove, bool protectionOn, ElevatedFix? fix) = await Task.Run(() =>
            {
                bool isProtected = check(helperExe) is null;
                return (isProtected, approves(), shadowAccount(), isProtected ? null : findFix?.Invoke(helperExe));
            }, CancellationToken.None).ConfigureAwait(false);
            if (!protectedFolder) { return Failed(fix?.Kind == ElevatedFixKind.OpenInstalledCopy ? NotProtectedButInstalled : NotProtected) with { Fix = fix }; }
            if (!mayApprove) { return Failed(NeedsAdministrator); }
            // Under administrator protection the helper would run as another account and refuse: no prompt, so nobody types a password for a change that cannot happen.
            if (protectionOn) { return Failed(AdministratorProtection); }
            ElevatedOutcome outcome = await RunStartedAsync(helperExe, operation, args, starter, progress, peers ?? new WindowsPipePeers(), silentWithin ?? SilentWithin, cancel).ConfigureAwait(false);
            // A refusal whose sentence says to install the app again comes with the button that leads there, as every other refusal a person can fix does (sgc-labs/Chappaai#250).
            return outcome.Result is { Done: false } r && ElevatedReasons.FixedByInstallingAgain(r.Why) && installAgain is not null ? outcome with { Fix = installAgain } : outcome;
        }
        finally
        {
            (starter as IDisposable)?.Dispose();
        }
    }

    private static async Task<ElevatedOutcome> RunStartedAsync(string helperExe, string operation, IReadOnlyDictionary<string, JsonElement> args,
        IHelperStarter starter, Action<ElevatedProgress> progress, IPipePeers peers, TimeSpan silentWithin, CancellationToken cancel)
    {
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream pipe = ElevatedPipe.CreateServer(name);
        if (!await starter.StartAsync(helperExe, name, operation, cancel).ConfigureAwait(false)) { return new ElevatedOutcome(new ElevatedResult(false, NothingChanged, Undone: true), Declined: true); }
        if (starter.StartedProcessId is not { } startedId) { return Failed(NoAnswer); }   // who may connect is not known, so nobody is answered: the pipe is closed and a helper finds no one there
        bool began = false;   // once a step has been announced the helper may have changed things, so "nothing was changed" is no longer known
        try
        {
            using CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            connect.CancelAfter(ConnectWithin);
            await pipe.WaitForConnectionAsync(connect.Token).ConfigureAwait(false);
            // Another program of this person's could have opened the pipe before the helper did: a request goes only to the helper itself.
            if (!IsTheHelper(pipe, peers, helperExe, startedId)) { return Failed(NotTheHelper); }
            string request = ElevatedMessage.ToLine(new ElevatedRequest(operation, args, Guid.NewGuid().ToString("D")));
            await ElevatedPipe.WriteLineAsync(pipe, request, cancel).ConfigureAwait(false);
            while (true)
            {
                string? line;
                using (CancellationTokenSource silent = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    silent.CancelAfter(silentWithin);
                    line = await ElevatedPipe.ReadLineAsync(pipe, silent.Token).ConfigureAwait(false);
                }
                if (line is null) { return Lost(began); }
                if (ElevatedMessage.TryReadProgress(line, out ElevatedProgress? p)) { began = true; progress(p!); continue; }
                if (ElevatedMessage.TryReadResult(line, out ElevatedResult? result)) { return new ElevatedOutcome(result!, Declined: false); }
                return Lost(began);   // a line that is neither: the other end is not the helper
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or InvalidDataException)
        {
            cancel.ThrowIfCancellationRequested();   // the app closing is the caller's to see
            return Lost(began);
        }
    }

    /// <summary>
    /// True when the program at the other end of the pipe is the helper this app just started. An installed app starts the elevated launcher
    /// (issue sgc-labs/Chappaai#183), which starts the helper (<see cref="BehindLauncher"/>): the connected program must then be that file, started by the very
    /// process Windows gave this app the id of, and after it. A program of the person's cannot be that process's child:
    /// Windows lets only an administrator name an administrator process as the parent of another, and the started process is kept open, so its id
    /// is nobody else's meanwhile. Where there is no launcher (a build folder) the started process is the helper itself: the connected program must
    /// have its id, and its file, if Windows describes it, must be the helper's.
    /// The id is always known here (<see cref="RunStartedAsync"/> goes no further without one): by file alone a program of the person's could pass, by starting
    /// either file without administrator rights and writing its own code into it.
    /// The client's id, its file and its parent are asked for one after another, each by the id (the pipe gives no handle to its client). A program that
    /// connected, passed its end of the pipe on and ended could therefore be taken for the helper if Windows then gave the helper the very same id. It would
    /// be sent the request and could answer it falsely; it would gain no rights by that.
    /// </summary>
    internal static bool IsTheHelper(NamedPipeServerStream pipe, IPipePeers peers, string helperExe, int startedId)
    {
        ElevatedPeer? described = peers.ClientOf(pipe);
        if (peers.ClientProcessId(pipe) is not { } connected) { return false; }
        return connected == startedId
            ? described is null || IsFile(described, helperExe)
            : IsFile(described, BehindLauncher(helperExe)) && peers.IsStartedBy(connected, startedId);
    }

    private static bool IsFile(ElevatedPeer? described, string path) =>
        described is not null && string.Equals(Path.GetFullPath(described.ImagePath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);

    /// <summary>The helper the launcher at <paramref name="helperExe"/> starts: <c>X.exe</c> starts <c>X.Helper.exe</c> in its own folder (src\Sgc.Launcher, the same rule).</summary>
    internal static string BehindLauncher(string helperExe) => Path.ChangeExtension(helperExe, ".Helper.exe");

    /// <summary>The helper went quiet or sent something that is not its own: nothing is claimed about what it changed once it had begun.</summary>
    private static ElevatedOutcome Lost(bool began) =>
        began ? new ElevatedOutcome(new ElevatedResult(false, LostTouch, Undone: false), Declined: false) : Failed(NoAnswer);

    private static ElevatedOutcome Failed(string sentence) => new(new ElevatedResult(false, sentence, Undone: true), Declined: false);
}
