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
namespace Sgc.Shell;

/// <summary>
/// One copy of an app at a time. The first copy holds a named lock and listens for a "show yourself" signal; a second copy
/// sends the signal and gets no lock, so it can exit. If another account made the lock's name first, the app runs without the
/// lock (a second copy then simply runs) instead of failing. Names are session-local.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex? _lock;
    private readonly EventWaitHandle? _show;
    private readonly RegisteredWaitHandle? _wait;

    private readonly string? _name;
    private int _disposed;

    private SingleInstance(Mutex? held, EventWaitHandle? show, RegisteredWaitHandle? wait, string? name)
    {
        (_lock, _show, _wait, _name) = (held, show, wait, name);
    }

    /// <summary>
    /// Takes the lock for <paramref name="name"/>, or, when another copy has it, asks that copy to show itself and returns null.
    /// </summary>
    /// <param name="name">The app's name, letters and digits.</param>
    /// <param name="onShowRequested">Called (on a pool thread) when a second copy asks this one to show itself; marshal to the UI thread.</param>
    public static SingleInstance? TryAcquire(string name, Action onShowRequested) => TryAcquire(name, onShowRequested, locked: null);

    /// <summary>The same, with a test's look at the moment the lock is taken and the copy is not yet listening.</summary>
    internal static SingleInstance? TryAcquire(string name, Action onShowRequested, Action? locked)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(onShowRequested);
        string lockName = @"Local\" + name;
        string showName = lockName + ".Show";
        // the signal is made (or opened) before the lock is tried: a second copy can then never find the lock held with nothing to signal, and a signal sent
        // before the first copy listens waits for it
        EventWaitHandle? show = null;
        try { show = new EventWaitHandle(false, EventResetMode.AutoReset, showName); }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { /* a second copy then just exits without waking the first */ }
        Mutex? held = null;
        bool first = true;
        try { held = new Mutex(initiallyOwned: true, lockName, out first); }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { held = null; first = true; }
        // it exists but nobody holds it (a copy let go while another still had it open): it is ours. Not when this program holds it already: a mutex lets the thread
        // that owns it take it again, so the wait would say yes to a second copy in the same program
        if (!first && held is not null && !HeldHere(lockName) && Take(held)) { first = true; }
        if (!first)
        {
            held?.Dispose();
            _ = show?.Set();
            show?.Dispose();
            return null;
        }
        locked?.Invoke();
        RegisteredWaitHandle? wait = show is null ? null : ThreadPool.RegisterWaitForSingleObject(show, (_, _) => onShowRequested(), null, Timeout.Infinite, executeOnlyOnce: false);
        if (held is not null) { lock (s_heldHere) { _ = s_heldHere.Add(lockName); } }
        return new SingleInstance(held, show, wait, held is null ? null : lockName);
    }

    private static readonly HashSet<string> s_heldHere = new(StringComparer.OrdinalIgnoreCase);   // the locks this program holds (Windows' names are not case sensitive)

    private static bool HeldHere(string lockName)
    {
        lock (s_heldHere) { return s_heldHere.Contains(lockName); }
    }

    /// <summary>Takes a lock that exists, if nobody holds it now. One a copy left without letting go (it ended) is taken too: Windows hands it over as abandoned.</summary>
    private static bool Take(Mutex existing)
    {
        try { return existing.WaitOne(0); }
        catch (AbandonedMutexException) { return true; }
    }

    /// <summary>
    /// Lets go of the lock and stops listening. The lock is released before its handle is closed: closing a handle does not release a mutex its thread owns, so
    /// while any other handle keeps the lock alive (a second copy between opening it and giving up) a copy started next would find it still held and exit. Call it on
    /// the thread that took the lock; from another thread only the handle is closed (Windows releases the lock when that thread ends).
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }   // once: the lock cannot be released after its handle is closed
        _ = _wait?.Unregister(null);
        _show?.Dispose();
        if (_lock is not null)
        {
            try { _lock.ReleaseMutex(); }
            catch (ApplicationException) { /* not the thread that took it, or already released: closing the handle is all that is left */ }
            _lock.Dispose();
            lock (s_heldHere) { _ = s_heldHere.Remove(_name!); }
        }
    }
}