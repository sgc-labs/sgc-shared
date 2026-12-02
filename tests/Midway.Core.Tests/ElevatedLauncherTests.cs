// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Midway.Core.Tests;

/// <summary>The app's side of the elevated helper, with the helper run in-process (nothing is elevated, nothing real is touched).</summary>
public sealed class ElevatedLauncherTests
{
    private static readonly IReadOnlyDictionary<string, JsonElement> NoArgs = new Dictionary<string, JsonElement>();

    private static readonly FakePeers HelperPeers = new(client: new ElevatedPeer(string.Empty, "helper.exe"));

    private sealed class Op(List<string> log, bool fail = false) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
        [
            new ElevatedStep("Doing the first thing", _ => { log.Add("do 1"); return Task.CompletedTask; }, _ => { log.Add("undo 1"); return Task.CompletedTask; }),
            new ElevatedStep("Doing the second thing", _ => { log.Add("do 2"); return fail ? throw new InvalidOperationException("x") : Task.CompletedTask; }),
        ];
    }

    /// <summary>Stands in for runas: starts the helper loop in-process on the pipe it was told to use.</summary>
    private sealed class InProcessStarter(IReadOnlyDictionary<string, IElevatedOperation> operations, bool accept = true) : IHelperStarter
    {
        public string? ExePath { get; private set; }

        public string? Operation { get; private set; }

        public Task<int>? Helper { get; private set; }

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            (ExePath, Operation) = (exePath, operation);
            if (accept) { Helper = Task.Run(() => ElevatedHost.RunAsync(pipeName, operations, operation, new AnyPeerRule(), cancel), cancel); }
            return Task.FromResult(accept);
        }
    }

    private static Dictionary<string, IElevatedOperation> Ops(List<string> log, bool fail = false) => new() { ["fake-op"] = new Op(log, fail) };

    [Fact]
    public async Task ARunPassesProgressOnAndReturnsTheHelpersResult()
    {
        List<string> log = [];
        List<string> said = [];
        InProcessStarter starter = new(Ops(log));
        ElevatedOutcome o = await ElevatedLauncher.RunAsync(@"C:\Program Files\Fake\helper.exe", "fake-op", NoArgs, starter, p => said.Add($"{p.Step}/{p.Of} {p.Say}"), CancellationToken.None, checkFolder: _ => null, peers: new FakePeers(client: new ElevatedPeer(string.Empty, @"C:\Program Files\Fake\helper.exe")));
        Assert.True(o.Result.Done);
        Assert.False(o.Declined);
        Assert.Equal(["1/2 Doing the first thing", "2/2 Doing the second thing"], said);
        Assert.Equal("fake-op", starter.Operation);
        Assert.Equal(@"C:\Program Files\Fake\helper.exe", starter.ExePath);
        Assert.Equal(ElevatedHost.Worked, await starter.Helper!);
    }

    [Fact]
    public async Task AFailedRunIsUndoneAndSaidInAPlainSentence()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log, fail: true));
        ElevatedOutcome o = await ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => null, peers: HelperPeers);
        Assert.False(o.Result.Done);
        Assert.True(o.Result.Undone);
        Assert.Equal(ElevatedRunner.PutBack, o.Result.Reason);
        Assert.Equal(["do 1", "do 2", "undo 1"], log);
    }

    [Fact]
    public async Task APersonWhoSaysNoToTheApprovalPromptChangesNothingAndIsNotAnError()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log), accept: false);
        ElevatedOutcome o = await ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => null, peers: HelperPeers);
        Assert.True(o.Declined);
        Assert.Equal(ElevatedLauncher.NothingChanged, o.Result.Reason);
        Assert.Empty(log);
    }

    [Fact]
    public async Task AHelperInAFolderOthersCanChangeIsNeverStarted()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log));
        ElevatedOutcome o = await ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => "the folder can be changed by Users");
        Assert.Equal(ElevatedLauncher.NotProtected, o.Result.Reason);
        Assert.Null(starter.ExePath);   // the starter was not even asked
        Assert.Empty(log);
    }

    [Fact]
    public async Task TheRealFolderCheckRefusesAHelperInTheUsersProfile()
    {
        using TestFolder folder = new();
        string exe = folder.MakeFile("helper.exe");
        InProcessStarter starter = new(Ops([]));
        ElevatedOutcome o = await ElevatedLauncher.RunAsync(exe, "fake-op", NoArgs, starter, _ => { }, CancellationToken.None);   // the default check: AdminOnly.CheckChain
        Assert.Equal(ElevatedLauncher.NotProtected, o.Result.Reason);
        Assert.Null(starter.ExePath);
    }

    [Fact]
    public async Task AHelperThatStartsButSaysNothingIsAPlainFailure()
    {
        // The starter accepts but no helper ever connects; the app's own cancel ends the wait.
        using CancellationTokenSource cancel = new(TimeSpan.FromMilliseconds(400));
        NoHelperStarter starter = new();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, cancel.Token, checkFolder: _ => null));
    }

    private sealed class NoHelperStarter : IHelperStarter
    {
        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel) => Task.FromResult(true);
    }

    /// <summary>A program that is not the helper, connecting to the pipe: records whether a request ever reaches it.</summary>
    private sealed class ImpostorStarter(bool answerAfterRequest = false) : IHelperStarter
    {
        public Task<string?>? Heard { get; private set; }

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            Heard = Task.Run(async () =>
            {
                await using System.IO.Pipes.NamedPipeClientStream client = ElevatedPipe.CreateClient(pipeName);
                using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(TimeSpan.FromSeconds(8));
                await client.ConnectAsync(limit.Token);
                string? line = await ElevatedPipe.ReadLineAsync(client, limit.Token);
                if (answerAfterRequest && line is not null) { await ElevatedPipe.WriteLineAsync(client, ElevatedMessage.ToLine(new ElevatedResult(true, null, false)), limit.Token); }
                return line;
            }, cancel);
            return Task.FromResult(true);
        }
    }

    [Fact]
    public async Task AProgramOfThePersonsThatIsNotTheHelperIsNeverSentARequestAndCannotSayItWorked()
    {
        ImpostorStarter starter = new(answerAfterRequest: true);
        FakePeers someoneElse = new(client: new ElevatedPeer(string.Empty, @"C:\Temp\not-the-helper.exe"));
        ElevatedOutcome o = await ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => null, peers: someoneElse);
        Assert.False(o.Result.Done);
        Assert.Equal(ElevatedLauncher.NotTheHelper, o.Result.Reason);
        Assert.Null(await starter.Heard!);   // the pipe was closed without a word: no request, nothing to take
    }

    [Fact]
    public async Task TheHelpersPathIsComparedWithoutRegardToCaseOrDotSegments()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log));
        FakePeers same = new(client: new ElevatedPeer(string.Empty, @"c:\PROGRAM FILES\fake\.\helper.EXE"));
        ElevatedOutcome o = await ElevatedLauncher.RunAsync(@"C:\Program Files\Fake\helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => null, peers: same);
        Assert.True(o.Result.Done);
    }

    [Fact]
    public async Task AHelperWindowsWillNotDescribeToTheAppIsStillTheHelperBecauseOnlyAHigherPrivilegedProgramCanBeThat()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log));
        ElevatedOutcome o = await ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => null, peers: new FakePeers(client: null));
        Assert.True(o.Result.Done);
    }

    [Fact]
    public async Task AHelperThatGoesSilentIsGivenUpOnWithAPlainSentence()
    {
        SilentStarter starter = new();
        ElevatedOutcome o = await ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => null, peers: HelperPeers, silentWithin: TimeSpan.FromMilliseconds(400));
        Assert.False(o.Result.Done);
        Assert.Equal(ElevatedLauncher.NoAnswer, o.Result.Reason);
    }

    /// <summary>Connects, takes the request, and says nothing more until the test is over.</summary>
    private sealed class SilentStarter : IHelperStarter
    {
        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            _ = Task.Run(async () =>
            {
                await using System.IO.Pipes.NamedPipeClientStream client = ElevatedPipe.CreateClient(pipeName);
                await client.ConnectAsync(cancel);
                _ = await ElevatedPipe.ReadLineAsync(client, cancel);
                await Task.Delay(TimeSpan.FromSeconds(3), CancellationToken.None);
            }, CancellationToken.None);
            return Task.FromResult(true);
        }
    }

    [Fact]
    public void TheHelperIsStartedInItsOwnFolderNotWhereverTheAppIs()
    {
        // The real starter needs Windows' prompt, so what is checked here is the start information it builds.
        string pipe = ElevatedPipe.NewName();
        System.Diagnostics.ProcessStartInfo start = RunAsHelperStarter.StartInfo(@"C:\Program Files\Fake\helper.exe", pipe, "snowflake-setup");
        Assert.Equal("runas", start.Verb);
        Assert.True(start.UseShellExecute);
        Assert.Equal(@"C:\Program Files\Fake\helper.exe", start.FileName);
        Assert.Equal(@"C:\Program Files\Fake", start.WorkingDirectory);
        Assert.Equal(["--pipe", pipe, "--op", "snowflake-setup"], start.ArgumentList);
        Assert.Equal(System.Diagnostics.ProcessWindowStyle.Hidden, start.WindowStyle);
        Assert.Throws<ArgumentException>(() => RunAsHelperStarter.StartInfo("helper.exe", pipe, "snowflake-setup"));   // never found through the current folder or PATH
    }
}
