// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Sgc.Core;
using Sgc.Core.Tests;

namespace Sgc.TestSupport;

/// <summary>
/// An app's update that a test walks through its steps, for the windows that show one: the real <see cref="AppUpdate"/> with everything
/// outside the PC and every program start replaced. The newest version is whatever <see cref="Newest"/> says and is vouched for, the
/// download waits for the test to end it, the file is one of zeros in a folder of its own, and the setup is never started. Use inside
/// <see cref="Sta.Run"/>.
/// </summary>
public sealed class UpdateStandIn : IDisposable
{
    private readonly ReleaseSource _source;
    private readonly long _size;
    private TestFolder? _folder;   // made with the first finished download
    private TaskCompletionSource<DownloadEnd>? _download;
    private TaskCompletionSource? _setup;
    private Action<long> _progress = _ => { };
    private TaskCompletionSource<Task?>? _opens;
    private bool _starts = true, _opening;

    /// <summary>An update that knows of nothing newer yet.</summary>
    /// <param name="source">The app's releases.</param>
    /// <param name="running">The version that is running.</param>
    /// <param name="newest">The newest version published.</param>
    /// <param name="size">The size of its setup, in bytes.</param>
    public UpdateStandIn(ReleaseSource source, string running, string newest, long size = 61_513_012)
    {
        Sta.UseDispatcherContext();
        _source = source;
        _size = size;
        Newest = newest;
        Update = new AppUpdate(source, V(running), new UpdateParts
        {
            Releases = async cancel =>
            {
                await Answering.WaitAsync(cancel);
                return Newest is { } text ? new([V(text)], Withdrawn ? [V(running)] : []) : null;
            },
            Proofs = new Vouching(this),
            Download = DownloadAsync,
            Start = path =>
            {
                Started.Add(path);
                _setup = new TaskCompletionSource();
                _opens = new TaskCompletionSource<Task?>(TaskCreationOptions.RunContinuationsAsynchronously);
                if (!_opening) { _opens.SetResult(_starts ? _setup.Task : null); }
                return _opens.Task;
            },
            Installed = () => Installed is { } text ? V(text) : null,
            CanInstall = () => CanInstall,
            InFront = () => InFront,
        });
    }

    /// <summary>
    /// An update that never finds anything and asks nobody, for a window whose test is about something else. Safe on any thread.
    /// </summary>
    /// <param name="source">The app's releases.</param>
    public static AppUpdate Nothing(ReleaseSource source) => new(source, null, new UpdateParts
    {
        Releases = _ => Task.FromResult<ReleaseList?>(null),
        Proofs = new NoProofs(),
        Download = (_, _, _) => throw new InvalidOperationException("Nothing is there to download."),
        Start = _ => throw new InvalidOperationException("Nothing is there to start."),
        Installed = () => null,
        CanInstall = () => false,
        InFront = () => false,
    });

    /// <summary>The update itself, for the window under test.</summary>
    public AppUpdate Update { get; }

    /// <summary>The version installed, when another account may have updated the app that runs; null when it is not known.</summary>
    public string? Installed { get; set; }

    /// <summary>The newest version published; null when it cannot be found out.</summary>
    public string? Newest { get; set; }

    /// <summary>Whether the version that runs was withdrawn.</summary>
    public bool Withdrawn { get; set; }

    /// <summary>What the answer to a check waits for: done unless a test holds it back, or lets it fail.</summary>
    public Task Answering { get; set; } = Task.CompletedTask;

    /// <summary>Whether releases are vouched for.</summary>
    public bool Vouched { get; set; } = true;

    /// <summary>Whether the app may install an update.</summary>
    public bool CanInstall { get; set; } = true;

    /// <summary>Whether the app's window is in front.</summary>
    public bool InFront { get; set; } = true;

    /// <summary>The setups that would have been started.</summary>
    public List<string> Started { get; } = [];

    /// <summary>How many downloads were begun.</summary>
    public int Downloads { get; private set; }

    /// <summary>Checks for a newer version, as the app's timer does.</summary>
    public UpdateAnswer Check()
    {
        Task<UpdateAnswer> check = Update.CheckAsync(CancellationToken.None);
        Until(() => check.IsCompleted, "the check ends");
        return check.Result;
    }

    /// <summary>Says how much of the download has come, in percent.</summary>
    public void Come(int percent)
    {
        _progress((_size * percent / 100) + 1);
        Until(() => Update.Percent >= percent, $"{percent}% shows");
    }

    /// <summary>Ends the download, with a step it leads to: ready, the setup starting or open, or one of the failures.</summary>
    public void End(UpdateStep step)
    {
        InFront = step != UpdateStep.Ready;
        _starts = step != UpdateStep.NotStarted;
        _opening = step == UpdateStep.SetupStarting;
        _download!.SetResult(step switch
        {
            UpdateStep.Stopped => DownloadEnd.Stopped,
            UpdateStep.FailedCheck => DownloadEnd.FailedCheck,
            UpdateStep.NoSpace => DownloadEnd.NoSpace,
            _ => DownloadEnd.Ready,
        });
        Until(() => Update.Step == step, $"{step} shows");
        InFront = true;   // the person is back, for what the test presses next
    }

    /// <summary>Ends the setup that was started without it having replaced the app, as when the person says no to Windows.</summary>
    public void EndSetup()
    {
        _setup!.SetResult();
        Until(() => Update.Step != UpdateStep.SetupOpen, "the setup has ended");
    }

    /// <summary>Takes the update from the start to a step, pressing no button.</summary>
    public void GoTo(UpdateStep step)
    {
        if (step == UpdateStep.None) { return; }
        CanInstall = step != UpdateStep.PageOnly;
        _ = Check();
        if (step is UpdateStep.Found or UpdateStep.PageOnly) { return; }
        _ = Update.UpdateAsync();
        Until(() => Downloads > 0, "the download begins");
        if (step == UpdateStep.Downloading) { Come(40); }
        else { End(step); }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _ = _opens?.TrySetResult(null);   // a setup still opening is waited for as the app ends
        Update.Dispose();
        _folder?.Dispose();
    }

    private static void Until(Func<bool> done, string what)
    {
        if (!Sta.Until(done)) { throw new TimeoutException("Not in time: " + what + "."); }
    }

    private static ReleaseVersion V(string text) =>
        ReleaseVersion.TryParse(text, out ReleaseVersion? version) ? version! : throw new ArgumentException(text, nameof(text));

    private async Task<(DownloadEnd End, UpdateFile? File)> DownloadAsync(ProvenSetup setup,
        Action<long> progress, CancellationToken cancel)
    {
        Downloads++;
        _progress = progress;
        _download = new TaskCompletionSource<DownloadEnd>(TaskCreationOptions.RunContinuationsAsynchronously);
        DownloadEnd end = await _download.Task.WaitAsync(cancel).ConfigureAwait(false);
        if (end != DownloadEnd.Ready) { return (end, null); }
        _folder ??= new TestFolder();
        UpdateFile file = new UpdateFolder(_source, _folder.Path, () => false).NewFile(setup);
        file.Reserve();
        return await file.ProveAsync(cancel).ConfigureAwait(false)
            ? (end, file)
            : throw new InvalidOperationException("The stand-in's file is not what it vouched for.");
    }

    private sealed class NoProofs : IReleaseProofs
    {
        public Task<ReleaseProof> ForAsync(ReleaseVersion version, CancellationToken cancel) => Task.FromResult(ReleaseProof.Unproven);
    }

    private sealed class Vouching(UpdateStandIn test) : IReleaseProofs
    {
        private static readonly ConcurrentDictionary<long, byte[]> s_zeros = new();   // by size: every window test asks for the same

        public Task<ReleaseProof> ForAsync(ReleaseVersion version, CancellationToken cancel)
        {
            byte[] zeros = s_zeros.GetOrAdd(test._size, size => SHA256.HashData(new byte[size]));
            return Task.FromResult(new ReleaseProof(true, test.Vouched ? new ProvenSetup(version, test._size, zeros) : null));
        }
    }
}
