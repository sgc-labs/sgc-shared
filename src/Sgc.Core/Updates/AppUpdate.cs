// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.ComponentModel;
using System.Diagnostics;

namespace Sgc.Core;

/// <summary>Where an update stands: what an app's card shows.</summary>
public enum UpdateStep
{
    /// <summary>No newer version is known.</summary>
    None,

    /// <summary>A newer version is out, and this copy can install it.</summary>
    Found,

    /// <summary>A newer version is out, and this copy cannot install it or nothing vouches for its file: the download page is offered.</summary>
    PageOnly,

    /// <summary>It is being downloaded and checked.</summary>
    Downloading,

    /// <summary>It is downloaded and checked, and waits for the person because the app's window was not in front.</summary>
    Ready,

    /// <summary>The setup is about to be started: a last look that it is still the version to install, then Windows. Nothing can be called off any more.</summary>
    SetupStarting,

    /// <summary>The setup was started and has not ended.</summary>
    SetupOpen,

    /// <summary>The download stopped.</summary>
    Stopped,

    /// <summary>What was downloaded is not the published file; it was deleted.</summary>
    FailedCheck,

    /// <summary>The disk is full.</summary>
    NoSpace,

    /// <summary>The setup could not be started, or the folder for it cannot be used.</summary>
    NotStarted,
}

/// <summary>What a check for a newer version found out.</summary>
public enum UpdateAnswer
{
    /// <summary>Nothing for certain, as with no answer. Never to be shown as "you have the newest".</summary>
    Unknown,

    /// <summary>This copy is the newest version.</summary>
    UpToDate,

    /// <summary>A newer version is out: <see cref="AppUpdate.Version"/>.</summary>
    Newer,
}

/// <summary>
/// An app's update of itself, from finding a newer version to its setup having started. It downloads when the person asks (<see cref="UpdateAsync"/>), and only a
/// setup file that is vouched for (<see cref="IReleaseProofs"/>). It starts nothing but that file, and starts it as the person: it never
/// asks for administrator rights itself. Use on the window's thread only; <see cref="Changed"/> comes on that thread.
/// </summary>
public sealed class AppUpdate : IDisposable
{
    private readonly ReleaseSource _source;
    private readonly ReleaseVersion? _running;
    private readonly UpdateParts _parts;
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _download;
    private Task<(DownloadEnd End, UpdateFile? File)>? _writing;
    private ReleaseVersion? _newer;
    private ProvenSetup? _setup;   // of _newer, once vouched for
    private UpdateFile? _file;
    private ReleaseVersion? _putAway;
    private bool _busy, _starting, _disposed;

    /// <summary>The update of the app that is running.</summary>
    /// <param name="source">Where its releases are.</param>
    /// <param name="running">The version that is running; null when it is not a release, and then nothing is ever newer.</param>
    /// <param name="canInstall">Whether this copy is one a setup would replace (the installed one, not a copy elsewhere).</param>
    /// <param name="inFront">Whether the app's window is the one in front, so that Windows' prompt comes to somebody who is looking.</param>
    public AppUpdate(ReleaseSource source, ReleaseVersion? running, Func<bool> canInstall, Func<bool> inFront)
        : this(source, running, UpdateParts.Real(source, canInstall, inFront))
    {
    }

    /// <summary>The same with each part given (for the tests).</summary>
    internal AppUpdate(ReleaseSource source, ReleaseVersion? running, UpdateParts parts)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(parts);
        _source = source;
        _running = running;
        _parts = parts;
    }

    /// <summary>Raised when anything here changes.</summary>
    public event EventHandler? Changed;

    /// <summary>Where the update stands.</summary>
    public UpdateStep Step { get; private set; }

    /// <summary>The newer version; null when none is known.</summary>
    public ReleaseVersion? Version => _newer;

    /// <summary>The size of its setup file, in bytes; 0 while nothing vouches for one.</summary>
    public long Size => _setup?.Size ?? 0;

    /// <summary>How much of it has been downloaded, from 0 to 100.</summary>
    public int Percent { get; private set; }

    /// <summary>Whether the app's card is wanted: there is something to show, and the person did not put it away.</summary>
    public bool CardWanted => Step != UpdateStep.None && !(Step is UpdateStep.Found or UpdateStep.PageOnly && _putAway is { } away && Version is { } version && version <= away);

    /// <summary>
    /// Asks for the newest version. While an update is going on it only answers, except that a downloaded file that waits is dropped when its version is no
    /// longer the newest.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancel"/> was cancelled.</exception>
    public async Task<UpdateAnswer> CheckAsync(CancellationToken cancel)
    {
        Looked now = await LookAsync(cancel);
        if (_disposed || !now.Heard || _busy) { return now.Answer; }
        bool same = now.Newer is { } newer && newer.Equals(_newer);
        if (same && now.Setup is null && _setup is not null && _parts.CanInstall()) { return now.Answer; }   // only the proof could not be had this time
        if (Step == UpdateStep.Ready && IsStillWaiting(now)) { return now.Answer; }
        Take(now.Newer, now.Setup);
        return now.Answer;
    }

    /// <summary>The person's Update or Try again: looks once more that this is still the version to install, downloads it, checks it and starts it.</summary>
    public async Task UpdateAsync()
    {
        if (_busy || _disposed || _setup is null || Step is not (UpdateStep.Found or UpdateStep.Stopped or UpdateStep.FailedCheck or UpdateStep.NoSpace)) { return; }
        _busy = true;
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _download = stop;
        Percent = 0;
        Set(UpdateStep.Downloading);
        try
        {
            Looked now = await LookAsync(stop.Token);
            if (_disposed) { return; }
            if (!now.Heard) { Set(UpdateStep.Stopped); return; }
            // Withdrawn, or another is out, and the person says yes to that one first; or nothing vouches for the file now.
            if (now.Setup is not { } setup || !setup.Version.Equals(_newer)) { Take(now.Newer, now.Setup); return; }
            _setup = setup;
            Progress<long> progress = new(done => Show(stop, done));
            _writing = _parts.Download(setup, ((IProgress<long>)progress).Report, stop.Token);
            (DownloadEnd end, UpdateFile? file) = await _writing;
            if (_disposed) { file?.Dispose(); return; }
            (_file, _writing) = (file, null);   // the file is this object's from here on, not the download's: Dispose must not delete it under an open setup
            stop.Token.ThrowIfCancellationRequested();   // Cancel, pressed after the last byte had come
            if (end != DownloadEnd.Ready)
            {
                Set(end switch
                {
                    DownloadEnd.FailedCheck => UpdateStep.FailedCheck,
                    DownloadEnd.NoSpace => UpdateStep.NoSpace,
                    DownloadEnd.NoFolder => UpdateStep.NotStarted,
                    _ => UpdateStep.Stopped,
                });
            }
            else if (_parts.InFront()) { await StartAsync(); }
            else { Set(UpdateStep.Ready); }
        }
        catch (OperationCanceledException)
        {
            if (!_disposed) { DropFile(); Set(UpdateStep.Found); }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Fail(); }
        finally
        {
            _download = null;
            _writing = null;
            _busy = false;
        }
    }

    /// <summary>The person's Install, for a file that was waiting.</summary>
    public async Task InstallAsync()
    {
        if (_busy || _disposed || Step != UpdateStep.Ready || _file is null) { return; }
        _busy = true;
        Set(UpdateStep.SetupStarting);
        try
        {
            Looked now = await LookAsync(_closing.Token);   // it may have waited for days
            if (_disposed) { return; }
            if (now.Heard && !IsStillWaiting(now)) { Take(now.Newer, now.Setup); return; }
            await StartAsync();
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Fail(); }   // which says nothing when it is the app that is closing
        finally { _busy = false; }
    }

    /// <summary>The person's Cancel: ends the download and deletes it.</summary>
    public void Cancel()
    {
        if (Step == UpdateStep.Downloading) { _download?.Cancel(); }
    }

    /// <summary>The person's Later: the card goes until a newer version still is found, or the app starts again. A file that waited is deleted.</summary>
    public void Later()
    {
        if (_busy || _disposed || Step == UpdateStep.None) { return; }
        DropFile();
        _putAway = _newer;
        Set(Offer());
    }

    /// <summary>
    /// As the app ends: a download is ended and deleted. A file whose setup is open or being started is let go of, not deleted, since the setup runs from it;
    /// <see cref="UpdateFolder.RemoveLeftovers"/> takes it away later.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        _closing.Cancel();
        try
        {
            if (_writing is { } writing && writing.Wait(TimeSpan.FromSeconds(3))) { writing.Result.File?.Dispose(); }   // never needs this thread, so waiting cannot lock up
        }
        catch (AggregateException) { }   // it was ended, and took its file away
        if (_starting || Step == UpdateStep.SetupOpen) { _file?.LetGo(); }
        DropFile();
        _closing.Dispose();
    }

    /// <summary>What a look for the newest version found.</summary>
    /// <param name="Answer">What to tell a person who asked.</param>
    /// <param name="Heard">Whether there was an answer at all; if not, what was known stays.</param>
    /// <param name="Newer">The newer version, if one is out.</param>
    /// <param name="Setup">Its setup file, if this copy could install it and it is vouched for.</param>
    private sealed record Looked(UpdateAnswer Answer, bool Heard, ReleaseVersion? Newer = null, ProvenSetup? Setup = null);

    private async Task<Looked> LookAsync(CancellationToken cancel)
    {
        if (_running is null || await _parts.Newest(cancel) is not { } newest) { return new(UpdateAnswer.Unknown, Heard: false); }
        if (!IsNewer(newest)) { return new(_running >= newest ? UpdateAnswer.UpToDate : UpdateAnswer.Unknown, Heard: true); }   // Unknown: an older copy, still running after an update
        ProvenSetup? setup = _parts.CanInstall() ? await _parts.Proofs.ForAsync(newest, cancel) : null;
        return new(UpdateAnswer.Newer, Heard: true, newest, newest.Equals(setup?.Version) ? setup : null);
    }

    /// <summary>Newer than the version that runs, and than the one installed, which another account may have updated meanwhile.</summary>
    private bool IsNewer(ReleaseVersion version) => _running is { } running && version > running && (_parts.Installed() is not { } installed || version > installed);

    private void Take(ReleaseVersion? newer, ProvenSetup? setup)
    {
        DropFile();
        (_newer, _setup) = (newer, setup);
        Set(Offer());
    }

    private UpdateStep Offer() => _newer is null ? UpdateStep.None : _setup is not null && _parts.CanInstall() ? UpdateStep.Found : UpdateStep.PageOnly;

    private async Task StartAsync()
    {
        if (_file is not { } file || !IsNewer(file.Setup.Version)) { Take(null, null); return; }
        Set(UpdateStep.SetupStarting);
        Task? ended = null;
        _starting = true;   // Windows may take a while, and the app can be closed meanwhile
        try { if (file.PathToStart() is { } path && _parts.CanInstall()) { ended = await _parts.Start(path); } }
        finally { _starting = false; }
        if (_disposed) { return; }   // Dispose let go of the file
        if (ended is null)
        {
            DropFile();
            Set(UpdateStep.NotStarted);
            return;
        }
        Set(UpdateStep.SetupOpen);
        await ended;
        if (_disposed) { return; }   // the setup closed the app, as it should
        if (_newer is { } newer && !IsNewer(newer)) { (_newer, _setup) = (null, null); }   // it worked
        Take(_newer, _setup);   // No at Windows' prompt, or it failed: it can be tried again
    }

    /// <summary>
    /// Whether the file that waits is still the one to install: of the newest version, and not vouched for differently now, since a release's file may be replaced.
    /// It was proven when it came, so that nothing vouches for it at this moment does not count against it.
    /// </summary>
    private bool IsStillWaiting(Looked now) =>
        _file?.Setup is { } waiting && waiting.Version.Equals(now.Newer) && (now.Setup is not { } setup || (setup.Size == waiting.Size && setup.Sha256.SequenceEqual(waiting.Sha256)));

    /// <summary>After something nobody foresaw: the card says that it did not work and offers a way on, and the app keeps running.</summary>
    private void Fail()
    {
        if (_disposed) { return; }
        DropFile();
        Set(Step == UpdateStep.Downloading ? UpdateStep.Stopped : UpdateStep.NotStarted);
    }

    private void Show(CancellationTokenSource run, long done)
    {
        if (_disposed || !ReferenceEquals(run, _download) || Step != UpdateStep.Downloading || Size == 0) { return; }
        int percent = (int)(done * 100 / Size);
        if (percent <= Percent) { return; }
        Percent = percent;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void DropFile()
    {
        _file?.Dispose();
        _file = null;
    }

    private void Set(UpdateStep step)
    {
        Step = step;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>What an <see cref="AppUpdate"/> does its work with.</summary>
internal sealed record UpdateParts
{
    /// <summary>The newest version published; null when it could not be found out.</summary>
    internal required Func<CancellationToken, Task<ReleaseVersion?>> Newest { get; init; }

    /// <summary>What vouches for a setup file.</summary>
    internal required IReleaseProofs Proofs { get; init; }

    /// <summary>Downloads and proves a setup file, never on the window's thread.</summary>
    internal required Func<ProvenSetup, Action<long>, CancellationToken, Task<(DownloadEnd End, UpdateFile? File)>> Download { get; init; }

    /// <summary>Starts the setup at a path. A task that ends when it does, or null when Windows did not start it.</summary>
    internal required Func<string, Task<Task?>> Start { get; init; }

    /// <summary>The version installed now; null when it cannot be told.</summary>
    internal required Func<ReleaseVersion?> Installed { get; init; }

    /// <summary>Whether this copy may install an update.</summary>
    internal required Func<bool> CanInstall { get; init; }

    /// <summary>Whether the app's window is in front.</summary>
    internal required Func<bool> InFront { get; init; }

    internal static UpdateParts Real(ReleaseSource source, Func<bool> canInstall, Func<bool> inFront) =>
        Real(source, canInstall, inFront, VelopackLeftovers.IsMoreThanThePerson);

    /// <summary>The same, told whether this copy has more than the person's rights (for the tests).</summary>
    internal static UpdateParts Real(ReleaseSource source, Func<bool> canInstall, Func<bool> inFront, Func<bool> elevated)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(canInstall);
        ArgumentNullException.ThrowIfNull(inFront);
        ReleaseFeed feed = new(source);
        UpdateFolder folder = new(source);
        return new()
        {
            Newest = feed.NewestAsync,
            Proofs = new GitHubProofs(source),
            Download = (setup, progress, cancel) => Task.Run(() => UpdateDownload.RunAsync(ReleaseWeb.Http, source, setup, folder, progress, DownloadLimits.Usual, cancel), cancel),
            Start = path => Task.Run<Task?>(() => StartSetup(path)),
            Installed = InstalledVersion,
            CanInstall = () => !elevated() && canInstall(),
            InFront = inFront,
        };
    }

    /// <summary>
    /// The start itself: through the shell, as double-clicking the file would be, and so as the person and with Windows' own checks of the file. Never with "runas":
    /// the setup asks for administrator rights itself when it comes to need them. Its folder is System32, so it does not keep the download's folder in use.
    /// </summary>
    internal static Task? StartSetup(string path)
    {
        try
        {
            Process? setup = Process.Start(SetupToStart(path));
            return setup is null ? null : EndOfAsync(setup);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { return null; }
    }

    internal static ProcessStartInfo SetupToStart(string path) =>
        new(path, SetupStart.ByTheApp) { UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory };

    private static async Task EndOfAsync(Process setup)
    {
        using (setup) { await setup.WaitForExitAsync().ConfigureAwait(false); }
    }

    /// <summary>The version of this program's file on the disk now, which a setup may have replaced since this copy started.</summary>
    private static ReleaseVersion? InstalledVersion()
    {
        try
        {
            string? text = Environment.ProcessPath is { } path ? FileVersionInfo.GetVersionInfo(path).ProductVersion : null;
            return ReleaseVersion.TryParse(text?.Split('+')[0], out ReleaseVersion? version) ? version : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
