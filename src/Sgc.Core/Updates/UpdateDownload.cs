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

namespace Sgc.Core;

/// <summary>How a download ended.</summary>
internal enum DownloadEnd
{
    /// <summary>The file is there, proven and held.</summary>
    Ready,

    /// <summary>No whole answer: offline, cut off, an error page, too long, another update going on, or the file kept in use.</summary>
    Stopped,

    /// <summary>What arrived is not the proven file.</summary>
    FailedCheck,

    /// <summary>The disk is full.</summary>
    NoSpace,

    /// <summary>The folder for downloads cannot be used.</summary>
    NoFolder,
}

/// <summary>How long a download may take.</summary>
/// <param name="Silence">Without any data.</param>
/// <param name="Whole">In all, so a server that sends a little now and then cannot keep it going for ever.</param>
internal readonly record struct DownloadLimits(TimeSpan Silence, TimeSpan Whole)
{
    /// <summary>What the apps use. Two hours is about 70 kbit/s for a setup of 60 MB.</summary>
    internal static readonly DownloadLimits Usual = new(TimeSpan.FromSeconds(60), TimeSpan.FromHours(2));
}

/// <summary>Downloads a proven setup file into an <see cref="UpdateFolder"/>. Whatever ends it early, nothing of it stays.</summary>
internal static class UpdateDownload
{
    /// <summary>
    /// Downloads and proves the file. The file is the caller's to dispose, and is given only with <see cref="DownloadEnd.Ready"/>.
    /// </summary>
    /// <param name="progress">Told how many bytes have arrived.</param>
    /// <param name="cancel">Ends it, and is thrown.</param>
    internal static async Task<(DownloadEnd End, UpdateFile? File)> RunAsync(
        HttpMessageInvoker http, ReleaseSource source, ProvenSetup setup, UpdateFolder folder, Action<long> progress,
        DownloadLimits limits, CancellationToken cancel)
    {
        UpdateFile file;
        try { file = folder.NewFile(setup); }
        // in use: another copy's update
        catch (Exception e) when (UpdateFolder.IsRefused(e)) { return (EndOf(e, DownloadEnd.NoFolder), null); }
        bool keep = false;
        try
        {
            DownloadEnd end = await FillAsync(http, source, file, progress, limits, cancel).ConfigureAwait(false);
            keep = end == DownloadEnd.Ready;
            return (end, keep ? file : null);
        }
        finally
        {
            if (!keep) { file.Dispose(); }
        }
    }

    private static async Task<DownloadEnd> FillAsync(HttpMessageInvoker http, ReleaseSource source, UpdateFile file, Action<long> progress,
        DownloadLimits limits, CancellationToken cancel)
    {
        long size = file.Setup.Size;
        if (OnDisk(file.Reserve) is { } noRoom) { return noRoom; }
        using CancellationTokenSource whole = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        using CancellationTokenSource quiet = CancellationTokenSource.CreateLinkedTokenSource(whole.Token);
        try
        {
            whole.CancelAfter(limits.Whole);
            quiet.CancelAfter(limits.Silence);
            using HttpResponseMessage? response = (await ReleaseWeb.GetAsync(http, source.SetupAddress(file.Setup.Version),
                source.UserAgent, files: true, quiet.Token)
                .ConfigureAwait(false)).Response;
            if (response is null) { return DownloadEnd.Stopped; }
            if (response.Content.Headers.ContentLength is { } said && said != size) { return DownloadEnd.FailedCheck; }
            using Stream body = await response.Content.ReadAsStreamAsync(quiet.Token).ConfigureAwait(false);
            byte[] buffer = new byte[1 << 17];
            long done = 0, told = 0;
            while (true)
            {
                quiet.CancelAfter(limits.Silence);
                int most = (int)Math.Min(buffer.Length, size - done + 1);   // one byte past the size at most
                int read = await body.ReadAsync(buffer.AsMemory(0, most), quiet.Token).ConfigureAwait(false);
                if (read == 0) { break; }
                if (done + read > size) { return DownloadEnd.FailedCheck; }
                long at = done;
                if (OnDisk(() => file.Write(buffer.AsSpan(0, read), at)) is { } failed) { return failed; }
                done += read;
                if (done * 100 / size is var percent && percent != told)
                {
                    told = percent;   // no more often than it is shown: the window's thread takes each of these
                    progress(done);
                }
            }
            if (done != size) { return DownloadEnd.Stopped; }
        }
        catch (Exception e) when (ReleaseWeb.IsNoAnswer(e))
        {
            cancel.ThrowIfCancellationRequested();
            return DownloadEnd.Stopped;
        }
        try { return await file.ProveAsync(cancel).ConfigureAwait(false) ? DownloadEnd.Ready : DownloadEnd.FailedCheck; }
        // kept open by something else, or taken away
        catch (Exception e) when (UpdateFolder.IsRefused(e)) { return EndOf(e, DownloadEnd.FailedCheck); }
    }

    private static DownloadEnd? OnDisk(Action write)
    {
        try
        {
            write();
            return null;
        }
        catch (Exception e) when (UpdateFolder.IsRefused(e)) { return EndOf(e, DownloadEnd.NoFolder); }
    }

    // SafeFs gives Windows' error in the exception inside, RandomAccess in its own HResult
    private static int Code(Exception e) => e.InnerException is Win32Exception inside ? inside.NativeErrorCode : e.HResult & 0xFFFF;

    /// <summary>What a refusal of the disk's means: no room, in use now (worth another try), or <paramref name="other"/>.</summary>
    internal static DownloadEnd EndOf(Exception e, DownloadEnd other) => e is not IOException ? other : Code(e) switch
    {
        39 or 112 or 1295 => DownloadEnd.NoSpace,   // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL, ERROR_DISK_QUOTA_EXCEEDED
        32 or 742 or 995 => DownloadEnd.Stopped,    // ERROR_SHARING_VIOLATION, ERROR_OPLOCK_BREAK_IN_PROGRESS, ERROR_OPERATION_ABORTED
        _ => other,
    };
}
