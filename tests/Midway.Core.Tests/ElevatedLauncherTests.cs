// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Midway.Core.Tests;

/// <summary>The app's side of the elevated helper, with the helper run in-process (nothing is elevated, nothing real is touched).</summary>
public sealed class ElevatedLauncherTests
{
    private static readonly IReadOnlyDictionary<string, JsonElement> NoArgs = new Dictionary<string, JsonElement>();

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
            if (accept) { Helper = Task.Run(() => ElevatedHost.RunAsync(pipeName, operations, operation, cancel), cancel); }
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
        ElevatedOutcome o = await ElevatedLauncher.RunAsync(@"C:\Program Files\Fake\helper.exe", "fake-op", NoArgs, starter, p => said.Add($"{p.Step}/{p.Of} {p.Say}"), CancellationToken.None, checkFolder: _ => null);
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
        ElevatedOutcome o = await ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => null);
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
        ElevatedOutcome o = await ElevatedLauncher.RunAsync("helper.exe", "fake-op", NoArgs, starter, _ => { }, CancellationToken.None, checkFolder: _ => null);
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
}
