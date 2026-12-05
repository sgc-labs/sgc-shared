// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;

namespace Sgc.Core.Tests;

/// <summary>Who is at the other end of the elevated helper's pipe, and what the helper requires of them (docs/elevated-helper.md).</summary>
public sealed class ElevatedPeersTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(45);   // a wait that succeeds returns at once; this is only how long a loaded build machine may take before it counts as stuck
    private const string AppFolder = @"C:\Program Files\Fake";

    private static string Me => WindowsIdentity.GetCurrent().User!.Value;

    private static AppPeerRule Rule(ElevatedPeer? server, string? user = null) => new(AppFolder, "PuddleJumper.App.exe", user ?? Me, new FakePeers(server: server));

    private static async Task<(NamedPipeServerStream Server, NamedPipeClientStream Client)> ConnectedPair()
    {
        string name = ElevatedPipe.NewName();
        NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        NamedPipeClientStream client = ElevatedPipe.CreateClient(name);
        using CancellationTokenSource limit = new(Wait);
        Task accept = server.WaitForConnectionAsync(limit.Token);
        await client.ConnectAsync(limit.Token);
        await accept;
        return (server, client);
    }

    [Fact]
    public async Task WindowsSaysWhichProgramMadeThePipeAndWhichProgramConnectedToIt()
    {
        (NamedPipeServerStream server, NamedPipeClientStream client) = await ConnectedPair();
        await using (server)
        await using (client)
        {
            string self = Environment.ProcessPath!;
            WindowsPipePeers peers = new();
            ElevatedPeer? madeIt = peers.ServerOf(client);
            Assert.NotNull(madeIt);
            Assert.Equal(self, madeIt.ImagePath, ignoreCase: true);
            Assert.Equal(Me, madeIt.UserSid);   // the account from the process's own token
            ElevatedPeer? connected = peers.ClientOf(server);
            Assert.NotNull(connected);
            Assert.Equal(self, connected.ImagePath, ignoreCase: true);
        }
    }

    [Fact]
    public void WindowsSaysWhichProcessStartedAnother()
    {
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using Process child = Process.Start(start)!;
        try
        {
            WindowsPipePeers peers = new();
            Assert.True(peers.IsStartedBy(child.Id, Environment.ProcessId));
            Assert.False(peers.IsStartedBy(Environment.ProcessId, child.Id));
            Assert.False(peers.IsStartedBy(child.Id, child.Id));
            Assert.False(peers.IsStartedBy(child.Id, 0));   // no such process to look at
        }
        finally { child.Kill(); }
    }

    [Theory]
    [InlineData(4242, 100, 4242, 99, true)]
    [InlineData(4242, 100, 4242, 100, true)]    // the clock did not move between the two starts
    [InlineData(4242, 100, 4242, 101, false)]   // the parent's id was given to a younger process
    [InlineData(4243, 100, 4242, 99, false)]
    [InlineData(4242 + 0x1_0000_0000, 100, 4242, 99, false)]   // not the same once cut to 32 bits
    public void AChildNamesItsParentAndIsNotOlderThanIt(long namedParent, long began, int parent, long parentBegan, bool child)
    {
        Assert.Equal(child, WindowsPipePeers.IsChild(namedParent, began, parent, parentBegan));
    }

    [Fact]
    public async Task AServerCannotActAsTheHelperThatConnectedToIt()
    {
        // The helper connects anonymously, so the app that made the pipe cannot borrow its administrator rights by impersonating it.
        (NamedPipeServerStream server, NamedPipeClientStream client) = await ConnectedPair();
        await using (server)
        await using (client)
        {
            string? seen = null;
            try { server.RunAsClient(() => seen = WindowsIdentity.GetCurrent().User?.Value); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException) { seen = "refused"; }   // "Cannot open an anonymous level security token"
            Assert.NotNull(seen);
            Assert.NotEqual(Me, seen);   // anonymous (S-1-5-7) or refused outright, never the helper's account
        }
    }

    [Fact]
    public async Task AClientThatDoesNotConnectAnonymouslyCanBeImpersonatedWhichIsWhatTheAnonymousOneAvoids()
    {
        string name = ElevatedPipe.NewName();
        await using NamedPipeServerStream server = ElevatedPipe.CreateServer(name);
        await using NamedPipeClientStream client = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Impersonation);
        using CancellationTokenSource limit = new(Wait);
        Task accept = server.WaitForConnectionAsync(limit.Token);
        await client.ConnectAsync(limit.Token);
        await accept;
        string? seen = null;
        server.RunAsClient(() => seen = WindowsIdentity.GetCurrent().User?.Value);
        Assert.Equal(Me, seen);   // so the test above does show the difference
    }

    [Fact]
    public void ThePipeMadeByTheAppInTheHelpersFolderUnderTheHelpersAccountIsAccepted()
    {
        using NamedPipeClientStream any = ElevatedPipe.CreateClient(ElevatedPipe.NewName());
        Assert.Null(Rule(new ElevatedPeer(Me, AppFolder + @"\PuddleJumper.App.exe")).Problem(any));
        Assert.Null(Rule(new ElevatedPeer(Me.ToLowerInvariant(), AppFolder.ToUpperInvariant() + @"\PUDDLEJUMPER.APP.EXE")).Problem(any));   // case does not matter on Windows
    }

    [Theory]
    [InlineData("nobody")]                                 // Windows would not say
    [InlineData("other-account")]                          // made by another account
    [InlineData("other-folder")]                           // a program anywhere else
    [InlineData("sub-folder")]                             // a folder inside the install's is not the install's folder
    [InlineData("sibling-prefix")]                         // Fake2 is not Fake
    [InlineData("not-an-exe")]                             // a script or a library cannot be the app
    [InlineData("another-exe-in-the-folder")]              // any other program of the install (an updater, a second helper) is not the app
    [InlineData("no-folder")]
    public void APipeMadeByAnythingButTheAppIsRefused(string kind)
    {
        using NamedPipeClientStream any = ElevatedPipe.CreateClient(ElevatedPipe.NewName());
        ElevatedPeer? peer = kind switch
        {
            "nobody" => null,
            "other-account" => new ElevatedPeer("S-1-5-21-1111111111-2222222222-3333333333-1002", AppFolder + @"\PuddleJumper.App.exe"),
            "other-folder" => new ElevatedPeer(Me, @"C:\Temp\Others\PuddleJumper.App.exe"),
            "sub-folder" => new ElevatedPeer(Me, AppFolder + @"\sub\PuddleJumper.App.exe"),
            "sibling-prefix" => new ElevatedPeer(Me, @"C:\Program Files\Fake2\PuddleJumper.App.exe"),
            "another-exe-in-the-folder" => new ElevatedPeer(Me, AppFolder + @"\Update.exe"),
            "not-an-exe" => new ElevatedPeer(Me, AppFolder + @"\PuddleJumper.App.dll"),
            _ => new ElevatedPeer(Me, "PuddleJumper.App.exe"),
        };
        Assert.NotNull(Rule(peer).Problem(any));
    }

    [Fact]
    public void TheRuleNamesTheAccountARequestMayUse()
    {
        Assert.Equal(Me, Rule(null).UserSid);
    }

    [Fact]
    public void AnAccountLookupThatDoesNotAnswerInTimeCountsAsNotKnownInsteadOfHoldingTheHelper()
    {
        const string sid = "S-1-5-21-1111111111-2222222222-3333333333-1002";
        using ManualResetEventSlim neverAnswers = new();
        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(AppPeerRule.IsRealUser(sid, _ => { neverAnswers.Wait(TimeSpan.FromSeconds(20)); return true; }, TimeSpan.FromMilliseconds(300)));
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(10), $"the helper waited {took.Elapsed} for a lookup that was given 300 ms");
        neverAnswers.Set();
        Assert.True(AppPeerRule.IsRealUser(sid, _ => true, TimeSpan.FromSeconds(5)));
        Assert.False(AppPeerRule.IsRealUser(sid, _ => false, TimeSpan.FromSeconds(5)));
        Assert.False(AppPeerRule.IsRealUser(sid, _ => throw new InvalidOperationException("the domain would not say"), TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void OnlyARealPersonsAccountCountsAsOne()
    {
        if (Me.StartsWith("S-1-5-21-", StringComparison.Ordinal)) { Assert.True(AppPeerRule.IsRealUser(Me)); }   // (a container's account is not an S-1-5-21 one)
        foreach (string? bad in new[]
        {
            null, string.Empty, "S-1-5-18", "S-1-5-19", "S-1-5-20", "S-1-1-0", "S-1-5-32-544", "S-1-5-80-1111111111-2222222222-3333333333-4444444444-5555555555",   // system accounts, groups, a service's own identity
            "S-1-5-21-1-2-3", "S-1-5-21-1-2-3-4-5", Me + "\n", " " + Me, Me + "-1", "s-1-5-21-1-2-3-4",
            "S-1-5-21-1111111111-2222222222-3333333333-1002",   // well formed, but no account of this PC or its domain has it
        })
        {
            Assert.False(AppPeerRule.IsRealUser(bad), bad);
        }
    }
}

/// <summary>The helper reads who is at the other end of its pipe without switching on any privilege (sgc-labs/sgc-shared#29, docs/elevated-helper.md).</summary>
public sealed class ElevatedPeersSourceTests
{
    [Fact]
    public void TheHelperNeverSwitchesOnAPrivilegeToReadItsPeer()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot.Library, "src", "Sgc.Core", "ElevatedPeers.cs"));
        Assert.DoesNotContain("SeDebugPrivilege", source);
        Assert.DoesNotContain("AdjustTokenPrivileges", source);
        Assert.DoesNotContain("LookupPrivilegeValue", source);
        Assert.DoesNotContain("RtlAdjustPrivilege", source);
        Assert.DoesNotContain("NtAdjustPrivilegesToken", source);
        Assert.DoesNotContain("AdjustTokenPrivileges", source, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SeDebugPrivilege", source, StringComparison.OrdinalIgnoreCase);
    }
}
