// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;

namespace Sgc.Core.Tests;

/// <summary>An update with stand-ins for GitHub, the download and the setup: nothing is started here.</summary>
public abstract class AppUpdateTestBase : IDisposable
{
    private protected static readonly ReleaseSource Source = new("sgc-labs", "PuddleJumper", "puddle-jumper-v", "PuddleJumperSetup-",
        "PuddleJumper", "Puddle Jumper");
    private protected readonly TestFolder _person = new();
    private protected readonly byte[] _bytes = RandomNumberGenerator.GetBytes(1000);
    private protected readonly HashSet<string> _vouched = ["0.9.3", "0.9.4", "0.9.5"];
    private protected readonly HashSet<string> _unpublished = [];   // tags the list names whose release is not out
    private protected readonly HashSet<string> _unsure = [];        // and those of which that is not certain
    private protected readonly List<string> _asked = [], _started = [];
    private protected string[] _below = [], _withdrawn = [];        // what else the list names, under the newest
    private protected readonly List<UpdateStep> _steps = [];
    private protected readonly TaskCompletionSource _setupEnds = new();
    private protected string? _newest = "0.9.4", _installed = "0.9.3";
    private protected bool _replaced;
    private protected Task _looking = Task.CompletedTask;
    private protected bool _canInstall = true, _inFront = true, _starts = true;
    private protected int _downloads;
    private protected Func<ProvenSetup, Action<long>, CancellationToken, Task<(DownloadEnd, UpdateFile?)>>? _download;

    public void Dispose()
    {
        _person.Dispose();
        GC.SuppressFinalize(this);
    }

    private protected Task _opening = Task.CompletedTask;
    private protected TimeSpan _installLook = TimeSpan.FromSeconds(20);

    private protected static ReleaseVersion V(string text) =>
        ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    private protected sealed class Proofs(AppUpdateTestBase test) : IReleaseProofs
    {
        public Task<ReleaseProof> ForAsync(ReleaseVersion version, CancellationToken cancel)
        {
            test._asked.Add(version.Text);
            return Task.FromResult(new ReleaseProof(test._unsure.Contains(version.Text) ? null : !test._unpublished.Contains(version.Text),
                test._vouched.Contains(version.Text) ? test.Proven(version) : null));
        }
    }

    private protected ProvenSetup Proven(ReleaseVersion version) => new(version, _replaced ? 999 : _bytes.Length, SHA256.HashData(_bytes));

    private protected AppUpdate Make(string? running = "0.9.3", IReleaseProofs? proofs = null)
    {
        AppUpdate update = new(Source, running is null ? null : V(running), new UpdateParts
        {
            Releases = async cancel =>
            {
                await _looking.WaitAsync(cancel);
                return _newest is null
                    ? null
                    : new([.. _below.Prepend(_newest).Where(v => v.Length > 0).Select(V)], [.. _withdrawn.Select(V)]);
            },
            Proofs = proofs ?? new Proofs(this),
            Download = (setup, progress, cancel) =>
            {
                _downloads++;
                return _download is { } other ? other(setup, progress, cancel) : FileOf(setup);
            },
            Start = async path =>
            {
                _started.Add(path);
                await _opening;
                // a setup started by mistake fails its test, and does not hang it
                return _starts ? _setupEnds.Task.WaitAsync(TimeSpan.FromSeconds(10)) : null;
            },
            Installed = () => _installed is null ? null : V(_installed),
            CanInstall = () => _canInstall,
            InFront = () => _inFront,
            InstallLook = _installLook,
        });
        update.Changed += (_, _) => _steps.Add(update.Step);
        return update;
    }

    /// <summary>The person's Install: they press it in our window, so that one is in front.</summary>
    private protected Task Install(AppUpdate update)
    {
        _inFront = true;
        return update.InstallAsync();
    }

    private protected async Task<(DownloadEnd, UpdateFile?)> FileOf(ProvenSetup setup)
    {
        UpdateFile file = new UpdateFolder(Source, _person.Path, () => false).NewFile(setup);
        file.Reserve();
        file.Write(_bytes, 0);
        Assert.True(await file.ProveAsync(CancellationToken.None));
        return (DownloadEnd.Ready, file);
    }

    private protected string[] Files =>
        Directory.Exists(_person.Combine("SGC Labs"))
            ? Directory.GetFiles(_person.Combine("SGC Labs"), "*.exe", SearchOption.AllDirectories)
            : [];

    private protected async Task<AppUpdate> Found()
    {
        AppUpdate update = Make();
        Assert.Equal(UpdateAnswer.Newer, await update.CheckAsync(default));
        Assert.Equal(UpdateStep.Found, update.Step);
        return update;
    }
}
