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

    /// <summary>Whether a file beside the helper is in use (<see cref="AdminOnly.AnyInUse"/>).</summary>
    bool AnyInUse(string path) => false;

    /// <summary>True when the process has administrator rights.</summary>
    bool IsAdministrator { get; }

    /// <summary>The account the process runs as (a SID), or null.</summary>
    string? UserSid { get; }

    /// <summary>True when this is a real person's account on this PC (see <see cref="AppPeerRule.IsRealUser"/>).</summary>
    bool IsRealUser(string sid);

    /// <summary>True when the account is signed in at this PC now (<see cref="AppPeerRule.IsSignedIn(string?)"/>). Not known is false.</summary>
    bool IsSignedIn(string sid) => false;

    /// <summary>Who is at the other end of a pipe.</summary>
    IPipePeers Peers { get; }

    /// <summary>Makes this folder the process's current folder, so nothing is looked for in the one the app started it from.</summary>
    void SetCurrentFolder(string folder);

    /// <summary>The helper's support log in this already-checked folder; none by default.
    /// The real one keeps a log only if administrators and SYSTEM alone can change this folder
    /// and every folder above it, and never throws.</summary>
    ISupportLog OpenSupportLog(string folder) => NoSupportLog.Instance;

    /// <summary>
    /// The support log of this folder when one is already there: none by default. A removal by the installer writes to a log that exists and
    /// never makes one. The real one makes nothing, and never throws.
    /// </summary>
    ISupportLog OpenExistingSupportLog(string folder) => NoSupportLog.Instance;

    /// <summary>
    /// Takes the one-helper-at-a-time lock (<see cref="HelperLock"/>) for this folder: the lock to hold until the helper ends, or null when another
    /// helper, or another program, holds it. Nothing is locked by default. The real one throws when the lock cannot be made or opened for any other reason.
    /// </summary>
    IDisposable? TakeLock(string folder) => NoLock.Instance;

    /// <summary>
    /// At the app's removal, after this helper has let go of the lock it took and closed the log: deletes the lock's files and the support log, and the
    /// support folder when nothing else is in it (<see cref="HelperLock.RemoveFiles(string)"/>). Nothing by default. The real one never throws.
    /// </summary>
    void RemoveLockFiles(string folder)
    {
    }
}

/// <summary>A lock that holds nothing (for an environment that has no files to lock).</summary>
public sealed class NoLock : IDisposable
{
    /// <summary>Shared by every caller, since it holds nothing.</summary>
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
    public bool AnyInUse(string path) => AdminOnly.AnyInUse(path);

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
    public bool IsSignedIn(string sid) => AppPeerRule.IsSignedIn(sid);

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
    /// <param name="args"><c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>.</param>
    /// <param name="allowlist">The operations for the helper's folder. If it throws <see cref="InvalidOperationException"/> (odd Windows records), nothing is done.</param>
    /// <param name="appExeName">File name of the only program trusted to call this helper (for example <c>Sample.App.exe</c>); it must be in the helper's folder.</param>
    /// <param name="environment">Defaults to the real process.</param>
    public static Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist, string appExeName, IElevatedEnvironment? environment = null, CancellationToken cancel = default) =>
        RunAsync(args, allowlist, appExeName, null, environment, cancel);

    /// <summary>Runs the helper for its command line, or for the single argument Windows Installer passes at removal.</summary>
    /// <param name="args"><c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>, or <see cref="ElevatedUninstallJob.Argument"/> alone.</param>
    /// <param name="uninstall">What to do when Windows Installer removes the app; null if the helper has no such job, and then that argument is refused like any other.</param>
    /// <param name="environment">Defaults to the real process.</param>
    public static Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist, string appExeName, ElevatedUninstallJob? uninstall, IElevatedEnvironment? environment = null, CancellationToken cancel = default) =>
        RunAsync(args, allowlist, appExeName, uninstall, null, environment, cancel);

    /// <summary>Runs the helper for its command line, or for one of the two command lines Windows Installer passes: at removal, and once the app is installed or updated.</summary>
    /// <param name="args"><c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>, or <see cref="ElevatedUninstallJob.Argument"/> alone or followed by the name of one of its steps, or <see cref="ElevatedInstallJob.Argument"/> alone or followed by one SID.</param>
    /// <param name="uninstall">What to do when Windows Installer removes the app; null if the helper has no such job, and then that argument is refused like any other.</param>
    /// <param name="install">What to do when Windows Installer has installed or updated the app; null if the helper has no such job, and then that argument is refused like any other.</param>
    /// <param name="environment">Defaults to the real process.</param>
    public static async Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist, string appExeName, ElevatedUninstallJob? uninstall, ElevatedInstallJob? install, IElevatedEnvironment? environment = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(allowlist);
        if (!AppPeerRule.IsPlainExeName(appExeName)) { throw new ArgumentException("The app is named by a plain .exe file name.", nameof(appExeName)); }
        IElevatedEnvironment env = environment ?? new WindowsElevatedEnvironment();
        if (uninstall is not null && args.Length == 1 && args[0] == ElevatedUninstallJob.Argument) { return await RunForUninstallAsync(uninstall, appExeName, env, cancel).ConfigureAwait(false); }
        if (args.Length == 2 && args[0] == ElevatedUninstallJob.Argument && uninstall?.Steps.FirstOrDefault(s => s.Name == args[1]) is { } step) { return await RunUninstallStepAsync(uninstall, step, env, cancel).ConfigureAwait(false); }
        if (install is not null && ElevatedInstallJob.IsFor(args)) { return await RunForInstallAsync(install, args, env, cancel).ConfigureAwait(false); }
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
            if (env.AnyInUse(self))   // .NET loads some files late: one that is held could stop a change half-way
            {
                log.Refused(SupportRefusal.FilesInUse);
                return ElevatedHost.FilesInUse;
            }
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
