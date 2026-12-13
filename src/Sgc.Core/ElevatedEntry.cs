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
using System.Security.Principal;

namespace Sgc.Core;

/// <summary>What the elevated helper asks of the process it runs in. The real one asks Windows; a test says what it likes.</summary>
public interface IElevatedEnvironment
{
    /// <summary>The helper's own program file, or null when Windows does not say.</summary>
    string? SelfPath { get; }

    /// <summary>Why this folder or file may not be run as administrator from (it can be changed by others, or holds a link), or null.</summary>
    string? CheckFolder(string path);

    /// <summary>True when the process has administrator rights.</summary>
    bool IsAdministrator { get; }

    /// <summary>The account the process runs as (a SID), or null.</summary>
    string? UserSid { get; }

    /// <summary>True when this is a real person's account on this PC (see <see cref="AppPeerRule.IsRealUser"/>).</summary>
    bool IsRealUser(string sid);

    /// <summary>Who is at the other end of a pipe.</summary>
    IPipePeers Peers { get; }

    /// <summary>Makes this folder the process's current folder, so nothing is looked for in the one the app started it from.</summary>
    void SetCurrentFolder(string folder);

    /// <summary>
    /// The helper's support log (<see cref="ISupportLog"/>), kept in this folder (its own, already checked): none by default. The real one keeps it
    /// only when the folder and every folder above it can be changed by administrators and SYSTEM alone, and never throws.
    /// </summary>
    ISupportLog OpenSupportLog(string folder) => NoSupportLog.Instance;

    /// <summary>
    /// The support log of this folder when one is already there (issue sgc-labs/Chappaai#222): none by default. A removal by the installer writes to a log that exists and
    /// never makes one. The real one makes nothing, and never throws.
    /// </summary>
    ISupportLog OpenExistingSupportLog(string folder) => NoSupportLog.Instance;

    /// <summary>
    /// Takes the one-helper-at-a-time lock (<see cref="HelperLock"/>) for this folder: the lock to hold until the helper ends, or null when another
    /// helper holds it. Nothing is locked by default. The real one throws when the lock cannot be made or opened for any other reason.
    /// </summary>
    IDisposable? TakeLock(string folder) => NoLock.Instance;

    /// <summary>
    /// At the app's removal, after this helper has let go of the lock it took and closed the log: deletes the lock's files and the support log, and the
    /// support folder when nothing else is in it (<see cref="HelperLock.RemoveFiles(string)"/>, sgc-labs/sgc-shared#67). Nothing by default. The real one never throws.
    /// </summary>
    void RemoveLockFiles(string folder)
    {
    }
}

/// <summary>A lock that holds nothing (for an environment that has no files to lock).</summary>
public sealed class NoLock : IDisposable
{
    /// <summary>The one instance.</summary>
    public static readonly NoLock Instance = new();

    private NoLock()
    {
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }
}

/// <summary>The real process.</summary>
public sealed class WindowsElevatedEnvironment : IElevatedEnvironment
{
    private readonly Func<string, string?> _lockFolderCheck;

    /// <summary>The real process, with the real check of the helper's folder.</summary>
    public WindowsElevatedEnvironment()
        : this(AdminOnly.CheckChain)
    {
    }

    /// <summary>For tests: the check <see cref="RemoveLockFiles"/> makes of the helper's folder.</summary>
    internal WindowsElevatedEnvironment(Func<string, string?> lockFolderCheck) => _lockFolderCheck = lockFolderCheck;

    /// <inheritdoc />
    public string? SelfPath => Environment.ProcessPath;

    /// <inheritdoc />
    public string? CheckFolder(string path) => AdminOnly.CheckInstall(path);   // the program, every folder above it, and everything inside its own folder

    /// <inheritdoc />
    public bool IsAdministrator
    {
        get
        {
            using WindowsIdentity me = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    /// <inheritdoc />
    public string? UserSid
    {
        get
        {
            using WindowsIdentity me = WindowsIdentity.GetCurrent();
            return me.User?.Value;
        }
    }

    /// <inheritdoc />
    public bool IsRealUser(string sid) => AppPeerRule.IsRealUser(sid);

    /// <inheritdoc />
    public IPipePeers Peers { get; } = new WindowsPipePeers();

    /// <inheritdoc />
    public void SetCurrentFolder(string folder) => Directory.SetCurrentDirectory(folder);

    /// <inheritdoc />
    public ISupportLog OpenSupportLog(string folder) => SupportLogStore.OpenForWrite(folder) is { } store ? new SupportLogFile(store) : NoSupportLog.Instance;

    /// <inheritdoc />
    public ISupportLog OpenExistingSupportLog(string folder) => SupportLogStore.OpenForWrite(folder, create: false) is { } store ? new SupportLogFile(store) : NoSupportLog.Instance;

    /// <inheritdoc />
    public IDisposable? TakeLock(string folder) => HelperLock.TryTake(folder);

    /// <inheritdoc />
    public void RemoveLockFiles(string folder) => HelperLock.RemoveFiles(folder, _lockFolderCheck);
}

/// <summary>
/// The whole of an elevated helper's <c>Main</c> (docs/elevated-helper.md), shared by every app's helper: each supplies only its allowlist
/// of operations. The helper checks itself before it opens the pipe (not run from a folder others can change; administrator rights; a real
/// account), reads nothing from the environment, and ends with an exit code (<see cref="ElevatedHost"/>); nothing it meets ends it with an
/// unhandled error, so Windows never shows a crash window on top of the administrator prompt.
/// </summary>
public static partial class ElevatedEntry
{
    /// <summary>Runs the helper for its command line.</summary>
    /// <param name="args">The helper's command line: <c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>.</param>
    /// <param name="allowlist">The operations this helper does, from the folder it runs from. It throws <see cref="InvalidOperationException"/> when Windows' records are odd, and then nothing is done.</param>
    /// <param name="appExeName">The file name of the one program that may ask this helper for anything: its app (for example <c>Sample.App.exe</c>), which must be in the helper's own folder. No other program there is trusted.</param>
    /// <param name="environment">The process the helper runs in; defaults to the real one.</param>
    /// <param name="cancel">Cancelled when the helper is told to stop.</param>
    public static Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist, string appExeName, IElevatedEnvironment? environment = null, CancellationToken cancel = default) =>
        RunAsync(args, allowlist, appExeName, null, environment, cancel);

    /// <summary>Runs the helper for its command line, which may also be the one argument Windows Installer starts it with for a removal (issue sgc-labs/Chappaai#222).</summary>
    /// <param name="args">The helper's command line: <c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>, or <see cref="ElevatedUninstallJob.Argument"/> alone.</param>
    /// <param name="allowlist">As for the other overload.</param>
    /// <param name="appExeName">As for the other overload.</param>
    /// <param name="uninstall">What this helper does when Windows Installer removes its app; none for a helper that has no such job, which refuses that argument as it refuses any other.</param>
    /// <param name="environment">The process the helper runs in; defaults to the real one.</param>
    /// <param name="cancel">Cancelled when the helper is told to stop.</param>
    public static async Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist, string appExeName, ElevatedUninstallJob? uninstall, IElevatedEnvironment? environment = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(allowlist);
        if (!AppPeerRule.IsPlainExeName(appExeName)) { throw new ArgumentException("The app is named by a plain .exe file name.", nameof(appExeName)); }
        IElevatedEnvironment env = environment ?? new WindowsElevatedEnvironment();
        if (uninstall is not null && args.Length == 1 && args[0] == ElevatedUninstallJob.Argument) { return await RunForUninstallAsync(uninstall, appExeName, env, cancel).ConfigureAwait(false); }
        ISupportLog log = NoSupportLog.Instance;
        try
        {
            // Until these pass nothing is written anywhere: a helper started by anything but its app, from a folder others can change, or without
            // administrator rights leaves no trace (it could not be trusted with a log, and it says nothing either).
            if (!ElevatedHost.TryParseArgs(args, out string pipe, out string operation, out bool keepSupportLog)) { return ElevatedHost.Refused; }
            string? self = env.SelfPath;
            if (self is null || !Path.IsPathFullyQualified(self) || env.CheckFolder(self) is not null) { return ElevatedHost.Refused; }   // never run from a folder others can change
            if (!env.IsAdministrator) { return ElevatedHost.Refused; }   // only ever with administrator rights
            string folder = Path.GetDirectoryName(self)!;
            log = keepSupportLog ? env.OpenSupportLog(folder) : NoSupportLog.Instance;   // the app said so (--support-log off, from the person's choice to keep no logs): nothing is opened, made or written, and an existing log is left as it is
            string? user = env.UserSid;
            if (user is null || !env.IsRealUser(user))   // acts for a person's account, not for a service or an account Windows does not know
            {
                log.Refused(SupportRefusal.NotARealAccount);
                return ElevatedHost.Refused;
            }
            env.SetCurrentFolder(folder);
            IReadOnlyDictionary<string, IElevatedOperation> operations;
            try { operations = allowlist(folder); }
            catch (InvalidOperationException)
            {
                log.Refused(SupportRefusal.RecordsOdd);   // Windows' records are odd
                return ElevatedHost.Refused;
            }
            // One helper at a time: held until this one ends. When another holds it, this one still answers its app (once it has checked who that is
            // and read a request that is its own), so the person is told in a sentence, and it changes nothing.
            using IDisposable? held = env.TakeLock(folder);
            return await ElevatedHost.RunAsync(pipe, operations, operation, new AppPeerRule(folder, appExeName, user, env.Peers), cancel, log, busy: held is null).ConfigureAwait(false);
        }
        catch (Exception)
        {
            log.Refused(SupportRefusal.Unexpected);
            return ElevatedHost.Refused;   // something nobody foresaw: do nothing more, and show nothing
        }
        finally
        {
            (log as IDisposable)?.Dispose();
        }
    }
}
