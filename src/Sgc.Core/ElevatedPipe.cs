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
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Sgc.Core;

/// <summary>
/// The pipe between an app and the elevated helper (docs/elevated-helper.md). The app makes it, with permissions set at
/// creation that let only the person who started the app, and SYSTEM, connect and never anyone over the network; there is
/// one instance, and the name is a GUID the app made. Lines are read with a limit, so a helper that misbehaves cannot make the
/// app read without end.
/// </summary>
public static class ElevatedPipe
{
    /// <summary>A new pipe name: a GUID in the form 32 hex digits.</summary>
    public static string NewName() => Guid.NewGuid().ToString("N");

    /// <summary>The pipe, ready for the helper to connect to. Only the current user and SYSTEM may open it; one instance only.</summary>
    /// <exception cref="ArgumentException">The name is not a GUID in the form 32 hex digits.</exception>
    /// <exception cref="IOException">A pipe of that name already exists (Windows may report this as <see cref="UnauthorizedAccessException"/>).</exception>
    public static NamedPipeServerStream CreateServer(string name)
    {
        RequireName(name);
        using WindowsIdentity me = WindowsIdentity.GetCurrent();
        SecurityIdentifier user = me.User ?? throw new InvalidOperationException("No user SID.");
        PipeSecurity security = new();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 4096, 4096, security);
    }

    /// <summary>
    /// The helper's end: connects to this PC's pipe of that name. It connects anonymously: whoever made the pipe is not told who is
    /// connected and cannot act with the helper's administrator rights (a pipe's server may otherwise impersonate its client).
    /// </summary>
    public static NamedPipeClientStream CreateClient(string name)
    {
        RequireName(name);
        return new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Anonymous);
    }

    /// <summary>Writes one line (a message from <see cref="ElevatedMessage"/>) and a newline.</summary>
    public static async Task WriteLineAsync(Stream stream, string line, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(line);
        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
        if (bytes.Length > ElevatedMessage.MostBytes + 1) { throw new ArgumentException("A message is over 64 KB."); }
        await stream.WriteAsync(bytes, cancel).ConfigureAwait(false);
        await stream.FlushAsync(cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one line. Null when the other end closed before sending a whole line.
    /// </summary>
    /// <exception cref="InvalidDataException">The line is over 64 KB.</exception>
    public static async Task<string?> ReadLineAsync(Stream stream, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(stream);
        List<byte> line = [];
        byte[] one = new byte[1];
        while (true)
        {
            if (await stream.ReadAsync(one, cancel).ConfigureAwait(false) == 0) { return null; }
            if (one[0] == (byte)'\n') { return Encoding.UTF8.GetString([.. line]); }
            if (line.Count >= ElevatedMessage.MostBytes) { throw new InvalidDataException("A line is over 64 KB."); }
            line.Add(one[0]);
        }
    }

    private static void RequireName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length != 32 || !Guid.TryParseExact(name, "N", out _)) { throw new ArgumentException("A pipe name is a GUID in the form 32 hex digits.", nameof(name)); }
    }
}