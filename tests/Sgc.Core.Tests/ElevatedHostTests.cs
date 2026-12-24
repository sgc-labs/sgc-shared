// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>The helper's loop, against an app's end of a real pipe (docs/elevated-helper.md):
/// one request, progress, one result, an exit code.</summary>
public sealed class ElevatedHostTests
{
    // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(45);

    private sealed class Op(string name, List<string> log, bool fail = false) : IElevatedOperation
    {
        public string Name => name;

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
        [
            new ElevatedStep("First step", _ =>
            {
                log.Add("do 1");
                return Task.CompletedTask;
            }, _ =>
            {
                log.Add("undo 1");
                return Task.CompletedTask;
            }),
            new ElevatedStep("Second step", _ =>
            {
                log.Add("do 2");
                return fail ? throw new InvalidOperationException("no") : Task.CompletedTask;
            }),
        ];
    }

    private static string RequestLine(string op) =>
        ElevatedMessage.ToLine(new ElevatedRequest(op, new Dictionary<string, JsonElement>(), Guid.NewGuid().ToString("D")));

    [Fact]
    public async Task ARequestForTheStartedOperationRunsAndEndsWithDone()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name, new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Op("fake-op", log) },
            "fake-op", new AnyPeerRule(), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op"), limit.Token);
        string? p1 = await ElevatedPipe.ReadLineAsync(server, limit.Token);
        string? p2 = await ElevatedPipe.ReadLineAsync(server, limit.Token);
        string? done = await ElevatedPipe.ReadLineAsync(server, limit.Token);
        Assert.Equal(ElevatedHost.Worked, await helper);
        Assert.True(ElevatedMessage.TryReadProgress(p1, out ElevatedProgress? a));
        Assert.Equal((1, 2, "First step"), (a!.Step, a.Of, a.Say));
        Assert.True(ElevatedMessage.TryReadProgress(p2, out ElevatedProgress? b));
        Assert.Equal("Second step", b!.Say);
        Assert.True(ElevatedMessage.TryReadResult(done, out ElevatedResult? r));
        Assert.True(r!.Done);
        Assert.Equal(["do 1", "do 2"], log);
    }

    [Fact]
    public async Task APipeThatIsNotOpenToThisAccountMeansAnotherAccountApproved()
    {
        // The app's pipe lets in the app's account and SYSTEM.
        // A helper another administrator approved meets it as this one does: open to SYSTEM alone.
        List<string> ran = [];
        MemoryStore store = new();
        using SupportLogFile log = new(store, () => new DateTime(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc));
        string name = ElevatedPipe.NewName();
        PipeSecurity security = new();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        await using NamedPipeServerStream server = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 4096, 4096, security);
        using CancellationTokenSource limit = new(Wait);
        int code = await ElevatedHost.RunAsync(name, new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Op("fake-op", ran) },
            "fake-op", new AnyPeerRule(), limit.Token, log);
        Assert.Equal(ElevatedHost.AnotherAccount, code);
        Assert.Equal("refused 2026-12-24T01:00Z AnotherAccount\n", store.Text);
        Assert.Empty(ran);
        Assert.False(server.IsConnected);
        // 3 is the launcher's own
        Assert.DoesNotContain(code, new[] { ElevatedHost.Worked, ElevatedHost.Failed, ElevatedHost.Refused, 3 });
    }

    [Fact]
    public async Task AFailingOperationIsUndoneAndSaidAndExitsFailed()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name,
            new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Op("fake-op", log, fail: true) }, "fake-op",
            new AnyPeerRule(), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine("fake-op"), limit.Token);
        _ = await ElevatedPipe.ReadLineAsync(server, limit.Token);
        _ = await ElevatedPipe.ReadLineAsync(server, limit.Token);
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? r));
        Assert.Equal(ElevatedHost.Failed, await helper);
        Assert.False(r!.Done);
        Assert.True(r.Undone);
        Assert.Equal(["do 1", "do 2", "undo 1"], log);
    }

    [Theory]
    [InlineData("other-op")]        // not the operation it was started for, though it is on the allowlist
    [InlineData("not-listed")]      // not on the allowlist at all
    public async Task ARequestForAnyOtherOperationIsRefusedAndNothingIsDone(string op)
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Dictionary<string, IElevatedOperation> ops = new() { ["fake-op"] = new Op("fake-op", log), ["other-op"] = new Op("other-op", log) };
        Task<int> helper = ElevatedHost.RunAsync(name, ops, "fake-op", new AnyPeerRule(), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine(op), limit.Token);
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? r));
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.False(r!.Done);
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(log);
    }

    [Fact]
    public async Task AnythingThatIsNotARequestIsRefused()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name, new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Op("fake-op", log) },
            "fake-op", new AnyPeerRule(), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, "{\"op\":\"fake-op\",\"run\":\"cmd /c format c:\"}", limit.Token);
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Empty(log);
    }

    [Fact]
    public async Task AnAppThatClosesBeforeSendingMakesTheHelperStopQuietly()
    {
        List<string> log = [];
        string name = ElevatedPipe.NewName();
        NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedHost.RunAsync(name, new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Op("fake-op", log) },
            "fake-op", new AnyPeerRule(), limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await server.DisposeAsync();   // closed before sending a request
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Empty(log);
    }

    [Fact]
    public async Task WithNobodyListeningTheHelperGivesUpWithoutAnException()
    {
        using CancellationTokenSource limit = new(TimeSpan.FromMilliseconds(300));
        int exit = await ElevatedHost.RunAsync(ElevatedPipe.NewName(), new Dictionary<string, IElevatedOperation>(), "fake-op",
            new AnyPeerRule(), limit.Token);
        Assert.Equal(ElevatedHost.Refused, exit);
    }

    [Fact]
    public void TheCommandLineIsExactlyAPipeNameAndAnOperationAndNothingElse()
    {
        string pipe = ElevatedPipe.NewName();
        Assert.True(ElevatedHost.TryParseArgs(["--pipe", pipe, "--op", "snowflake-settings"], out string p, out string op));
        Assert.Equal((pipe, "snowflake-settings"), (p, op));
        foreach (string[] bad in new[]
        {
            Array.Empty<string>(),
            new[] { "--pipe", pipe },
            new[] { "--op", "x", "--pipe", pipe },                                  // wrong order
            new[] { "--pipe", pipe, "--op", "snowflake-settings", "--extra" },     // anything more
            new[] { "--pipe", "chappaai", "--op", "snowflake-settings" },             // not a pipe name
            new[] { "--pipe", pipe, "--op", "Snowflake-Settings" },                 // not an operation name
            new[] { "--pipe", pipe, "--op", "a b" },
            new[] { "--pipe", pipe, "--op", "" },
            new[] { "--pipe", pipe, "--op", new string('a', 41) },
            new[] { "-pipe", pipe, "--op", "x" },
        })
        {
            Assert.False(ElevatedHost.TryParseArgs(bad, out _, out _), string.Join(' ', bad));
        }
    }

    [Fact]
    public void TheOnlyOptionIsTheTwoWordsSupportLogOffAfterThePipeAndTheOperation()
    {
        string pipe = ElevatedPipe.NewName();
        Assert.True(ElevatedHost.TryParseArgs(["--pipe", pipe, "--op", "snowflake-settings"], out string p, out string op, out bool keep));
        Assert.True(keep);   // a log is kept unless the app says not
        Assert.True(ElevatedHost.TryParseArgs(["--pipe", pipe, "--op", "snowflake-settings", "--support-log", "off"],
            out p, out op, out keep));
        Assert.Equal((pipe, "snowflake-settings", false), (p, op, keep));
        foreach (string[] bad in new[]
        {
            new[] { "--pipe", pipe, "--op", "x", "--support-log" },                                        // no value
            // only "off" is a value: keeping is the default
            new[] { "--pipe", pipe, "--op", "x", "--support-log", "on" },
            new[] { "--pipe", pipe, "--op", "x", "--support-log", "OFF" },
            new[] { "--pipe", pipe, "--op", "x", "--support-log", @"C:\Windows\support.log" },              // never a path
            new[] { "--pipe", pipe, "--op", "x", "--support-log", "off", "--extra" },
            new[] { "--pipe", pipe, "--op", "x", "--log", "off" },
            // after the pipe and the operation, nowhere else
            new[] { "--support-log", "off", "--pipe", pipe, "--op", "x" },
            new[] { "--pipe", pipe, "--support-log", "off", "--op", "x" },
        })
        {
            Assert.False(ElevatedHost.TryParseArgs(bad, out _, out _, out _), string.Join(' ', bad));
        }
        // the older call takes only what it always did
        Assert.False(ElevatedHost.TryParseArgs(["--pipe", pipe, "--op", "x", "--support-log", "off"], out _, out _));
    }
}