// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Principal;

namespace Midway.Core;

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
}

/// <summary>The real process.</summary>
public sealed class WindowsElevatedEnvironment : IElevatedEnvironment
{
    /// <inheritdoc />
    public string? SelfPath => Environment.ProcessPath;

    /// <inheritdoc />
    public string? CheckFolder(string path) => AdminOnly.CheckChain(path);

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
}

/// <summary>
/// The whole of an elevated helper's <c>Main</c> (docs/elevated-helper.md), shared by every app's helper: each supplies only its allowlist
/// of operations. The helper checks itself before it opens the pipe (not run from a folder others can change; administrator rights; a real
/// account), reads nothing from the environment, and ends with an exit code (<see cref="ElevatedHost"/>); nothing it meets ends it with an
/// unhandled error, so Windows never shows a crash window on top of the administrator prompt.
/// </summary>
public static class ElevatedEntry
{
    /// <summary>Runs the helper for its command line.</summary>
    /// <param name="args">The helper's command line: <c>--pipe &lt;name&gt; --op &lt;operation&gt;</c>.</param>
    /// <param name="allowlist">The operations this helper does, from the folder it runs from. It throws <see cref="InvalidOperationException"/> when Windows' records are odd, and then nothing is done.</param>
    /// <param name="environment">The process the helper runs in; defaults to the real one.</param>
    /// <param name="cancel">Cancelled when the helper is told to stop.</param>
    public static async Task<int> RunAsync(string[] args, Func<string, IReadOnlyDictionary<string, IElevatedOperation>> allowlist, IElevatedEnvironment? environment = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(allowlist);
        IElevatedEnvironment env = environment ?? new WindowsElevatedEnvironment();
        try
        {
            if (!ElevatedHost.TryParseArgs(args, out string pipe, out string operation)) { return ElevatedHost.Refused; }
            string? self = env.SelfPath;
            if (self is null || !Path.IsPathFullyQualified(self) || env.CheckFolder(self) is not null) { return ElevatedHost.Refused; }   // never run from a folder others can change
            if (!env.IsAdministrator) { return ElevatedHost.Refused; }   // only ever with administrator rights
            string? user = env.UserSid;
            if (user is null || !env.IsRealUser(user)) { return ElevatedHost.Refused; }   // acts for a person's account, not for a service or an account Windows does not know
            string folder = Path.GetDirectoryName(self)!;
            env.SetCurrentFolder(folder);
            IReadOnlyDictionary<string, IElevatedOperation> operations = allowlist(folder);
            return await ElevatedHost.RunAsync(pipe, operations, operation, new AppPeerRule(folder, user, env.Peers), cancel).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return ElevatedHost.Refused;   // Windows' records are odd, or something nobody foresaw: do nothing more, and show nothing
        }
    }
}
