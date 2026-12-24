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
using System.Runtime.InteropServices;

namespace Sgc.Core;

/// <summary>Where an update stands: what an app shows of it.</summary>
public enum UpdateStep
{
    /// <summary>No newer version is known.</summary>
    None,

    /// <summary>A newer version is out, and this copy can install it.</summary>
    Found,

    /// <summary>
    /// A newer version is out, and this copy cannot install it or nothing vouches for its file: the download page is offered.
    /// </summary>
    PageOnly,

    /// <summary>It is being downloaded and checked.</summary>
    Downloading,

    /// <summary>It is downloaded and checked, and waits for the person because the app's window was not in front.</summary>
    Ready,

    /// <summary>
    /// The setup is about to be started: a last look that it is still the version to install. Nothing can be called off any more.
    /// </summary>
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

    /// <summary>
    /// The newest version is installed, but this is an older copy still running, as after another account updated the app.
    /// </summary>
    OpenAgain,

    /// <summary>No newer version is out, and the one that runs was withdrawn.</summary>
    Withdrawn,
}

/// <summary>
/// An app's update of itself, from finding a newer version to its setup having started. It downloads when the person asks
/// (<see cref="UpdateAsync"/>), and only a setup file that is vouched for (<see cref="IReleaseProofs"/>). It starts that file as the
/// person, and never asks for administrator rights itself. Use on the window's thread only; <see cref="Changed"/> comes on that thread.
/// </summary>
public sealed class AppUpdate : IDisposable
{
    /// <summary>The most versions of a list that GitHub is asked about in one look. Past that nothing is certain.</summary>
    internal const int MostAsked = 3;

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
    private Task<Task?>? _starting;   // while Windows opens the setup
    private bool _busy, _disposed;
    private int _begun;   // how many times the person's click began something

    /// <summary>The update of the app that is running.</summary>
    /// <param name="source">Where its releases are.</param>
    /// <param name="running">The version that is running; null when it is not a release, and then nothing is ever newer.</param>
    /// <param name="canInstall">Whether this copy is one a setup would replace (the installed one, not a copy elsewhere).</param>
    public AppUpdate(ReleaseSource source, ReleaseVersion? running, Func<bool> canInstall)
        : this(source, running, UpdateParts.Real(source, canInstall))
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

    /// <summary>Whether there is something to show that the person did not put away.</summary>
    public bool Wanted =>
        Step != UpdateStep.None
        && !(Step is UpdateStep.Found or UpdateStep.PageOnly && _putAway is { } away && Version is { } version && version <= away);

    /// <summary>
    /// Asks for the newest version. While an update is going on it only answers, but a downloaded file that waits is dropped when its
    /// version is no longer the newest. When an update began while GitHub was asked, <see cref="Version"/> is still the update's.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancel"/> was cancelled.</exception>
    public async Task<UpdateAnswer> CheckAsync(CancellationToken cancel)
    {
        int begun = _begun;
        Looked now = await LookAsync(cancel);
        // an answer older than the update that began meanwhile changes nothing
        if (_disposed || !now.Heard || _busy || begun != _begun) { return now.Answer; }
        bool same = now.Newer is { } newer && newer.Equals(_newer);
        // only the proof could not be had this time
        if (same && now.Setup is null && _setup is not null && _parts.CanInstall()) { return now.Answer; }
        if (Step == UpdateStep.Ready && IsStillWaiting(now)) { return now.Answer; }
        Take(now.Newer, now.Setup);
        return now.Answer;
    }

    /// <summary>
    /// The person's Update or Try again: looks once more that this is still the version to install, downloads it, checks it and starts it.
    /// </summary>
    public async Task UpdateAsync()
    {
        if (_busy
            || _disposed
            || _setup is null
            || Step is not (UpdateStep.Found or UpdateStep.Stopped or UpdateStep.FailedCheck or UpdateStep.NoSpace))
        {
            return;
        }
        _busy = true;
        _begun++;
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _download = stop;
        _putAway = null;   // it is wanted after all, so what becomes of it is shown
        Percent = 0;
        try
        {
            Set(UpdateStep.Downloading);
            Looked now = await LookAsync(stop.Token);
            if (_disposed) { return; }
            if (!now.Heard)
            {
                Set(UpdateStep.Stopped);
                return;
            }
            // Withdrawn, or another is out, and the person says yes to that one first; or nothing vouches for the file now.
            if (now.Setup is not { } setup || !setup.Version.Equals(_newer))
            {
                Take(now.Newer, now.Setup);
                return;
            }
            _setup = setup;
            Progress<long> progress = new(done => Show(stop, done));
            _writing = _parts.Download(setup, ((IProgress<long>)progress).Report, stop.Token);
            (DownloadEnd end, UpdateFile? file) = await _writing;
            if (_disposed)
            {
                file?.Dispose();
                return;
            }
            // the file is this object's from here on, not the download's: Dispose must not delete it under an open setup
            (_file, _writing) = (file, null);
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
            if (!_disposed)
            {
                DropFile();
                Set(UpdateStep.Found);
            }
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
        if (_busy || _disposed || Step != UpdateStep.Ready || _file is not { } file) { return; }
        _busy = true;
        _begun++;
        try
        {
            Set(UpdateStep.SetupStarting);
            Looked now = await LookInTimeAsync();   // it may have waited for days, and been withdrawn meanwhile
            if (_disposed) { return; }
            if (!now.Heard && IsNewer(file.Setup.Version))
            {
                DropFile();
                Set(UpdateStep.NotStarted);
                return;
            }
            if (!IsStillWaiting(now))
            {
                Take(now.Newer, now.Setup);
                return;
            }
            // the person has gone to another window since the click
            if (!_parts.InFront())
            {
                Set(UpdateStep.Ready);
                return;
            }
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

    /// <summary>
    /// The person's Later: the notice goes until a newer version still is found, or the app starts again. A file that waited is deleted.
    /// </summary>
    public void Later()
    {
        if (_busy || _disposed || Step == UpdateStep.None) { return; }
        DropFile();
        _putAway = _newer;
        Set(Offer());
    }

    /// <summary>
    /// As the app ends: a download is ended and deleted. A file whose setup is open or being started is let go of, not deleted, since the
    /// setup runs from it; <see cref="UpdateFolder.RemoveLeftovers"/> takes it away later.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        _closing.Cancel();
        try
        {
            // never needs this thread, so waiting cannot lock up
            if (_writing is { } writing && writing.Wait(TimeSpan.FromSeconds(3))) { writing.Result.File?.Dispose(); }
        }
        catch (AggregateException) { }   // it was ended, and took its file away
        if (_starting is not null || Step == UpdateStep.SetupOpen)
        {
            // held until Windows has opened it, so no other file is opened in its place, but the app's end waits no longer than this
            try { _ = _starting?.Wait(TimeSpan.FromSeconds(3)); }
            catch (AggregateException) { }
            LetGo();
        }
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
        if (_running is not { } running || await _parts.Releases(cancel) is not { } list)
        {
            return new(UpdateAnswer.Unknown, Heard: false);
        }
        int asked = 0;
        bool sure = true;
        foreach (ReleaseVersion version in list.Versions)
        {
            if (!IsNewer(version))
            {
                if (version > running) { return new(UpdateAnswer.OpenAgain, Heard: true); }
                break;
            }
            if (version.IsPreRelease && !running.IsPreRelease) { continue; }   // only a pre-release is offered one
            if (asked++ == MostAsked) { return new(UpdateAnswer.Unknown, Heard: false); }
            ReleaseProof said = await _parts.Proofs.ForAsync(version, cancel);
            // a tag with no release: the one below it may be what is out
            if (said.Published != true)
            {
                sure &= said.Published == false;
                continue;
            }
            return new(UpdateAnswer.Newer, Heard: true, version,
                _parts.CanInstall() && version.Equals(said.Setup?.Version) ? said.Setup : null);
        }
        if (!sure) { return new(UpdateAnswer.Unknown, Heard: false); }
        if (list.Withdrawn.Contains(running)) { return new(UpdateAnswer.Withdrawn, Heard: true); }
        // with nothing out, nothing shows this one to be the newest
        return list.Versions.Count == 0 ? new(UpdateAnswer.Unknown, Heard: false) : new(UpdateAnswer.UpToDate, Heard: true);
    }

    /// <summary>The same with a limit, for a look that nobody can call off. No answer in time is no answer.</summary>
    private async Task<Looked> LookInTimeAsync()
    {
        using CancellationTokenSource look = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        look.CancelAfter(_parts.InstallLook);
        try { return await LookAsync(look.Token); }
        catch (OperationCanceledException) { return new(UpdateAnswer.Unknown, Heard: false); }
    }

    /// <summary>Newer than the version that runs, and than the one installed, which another account may have updated meanwhile.</summary>
    private bool IsNewer(ReleaseVersion version) =>
        _running is { } running && version > running && (_parts.Installed() is not { } installed || version > installed);

    private void Take(ReleaseVersion? newer, ProvenSetup? setup)
    {
        DropFile();
        (_newer, _setup) = (newer, setup);
        Set(Offer());
    }

    private UpdateStep Offer() =>
        _newer is null ? UpdateStep.None : _setup is not null && _parts.CanInstall() ? UpdateStep.Found : UpdateStep.PageOnly;

    private async Task StartAsync()
    {
        if (_file is not { } file || !IsNewer(file.Setup.Version))
        {
            Take(null, null);
            return;
        }
        Set(UpdateStep.SetupStarting);
        Task? ended = null;
        try
        {
            if (file.PathToStart() is { } path && _parts.CanInstall())
            {
                _starting = _parts.Start(path);   // Windows may take a while, and the app can be closed meanwhile
                ended = await _starting;
            }
        }
        finally { _starting = null; }
        if (_disposed) { return; }   // Dispose let go of the file
        if (ended is null)
        {
            DropFile();
            Set(UpdateStep.NotStarted);
            return;
        }
        Set(UpdateStep.SetupOpen);
        try { await ended; }
        // whether it has ended cannot be told, so its file is left to it
        catch (Exception e) when (e is not OutOfMemoryException) { LetGo(); }
        if (_disposed) { return; }   // the setup closed the app, as it should
        if (_newer is { } newer && !IsNewer(newer)) { (_newer, _setup) = (null, null); }   // it worked
        Take(_newer, _setup);   // No at Windows' prompt, or it failed: it can be tried again
    }

    /// <summary>
    /// Whether the file that waits is still the one to install: of the newest version, and not vouched for differently now, since a
    /// release's file may be replaced. That nothing vouches for it at this moment does not count against it: it was proven when it came.
    /// </summary>
    private bool IsStillWaiting(Looked now) =>
        _file?.Setup is { } waiting
        && waiting.Version.Equals(now.Newer)
        && (now.Setup is not { } setup || (setup.Size == waiting.Size && setup.Sha256.SequenceEqual(waiting.Sha256)));

    /// <summary>
    /// After something nobody foresaw: the notice says that it did not work and offers a way on, and the app keeps running.
    /// </summary>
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

    private void LetGo()
    {
        _file?.LetGo();
        _file = null;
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
    /// <summary>The versions the list of releases names; null when it could not be read.</summary>
    internal required Func<CancellationToken, Task<ReleaseList?>> Releases { get; init; }

    /// <summary>What says whether a version is out, and vouches for its setup file.</summary>
    internal required IReleaseProofs Proofs { get; init; }

    /// <summary>Downloads and proves a setup file, never on the window's thread.</summary>
    internal required Func<ProvenSetup, Action<long>, CancellationToken, Task<(DownloadEnd End, UpdateFile? File)>> Download { get; init; }

    /// <summary>Starts the setup at a path. A task that ends when it does, or null when Windows did not start it.</summary>
    internal required Func<string, Task<Task?>> Start { get; init; }

    /// <summary>The version installed now; null when it cannot be told.</summary>
    internal required Func<ReleaseVersion?> Installed { get; init; }

    /// <summary>Whether this copy may install an update.</summary>
    internal required Func<bool> CanInstall { get; init; }

    /// <summary>Whether a window of this app is the one in front, so that Windows' prompt comes to somebody who is looking.</summary>
    internal required Func<bool> InFront { get; init; }

    /// <summary>The longest the last look before Install may take.</summary>
    internal TimeSpan InstallLook { get; init; } = TimeSpan.FromSeconds(20);

    internal static UpdateParts Real(ReleaseSource source, Func<bool> canInstall) =>
        Real(source, canInstall, VelopackLeftovers.IsMoreThanThePerson, NativeMethods.GetForegroundWindow);

    /// <summary>The same, told whether this copy has more than the person's rights, and which window is in front (for the tests).</summary>
    internal static UpdateParts Real(ReleaseSource source, Func<bool> canInstall, Func<bool> elevated, Func<IntPtr> front)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(canInstall);
        ReleaseFeed feed = new(source);
        UpdateFolder folder = new(source);
        return new()
        {
            Releases = feed.ReadAsync,
            Proofs = new GitHubProofs(source),
            Download = (setup, progress,
                cancel) => Task.Run(() => UpdateDownload.RunAsync(ReleaseWeb.Http, source, setup, folder, progress,
                    DownloadLimits.Usual, cancel), cancel),
            Start = path => Task.Run<Task?>(() => StartSetup(path)),
            Installed = InstalledVersion,
            CanInstall = () => !elevated() && canInstall(),
            InFront = () => IsOurs(front()),
        };
    }

    /// <summary>
    /// Whether a window belongs to this program and is on show. Asked of Windows' foreground window: WPF's Window.IsActive can be true for
    /// its own thread while the person works in another app, and the hidden window behind a tray menu is made the foreground one
    /// (Microsoft, TrackPopupMenu).
    /// </summary>
    internal static bool IsOurs(IntPtr window) =>
        NativeMethods.GetWindowThreadProcessId(window, out uint process) != 0 && process == Environment.ProcessId
        && NativeMethods.IsWindowVisible(window);

    /// <summary>
    /// Starts it through the shell, and so as the person. Never with "runas": the setup asks for administrator rights itself when it needs
    /// them. Its folder is System32, so it does not keep the download's folder in use.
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

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    }
}
