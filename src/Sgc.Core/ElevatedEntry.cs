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

/// <summary>The process the elevated helper runs in; a test answers as it likes.</summary>
public interface IElevatedEnvironment
{
    /// <summary>The helper's own program file, or null when Windows does not say.</summary>
    string? SelfPath { get; }

    /// <summary>Why this folder or file may not be run from as administrator (others can change it, or it holds a link), or null.</summary>
    string? CheckFolder(string path);

    /// <summary><see cref="AdminOnly.AnyInUse"/></summary>
    bool AnyInUse(string path) => false;

    bool IsAdministrator { get; }

    /// <summary>The account the process runs as, or null.</summary>
    string? UserSid { get; }

    /// <summary><see cref="AppPeerRule.IsRealUser(string?)"/></summary>
    bool IsRealUser(string sid);

    /// <summary><see cref="AppPeerRule.IsSignedIn(string?)"/>; not known is false.</summary>
    bool IsSignedIn(string sid) => false;

    IPipePeers Peers { get; }

    /// <summary>Leaves the folder the app started the helper from, so nothing is looked for there.</summary>
    void SetCurrentFolder(string folder);

    /// <summary>
    /// The support log in this already checked folder. The real one keeps a log only if administrators and SYSTEM alone can change this
    /// folder and every folder above it, and never throws.
    /// </summary>
    ISupportLog OpenSupportLog(string folder) => NoSupportLog.Instance;

    /// <summary>The support log only if one is already there, for a removal by the installer. The real one never throws.</summary>
    ISupportLog OpenExistingSupportLog(string folder) => NoSupportLog.Instance;

    /// <summary>
    /// The one-helper-at-a-time lock (<see cref="HelperLock"/>); null when another program holds it. The real one throws when the lock
    /// cannot be made or opened for any other reason.
    /// </summary>
    IDisposable? TakeLock(string folder) => NoLock.Instance;

    /// <summary>
    /// At the app's removal, once this helper has let go of its lock and closed the log: deletes both, and the support folder when nothing
    /// else is in it. The real one never throws.
    /// </summary>
    void RemoveLockFiles(string folder)
    {
    }
}

/// <summary>For an environment that has no files to lock.</summary>
public sealed class NoLock : IDisposable
{
    public static readonly NoLock Instance = new();

    private NoLock()
    {
    }

    public void Dispose()
    {
    }
}

public sealed class WindowsElevatedEnvironment : IElevatedEnvironment
{
    private readonly Func<string, string?> _lockFolderCheck;

    public WindowsElevatedEnvironment()
        : this(AdminOnly.CheckChain)
    {
    }

    /// <summary>For tests: the check <see cref="RemoveLockFiles"/> makes of the helper's folder.</summary>
    internal WindowsElevatedEnvironment(Func<string, string?> lockFolderCheck) => _lockFolderCheck = lockFolderCheck;

    public string? SelfPath => Environment.ProcessPath;

    public string? CheckFolder(string path) => AdminOnly.CheckInstall(path);

    public bool AnyInUse(string path) => AdminOnly.AnyInUse(path);

    public bool IsAdministrator
    {
        get
        {
            using WindowsIdentity me = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public string? UserSid
    {
        get
        {
            using WindowsIdentity me = WindowsIdentity.GetCurrent();
            return me.User?.Value;
        }
    }

    public bool IsRealUser(string sid) => AppPeerRule.IsRealUser(sid);

    public bool IsSignedIn(string sid) => AppPeerRule.IsSignedIn(sid);

    public IPipePeers Peers { get; } = new WindowsPipePeers();

    public void SetCurrentFolder(string folder) => Directory.SetCurrentDirectory(folder);

    public ISupportLog OpenSupportLog(string folder) =>
        SupportLogStore.OpenForWrite(folder) is { } store ? new SupportLogFile(store) : NoSupportLog.Instance;

    public ISupportLog OpenExistingSupportLog(string folder) =>
        SupportLogStore.OpenForWrite(folder, create: false) is { } store ? new SupportLogFile(store) : NoSupportLog.Instance;

    public IDisposable? TakeLock(string folder) => HelperLock.TryTake(folder);

    public void RemoveLockFiles(string folder) => HelperLock.RemoveFiles(folder, _lockFolderCheck);
}

/// <summary>
/// The whole of an elevated helper's <c>Main</c> (docs/elevated-helper.md); an app supplies only its allowlist of operations. The helper
/// checks itself before it opens the pipe (a folder others cannot change, administrator rights, a real account), reads nothing from the
/// environment, and never ends with an unhandled error, so Windows shows no crash window on top of the administrator prompt.
/// </summary>
public static partial class ElevatedEntry
{
    /// <summary>Runs the helper for its command line.</summary>
    /// <param name="args"><c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>.</param>
    /// <param name="allowlist">The operations for the helper's folder. If it throws <see cref="InvalidOperationException"/> (odd Windows
    /// records), nothing is done.</param>
    /// <param name="appExeName">The only program trusted to call this helper, by its file name in the helper's folder.</param>
    /// <param name="environment">The real process when left out.</param>
    public static Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist,
        string appExeName, IElevatedEnvironment? environment = null, CancellationToken cancel = default) =>
        RunAsync(args, allowlist, appExeName, null, environment, cancel);

    /// <summary>The same, or the run Windows Installer asks for at removal.</summary>
    /// <param name="args">As above, or <see cref="ElevatedUninstallJob.Argument"/> alone.</param>
    /// <param name="uninstall">Null when the helper has no such job: that argument is then refused.</param>
    public static Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist,
        string appExeName, ElevatedUninstallJob? uninstall, IElevatedEnvironment? environment = null, CancellationToken cancel = default) =>
        RunAsync(args, allowlist, appExeName, uninstall, null, environment, cancel);

    /// <summary>
    /// The same, or one of the two runs Windows Installer asks for: at removal, and once the app is installed or updated.
    /// </summary>
    /// <param name="args">As above, or <see cref="ElevatedUninstallJob.Argument"/> alone or followed by the name of one of its steps, or
    /// <see cref="ElevatedInstallJob.Argument"/> alone or followed by one SID.</param>
    /// <param name="uninstall">Null when the helper has no such job: that argument is then refused.</param>
    /// <param name="install">Null in the same way.</param>
    public static async Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist,
        string appExeName, ElevatedUninstallJob? uninstall, ElevatedInstallJob? install, IElevatedEnvironment? environment = null,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(allowlist);
        if (!AppPeerRule.IsPlainExeName(appExeName))
        {
            throw new ArgumentException("The app is named by a plain .exe file name.", nameof(appExeName));
        }
        IElevatedEnvironment env = environment ?? new WindowsElevatedEnvironment();
        if (uninstall is not null && args.Length == 1 && args[0] == ElevatedUninstallJob.Argument)
        {
            return await RunForUninstallAsync(uninstall, appExeName, env, cancel).ConfigureAwait(false);
        }
        if (args.Length == 2
            && args[0] == ElevatedUninstallJob.Argument
            && uninstall?.Steps.FirstOrDefault(s => s.Name == args[1]) is { } step)
        {
            return await RunUninstallStepAsync(uninstall, step, env, cancel).ConfigureAwait(false);
        }
        if (install is not null && ElevatedInstallJob.IsFor(args))
        {
            return await RunForInstallAsync(install, args, env, cancel).ConfigureAwait(false);
        }
        ISupportLog log = NoSupportLog.Instance;
        try
        {
            // Until these pass nothing is written anywhere: a helper with a wrong command line, in a folder others can change, or without
            // administrator rights could not be trusted with a log.
            if (!ElevatedHost.TryParseArgs(args, out string pipe, out string operation, out bool keepSupportLog))
            {
                return ElevatedHost.Refused;
            }
            string? self = env.SelfPath;
            if (self is null || !Path.IsPathFullyQualified(self) || env.CheckFolder(self) is not null) { return ElevatedHost.Refused; }
            if (!env.IsAdministrator) { return ElevatedHost.Refused; }   // only ever with administrator rights
            string folder = Path.GetDirectoryName(self)!;
            // the person chose to keep no logs: an existing one is left as it is
            log = keepSupportLog ? env.OpenSupportLog(folder) : NoSupportLog.Instance;
            string? user = env.UserSid;
            // a person's account, not a service's or one Windows does not know
            if (user is null || !env.IsRealUser(user))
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
            // Held until this one ends. When another holds it, this one still answers its app (once it has checked who that is and read a
            // request that is its own), so the person is told in a sentence, and it changes nothing.
            using IDisposable? held = env.TakeLock(folder);
            return await ElevatedHost.RunAsync(pipe, operations, operation, new AppPeerRule(folder, appExeName, user, env.Peers),
                cancel, log, busy: held is null)
                .ConfigureAwait(false);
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
