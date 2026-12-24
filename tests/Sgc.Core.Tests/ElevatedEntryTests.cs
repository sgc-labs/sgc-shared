// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>The whole of an elevated helper's Main, shared by every app's helper:
/// what it refuses before it opens the pipe, and what it does after (docs/elevated-helper.md).</summary>
public sealed class ElevatedEntryTests
{
    // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(45);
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

        /// <summary>Another helper holds the one-at-a-time lock.</summary>
        public bool Busy { get; set; }

        public int LocksTaken { get; private set; }

        public int LocksReleased { get; private set; }

        public IDisposable? TakeLock(string folder)
        {
            LocksTaken++;
            return Busy ? null : new Released(this);
        }

        private sealed class Released(Env env) : IDisposable
        {
            public void Dispose() => env.LocksReleased++;
        }

        public string? CheckFolder(string path) => Problem;

        /// <summary>Another program holds a file beside the helper.</summary>
        public bool InUse { get; set; }

        public bool AnyInUse(string path) => InUse && path == Self;

        public void SetCurrentFolder(string folder) => Folders.Add(folder);
    }

    private sealed class Op(List<string> log) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
            [new ElevatedStep("Doing it", _ =>
            {
                log.Add("do");
                return Task.CompletedTask;
            }, _ =>
            {
                log.Add("undo");
                return Task.CompletedTask;
            })];
    }

    private sealed class Gated(Task gate) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) => [new ElevatedStep("Doing it", _ => gate)];
    }

    private static Func<string, IReadOnlyDictionary<string, IElevatedOperation>> Allowlist(List<string> log,
        List<string>? asked = null) => folder =>
    {
        asked?.Add(folder);
        return new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Op(log) };
    };

    private static string[] Args(string pipe, string op = "fake-op") => ["--pipe", pipe, "--op", op];

    private static string RequestLine(params (string Key, object Value)[] args) =>
        ElevatedMessage.ToLine(new ElevatedRequest("fake-op",
            args.ToDictionary(a => a.Key, a => JsonSerializer.SerializeToElement(a.Value)), Guid.NewGuid().ToString("D")));

    [Fact]
    public async Task AHelperThatIsAskedForAnythingButAPipeAndAnOperationDoesNothing()
    {
        List<string> asked = [];
        Env env = new();
        Assert.Equal(ElevatedHost.Refused,
            await ElevatedEntry.RunAsync(["--pipe", "x", "--op", "fake-op"], Allowlist([], asked), "Fake.App.exe", env));
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync([], Allowlist([], asked), "Fake.App.exe", env));
        Assert.Equal(ElevatedHost.Refused,
            await ElevatedEntry.RunAsync([.. Args(ElevatedPipe.NewName()), "--extra"], Allowlist([], asked), "Fake.App.exe", env));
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
            case "no-path":
                env.SelfPath = null;
                break;
            case "relative-path":
                env.SelfPath = "Fake.Elevated.exe";
                break;
            case "folder-others-can-change":
                env.Problem = @"C:\Program Files\Fake can be changed by Users";
                break;
            case "not-administrator":
                env.IsAdministrator = false;
                break;
            case "no-account":
                env.UserSid = null;
                break;
            case "a-service-account":
                env.UserSid = "S-1-5-18";
                break;
            default:
                env.UserSid = "S-1-5-21-1111111111-2222222222-3333333333-1002";
                break;
        }
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe), Allowlist(log, asked), "Fake.App.exe", env, limit.Token);
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.False(server.IsConnected);   // it never connected to the pipe
        Assert.Empty(asked);
        Assert.Empty(log);
        Assert.Empty(env.Folders);
    }

    [Fact]
    public async Task AFileThatIsHeldStopsTheHelperBeforeItLocksOrPlansAnything()
    {
        List<string> log = [], asked = [];
        Env env = new() { InUse = true };
        Assert.Equal(ElevatedHost.FilesInUse,
            await ElevatedEntry.RunAsync(Args(ElevatedPipe.NewName()), Allowlist(log, asked), "Fake.App.exe", env));
        Assert.Empty(asked);
        Assert.Empty(log);
        Assert.Equal(0, env.LocksTaken);
        Assert.Equal(ElevatedHost.Refused,
            await ElevatedEntry.RunAsync(Args(ElevatedPipe.NewName()), Allowlist(log, asked), "Fake.App.exe",
                new Env { InUse = true, Problem = "open to others" }));
    }

    [Fact]
    public async Task AHelperWhoseAllowlistCannotBeMadeOrBlowsUpEndsWithAnExitCodeAndNoUnhandledError()
    {
        foreach (Exception e in new Exception[] { new InvalidOperationException("odd records"), new DivideByZeroException(),
            new System.ComponentModel.Win32Exception(5), new OperationCanceledException() })
        {
            Env env = new();
            int exit = await ElevatedEntry.RunAsync(Args(ElevatedPipe.NewName()), _ => throw e, "Fake.App.exe", env);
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
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe), Allowlist(log, asked), "Fake.App.exe", env, limit.Token);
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
    public async Task AHelperThatFindsAnotherHelperAtWorkTellsItsAppSoAndChangesNothing()
    {
        List<string> log = [];
        Env env = new() { Busy = true };
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe), Allowlist(log), "Fake.App.exe", env, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine(("userSid", Me)), limit.Token);
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? result));
        Assert.False(result!.Done);
        Assert.True(result.Undone);   // nothing was begun, so nothing needs putting back
        Assert.Equal(ElevatedWhy.Busy, result.Why);
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.Busy), result.Reason);
        Assert.Equal(ElevatedHost.Refused, await helper);
        Assert.Empty(log);   // the operation was never run
        Assert.Equal(1, env.LocksTaken);
    }

    [Fact]
    public async Task AHelperHoldsTheLockWhileItWorksAndLetsGoWhenItEnds()
    {
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Env env = new();
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe),
            _ => new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Gated(gate.Task) }, "Fake.App.exe", env, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        await ElevatedPipe.WriteLineAsync(server, RequestLine(("userSid", Me)), limit.Token);
        Assert.True(ElevatedMessage.TryReadProgress(await ElevatedPipe.ReadLineAsync(server, limit.Token), out _));
        Assert.Equal((1, 0), (env.LocksTaken, env.LocksReleased));   // still at work: the lock is held
        gate.SetResult();
        Assert.True(ElevatedMessage.TryReadResult(await ElevatedPipe.ReadLineAsync(server, limit.Token), out ElevatedResult? result));
        Assert.True(result!.Done);
        Assert.Equal(ElevatedHost.Worked, await helper);
        Assert.Equal((1, 1), (env.LocksTaken, env.LocksReleased));
    }

    [Fact]
    public async Task AHelperThatFailsItsOwnChecksNeverTakesTheLock()
    {
        Env env = new() { IsAdministrator = false };
        Assert.Equal(ElevatedHost.Refused, await ElevatedEntry.RunAsync(Args(ElevatedPipe.NewName()), Allowlist([]), "Fake.App.exe", env));
        Assert.Equal(0, env.LocksTaken);
    }

    [Fact]
    public async Task AHelperWhosePipeWasNotMadeByTheAppSaysNothingAndDoesNothing()
    {
        List<string> log = [];
        Env env = new() { Peers = new FakePeers(server: new ElevatedPeer(Me, @"C:\Temp\Not.The.App.exe")) };
        string pipe = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(pipe);
        using CancellationTokenSource limit = new(Wait);
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe), Allowlist(log), "Fake.App.exe", env, limit.Token);
        try
        {
            // the helper can connect, refuse and hang up before this returns ("The pipe is being closed", seen on GitHub's runner)
            await server.WaitForConnectionAsync(limit.Token);
            await ElevatedPipe.WriteLineAsync(server, RequestLine(), limit.Token);
        }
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
        Task<int> helper = ElevatedEntry.RunAsync(Args(pipe, "other-op"), Allowlist(log), "Fake.App.exe", env, limit.Token);
        await server.WaitForConnectionAsync(limit.Token);
        // fake-op is on the allowlist, but the helper was started for other-op
        await ElevatedPipe.WriteLineAsync(server, RequestLine(), limit.Token);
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
        // the profile is no admin-only place
        Assert.NotNull(real.CheckFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Sgc-Core-Tests-nothing")));
        using TestFolder folder = new();
        string helper = folder.MakeFile("X.exe");
        Assert.False(real.AnyInUse(helper));
        using (new FileStream(folder.MakeFile("lib.dll"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(real.AnyInUse(helper));
        }
    }
}
