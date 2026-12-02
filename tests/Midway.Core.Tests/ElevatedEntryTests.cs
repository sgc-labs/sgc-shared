// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace Midway.Core.Tests;

/// <summary>The whole of an elevated helper's Main, shared by every app's helper: what it refuses before it opens the pipe, and what it does after (docs/elevated-helper.md).</summary>
public sealed class ElevatedEntryTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(45);   // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck
    private const string Folder = @"C:\Program Files\Fake";
    private static readonly string Self = Folder + @"\Fake.Elevated.exe";

    private static string Me => WindowsIdentity.GetCurrent().User!.Value;

    private sealed class Env : IElevatedEnvironment
    {
        public string? SelfPath { get; set; } = Self;

        public string? Problem { get; set; }

        public bool IsAdministrator { get; set; } = true;

        public string? UserSid { get; set; } = Me;

        public bool IsRealUser(string sid) => sid == Me;   // the person running the test: no other account is known to this fake PC

        public IPipePeers Peers { get; set; } = new FakePeers(server: new ElevatedPeer(Me, Folder + @"\Fake.App.exe"));

        public List<string> Folders { get; } = [];

        public string? CheckFolder(string path) => Problem;

        public void SetCurrentFolder(string folder) => Folders.Add(folder);
    }

    private sealed class Op(List<string> log) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
            [new ElevatedStep("Doing it", _ => { log.Add("do"); return Task.CompletedTask; }, _ => { log.Add("undo"); return Task.CompletedTask; })];
    }

    private static Func<string, IReadOnlyDictionary<string, IElevatedOperation>> Allowlist(List<string> log, List<string>? asked = null) => folder =>
    {
        asked?.Add(folder);
        return new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Op(log) };
    };

    private static string[] Args(string pipe, string op = "fake-op") => ["--pipe", pipe, "--op", op];

    private static string RequestLine(params (string Key, object Value)[] args) =>
        ElevatedMessage.ToLine(new ElevatedRequest("fake-op", args.ToDictionary(a => a.Key, a => JsonSerializer.SerializeToElement(a.Value)), Guid.NewGuid().ToString("D")));

    [Fact]
    public async Task AHelperThatIsAskedForAnythingButAPipeAndAnOperationDoesNothing()
    {
        List<string> asked = [];
        Env env = new();
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync(["--pipe", "x", "--op", "fake-op"], Allowlist([], asked), env));
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync([], Allowlist([], asked), env));
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync([.. Args(ElevatedPipe.NewName()), "--extra"], Allowlist([], asked), env));
        Assert.Empty(asked);   // the allowlist was never even built
        Assert.Empty(env.Folders);
    }

    [Theory]
    [InlineData("no-path")]
    [InlineData("relative-path")]
    [InlineData("folder-others-can-change")]
    [InlineData("not-administrator")]
    [InlineData("no-account")]
    [InlineData("a-service-account")]
    [InlineData("an-account-windows-does-not-know")]
    public async Task AHelperThatChecksItselfAndFailsDoesNothingAndOpensNoPipe(string kind)
    {
        List<string> asked = [];
        List<string> log = [];
        Env env = new();
        switch (kind)
        {
            case "no-path": env.SelfPath = null; break;
            case "relative-path": env.SelfPath = "Fake.Elevated.exe"; break;
            case "folder-others-can-change": env.Problem = @"C:\Program Files\Fake can be changed by Users"; break;
            case "not-administrator": env.IsAdministrator = false; break;
            case "no-account": env.UserSid = null; break;
            case "a-service-account": env.UserSid = "S-1-5-18"; break;
            default: env.UserSid = "S-1-5-21-1111111111-2222222222-3333333333-1002"; break;
        }
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe), Allowlist(log, asked), env, limit.Token);
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.False(server.IsConnected);   // it never connected to the pipe
        Assert.Empty(asked);
        Assert.Empty(log);
        Assert.Empty(env.Folders);
    }

    [Fact]
    public async Task AHelperWhoseAllowlistCannotBeMadeOrBlowsUpEndsWithAnExitCodeAndNoUnhandledError()
    {
        foreach (Exception e in new Exception[] { new InvalidOperationException("odd records"), new DivideByZeroException(), new System.ComponentModel.Win32Exception(5), new OperationCanceledException() })
        {
            Env env = new();
            int exit = await ElevatedEntry.RunAsync(Args(ElevatedPipe.NewName()), _ => throw e, env);
            Assert.Equal(ElevatedHost.Refused, exit);
        }
    }

    [Fact]
    public async Task AHelperThatPassesItsChecksStartsInItsOwnFolderBuildsItsAllowlistFromThereAndDoesTheOneOperation()
    {
        List<string> asked = [];
        List<string> log = [];
        Env env = new();
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe), Allowlist(log, asked), env, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine(("userSid", Me)), limit.Token);
        Assert.True(ElevatedMessage.TryReadProgress(await ElevatedPipe.ReadLineAsync(server, limit.Token), out _));
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? result));
        Assert.True(result!.Done);
        Assert.Equal(ElevatedHost.Worked, await helper);
        Assert.Equal(["do"], log);
        Assert.Equal([Folder], asked);
        Assert.Equal([Folder], env.Folders);
    }

    [Fact]
    public async Task AHelperWhosePipeWasNotMadeByTheAppSaysNothingAndDoesNothing()
    {
        List<string> log = [];
        Env env = new() { Peers = new FakePeers(server: new ElevatedPeer(Me, @"C:\Temp\Not.The.App.exe")) };
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe), Allowlist(log), env, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        try { await ElevatedPipe.WriteLineAsync(server, RequestLine(), limit.Token); }
        catch (IOException) { /* the helper had already gone, which is the point */ }
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Empty(log);
    }

    [Fact]
    public async Task AHelperAsksForNoOperationButTheOneItWasStartedFor()
    {
        List<string> log = [];
        Env env = new();
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe, "other-op"), Allowlist(log), env, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine(), limit.Token);   // fake-op is on the allowlist, but the helper was started for other-op
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Empty(log);
    }

    [Fact]
    public void TheRealEnvironmentIsTheRealProcess()
    {
        WindowsElevatedEnvironment real = new();
        Assert.Equal(Environment.ProcessPath, real.SelfPath);
        Assert.Equal(Me, real.UserSid);
        Assert.False(real.IsRealUser("S-1-5-21-1111111111-2222222222-3333333333-1002"));
        Assert.IsType<WindowsPipePeers>(real.Peers);
        Assert.Equal(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator), real.IsAdministrator);
        Assert.NotNull(real.CheckFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Midway-Core-Tests-nothing")));   // the profile is no admin-only place
    }
}
