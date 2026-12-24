// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Sgc.Core.Tests;

/// <summary>The pipe between an app and the elevated helper (docs/elevated-helper.md): who may open it, and how lines are read.</summary>
public sealed class ElevatedPipeTests
{
    // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(45);

    [Fact]
    public async Task AClientConnectsAndLinesGoBothWays()
    {
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        await using NamedPipeClientStream client = ElevatedPipe.CreateClient(name);
        using CancellationTokenSource limit = new(Wait);
        Task accept = server.WaitForConnectionAsync(limit.Token);
        await client.ConnectAsync(limit.Token);
        await accept;
        string request = ElevatedMessage.ToLine(new ElevatedRequest("snowflake-setup",
            new Dictionary<string, System.Text.Json.JsonElement>(), Guid.NewGuid().ToString("D")));
        await ElevatedPipe.WriteLineAsync(server, request, limit.Token);
        Assert.Equal(request, await ElevatedPipe.ReadLineAsync(client, limit.Token));
        await ElevatedPipe.WriteLineAsync(client, ElevatedMessage.ToLine(new ElevatedProgress(1, 2, "Starting")), limit.Token);
        await ElevatedPipe.WriteLineAsync(client, ElevatedMessage.ToLine(new ElevatedResult(true, null, false)), limit.Token);
        string? progress = await ElevatedPipe.ReadLineAsync(server, limit.Token);
        Assert.True(ElevatedMessage.TryReadProgress(progress, out ElevatedProgress? p));
        Assert.Equal("Starting", p!.Say);
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? r));
        Assert.True(r!.Done);
    }

    [Fact]
    public void OnlyTheCurrentUserAndSystemMayOpenItAndNeverTheNetwork()
    {
        using NamedPipeServerStream server = ElevatedPipe.CreateServer(ElevatedPipe.NewName());
        PipeSecurity security = server.GetAccessControl();
        Assert.True(security.AreAccessRulesProtected);   // nothing inherited
        string me = WindowsIdentity.GetCurrent().User!.Value;
        List<(string Sid, AccessControlType Type)> rules = security.GetAccessRules(true, false, typeof(SecurityIdentifier))
            .Cast<PipeAccessRule>().Select(r => (r.IdentityReference.Value, r.AccessControlType)).ToList();
        Assert.Contains((me, AccessControlType.Allow), rules);
        Assert.Contains(("S-1-5-18", AccessControlType.Allow), rules);
        Assert.Contains(("S-1-5-2", AccessControlType.Deny), rules);
        // no Everyone, no Users, no Authenticated Users
        Assert.DoesNotContain(rules, r => r.Type == AccessControlType.Allow && r.Sid is not ("S-1-5-18") && r.Sid != me);
    }

    [Fact]
    public void ASecondPipeOfTheSameNameIsRefused()
    {
        string name = ElevatedPipe.NewName();
        using NamedPipeServerStream first = ElevatedPipe.CreateServer(name);
        // Windows says "access denied" for a second first instance
        Exception e = Assert.ThrowsAny<Exception>(() => ElevatedPipe.CreateServer(name));
        Assert.True(e is IOException or UnauthorizedAccessException, e.GetType().Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("chappaai")]
    [InlineData("..\\evil")]
    [InlineData("3f2504e0-4f89-41d3-9a0c-0305e82c3301")]     // the dashed form is not what NewName makes
    [InlineData("zzzz04e04f8941d39a0c0305e82c3301")]
    public void ANameThatIsNotAGuidIsRefused(string name)
    {
        Assert.Throws<ArgumentException>(() => ElevatedPipe.CreateServer(name));
        Assert.Throws<ArgumentException>(() => ElevatedPipe.CreateClient(name));
    }

    [Fact]
    public async Task ALineOver64KbIsRefusedWhileItIsRead()
    {
        using MemoryStream big = new(Encoding.UTF8.GetBytes(new string('a', ElevatedMessage.MostBytes + 10) + "\n"));
        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedPipe.ReadLineAsync(big, CancellationToken.None));
    }

    [Fact]
    public async Task AnEndBeforeAWholeLineIsNullNotAHalfMessage()
    {
        using MemoryStream half = new(Encoding.UTF8.GetBytes("{\"done\":tr"));
        Assert.Null(await ElevatedPipe.ReadLineAsync(half, CancellationToken.None));
        using MemoryStream empty = new();
        Assert.Null(await ElevatedPipe.ReadLineAsync(empty, CancellationToken.None));
    }

    [Fact]
    public async Task ManyLinesAreReadOneAtATimeAndTheCancelIsSeen()
    {
        using MemoryStream two = new(Encoding.UTF8.GetBytes("one\ntwo\n"));
        Assert.Equal("one", await ElevatedPipe.ReadLineAsync(two, CancellationToken.None));
        Assert.Equal("two", await ElevatedPipe.ReadLineAsync(two, CancellationToken.None));
        Assert.Null(await ElevatedPipe.ReadLineAsync(two, CancellationToken.None));
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ElevatedPipe.ReadLineAsync(new MemoryStream(Encoding.UTF8.GetBytes("x\n")), cancelled.Token));
    }
}