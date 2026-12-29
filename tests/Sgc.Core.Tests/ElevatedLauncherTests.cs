// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>The app's side of the elevated helper, with the helper run in-process (nothing is elevated, nothing real is touched).</summary>
public sealed class ElevatedLauncherTests
{
    private static readonly IReadOnlyDictionary<string, JsonElement> NoArgs = new Dictionary<string, JsonElement>();

    /// <summary>The id every stand-in starter says it started, and the one that then connects, unless a test says otherwise.</summary>
    private const int Started = 4242;

    private static readonly FakePeers HelperPeers = new(client: new ElevatedPeer(string.Empty, "helper.exe"), clientPid: Started);

    private sealed class Op(List<string> log, bool fail = false) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
        [
            new ElevatedStep("Doing the first thing", _ =>
            {
                log.Add("do 1");
                return Task.CompletedTask;
            }, _ =>
            {
                log.Add("undo 1");
                return Task.CompletedTask;
            }),
            new ElevatedStep("Doing the second thing", _ =>
            {
                log.Add("do 2");
                return fail ? throw new InvalidOperationException("x") : Task.CompletedTask;
            }),
        ];
    }

    /// <summary>Stands in for runas: starts the helper loop in-process on the pipe it was told to use.</summary>
    private sealed class InProcessStarter(IReadOnlyDictionary<string, IElevatedOperation> operations, bool accept = true) : IHelperStarter
    {
        public string? ExePath { get; private set; }

        public string? Operation { get; private set; }

        public Task<int>? Helper { get; private set; }

        /// <summary>The id of the process Windows said it started; null when it did not say.</summary>
        public int? StartedProcessId { get; init; } = Started;

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            (ExePath, Operation) = (exePath, operation);
            if (accept)
            {
                Helper = Task.Run(() => ElevatedHost.RunAsync(pipeName, operations, operation, new AnyPeerRule(), cancel), cancel);
            }
            return Task.FromResult(accept);
        }
    }

    private static Dictionary<string, IElevatedOperation> Ops(List<string> log, bool fail = false) =>
        new() { ["fake-op"] = new Op(log, fail) };

    [Fact]
    public async Task ARunPassesProgressOnAndReturnsTheHelpersResult()
    {
        List<string> log = [];
        List<string> said = [];
        InProcessStarter starter = new(Ops(log));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync(@"C:\Program Files\Fake\helper.exe", "fake-op", NoArgs, starter,
            p => said.Add($"{p.Step}/{p.Of} {p.Say}"), CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true,
            administratorProtection: () => false,
            peers: new FakePeers(client: new ElevatedPeer(string.Empty, @"C:\Program Files\Fake\helper.exe"), clientPid: Started));
        Assert.True(o.Result.Done);
        Assert.False(o.Declined);
        // the yes is told once, first, before any step
        Assert.Equal(["0/1 Approved.", "1/2 Doing the first thing", "2/2 Doing the second thing"], said);
        Assert.Equal("fake-op", starter.Operation);
        Assert.Equal(@"C:\Program Files\Fake\helper.exe", starter.ExePath);
        Assert.Equal(ElevatedHost.Worked, await starter.Helper!);
    }

    [Fact]
    public async Task AFailedRunIsUndoneAndSaidInAPlainSentence()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log, fail: true));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true,
            administratorProtection: () => false, peers: HelperPeers);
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
        List<ElevatedProgress> said = [];
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, said.Add,
            CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true,
            administratorProtection: () => false, peers: HelperPeers);
        Assert.True(o.Declined);
        Assert.Empty(said);   // a no is never told as approved
        Assert.Equal(ElevatedLauncher.NothingChanged, o.Result.Reason);
        Assert.Empty(log);
    }

    [Fact]
    public async Task AHelperInAFolderOthersCanChangeIsNeverStarted()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => "the folder can be changed by Users");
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
        // the default check: AdminOnly.CheckChain
        ElevatedOutcome o = await ElevatedLauncher.RunAsync(exe, "fake-op", NoArgs, starter, _ => { }, CancellationToken.None);
        Assert.Equal(ElevatedLauncher.NotProtected, o.Result.Reason);
        Assert.Null(o.Fix);   // no fix was asked for, so no button
        Assert.Null(starter.ExePath);
    }

    [Fact]
    public async Task AFolderOthersCanChangeGetsTheDownloadButtonWhenNoInstalledCopyWasFound()
    {
        InProcessStarter starter = new(Ops([]));
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, "https://example.test/releases");
        string? asked = null;
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => "can be changed by Users", findFix: p =>
        {
            asked = p;
            return download;
        });
        Assert.Equal("helper.exe", asked);   // the fix is looked for from the refused helper
        Assert.Equal(ElevatedLauncher.NotProtected, o.Result.Reason);
        Assert.Same(download, o.Fix);
        Assert.False(o.Result.Done);
        Assert.True(o.Result.Undone);
        Assert.Null(starter.ExePath);
    }

    [Fact]
    public async Task AFolderOthersCanChangeGetsTheOpenButtonAndItsOwnSentenceWhenTheAppIsInstalled()
    {
        InProcessStarter starter = new(Ops([]));
        ElevatedFix open = new(ElevatedFixKind.OpenInstalledCopy, @"C:\Program Files\Sample App\SampleApp.exe");
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => "can be changed by Users", findFix: _ => open);
        Assert.Equal(ElevatedLauncher.NotProtectedButInstalled, o.Result.Reason);
        Assert.Same(open, o.Fix);
        Assert.Null(starter.ExePath);
    }

    [Fact]
    public async Task NoFixIsLookedForWhenTheFolderIsProtectedOrTheRefusalIsSomethingElse()
    {
        int looked = 0;
        ElevatedOutcome standard = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, new InProcessStarter(Ops([])),
            _ => { }, CancellationToken.None, checkFolder: _ => null, canApproveItself: () => false, findFix: _ =>
        {
            looked++;
            return null;
        });
        Assert.Equal(ElevatedLauncher.NeedsAdministrator, standard.Result.Reason);   // a standard account is told so, with no button
        Assert.Null(standard.Fix);
        Assert.Equal(0, looked);
    }

    /// <summary>An operation whose one check refuses for a reason on the list.</summary>
    private sealed class Refuses(ElevatedWhy why) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) =>
            [new ElevatedStep("Checking the files", _ => throw new ElevatedRefusal(why), Checks: true)];
    }

    [Theory]
    [InlineData(ElevatedWhy.ProgramNotAsBuilt)]
    [InlineData(ElevatedWhy.ListsMissing)]
    public async Task ARefusalOnlyInstallingAgainFixesComesWithTheButtonThatLeadsThere(ElevatedWhy why)
    {
        // its sentence says "Open the download page": the button is there to press
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, "https://example.test/releases");
        InProcessStarter starter = new(new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Refuses(why) });
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true, administratorProtection: () => false,
            peers: HelperPeers, installAgain: download);
        Assert.Equal((false, why, ElevatedReasons.Say(why)), (o.Result.Done, o.Result.Why, o.Result.Reason));
        Assert.Same(download, o.Fix);
        // the sentence names the button it comes with
        Assert.Contains(download.ButtonText, o.Result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AnyOtherRefusalOrRunGetsNoInstallButton()
    {
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, "https://example.test/releases");
        foreach (ElevatedWhy why in ElevatedReasons.All.Where(w => !ElevatedReasons.FixedByInstallingAgain(w)))
        {
            ElevatedOutcome refused = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
                new InProcessStarter(new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Refuses(why) }), _ => { },
                CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true, administratorProtection: () => false,
                peers: HelperPeers, installAgain: download);
            Assert.Equal(why, refused.Result.Why);
            // never the download page; the firewall refusal has its own
            Assert.Equal(ElevatedReasons.FixedInFirewallSettings(why) ? ElevatedFix.FirewallSettings : null, refused.Fix);
        }
        ElevatedOutcome failed = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
            new InProcessStarter(Ops([], fail: true)), _ => { }, CancellationToken.None, checkFolder: _ => null,
            canApproveItself: () => true, administratorProtection: () => false, peers: HelperPeers, installAgain: download);
        Assert.Null(failed.Fix);
        ElevatedOutcome worked = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, new InProcessStarter(Ops([])),
            _ => { }, CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true, administratorProtection: () => false,
            peers: HelperPeers, installAgain: download);
        Assert.True(worked.Result.Done);
        Assert.Null(worked.Fix);
        // and without a button to give, the refusal still comes, without one
        ElevatedOutcome none = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
            new InProcessStarter(new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Refuses(ElevatedWhy.ProgramNotAsBuilt) }),
            _ => { }, CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true,
            administratorProtection: () => false, peers: HelperPeers);
        Assert.Equal(ElevatedWhy.ProgramNotAsBuilt, none.Result.Why);
        Assert.Null(none.Fix);
    }

    private sealed class DisposableStarter : IHelperStarter, IDisposable
    {
        public bool Disposed { get; private set; }

        public bool Started { get; private set; }

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            Started = true;
            return Task.FromResult(false);
        }

        public void Dispose() => Disposed = true;
    }

    private static Task<ElevatedOutcome> RefusedFor(ElevatedWhy why, ElevatedFix? installAgain = null) =>
        ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
            new InProcessStarter(new Dictionary<string, IElevatedOperation> { ["fake-op"] = new Refuses(why) }),
            _ => { }, CancellationToken.None,
            checkFolder: _ => null, canApproveItself: () => true, administratorProtection: () => false,
            peers: HelperPeers, installAgain: installAgain);

    [Fact]
    public async Task TheFirewallRefusalAlwaysComesWithTheLibrarysOwnFirewallButtonWhichItsSentenceNames()
    {
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, "https://example.test/releases");
        foreach (ElevatedFix? given in new[] { download, null })
        {
            ElevatedOutcome o = await RefusedFor(ElevatedWhy.FirewallNotRunning, installAgain: given);
            Assert.Equal((false, true, ElevatedWhy.FirewallNotRunning, ElevatedReasons.Say(ElevatedWhy.FirewallNotRunning)),
                (o.Result.Done, o.Result.Undone, o.Result.Why, o.Result.Reason));
            // never the download page, though the app gave one, and with no asking: the sentence names it
            Assert.Same(ElevatedFix.FirewallSettings, o.Fix);
            Assert.Equal((ElevatedFixKind.OpenFirewallSettings, "windowsdefender://network/"), (o.Fix!.Kind, o.Fix.Target));
            Assert.Contains(o.Fix.ButtonText, o.Result.Reason, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task NoOtherRefusalFailureOrRunGetsTheFirewallButton()
    {
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, "https://example.test/releases");
        foreach (ElevatedWhy why in ElevatedReasons.All.Where(w => !ElevatedReasons.FixedInFirewallSettings(w)))
        {
            ElevatedOutcome refused = await RefusedFor(why, installAgain: download);
            Assert.Equal(why, refused.Result.Why);
            // the install refusals keep their own button, the rest have none
            Assert.Equal(ElevatedReasons.FixedByInstallingAgain(why) ? download : null, refused.Fix);
        }
        ElevatedOutcome failed = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
            new InProcessStarter(Ops([], fail: true)), _ => { }, CancellationToken.None, checkFolder: _ => null,
            canApproveItself: () => true, administratorProtection: () => false, peers: HelperPeers);
        Assert.False(failed.Result.Done);
        Assert.Null(failed.Fix);
        ElevatedOutcome worked = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, new InProcessStarter(Ops([])),
            _ => { }, CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true,
            administratorProtection: () => false, peers: HelperPeers);
        Assert.True(worked.Result.Done);
        Assert.Null(worked.Fix);
        // a refusal before the helper is started never gets it either
        ElevatedOutcome standard = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, new InProcessStarter(Ops([])),
            _ => { }, CancellationToken.None, checkFolder: _ => null, canApproveItself: () => false,
            administratorProtection: () => false, peers: HelperPeers);
        Assert.Null(standard.Fix);
    }

    [Fact]
    public async Task TheAppCannotPutTheFirewallButtonOrAnInstalledCopyOnTheWrongRefusal()
    {
        // the install-again button is only ever the download page: any other kind is a mistake in the app, found at once
        foreach (ElevatedFix wrong in new[] { ElevatedFix.FirewallSettings,
            new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, @"C:\Program Files\App\App.exe") })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => RefusedFor(ElevatedWhy.ProgramNotAsBuilt, installAgain: wrong));
            // and the starter is still disposed, as RunAsync promises, and never started
            DisposableStarter starter = new();
            await Assert.ThrowsAsync<ArgumentException>(() => ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter,
                _ => { }, CancellationToken.None,
                checkFolder: _ => null, canApproveItself: () => true, administratorProtection: () => false,
                peers: HelperPeers, installAgain: wrong));
            Assert.Equal((true, false), (starter.Disposed, starter.Started));
        }
        // the button found for a folder that is not protected is an installed copy or the download page, never the firewall page
        ElevatedOutcome notProtected = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
            new InProcessStarter(Ops([])), _ => { }, CancellationToken.None,
            checkFolder: _ => "open to others", canApproveItself: () => true, administratorProtection: () => false, peers: HelperPeers,
            findFix: _ => ElevatedFix.FirewallSettings);
        Assert.False(notProtected.Result.Done);
        Assert.Null(notProtected.Fix);
    }

    private sealed class RefusesAndCannotUndo(ElevatedWhy why, bool irreversible) : IElevatedOperation
    {
        public string Name => "fake-op";

        public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args) => irreversible
            ? [new ElevatedStep("Checking the files", _ => Task.CompletedTask, Irreversible: true, Checks: true),
                new ElevatedStep("Checking the files", _ => throw new ElevatedRefusal(why), Checks: true)]
            : [new ElevatedStep("Checking the files", _ => Task.CompletedTask, _ => throw new IOException("x"), Checks: true),
                new ElevatedStep("Checking the files", _ => throw new ElevatedRefusal(why), Checks: true)];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARefusalThatLeftSomethingChangedIsNotNamedAndGetsNoButton(bool irreversible)
    {
        // every named sentence says nothing was changed: when a check's undo failed,
        // or a check could not be undone, the person is told what was left instead
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
            new InProcessStarter(new Dictionary<string, IElevatedOperation> { ["fake-op"] =
                new RefusesAndCannotUndo(ElevatedWhy.FirewallNotRunning, irreversible) }),
            _ => { }, CancellationToken.None,
            checkFolder: _ => null, canApproveItself: () => true, administratorProtection: () => false, peers: HelperPeers);
        Assert.Equal((false, false, ElevatedWhy.None), (o.Result.Done, o.Result.Undone, o.Result.Why));
        Assert.DoesNotContain("nothing was changed", o.Result.Reason!, StringComparison.OrdinalIgnoreCase);
        Assert.Null(o.Fix);
    }

    [Fact]
    public async Task ABusyRefusalGetsNoButtonAndTheFirewallButtonOpensOnlyItsOwnPage()
    {
        // the helper sends only a name: the sentence is the app's own and the button the library's,
        // so another name never brings the firewall button
        ElevatedOutcome busy = await RefusedFor(ElevatedWhy.Busy);
        Assert.Equal(ElevatedWhy.Busy, busy.Result.Why);
        Assert.Null(busy.Fix);
        ElevatedOutcome real = await RefusedFor(ElevatedWhy.FirewallNotRunning);
        Assert.Equal((ElevatedFixKind.OpenFirewallSettings, "windowsdefender://network/"), (real.Fix!.Kind, real.Fix.Target));
    }

    [Fact]
    public void EachFixSaysWhatItDoesInPlainWordsForTheButtonAndTheScreenReader()
    {
        ElevatedFix open = new(ElevatedFixKind.OpenInstalledCopy, "x"), get = new(ElevatedFixKind.GetInstaller, "y"),
            firewall = ElevatedFix.FirewallSettings;
        Assert.Equal("Open the installed copy", open.ButtonText);
        Assert.Equal("Open the download page", get.ButtonText);
        Assert.Equal("Open firewall settings", firewall.ButtonText);
        Assert.Equal(3, new[] { open.HelpText, get.HelpText, firewall.HelpText }.Distinct().Count());
        foreach (ElevatedFix f in new[] { open, get, firewall })
        {
            foreach (string s in new[] { f.ButtonText, f.HelpText }.Where(s => s.Length > 0))
            {
                Assert.DoesNotContain("helper", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("protected", s, StringComparison.OrdinalIgnoreCase);
            }
        }
        Assert.Empty(open.HelpText);   // its label says it
        Assert.Equal("Opens in your browser.", get.HelpText);
    }

    [Fact]
    public async Task AHelperThatStartsButSaysNothingIsAPlainFailure()
    {
        // The starter accepts but no helper ever connects; the app's own cancel ends the wait.
        using CancellationTokenSource cancel = new(TimeSpan.FromMilliseconds(400));
        NoHelperStarter starter = new();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
            starter, _ => { }, cancel.Token, checkFolder: _ => null, canApproveItself: () => true, administratorProtection: () => false));
    }

    private sealed class NoHelperStarter : IHelperStarter
    {
        public int? StartedProcessId => Started;

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel) => Task.FromResult(true);
    }

    /// <summary>A program that is not the helper, connecting to the pipe: records whether a request ever reaches it.</summary>
    private sealed class ImpostorStarter(bool answerAfterRequest = false, int giveUpMs = 8000) : IHelperStarter
    {
        public Task<string?>? Heard { get; private set; }

        public int? StartedProcessId { get; set; } = Started;

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            Heard = Task.Run(async () =>
            {
                await using System.IO.Pipes.NamedPipeClientStream client = ElevatedPipe.CreateClient(pipeName);
                using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(giveUpMs);
                await client.ConnectAsync(limit.Token);
                string? line = await ElevatedPipe.ReadLineAsync(client, limit.Token);
                if (answerAfterRequest && line is not null)
                {
                    await ElevatedPipe.WriteLineAsync(client, ElevatedMessage.ToLine(new ElevatedResult(true, null, false)), limit.Token);
                }
                return line;
            }, cancel);
            return Task.FromResult(true);
        }
    }

    [Fact]
    public async Task AnotherProgramGetsNoRequestAndCannotReportSuccess()
    {
        ImpostorStarter starter = new(answerAfterRequest: true);
        FakePeers someoneElse = new(client: new ElevatedPeer(string.Empty, @"C:\Temp\not-the-helper.exe"), clientPid: Started);
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true,
            administratorProtection: () => false, peers: someoneElse);
        Assert.False(o.Result.Done);
        Assert.Equal(ElevatedLauncher.NotTheHelper, o.Result.Reason);
        Assert.Null(await starter.Heard!);   // the pipe was closed without a word: no request, nothing to take
    }

    [Fact]
    public async Task TheHelpersPathIsComparedWithoutRegardToCaseOrDotSegments()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log));
        FakePeers same = new(client: new ElevatedPeer(string.Empty, @"c:\PROGRAM FILES\fake\.\helper.EXE"), clientPid: Started);
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync(@"C:\Program Files\Fake\helper.exe", "fake-op", NoArgs, starter,
            _ => { }, CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true,
            administratorProtection: () => false, peers: same);
        Assert.True(o.Result.Done);
    }

    [Fact]
    public async Task AProgramWindowsWillNotDescribeIsNotTheHelperUnlessItIsTheProcessThatWasStarted()
    {
        // A program of the person can arrange to be one Windows will not describe (it can deny the right to look at itself),
        // so "cannot tell" is not "the helper".
        InProcessStarter starter = new(Ops([]));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: new FakePeers(client: null, clientPid: 999),
            canApproveItself: () => true, administratorProtection: () => false);
        Assert.False(o.Result.Done);
        Assert.Equal(ElevatedLauncher.NotTheHelper, o.Result.Reason);
    }

    [Fact]
    public async Task TheProcessWindowsStartedIsTheHelperWhateverElseWindowsWillSayAboutIt()
    {
        List<string> log = [];
        InProcessStarter starter = new(Ops(log)) { StartedProcessId = 4242 };
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: new FakePeers(client: null, clientPid: 4242),
            canApproveItself: () => true, administratorProtection: () => false);
        Assert.True(o.Result.Done);   // not described, but it is the process that was started: nothing else can have that id
    }

    [Fact]
    public async Task AnotherProcessThanTheOneStartedIsNeverSentARequestEvenWhenItsFileIsTheHelpers()
    {
        // A copy of the helper's own file, run without administrator rights and injected into, has the right path and the wrong id.
        ImpostorStarter starter = new(answerAfterRequest: true);
        starter.StartedProcessId = 4242;
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null,
            peers: new FakePeers(client: new ElevatedPeer(string.Empty, "helper.exe"), clientPid: 999), canApproveItself: () => true,
            administratorProtection: () => false);
        Assert.False(o.Result.Done);
        Assert.Equal(ElevatedLauncher.NotTheHelper, o.Result.Reason);
        Assert.Null(await starter.Heard!);
    }

    // ---- behind the launcher: the process that connects is the one the started process started ----

    private const string Launcher = @"C:\Program Files\Fake\X.Elevated.exe", Behind = @"C:\Program Files\Fake\X.Elevated.Helper.exe";

    [Fact]
    public async Task TheHelperTheStartedLauncherStartedIsTheHelper()
    {
        InProcessStarter starter = new(Ops([])) { StartedProcessId = 4242 };
        FakePeers peers = new(client: new ElevatedPeer(string.Empty, Behind), clientPid: 999, started: (999, 4242));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync(Launcher, "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: peers, canApproveItself: () => true,
            administratorProtection: () => false);
        Assert.True(o.Result.Done);
    }

    [Theory]
    // the helper's own file, started by something else (a program of the person's that injects into it)
    [InlineData(Behind, 999, 999, 4243)]
    [InlineData(Behind, 999, 998, 4242)]      // the launcher started another process than the one that connected
    [InlineData(Launcher, 999, 999, 4242)]    // a second copy of the launcher's file
    [InlineData(@"C:\Temp\X.Elevated.Helper.exe", 999, 999, 4242)]
    [InlineData(@"C:\Program Files\Fake\Other.exe", 999, 999, 4242)]
    [InlineData(Behind, 4242, 999, 4242)]     // the started process itself, with a file that is not the one that was started
    [InlineData(null, 999, 999, 4242)]        // Windows will not describe it
    public async Task AnyOtherProcessIsRefusedWhenALauncherWasStarted(string? file, int connected, int child, int parent)
    {
        ImpostorStarter starter = new(answerAfterRequest: true) { StartedProcessId = 4242 };
        FakePeers peers = new(client: file is null ? null : new ElevatedPeer(string.Empty, file),
            clientPid: connected, started: (child, parent));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync(Launcher, "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: peers, canApproveItself: () => true,
            administratorProtection: () => false);
        Assert.Equal(ElevatedLauncher.NotTheHelper, o.Result.Reason);
        Assert.Null(await starter.Heard!);
    }

    [Theory]
    [InlineData(Behind)]
    [InlineData(Launcher)]
    [InlineData(null)]
    public async Task WithoutTheStartedProcesssIdNobodyIsSentARequestWhateverItsFileIs(string? file)
    {
        // either file can be started without administrator rights and have code written into it, so a file alone says nothing
        ImpostorStarter starter = new(answerAfterRequest: true, giveUpMs: 1000) { StartedProcessId = null };
        FakePeers peers = new(client: file is null ? null : new ElevatedPeer(string.Empty, file), clientPid: 999, started: (999, 999));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync(Launcher, "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: peers, canApproveItself: () => true,
            administratorProtection: () => false);
        Assert.Equal(ElevatedLauncher.DidNotStart, o.Result.Reason);
        Assert.False(o.Declined);
        // the pipe may be gone before it could connect
        try
        {
            Assert.Null(await starter.Heard!);
        }
        catch (Exception e) when (e is TimeoutException or IOException or OperationCanceledException) { }
    }

    [Fact]
    public async Task AClientWindowsGivesNoIdForIsRefused()
    {
        ImpostorStarter starter = new(answerAfterRequest: true);
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync(Launcher, "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: new FakePeers(client: new ElevatedPeer(string.Empty, Launcher)),
            canApproveItself: () => true, administratorProtection: () => false);
        Assert.Equal(ElevatedLauncher.NotTheHelper, o.Result.Reason);
        Assert.Null(await starter.Heard!);
    }

    [Fact]
    public void TheLauncherAndTheAppLookForTheSameFileBehindIt()
    {
        Assert.Equal(Behind, ElevatedLauncher.BehindLauncher(Launcher));
        Assert.Contains("helperSuffix = \".Helper.exe\"",
            File.ReadAllText(Path.Join(RepoRoot.Library, "src", "Sgc.Launcher", "main.go")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheProcessThatWasStartedIsRefusedWhenWindowsDescribesItAsAnotherProgram()
    {
        ImpostorStarter starter = new(answerAfterRequest: true);
        starter.StartedProcessId = 4242;
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null,
            peers: new FakePeers(client: new ElevatedPeer(string.Empty, @"C:\Temp\other.exe"), clientPid: 4242),
            canApproveItself: () => true, administratorProtection: () => false);
        Assert.Equal(ElevatedLauncher.NotTheHelper, o.Result.Reason);
        Assert.Null(await starter.Heard!);
    }

    [Fact]
    public async Task AStandardAccountIsToldToUseAnAdministratorAndNoPromptIsShown()
    {
        InProcessStarter starter = new(Ops([]));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: HelperPeers, canApproveItself: () => false);
        Assert.Equal(ElevatedLauncher.NeedsAdministrator, o.Result.Reason);
        Assert.True(o.Result.Undone);
        Assert.False(o.Declined);
        Assert.Null(starter.ExePath);   // Windows' prompt for another account's password was never started
    }

    [Fact]
    public async Task UnderAdministratorProtectionThePersonIsToldPlainlyAndNoPromptIsShown()
    {
        // Seen in the VM on build 26300.9974, the approved helper ran as ADMIN_<name> and the app said "did not finish ... Try again"
        InProcessStarter starter = new(Ops([]));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: HelperPeers,
            canApproveItself: () => true, administratorProtection: () => true);
        Assert.Equal(ElevatedLauncher.AdministratorProtection, o.Result.Reason);
        Assert.True(o.Result.Undone);
        Assert.False(o.Declined);
        Assert.Null(starter.ExePath);   // Windows' password prompt was never started
    }

    [Fact]
    public async Task AFolderThatIsNotSafeAndAStandardAccountAreSaidBeforeAdministratorProtection()
    {
        // each of those has something the person can do; administrator protection has nothing to try in the app
        ElevatedOutcome folder = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, new InProcessStarter(Ops([])),
            _ => { }, CancellationToken.None, checkFolder: _ => "not safe", peers: HelperPeers,
            canApproveItself: () => true, administratorProtection: () => true);
        Assert.Equal(ElevatedLauncher.NotProtected, folder.Result.Reason);
        ElevatedOutcome standard = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, new InProcessStarter(Ops([])),
            _ => { }, CancellationToken.None, checkFolder: _ => null, peers: HelperPeers,
            canApproveItself: () => false, administratorProtection: () => true);
        Assert.Equal(ElevatedLauncher.NeedsAdministrator, standard.Result.Reason);
    }

    [Theory]
    [InlineData(null, false)]   // not set: Windows' classic prompt
    [InlineData(0, false)]
    [InlineData(1, false)]      // admin approval mode, the usual setting
    [InlineData(2, true)]       // admin approval mode with administrator protection
    [InlineData(3, false)]      // a value Windows does not define is not taken for it
    public void OnlyTheValueTwoIsAdministratorProtection(int? value, bool on)
    {
        Assert.Equal(on, WindowsElevation.AdministratorProtectionOn(value));
        _ = WindowsElevation.AdministratorProtectionOn();   // the real policy is readable without administrator rights
    }

    [Theory]
    // a default token that is not elevated: a standard account (or an administrator with the prompt off, which is elevated already)
    [InlineData(1, false, false)]
    [InlineData(1, true, true)]
    [InlineData(2, true, true)]     // a full token: an elevated administrator
    [InlineData(3, false, true)]    // the limited half of an administrator's pair: Windows asks yes or no
    public void OnlyAnUnsplitTokenThatIsNotElevatedIsAStandardAccount(int type, bool elevated, bool canApprove)
    {
        Assert.Equal(canApprove, WindowsElevation.CanApproveItself(new ProcessToken(type, elevated)));
        Assert.Equal(canApprove, new ProcessToken(type, elevated).CanApproveItself);
    }

    [Fact]
    public void WhenWindowsWillNotSayTheAccountIsGivenTheBenefitOfTheDoubt()
    {
        Assert.True(WindowsElevation.CanApproveItself(null));
        _ = WindowsElevation.CanApproveItself();   // the real token is readable
    }

    [Fact]
    public async Task TheChecksAndTheStartAreOffTheCallersThread()
    {
        // The caller of a button's run is the window's thread: reading permissions through every file of the install must not freeze it.
        using ManualResetEventSlim gate = new();
        InProcessStarter starter = new(Ops([]));
        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        Task<ElevatedOutcome> run = ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: folder =>
        {
            gate.Wait(TimeSpan.FromSeconds(8));
            return "the folder can be changed by Users";
        }, canApproveItself: () => true, administratorProtection: () => false);
        TimeSpan toReturn = took.Elapsed;
        gate.Set();
        Assert.Equal(ElevatedLauncher.NotProtected, (await run).Result.Reason);
        Assert.True(toReturn < TimeSpan.FromSeconds(3), $"the call took {toReturn} to return: the check ran on the caller's thread");
    }

    [Fact]
    public async Task AHelperThatStopsAnsweringAfterItBeganIsNotSaidToHaveChangedNothing()
    {
        // the silence allowed is long enough for a loaded build machine to connect and say its first words (400 ms was not);
        // the helper then stays silent for longer than that
        BeginsThenSilentStarter starter = new();
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: HelperPeers, silentWithin: TimeSpan.FromSeconds(3),
            canApproveItself: () => true, administratorProtection: () => false);
        Assert.Equal(ElevatedLauncher.LostTouch, o.Result.Reason);
        Assert.False(o.Result.Undone);   // after a step has begun nobody can say it was all put back
        Assert.DoesNotContain("nothing was changed", o.Result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class BeginsThenSilentStarter : IHelperStarter
    {
        public int? StartedProcessId => Started;

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            _ = Task.Run(async () =>
            {
                await using System.IO.Pipes.NamedPipeClientStream client = ElevatedPipe.CreateClient(pipeName);
                await client.ConnectAsync(cancel);
                _ = await ElevatedPipe.ReadLineAsync(client, cancel);
                await ElevatedPipe.WriteLineAsync(client,
                    ElevatedMessage.ToLine(new ElevatedProgress(1, 2, "Doing the first thing")), cancel);
                await Task.Delay(TimeSpan.FromSeconds(20), CancellationToken.None);
            }, CancellationToken.None);
            return Task.FromResult(true);
        }
    }

    [Fact]
    public void EveryLauncherSentenceIsPlainHasANextStepAndFitsTheMessageRules()
    {
        string[] sentences = [ElevatedLauncher.NotProtected, ElevatedLauncher.NotProtectedButInstalled, ElevatedLauncher.NeedsAdministrator,
            ElevatedLauncher.AdministratorProtection, ElevatedLauncher.UnsupportedAccount, ElevatedLauncher.RefusedAfterApproval,
            ElevatedLauncher.ApprovedByAnother, ElevatedLauncher.DidNotStart, ElevatedLauncher.CouldNotStart,
            ElevatedLauncher.NotTheHelper, ElevatedLauncher.LostTouch,
            ElevatedRunner.PutBack, ElevatedRunner.PutBackButRepairs, ElevatedRunner.NotAllPutBack, ElevatedRunner.Stopped,
            ElevatedRunner.StoppedButRepairs, ElevatedRunner.StoppedInChecks, ElevatedRunner.StoppedNotAllPutBack,
            ElevatedRunner.CouldNotGoAhead, ElevatedRunner.CouldNotFinish, ElevatedRunner.NotUnderstood, ElevatedRunner.DidNotClose];
        foreach (string s in sentences)
        {
            // one plain sentence the app would accept: short, no control characters, no path
            Assert.True(ElevatedMessage.IsSentence(s), s);
            Assert.DoesNotContain("service", s, StringComparison.OrdinalIgnoreCase);   // never "start the Windows service"
            Assert.DoesNotContain("pipe", s, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("helper", s, StringComparison.OrdinalIgnoreCase);    // the person has never heard of one
            Assert.DoesNotContain("protected", s, StringComparison.OrdinalIgnoreCase); // nor of a protected folder
        }
        Assert.Contains("installed with its installer", ElevatedLauncher.NotProtected, StringComparison.Ordinal);
        Assert.Contains("open that copy instead", ElevatedLauncher.NotProtectedButInstalled, StringComparison.Ordinal);
        Assert.Contains("Sign in to an administrator account", ElevatedLauncher.NeedsAdministrator, StringComparison.Ordinal);
        // the name Windows Security gives it, read as a setting, to look up
        Assert.Contains("Windows' Administrator protection setting", ElevatedLauncher.AdministratorProtection, StringComparison.Ordinal);
        // only this change is refused: sharing that runs is not stopped
        Assert.Contains("keeps running", ElevatedLauncher.AdministratorProtection, StringComparison.Ordinal);
        Assert.Contains("Nothing was changed", ElevatedLauncher.AdministratorProtection, StringComparison.Ordinal);
        // no advice to weaken the PC, nothing that cannot work, and no promise of support not decided
        foreach (string never in new[] { "turn", "switch", "off", "disable", "try again", "account", "yet" })
        {
            // a no-break space (#202) is read as a space
            Assert.DoesNotContain(never, ElevatedLauncher.AdministratorProtection.Replace('\u00A0', ' '),
                StringComparison.OrdinalIgnoreCase);
        }
        // the window offers only Close: the line names the button
        foreach (string s in new[] { ElevatedLauncher.CouldNotStart, ElevatedLauncher.NotTheHelper, ElevatedLauncher.DidNotStart,
            ElevatedRunner.PutBack, ElevatedRunner.PutBackButRepairs, ElevatedRunner.CouldNotGoAhead, ElevatedRunner.NotAllPutBack,
            ElevatedRunner.StoppedNotAllPutBack })
        {
            Assert.True(s.EndsWith(" " + ElevatedProgressModel.TryAgainLine, StringComparison.Ordinal)
                || s.Contains(ElevatedProgressModel.TryAgain + "; ", StringComparison.Ordinal), s);
        }
        // a line shown in the window never ends on "again." alone:
        // "try again." at the end of a sentence is held together by a no-break space (#202)
        string[] shown = [ElevatedRunner.NotUnderstood, ElevatedRunner.CouldNotGoAhead, ElevatedRunner.PutBack,
            ElevatedRunner.PutBackButRepairs, ElevatedRunner.NotAllPutBack, ElevatedRunner.Stopped, ElevatedRunner.StoppedButRepairs,
            ElevatedRunner.StoppedInChecks, ElevatedRunner.StoppedNotAllPutBack, ElevatedRunner.CouldNotFinish,
            ElevatedRunner.DidNotClose,
            ElevatedLauncher.NeedsAdministrator, ElevatedLauncher.AdministratorProtection, ElevatedLauncher.NotProtected,
            ElevatedLauncher.NotProtectedButInstalled, ElevatedLauncher.UnsupportedAccount,
            ElevatedLauncher.RefusedAfterApproval, ElevatedLauncher.ApprovedByAnother, ElevatedLauncher.DidNotStart,
            ElevatedLauncher.CouldNotStart, ElevatedLauncher.NotTheHelper, ElevatedLauncher.LostTouch,
            ElevatedProgressModel.NotTheHelperLine,
            .. Enum.GetValues<ElevatedWhy>()
                .Where(w => w != ElevatedWhy.None)
                .SelectMany(w => new[] { ElevatedReasons.Say(w), ElevatedReasons.OnShow(w) })];
        foreach (string s in shown)
        {
            Assert.False(s.EndsWith(" try again.", StringComparison.Ordinal), s);
            Assert.False(s.EndsWith(" check it.", StringComparison.Ordinal), s);
        }
        // the same account would be refused the same way
        Assert.DoesNotContain("again", ElevatedLauncher.RefusedAfterApproval, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sign in to a local or Microsoft account", ElevatedLauncher.UnsupportedAccount, StringComparison.Ordinal);
        // no promise of support not decided
        Assert.DoesNotContain("yet", ElevatedLauncher.UnsupportedAccount, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Run it again", ElevatedRunner.CouldNotFinish, StringComparison.Ordinal);   // it named no button
        Assert.Contains("same button", ElevatedRunner.CouldNotFinish, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSentencesNameTheSupportReportInAbout()
    {
        // Each app's tests (Puddle Jumper's PjAboutSupportReportTests) check its About window
        // has the button these messages point to.
        Assert.Contains("log file from About", ElevatedRunner.NotAllPutBack, StringComparison.Ordinal);
        Assert.Contains("log file from About", ElevatedRunner.StoppedNotAllPutBack, StringComparison.Ordinal);
        Assert.Contains("log file from About", ElevatedRunner.CouldNotGoAhead, StringComparison.Ordinal);
        Assert.Equal("if it happens again, save a log file from About.", ElevatedRunner.TroubleshootingAdvice);
    }

    [Fact]
    public async Task AHelperThatGoesSilentIsGivenUpOnWithAPlainSentence()
    {
        SilentStarter starter = new();
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, canApproveItself: () => true, administratorProtection: () => false,
            peers: HelperPeers, silentWithin: TimeSpan.FromSeconds(3));
        Assert.False(o.Result.Done);
        Assert.Equal(ElevatedLauncher.DidNotStart, o.Result.Reason);
    }

    /// <summary>Connects, takes the request, and says nothing more until the test is over.</summary>
    private sealed class SilentStarter : IHelperStarter
    {
        public int? StartedProcessId => Started;

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            _ = Task.Run(async () =>
            {
                await using System.IO.Pipes.NamedPipeClientStream client = ElevatedPipe.CreateClient(pipeName);
                await client.ConnectAsync(cancel);
                _ = await ElevatedPipe.ReadLineAsync(client, cancel);
                await Task.Delay(TimeSpan.FromSeconds(20), CancellationToken.None);
            }, CancellationToken.None);
            return Task.FromResult(true);
        }
    }

    /// <summary>Stands in for a helper Windows cannot start.</summary>
    private sealed class CannotStartStarter(int error) : IHelperStarter
    {
        public int Asked { get; private set; }

        public int? StartedProcessId => null;

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            Asked++;
            throw new System.ComponentModel.Win32Exception(error);
        }
    }

    [Theory]
    [InlineData(5)]      // it cannot be opened
    [InlineData(1260)]   // this PC's settings do not let it start
    public async Task AHelperWindowsCannotStartIsSaidInASentence(int error)
    {
        ElevatedOutcome outcome = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "count", new Dictionary<string, JsonElement>(),
            new CannotStartStarter(error), _ => { }, CancellationToken.None,
            _ => null, canApproveItself: () => true, administratorProtection: () => false);
        Assert.False(outcome.Declined);
        // Windows may have asked nobody: nothing is said of a permission
        Assert.Equal(ElevatedLauncher.CouldNotStart, outcome.Result!.Reason);
        Assert.True(outcome.Result.Undone);
    }

    [Theory]
    [InlineData(2, false)]   // the file is not there
    [InlineData(3, false)]   // nor its folder
    [InlineData(2, true)]    // Windows missed something else: the file is there
    public async Task AHelperThatIsGoneWhenWindowsStartsItIsAFileThatIsMissing(int error, bool there)
    {
        using TestFolder folder = new();
        string exe = error == 3 ? folder.Combine(@"gone\helper.exe") : there ? folder.MakeFile("helper.exe") : folder.Combine("helper.exe");
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, "https://example.test/releases");
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync(exe, "count", NoArgs, new CannotStartStarter(error),
            _ => { }, CancellationToken.None,
            _ => null, canApproveItself: () => true, administratorProtection: () => false, installAgain: download);
        if (there)
        {
            Assert.Equal((ElevatedLauncher.CouldNotStart, ElevatedWhy.None, null), (o.Result.Reason, o.Result.Why, o.Fix));
            return;
        }
        Assert.Equal((ElevatedWhy.ProgramNotAsBuilt, ElevatedLauncher.FileGone, true), (o.Result.Why, o.Result.Reason, o.Result.Undone));
        Assert.Same(download, o.Fix);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHelperThatIsNotInItsFolderIsNotCalledAFolderThatIsNotSafe(bool button)
    {
        // an installed copy whose helper an antivirus took:
        // "a folder such as Downloads" is untrue of it, and so is the way out that sentence gives
        using TestFolder folder = new();
        ElevatedFix? download = button ? new(ElevatedFixKind.GetInstaller, "https://example.test/releases") : null;
        CannotStartStarter starter = new(2);
        // the real check of the folder
        ElevatedOutcome o = await ElevatedLauncher.RunAsync(folder.Combine("helper.exe"), "count", NoArgs, starter, _ => { },
            CancellationToken.None, installAgain: download);
        Assert.Equal((ElevatedWhy.ProgramNotAsBuilt, ElevatedLauncher.FileGone, true, false),
            (o.Result.Why, o.Result.Reason, o.Result.Undone, o.Declined));
        Assert.Same(download, o.Fix);
        Assert.Equal(0, starter.Asked);
        Assert.Equal("A file Sample App needs is missing, so nothing was changed. An antivirus may have removed it. Open the download page "
            + "and install Sample App again. If it goes again, allow it in your antivirus.", o.Result.Reason);
        ElevatedProgressModel shown = new();
        shown.End(o.Result);
        Assert.Equal((ElevatedReasons.OnShow(ElevatedWhy.ProgramNotAsBuilt), ElevatedLauncher.FileGone), (shown.OnShow, shown.Detail));
        // a stray copy with no helper, beside an installed one: opening the installed copy is what helps, as for any other stray copy
        ElevatedFix installed = new(ElevatedFixKind.OpenInstalledCopy, @"C:\Program Files\App\App.exe");
        ElevatedOutcome stray = await ElevatedLauncher.RunAsync(folder.Combine("helper.exe"), "count", NoArgs, starter, _ => { },
            CancellationToken.None, findFix: _ => installed, installAgain: download);
        Assert.Equal((ElevatedLauncher.NotProtectedButInstalled, ElevatedWhy.None), (stray.Result.Reason, stray.Result.Why));
        Assert.Same(installed, stray.Fix);
        // one that is there is judged by its folder, as before
        ElevatedOutcome there = await ElevatedLauncher.RunAsync(folder.MakeFile("helper.exe"), "count", NoArgs, starter, _ => { },
            CancellationToken.None, installAgain: download);
        Assert.Equal((ElevatedLauncher.NotProtected, null), (there.Result.Reason, there.Fix));
    }

    [Fact]
    public async Task AFileTheHelperFindsHeldIsSaidAsThat()
    {
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs,
            new EndsAtOnceStarter(ElevatedHost.FilesInUse), _ => { }, CancellationToken.None, checkFolder: _ => null, peers: HelperPeers,
            canApproveItself: () => true, administratorProtection: () => false);
        Assert.Equal((ElevatedWhy.FileInUse, ElevatedReasons.Say(ElevatedWhy.FileInUse), true),
            (o.Result.Why, o.Result.Reason, o.Result.Undone));
        // 3 is the launcher's own
        int[] codes = [ElevatedHost.Worked, ElevatedHost.Failed, ElevatedHost.Refused, 3,
            ElevatedHost.AnotherAccount, ElevatedHost.FilesInUse];
        Assert.Equal(codes, codes.Distinct());
    }

    [Fact]
    public async Task AFileThatIsHeldIsSaidAsThatBeforeWindowsAsksAnything()
    {
        CannotStartStarter starter = new(5);
        List<string> looked = [];
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, "https://example.test/releases");
        Task<ElevatedOutcome> Run(bool approves) => ElevatedLauncher.RunWithChecksAsync("helper.exe", "count", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null,
            canApproveItself: () => approves, administratorProtection: () => false, installAgain: download, inUse: p =>
            {
                looked.Add(p);
                return true;
            });
        ElevatedOutcome o = await Run(approves: true);
        Assert.Equal((ElevatedWhy.FileInUse, ElevatedReasons.Say(ElevatedWhy.FileInUse), true, false),
            (o.Result.Why, o.Result.Reason, o.Result.Undone, o.Declined));
        Assert.Null(o.Fix);
        Assert.Equal((0, "helper.exe"), (starter.Asked, Assert.Single(looked)));
        Assert.Equal(ElevatedLauncher.NeedsAdministrator, (await Run(approves: false)).Result.Reason);
        Assert.Single(looked);
    }

    [Fact]
    public void AnAppCannotReplaceTheChecks()
    {
        MethodInfo run = Assert.Single(typeof(ElevatedLauncher).GetMethods(), m => m.Name == nameof(ElevatedLauncher.RunAsync));
        Assert.Equal(["helperExe", "operation", "args", "starter", "progress", "cancel", "findFix", "installAgain"],
            run.GetParameters().Select(p => p.Name));
        string code = File.ReadAllText(Path.Join(RepoRoot.Library, "src", "Sgc.Core", "ElevatedLauncher.cs"));
        Assert.Contains("cancel, AdminOnly.CheckInstall,", code, StringComparison.Ordinal);
        Assert.Contains("inUse: AdminOnly.AnyInUse);", code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALauncherWhoseHelperIsGoneSaysAFileIsMissing(bool helperThere)
    {
        // an antivirus that took X.Helper.exe and left X.exe:
        // the check before the prompt passes, and pressing again would end the same way each time
        using TestFolder folder = new();
        string launcher = folder.MakeFile("X.exe");
        if (helperThere) { folder.MakeFile("X.Helper.exe"); }
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, "https://example.test/releases");
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync(launcher, "fake-op", NoArgs, new EndsAtOnceStarter(3), _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: HelperPeers,
            canApproveItself: () => true, administratorProtection: () => false, installAgain: download);
        Assert.Equal(helperThere
            ? (ElevatedLauncher.DidNotStart, ElevatedWhy.None, null)
            : (ElevatedLauncher.FileGone, ElevatedWhy.ProgramNotAsBuilt, download), (o.Result.Reason, o.Result.Why, o.Fix));
    }

    [Fact]
    public async Task ARunGivenUpDuringTheChecksNeverAsksWindows()
    {
        using CancellationTokenSource cancel = new();
        CannotStartStarter starter = new(2);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ElevatedLauncher.RunWithChecksAsync("helper.exe", "count",
            new Dictionary<string, JsonElement>(), starter, _ => { }, cancel.Token,
            _ =>
            {
                cancel.Cancel();
                return null;
            }, canApproveItself: () => true, administratorProtection: () => false));
        Assert.Equal(0, starter.Asked);
    }

    /// <summary>Stands in for a helper Windows approved that ends before it connects, with this exit code.</summary>
    private sealed class EndsAtOnceStarter(int code) : IHelperStarter
    {
        private readonly TaskCompletionSource<int> _exited = new();

        public int? StartedProcessId => Started;

        public Task<int>? Exited => _exited.Task;

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            _exited.SetResult(code);
            return Task.FromResult(true);
        }
    }

    [Theory]
    [InlineData(ElevatedHost.Refused, ElevatedLauncher.RefusedAfterApproval)]
    [InlineData(ElevatedHost.AnotherAccount, ElevatedLauncher.ApprovedByAnother)]
    [InlineData(3, ElevatedLauncher.DidNotStart)]          // the launcher could not start the helper (src/Sgc.Launcher, cannotStart)
    [InlineData(ElevatedHost.Worked, ElevatedLauncher.DidNotStart)]
    [InlineData(-1, ElevatedLauncher.DidNotStart)]         // the code could not be read
    public async Task AHelperThatEndsBeforeItConnectsIsSaidAtOnceAndTruly(int code, string sentence)
    {
        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, new EndsAtOnceStarter(code),
            _ => { }, CancellationToken.None, checkFolder: _ => null, peers: HelperPeers,
            canApproveItself: () => true, administratorProtection: () => false);
        Assert.Equal(sentence, o.Result.Reason);
        Assert.True(o.Result.Undone);   // no request was sent
        Assert.False(o.Declined);
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(10),
            $"took {took.Elapsed}: the launcher waited for a connection that could not come");
    }

    [Fact]
    public async Task AHelperThatConnectsIsNotTakenForOneThatEndedEvenIfItEndsLater()
    {
        // the in-process helper connects and answers; its exit is only known after
        TaskCompletionSource<int> ends = new();
        InProcessStarterWithExit starter = new(Ops([]), ends.Task);
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: HelperPeers, canApproveItself: () => true,
            administratorProtection: () => false);
        ends.SetResult(ElevatedHost.Worked);
        Assert.True(o.Result.Done);
    }

    private sealed class InProcessStarterWithExit(IReadOnlyDictionary<string, IElevatedOperation> operations,
        Task<int> exited) : IHelperStarter
    {
        public int? StartedProcessId => Started;

        public Task<int>? Exited => exited;

        public Task<bool> StartAsync(string exePath, string pipeName, string operation, CancellationToken cancel)
        {
            _ = Task.Run(() => ElevatedHost.RunAsync(pipeName, operations, operation, new AnyPeerRule(), cancel), cancel);
            return Task.FromResult(true);
        }
    }

    [Theory]
    [InlineData("S-1-12-1-1234567890-1234567890-1234567890-1234567890")]   // a work or school account through Microsoft Entra
    [InlineData("S-1-5-18")]
    [InlineData(null)]
    public async Task AnAccountTheHelperWouldRefuseIsToldSoAndNoPromptIsShown(string? sid)
    {
        InProcessStarter starter = new(Ops([]));
        ElevatedOutcome o = await ElevatedLauncher.RunWithChecksAsync("helper.exe", "fake-op", NoArgs, starter, _ => { },
            CancellationToken.None, checkFolder: _ => null, peers: HelperPeers,
            canApproveItself: () => true, administratorProtection: () => false, userSid: () => sid);
        Assert.Equal(ElevatedLauncher.UnsupportedAccount, o.Result.Reason);
        Assert.True(o.Result.Undone);
        Assert.Null(starter.ExePath);   // Windows' prompt was never started
    }

    [Theory]
    [InlineData("S-1-5-21-1-2-3-1001", true)]
    [InlineData("S-1-5-21-1234567890-1234567890-1234567890-1001", true)]
    [InlineData("S-1-5-21-1-2-3", false)]
    [InlineData("S-1-5-21-1-2-3-4-5", false)]
    [InlineData("S-1-5-21-12345678901-2-3-4", false)]
    [InlineData("S-1-12-1-1-2-3-4", false)]
    [InlineData("S-1-5-21-1-2-3-1001\n", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TheAppAsksItsAccountTheHelpersOwnQuestion(string? sid, bool shape)
    {
        Assert.Equal(shape, AppPeerRule.HasUserSidShape(sid));
        // the helper's rule is that shape and an account Windows knows
        Assert.Equal(shape, AppPeerRule.IsRealUser(sid, _ => true, TimeSpan.FromSeconds(5)));
        Assert.True(AppPeerRule.HasUserSidShape(System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value),
            "the account the tests run as");
    }

    [Fact]
    public async Task TheRealStarterSeesTheStartedProcessEndWithItsCode()
    {
        // a harmless program started without the shell stands in for the one Windows' prompt starts
        System.Diagnostics.Process started = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(Path.Join(Environment.SystemDirectory, "cmd.exe"), "/d /c exit 2")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
        using RunAsHelperStarter starter = new();
        starter.Hold(started);
        Assert.NotNull(starter.Exited);
        Assert.Equal(2, await starter.Exited!.WaitAsync(TimeSpan.FromSeconds(30)));
        starter.Hold(null);
        Assert.Null(starter.Exited);   // let go of with the handle
    }

    [Fact]
    public async Task LettingGoWaitsForTheExitBeingReadBeforeTheHandleIsClosed()
    {
        // The exit is being read on the pool thread when the app lets go: the handle must stay open until that read is over (closing a
        // handle a wait or a read still uses is undefined), and only then be closed.
        using ManualResetEventSlim reading = new(false), release = new(false);
        System.Diagnostics.Process started = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(Path.Join(Environment.SystemDirectory, "cmd.exe"), "/d /c exit 3")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
        RunAsHelperStarter starter = new() { WhileReadingExit = () =>
        {
            reading.Set();
            release.Wait(TimeSpan.FromSeconds(30));
        } };
        starter.Hold(started);
        Task<int> exited = starter.Exited!;
        Assert.True(reading.Wait(TimeSpan.FromSeconds(30)), "the exit was not read");
        Task lettingGo = Task.Run(starter.Dispose);
        // not let go of while the exit is still being read
        _ = await Assert.ThrowsAsync<TimeoutException>(() => lettingGo.WaitAsync(TimeSpan.FromMilliseconds(300)));
        Assert.NotNull(starter.Held);
        release.Set();
        await lettingGo.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(3, await exited.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Null(starter.Held);
        Assert.Null(starter.Exited);
    }

    [Fact]
    public void LettingGoOfAProcessStillRunningStopsTheWaitAndLeavesTheProcessAlone()
    {
        System.Diagnostics.Process started = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(Path.Join(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
        int id = started.Id;
        try
        {
            RunAsHelperStarter starter = new();
            starter.Hold(started);
            Task<int> exited = starter.Exited!;
            starter.Dispose();
            Assert.False(exited.IsCompleted);
            Assert.False(System.Diagnostics.Process.GetProcessById(id).HasExited);
        }
        finally
        {
            using System.Diagnostics.Process again = System.Diagnostics.Process.GetProcessById(id);
            again.Kill();
            again.WaitForExit(10_000);
        }
    }

    [Fact]
    public void AStartedProcessWhoseIdIsZeroIsNotAnIdAtAll()
    {
        // A process Windows gives no usable handle or id for must count as "Windows gave
        // no id" (the request is then refused), not as an id.
        System.Diagnostics.Process idle = System.Diagnostics.Process.GetProcessById(0);
        Assert.Equal(0, idle.Id);
        using RunAsHelperStarter starter = new();
        starter.Hold(idle);
        Assert.Null(starter.StartedProcessId);
        Assert.Null(starter.Held);
        starter.Hold(null);
        Assert.Null(starter.StartedProcessId);
        System.Diagnostics.Process me = System.Diagnostics.Process.GetCurrentProcess();
        int myId = me.Id;
        starter.Hold(me);
        Assert.Equal(myId, starter.StartedProcessId);
    }

    [Fact]
    public void TheStartedProcessIsHeldOnlyWithTheRightsTheChecksNeed()
    {
        // A harmless program started without the shell stands in for the one Windows' prompt starts:
        // the handle .NET has to it carries every right.
        System.Diagnostics.Process started = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(Path.Join(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
        int id = started.Id;
        try
        {
            Assert.Equal(0x1FFFFFu, GrantedAccess(started.SafeHandle));   // what the app held before the launcher protected it
            using RunAsHelperStarter starter = new();   // disposed again at the end, which must be harmless
            starter.Hold(started);
            Assert.Equal(id, starter.StartedProcessId);
            Assert.NotNull(starter.Held);
            Assert.Equal(0x101000u, GrantedAccess(starter.Held!));   // query-limited information and synchronise, nothing else
            Assert.False(TerminateProcess(starter.Held!, 1));
            Assert.Equal(5, Marshal.GetLastPInvokeError());   // access denied: a copy of this handle cannot end it
            Assert.False(System.Diagnostics.Process.GetProcessById(id).HasExited);
            starter.Dispose();
            Assert.Null(starter.Held);
        }
        finally
        {
            using System.Diagnostics.Process again = System.Diagnostics.Process.GetProcessById(id);
            again.Kill();
            again.WaitForExit(10_000);
        }
    }

    private static uint GrantedAccess(SafeHandle handle)
    {
        // OBJECT_BASIC_INFORMATION: attributes, granted access, then counts the test does not need.
        uint[] info = new uint[14];
        Assert.Equal(0, NtQueryObject(handle, 0, info, (uint)(info.Length * sizeof(uint)), IntPtr.Zero));
        return info[1];
    }

    [DllImport("ntdll.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int NtQueryObject(SafeHandle handle, int infoClass, [Out] uint[] info, uint length, IntPtr returned);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(SafeHandle process, uint exitCode);

    [Fact]
    public void TheHelperIsStartedInItsOwnFolderNotWhereverTheAppIs()
    {
        // The real starter needs Windows' prompt, so what is checked here is the start information it builds.
        string pipe = ElevatedPipe.NewName();
        System.Diagnostics.ProcessStartInfo start = RunAsHelperStarter.StartInfo(@"C:\Program Files\Fake\helper.exe",
            pipe, "snowflake-setup");
        Assert.Equal("runas", start.Verb);
        Assert.True(start.UseShellExecute);
        Assert.Equal(@"C:\Program Files\Fake\helper.exe", start.FileName);
        Assert.Equal(@"C:\Program Files\Fake", start.WorkingDirectory);
        Assert.Equal(["--pipe", pipe, "--op", "snowflake-setup"], start.ArgumentList);
        Assert.Equal(System.Diagnostics.ProcessWindowStyle.Hidden, start.WindowStyle);
        // never found through the current folder or PATH
        Assert.Throws<ArgumentException>(() => RunAsHelperStarter.StartInfo("helper.exe", pipe, "snowflake-setup"));
    }

    [Fact]
    public void ALogFreeRunAddsExactlyTheTwoWordsThatTurnTheHelpersSupportLogOff()
    {
        string pipe = ElevatedPipe.NewName();
        System.Diagnostics.ProcessStartInfo start = RunAsHelperStarter.StartInfo(@"C:\Program Files\Fake\helper.exe", pipe,
            "snowflake-remove", keepSupportLog: false);
        Assert.Equal(["--pipe", pipe, "--op", "snowflake-remove", "--support-log", "off"], start.ArgumentList);
        // and the helper takes what the app sends
        Assert.True(ElevatedHost.TryParseArgs([.. start.ArgumentList], out _, out _, out bool keep));
        Assert.False(keep);
        Assert.Equal(4,
            RunAsHelperStarter.StartInfo(@"C:\Program Files\Fake\helper.exe", pipe, "snowflake-remove",
                keepSupportLog: true).ArgumentList.Count);
    }
}
