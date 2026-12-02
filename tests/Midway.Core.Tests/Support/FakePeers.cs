// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Pipes;
using System.Security.Principal;

namespace Midway.Core.Tests;

/// <summary>Says who is at the other end of a pipe, as a test needs it.</summary>
internal sealed class FakePeers(ElevatedPeer? server = null, ElevatedPeer? client = null, int? clientPid = null) : IPipePeers
{
    public int? ClientProcessId(NamedPipeServerStream pipe) => clientPid;

    public ElevatedPeer? ServerOf(NamedPipeClientStream pipe) => server;

    public ElevatedPeer? ClientOf(NamedPipeServerStream pipe) => client;
}

/// <summary>A rule for tests of the helper's loop: accepts whoever made the pipe (the test), and the account is the test's own.</summary>
internal sealed class AnyPeerRule(string? userSid = null, string? problem = null) : IElevatedPeerRule
{
    public string UserSid { get; } = userSid ?? WindowsIdentity.GetCurrent().User!.Value;

    public string? Problem(NamedPipeClientStream pipe) => problem;
}
