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
    /// The id of the process <see cref="StartAsync"/> started, or null when Windows gave none (the default).
    /// It tells the app exactly which process may connect to the pipe, whatever else Windows reports; without it no request is sent.
    /// </summary>
    int? StartedProcessId => null;

    /// <summary>
    /// Completes with the started process's exit code (-1 when unreadable), so a helper that ends before connecting is seen at once.
    /// Null when Windows gave nothing to wait on (the default).
    /// </summary>
    Task<int>? Exited => null;
}

/// <summary>Starts the helper by full path through the runas prompt. Its command line holds only the pipe and operation names, plus <c>--support-log off</c> when logs are off.</summary>
/// <param name="keepSupportLog">False when the person turned support logs off in Settings.</param>
public sealed class RunAsHelperStarter(bool keepSupportLog = true) : IHelperStarter, IDisposable
{
    /// <summary>The only rights the app keeps on the started process: query-limited information (what its checks of the helper read) and synchronise.</summary>
    internal const uint HeldRights = 0x1000 | 0x100000;

    private SafeProcessHandle? _held;
    private ProcessWait? _waitOn;
    private RegisteredWaitHandle? _wait;
    private TaskCompletionSource<int>? _exited;

    /// <inheritdoc />
    public int? StartedProcessId { get; private set; }

    /// <inheritdoc />
    public Task<int>? Exited => _exited?.Task;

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
            LetGo();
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
                WatchExit(held);
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException) { }   // Windows gave no handle .NET can use: no id
        }
    }

    /// <summary>
    /// Waits on the held handle (it has synchronise) on a pool thread, and reads the exit code with it (query-limited information is enough, Microsoft
    /// Learn, GetExitCodeProcess): no right more than the checks already hold. The wait is stopped before the handle is let go.
    /// </summary>
    private void WatchExit(SafeProcessHandle held)
    {
        TaskCompletionSource<int> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _exited = exited;
        _waitOn = new ProcessWait(held);
        _wait = ThreadPool.RegisterWaitForSingleObject(_waitOn, (_, _) =>
        {
            bool added = false;
            try
            {
                held.DangerousAddRef(ref added);
                WhileReadingExit?.Invoke();
                exited.TrySetResult(NativeMethods.GetExitCodeProcess(held, out uint code) ? unchecked((int)code) : -1);
            }
            catch (ObjectDisposedException) { exited.TrySetResult(-1); }   // let go of meanwhile: nobody is waiting any more
            finally
            {
                if (added) { held.DangerousRelease(); }
            }
        }, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>A test's seam: runs on the pool thread as the exit is read, so a test can hold the read open while the process is let go of.</summary>
    internal Action? WhileReadingExit { get; set; }

    /// <summary>
    /// Stops the wait, and waits for it to be stopped, before the handle is closed. Windows' behaviour is undefined when a handle is closed while a wait
    /// on it is pending (Microsoft Learn, WaitForMultipleObjects), and the event given to Unregister is set only once the wait is unregistered and any
    /// callback in progress has finished (Microsoft Learn, RegisteredWaitHandle.Unregister). Never called from the callback itself, which must not wait
    /// for its own unregistering (Microsoft Learn, UnregisterWaitEx); the exit's continuations run asynchronously, so none runs on that thread either.
    /// </summary>
    private void LetGo()
    {
        if (_wait is { } wait)
        {
            using ManualResetEvent stopped = new(false);
            if (wait.Unregister(stopped)) { stopped.WaitOne(); }
        }
        _wait = null;
        _waitOn?.Dispose();
        _waitOn = null;
        _exited = null;
        _held?.Dispose();
        _held = null;
        StartedProcessId = null;
    }

    /// <summary>Lets go of the process (the helper itself is not touched).</summary>
    public void Dispose() => LetGo();

    /// <summary>The held process handle as something a pool thread can wait on; it does not own the handle.</summary>
    private sealed class ProcessWait : WaitHandle
    {
        internal ProcessWait(SafeProcessHandle process) => SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false);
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

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);
    }

    /// <summary>
    /// Starts the helper by full path with the "runas" verb, no window, and its own admin-only folder as the current folder, not the app's.
    /// The command line is just the pipe name and operation name, plus <c>--support-log off</c> (never a path) when logs are off.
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
/// <param name="Note">What the app itself found still to be looked at after a run that did everything: one plain sentence of its own, shown beside what is done. Never from the helper; null when there is nothing to say.</param>
/// <param name="Headline">What the run came to, a few words with no full stop, where neither of the job's two headlines is true; otherwise null. The app's own words, never the helper's.</param>
public sealed record ElevatedOutcome(ElevatedResult Result, bool Declined, ElevatedFix? Fix = null, string? Note = null, string? Headline = null);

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
    /// Said when Windows' administrator protection is on: approval would run the change as a separate account Windows keeps, which the app refuses,
    /// so typing a password would be for nothing. It does not send anyone to turn the setting off, and says only this change is refused (sharing and the like keep running).
    /// "Administrator protection" is capitalised as in Windows Security, so it reads as a setting and can be looked up.
    /// </summary>
    public const string AdministratorProtection = "This app cannot make this change on a PC where Windows' Administrator protection setting is on. Nothing was changed, and anything already running keeps running.";

    /// <summary>
    /// Said, before Windows' approval prompt, when the person's own account is not one the helper acts for (<see cref="AppPeerRule.HasUserSidShape"/>: a local,
    /// Microsoft or domain account), such as a work or school account that signs in through Microsoft Entra: the helper would refuse it after the prompt.
    /// </summary>
    public const string UnsupportedAccount = "This app cannot make changes for the Windows account you are signed in with. Sign in to a local or Microsoft account and try again. Nothing was changed.";

    /// <summary>Said when, after Windows' approval, the part of the app that makes changes refused before it was asked anything (it ended with <see cref="ElevatedHost.Refused"/>).</summary>
    public const string RefusedAfterApproval = "Windows gave permission, but the app could not make this change, so nothing was changed.";

    /// <summary>Said when, after approval, the helper ran as another account and could not reach the app (it ended with <see cref="ElevatedHost.AnotherAccount"/>): Windows can be set to ask an administrator for a name and password, and took another administrator's.
    /// Or administrator protection was switched and the PC not restarted since, so Windows ran the helper as an account of its own though the person used theirs: hence the restart.</summary>
    public const string ApprovedByAnother = "Windows was given permission with another account, so nothing was changed. Press the same button, then use your own account. If you did, restart the PC.";

    /// <summary>Said when, after approval, the helper ended before being asked anything for another reason (the launcher could not start it, or it stopped), or was not heard from before its first step.</summary>
    /// <remarks>This sentence and the ones below end "try again." with a no-break space between the two words, so the window never ends a line on one word alone (sgc-labs/sgc-shared#202).</remarks>
    public const string DidNotStart = "Windows gave permission, but the change did not start, so nothing was changed. Press the same button to try\u00A0again.";

    /// <summary>Said when the helper's own file is gone: installing again does not last while an antivirus takes it each time.</summary>
    public static string FileGone => AppIdentity.Fill("A file {app} needs is missing, so nothing was changed. An antivirus may have removed it. Open the download page and install {app} again. If it goes again, allow it in your antivirus.");

    /// <summary>Said when Windows did not start the part of the app that makes changes, and its file was not found to be missing.</summary>
    public const string CouldNotStart = "Windows could not start the change, so nothing was changed. Press the same button to try\u00A0again.";

    /// <summary>Said when something other than the app's own helper connected to the pipe.</summary>
    public const string NotTheHelper = "Windows' permission step went wrong, so nothing was changed. Press the same button to try\u00A0again.";

    /// <summary>Said when the helper stopped answering after it had begun: what it changed before then is not known.</summary>
    public const string LostTouch = "The change stopped part-way and the app could not tell how far it got. Check whether the app shows the change. If it does not, press the same button to try\u00A0again.";

    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(30);

    /// <summary>The longest the helper may be silent between two messages. A step can take minutes (stopping a service waits for it), but not ten.</summary>
    public static readonly TimeSpan SilentWithin = TimeSpan.FromMinutes(10);

    /// <summary>Runs one operation in the helper.</summary>
    /// <param name="helperExe">The helper's full path (in the admin-only install folder).</param>
    /// <param name="operation">The operation's name.</param>
    /// <param name="args">Its arguments.</param>
    /// <param name="starter">How to start the helper (<see cref="RunAsHelperStarter"/> in the app). One that is <see cref="IDisposable"/> is disposed when the run is over.</param>
    /// <param name="progress">Called for each progress message, on a pool thread; first with <see cref="ElevatedProgress.Approved"/> once Windows' question is answered yes.</param>
    /// <param name="cancel">Cancelled when the app is closing.</param>
    /// <param name="checkFolder">Returns a reason when the helper's folder is not protected, or null; defaults to <see cref="AdminOnly.CheckInstall"/> (the helper, every folder above it and everything in its own folder).</param>
    /// <param name="silentWithin">The longest the helper may say nothing; defaults to <see cref="SilentWithin"/>.</param>
    /// <param name="peers">Who connected to the pipe; defaults to Windows' own answer. Only the program the app started is sent a request.</param>
    /// <param name="canApproveItself">False when the app's account cannot give administrator approval itself (a standard account); defaults to <see cref="WindowsElevation.CanApproveItself()"/>.</param>
    /// <param name="administratorProtection">True when Windows' administrator protection is on; defaults to <see cref="WindowsElevation.AdministratorProtectionOn()"/>.</param>
    /// <param name="findFix">Given the refused helper's path, the button to offer with the refusal for a folder that is not protected (or null for none); by default none. Runs off the caller's thread.
    /// Only <see cref="ElevatedFixKind.OpenInstalledCopy"/> and <see cref="ElevatedFixKind.GetInstaller"/> are taken; any other kind it returns gives no button.</param>
    /// <param name="userSid">The account the app runs as; defaults to Windows' own answer (<see cref="System.Security.Principal.WindowsIdentity.GetCurrent()"/>).</param>
    /// <param name="installAgain">The button to offer with a refusal that only installing the app again fixes (<see cref="ElevatedReasons.FixedByInstallingAgain"/>): the page the installer is downloaded from,
    /// so only a <see cref="ElevatedFixKind.GetInstaller"/> button (any other kind throws); by default none.</param>
    /// <param name="inUse">Whether a file the start needs is in use; defaults to <see cref="AdminOnly.AnyInUse"/>, or to no when <paramref name="checkFolder"/> is given.</param>
    /// <remarks>
    /// A refusal for how Windows Firewall is set (<see cref="ElevatedReasons.FixedInFirewallSettings"/>) always comes with <see cref="ElevatedFix.FirewallSettings"/>, which its sentence
    /// names. The library makes that button itself, and this launcher puts it on no other result; an app's button handler opens it with <see cref="ElevatedFix.OpenAsThePerson"/>.
    /// A button comes only with a refusal that put everything back (<see cref="ElevatedResult.Undone"/>), the only kind whose sentence says nothing was changed.
    /// </remarks>
    public static async Task<ElevatedOutcome> RunAsync(string helperExe, string operation, IReadOnlyDictionary<string, JsonElement> args,
        IHelperStarter starter, Action<ElevatedProgress> progress, CancellationToken cancel, Func<string, string?>? checkFolder = null, IPipePeers? peers = null, TimeSpan? silentWithin = null,
        Func<bool>? canApproveItself = null, Func<string, ElevatedFix?>? findFix = null, ElevatedFix? installAgain = null, Func<bool>? administratorProtection = null, Func<string?>? userSid = null, Func<string, bool>? inUse = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(helperExe);
        ArgumentNullException.ThrowIfNull(starter);
        ArgumentNullException.ThrowIfNull(progress);
        try
        {
            // inside the try, so a starter that is IDisposable is still disposed when the app passes the wrong button
            if (installAgain is not null && installAgain.Kind != ElevatedFixKind.GetInstaller) { throw new ArgumentException("The install-again button opens the download page.", nameof(installAgain)); }
            // Reading permissions through a tree of files and the account's token is disk work: off the window's thread (the caller is on it).
            Func<string, string?> check = checkFolder ?? AdminOnly.CheckInstall;
            Func<bool> approves = canApproveItself ?? WindowsElevation.CanApproveItself;
            Func<bool> shadowAccount = administratorProtection ?? WindowsElevation.AdministratorProtectionOn;
            Func<string?> who = userSid ?? CurrentUserSid;
            (bool protectedFolder, bool helperGone, bool mayApprove, bool protectionOn, bool accountHandled, ElevatedFix? fix) = await Task.Run(() =>
            {
                bool isProtected = check(helperExe) is null;
                ElevatedFix? found = isProtected ? null : findFix?.Invoke(helperExe);
                bool gone = !isProtected && found?.Kind != ElevatedFixKind.OpenInstalledCopy && IsGone(helperExe);   // a file that is not there fails the check too, and that is no folder open to others; an installed copy to open is the better way out
                return (isProtected, gone, approves(), shadowAccount(), AppPeerRule.HasUserSidShape(who()), found?.Kind is ElevatedFixKind.OpenInstalledCopy or ElevatedFixKind.GetInstaller ? found : null);
            }, CancellationToken.None).ConfigureAwait(false);
            if (helperGone) { return HelperGone with { Fix = installAgain ?? fix }; }
            if (!protectedFolder) { return Failed(fix?.Kind == ElevatedFixKind.OpenInstalledCopy ? NotProtectedButInstalled : NotProtected) with { Fix = fix }; }
            if (!mayApprove) { return Failed(NeedsAdministrator); }
            // Under administrator protection the helper would run as another account and refuse: no prompt, so nobody types a password for a change that cannot happen.
            if (protectionOn) { return Failed(AdministratorProtection); }
            // The helper acts only for an account of this shape (the same rule): any other is told so here, not after a prompt that cannot lead anywhere.
            if (!accountHandled) { return Failed(UnsupportedAccount); }
            Func<string, bool> held = LookForFilesInUse(checkFolder, inUse);
            if (await Task.Run(() => held(helperExe), CancellationToken.None).ConfigureAwait(false)) { return Refused(ElevatedWhy.FileInUse); }
            ElevatedOutcome outcome = await RunStartedAsync(helperExe, operation, args, starter, progress, peers ?? new WindowsPipePeers(), silentWithin ?? SilentWithin, cancel).ConfigureAwait(false);
            // A refusal whose sentence says to install the app again comes with the button that leads there, as every other refusal a person can fix does.
            // Only a refusal that put everything back says nothing was changed, so only that one gets a button.
            return outcome.Result is not { Done: false, Undone: true } r ? outcome
                : ElevatedReasons.FixedByInstallingAgain(r.Why) && installAgain is not null ? outcome with { Fix = installAgain }
                : ElevatedReasons.FixedInFirewallSettings(r.Why) ? outcome with { Fix = ElevatedFix.FirewallSettings }
                : outcome;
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
        cancel.ThrowIfCancellationRequested();   // given up during the checks: Windows is not asked for a run nobody waits for
        bool approved;
        try { approved = await starter.StartAsync(helperExe, name, operation, cancel).ConfigureAwait(false); }
        catch (Win32Exception e) { return e.NativeErrorCode is FileNotFound or PathNotFound && IsGone(helperExe) ? HelperGone : Failed(CouldNotStart); }   // nothing ran
        if (!approved) { return new ElevatedOutcome(new ElevatedResult(false, NothingChanged, Undone: true), Declined: true); }
        progress(ElevatedProgress.Approved);   // Windows' question was answered yes (the start returns only then): the window stops pointing to where the question might be
        if (starter.StartedProcessId is not { } startedId) { return Failed(DidNotStart); }   // who may connect is not known, so nobody is answered: the pipe is closed and a helper finds no one there
        bool began = false;   // once a step has been announced the helper may have changed things, so "nothing was changed" is no longer known
        try
        {
            using CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            connect.CancelAfter(ConnectWithin);
            Task connected = pipe.WaitForConnectionAsync(connect.Token);
            // A helper that ends before connecting (it refused, or the launcher could not start it) is seen at once, not after the whole wait.
            // No request was sent then, whatever happened on the pipe, so nothing changed.
            if (starter.Exited is { } exited && await Task.WhenAny(connected, exited).ConfigureAwait(false) == exited && !connected.IsCompletedSuccessfully)
            {
                connect.Cancel();
                try { await connected.ConfigureAwait(false); }
                catch (Exception e) when (e is OperationCanceledException or IOException) { }
                cancel.ThrowIfCancellationRequested();
                int code = await exited.ConfigureAwait(false);
                if (code == LauncherCannotStart && IsGone(BehindLauncher(helperExe))) { return HelperGone; }   // the launcher is there and the program it starts is not
                if (code == ElevatedHost.FilesInUse) { return Refused(ElevatedWhy.FileInUse); }
                return Failed(code switch { ElevatedHost.Refused => RefusedAfterApproval, ElevatedHost.AnotherAccount => ApprovedByAnother, _ => DidNotStart });
            }
            await connected.ConfigureAwait(false);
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
    /// True when the program at the other end of the pipe is the helper this app just started. An installed app starts the elevated launcher, which starts the helper (<see cref="BehindLauncher"/>): the connected program must then be that file, started by the very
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
        began ? new ElevatedOutcome(new ElevatedResult(false, LostTouch, Undone: false), Declined: false) : Failed(DidNotStart);

    /// <summary>The look given, else the real one, which would see a test's folder.</summary>
    internal static Func<string, bool> LookForFilesInUse(Func<string, string?>? checkFolder, Func<string, bool>? inUse) =>
        inUse ?? (checkFolder is null ? AdminOnly.AnyInUse : _ => false);

    private const int FileNotFound = 2, PathNotFound = 3;   // ERROR_FILE_NOT_FOUND, ERROR_PATH_NOT_FOUND

    private const int LauncherCannotStart = 3;   // src\Sgc.Launcher, cannotStart: an exit code, no error of Windows'

    /// <summary>The helper's own file is not in its folder: an antivirus may have taken it. The refusal for a file of the app's that is missing, so installing again is what it says to do.</summary>
    private static ElevatedOutcome HelperGone => new(new ElevatedResult(false, FileGone, Undone: true, ElevatedWhy.ProgramNotAsBuilt), Declined: false);

    /// <summary>A refusal this side gives with no helper run.</summary>
    private static ElevatedOutcome Refused(ElevatedWhy why) => new(new ElevatedResult(false, ElevatedReasons.Say(why), Undone: true, why), Declined: false);

    /// <summary>True only when Windows says the file, or its folder, is not there: one that cannot be looked at is not called missing.</summary>
    private static bool IsGone(string file)
    {
        if (!Path.IsPathFullyQualified(file)) { return false; }
        try { _ = File.GetAttributes(file); return false; }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string? CurrentUserSid()
    {
        using System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent();
        return me.User?.Value;
    }

    private static ElevatedOutcome Failed(string sentence) => new(new ElevatedResult(false, sentence, Undone: true), Declined: false);
}
