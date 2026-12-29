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
using System.Buffers;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// Where an update is downloaded to: "SGC Labs\(app)\Updates" in the person's own AppData\Local. Each download gets a new folder with a
/// random name that holds only its file. Every step goes by handle and refuses links. One update at a time for each person: a file held
/// open there says one is going on.
/// </summary>
public sealed class UpdateFolder
{
    private const string Family = "SGC Labs", Updates = "Updates", BusyName = "busy";
    private static readonly TimeSpan HoldPause = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// How long a finished file that something else holds is waited for. No try begins later than this and one pause; one that has begun is
    /// not cut off.
    /// </summary>
    internal static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(5);

    private readonly ReleaseSource _source;
    private readonly string _local;
    private readonly Func<bool> _elevated;

    /// <summary>The folder of an app's updates for the person running it.</summary>
    public UpdateFolder(ReleaseSource source)
        : this(source, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), VelopackLeftovers.IsMoreThanThePerson)
    {
    }

    /// <summary>The same with the person's folder given, and whether this copy has more than their rights (for the tests).</summary>
    internal UpdateFolder(ReleaseSource source, string localAppData, Func<bool> elevated)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _local = localAppData;
        _elevated = elevated;
    }

    /// <summary>The folder's path.</summary>
    internal string Path => System.IO.Path.Join(_local, Family, _source.Folder, Updates);

    /// <summary>
    /// Removes what earlier downloads left, and the folder itself when nothing else is in it: only files and folders an update names
    /// itself, one level down, never through a link. What is in use stays. Does nothing in a copy with administrator rights, or while an
    /// update is going on.
    /// </summary>
    /// <returns>True when nothing of an update is left.</returns>
    public bool RemoveLeftovers()
    {
        if (_elevated()) { return false; }
        try
        {
            using SafeNode app = OpenApp(create: false);
            using (SafeNode updates = SafeFs.OpenChild(app, Updates, directory: true))
            {
                using (Busy(updates)) { Clear(updates); }
                SafeFs.DeleteChild(updates, BusyName);
            }
            SafeFs.DeleteChild(app, Updates);   // refused while anything is in it
            return true;
        }
        catch (Exception e) when (IsRefused(e)) { return SafeFs.IsNotThere(e); }
    }

    /// <summary>A new folder and an empty file in it for one version's setup.</summary>
    /// <exception cref="IOException">It cannot be made, or another update is going on.</exception>
    /// <exception cref="UnsafePathException">Something in the path is a link or not on this PC.</exception>
    internal UpdateFile NewFile(ProvenSetup setup)
    {
        if (_elevated()) { throw new UnsafePathException("An update is never downloaded with administrator rights."); }
        SafeNode? updates = null, busy = null, room = null;
        try
        {
            using SafeNode app = OpenApp(create: true);
            updates = OpenOrCreate(app, Updates, create: true);
            busy = Busy(updates);
            Clear(updates);
            string folder = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), name = _source.SetupName(setup.Version);
            SafeFs.CreateChild(updates, folder, directory: true, securityDescriptor: null).Dispose();
            room = SafeFs.HoldChild(updates, folder, directory: true);
            SafeNode file = SafeFs.CreateChild(room, name, directory: false, securityDescriptor: null, exclusive: true);
            return new UpdateFile(setup, System.IO.Path.Join(Path, folder, name), updates, busy, room, file);
        }
        catch
        {
            room?.Dispose();
            busy?.Dispose();
            updates?.Dispose();
            throw;
        }
    }

    /// <summary>True for what a file or folder that cannot be used throws.</summary>
    internal static bool IsRefused(Exception e) => e is IOException or UnauthorizedAccessException or UnsafePathException;

    /// <summary>
    /// Opens a finished file so that nobody can change it, once whatever looks at a new file (a virus scanner) lets go of it.
    /// </summary>
    internal static Task<SafeNode> HoldAsync(SafeNode room, string name, CancellationToken cancel) =>
        HoldAsync(() => SafeFs.HoldChild(room, name, directory: false), TimeProvider.System, cancel);

    /// <summary>
    /// The same with one try and the clock given, for the tests. Bounded by the clock, not by a number of tries, since a try can take a
    /// while itself.
    /// </summary>
    internal static async Task<SafeNode> HoldAsync(Func<SafeNode> hold, TimeProvider clock, CancellationToken cancel)
    {
        long start = clock.GetTimestamp();
        while (true)
        {
            try { return hold(); }
            catch (IOException e) when (cancel.IsCancellationRequested
                || (!SafeFs.IsNotThere(e) && clock.GetElapsedTime(start) < HoldLimit))
            {
                await Task.Delay(HoldPause, clock, cancel).ConfigureAwait(false);   // ends at once when cancelled
            }
        }
    }

    private SafeNode OpenApp(bool create)
    {
        using SafeNode local = SafeFs.OpenRoot(_local, directory: true);
        using SafeNode family = OpenOrCreate(local, Family, create);
        return OpenOrCreate(family, _source.Folder, create);
    }

    private static SafeNode OpenOrCreate(SafeNode parent, string name, bool create)
    {
        try { return SafeFs.HoldChild(parent, name, directory: true); }
        catch (IOException e) when (create && SafeFs.IsNotThere(e))
        {
            SafeFs.CreateChild(parent, name, directory: true, securityDescriptor: null).Dispose();
            return SafeFs.HoldChild(parent, name, directory: true);
        }
    }

    /// <summary>
    /// The file that says an update is going on, held so that no other copy can open it. Windows lets go of it however this copy ends.
    /// </summary>
    private static SafeNode Busy(SafeNode updates) => OpenOrMake(
        () => SafeFs.OpenChild(updates, BusyName, directory: false, SafeAccess.Read, exclusive: true),
        () => SafeFs.CreateChild(updates, BusyName, directory: false, securityDescriptor: null, exclusive: true));

    /// <summary>Opens a file, or makes it. Where another copy made it just now, that one is opened.</summary>
    internal static T OpenOrMake<T>(Func<T> open, Func<T> make)
    {
        try { return open(); }
        catch (IOException e) when (SafeFs.IsNotThere(e)) { }
        try { return make(); }
        catch (IOException e)
        {
            try { return open(); }
            catch (IOException again) when (SafeFs.IsNotThere(again))
            {
                ExceptionDispatchInfo.Throw(e);   // nobody made it: why it could not be made is what counts, such as a full disk
                throw;
            }
        }
    }

    private void Clear(SafeNode updates)
    {
        foreach (SafeEntry entry in SafeFs.ListChildren(updates))
        {
            if (!entry.IsDirectory || entry.IsLink || !Regex.IsMatch(entry.Name, "^[0-9a-f]{32}\\z", RegexOptions.CultureInvariant))
            {
                continue;
            }
            try
            {
                using (SafeNode room = SafeFs.OpenChild(updates, entry.Name, directory: true))
                {
                    foreach (SafeEntry file in SafeFs.ListChildren(room))
                    {
                        if (!file.IsDirectory && !file.IsLink && _source.IsSetupName(file.Name))
                        {
                            SafeFs.DeleteChild(room, file.Name, evenRunning: false);
                        }
                    }
                }
                SafeFs.DeleteChild(updates, entry.Name);
            }
            catch (Exception e) when (IsRefused(e)) { }   // still in use, or not ours: another time
        }
    }
}

/// <summary>
/// One download's file, written first, shared with no one. <see cref="ProveAsync"/> then opens it again so that nobody can change, delete
/// or rename it, and checks its size and hash through that same handle. It stays held until this is disposed, which also deletes it.
/// </summary>
internal sealed class UpdateFile : IDisposable
{
    private readonly SafeNode _updates, _busy, _room;
    private readonly string _path;
    private SafeNode? _file;
    private bool _closed, _proven;

    internal UpdateFile(ProvenSetup setup, string path, SafeNode updates, SafeNode busy, SafeNode room, SafeNode file)
    {
        Setup = setup;
        _path = path;
        (_updates, _busy, _room, _file) = (updates, busy, room, file);
    }

    internal ProvenSetup Setup { get; }

    private string Name => Path.GetFileName(_path);

    /// <summary>Takes the whole size on the disk now, so a disk without room says so before anything is downloaded.</summary>
    internal void Reserve() => RandomAccess.SetLength(Writing().Handle, Setup.Size);

    internal void Write(ReadOnlySpan<byte> bytes, long at) => RandomAccess.Write(Writing().Handle, bytes, at);

    /// <summary>True when what is on the disk is exactly the proven file, from here on held so that it stays so.</summary>
    internal async Task<bool> ProveAsync(CancellationToken cancel)
    {
        SafeNode written = Writing();
        RandomAccess.FlushToDisk(written.Handle);
        _closed = true;
        _file = null;
        written.Dispose();
        SafeNode held = await UpdateFolder.HoldAsync(_room, Name, cancel).ConfigureAwait(false);
        _file = held;
        _proven = held.FileId == written.FileId && RandomAccess.GetLength(held.Handle) == Setup.Size && Matches(held, cancel);
        return _proven;
    }

    /// <summary>
    /// The file's path, when it is proven, held, still what that path opens, and alone in its folder, where Windows looks first for files a
    /// program loads. Null otherwise. Asked for just before the start: holding the file keeps nobody from putting another beside it. A
    /// program that runs as the person could still act between this and Windows' own look, but it could as well start a setup of its own.
    /// </summary>
    internal string? PathToStart()
    {
        if (!_proven || _file is not { } held) { return null; }
        try
        {
            SafeFs.OpenChild(_room, Name, directory: false).Dispose();   // refuses a link, which a held file can still be made into
            // the way Windows will find it: by the whole path, whose drive letter can lead elsewhere
            using SafeNode opened = SafeFs.OpenRoot(_path, directory: false);
            if (opened.FileId != held.FileId) { return null; }
            return string.Equals(SafeFs.RealPath(held), _path, StringComparison.OrdinalIgnoreCase) && SafeFs.ListChildren(_room).Count == 1
                ? _path
                : null;
        }
        catch (Exception e) when (UpdateFolder.IsRefused(e)) { return null; }
    }

    /// <summary>Lets the file go and deletes it. What cannot be deleted now stays for <see cref="UpdateFolder.RemoveLeftovers"/>.</summary>
    public void Dispose() => Close(delete: true);

    /// <summary>Lets the file go without deleting it, for a setup that runs from it.</summary>
    internal void LetGo() => Close(delete: false);

    private void Close(bool delete)
    {
        if (_room.Handle.IsClosed) { return; }
        _closed = true;
        _proven = false;
        _file?.Dispose();
        _file = null;
        if (delete) { TryDelete(_room, Name); }
        _room.Dispose();
        if (delete) { TryDelete(_updates, Path.GetFileName(Path.GetDirectoryName(_path)!)); }
        _busy.Dispose();
        _updates.Dispose();
    }

    private SafeNode Writing() =>
        _file is { } file && !_closed ? file : throw new InvalidOperationException("The file is not being written.");

    private bool Matches(SafeNode held, CancellationToken cancel)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(1 << 17);
        try
        {
            long at = 0;
            int read;
            while ((read = RandomAccess.Read(held.Handle, buffer, at)) > 0)
            {
                cancel.ThrowIfCancellationRequested();
                hash.AppendData(buffer, 0, read);
                at += read;
            }
            return at == Setup.Size && CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Setup.Sha256);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static void TryDelete(SafeNode parent, string name)
    {
        try { SafeFs.DeleteChild(parent, name, evenRunning: false); }
        catch (Exception e) when (UpdateFolder.IsRefused(e)) { }
    }
}
