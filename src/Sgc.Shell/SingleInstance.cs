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
using System.Runtime.InteropServices;

namespace Sgc.Shell;

/// <summary>
/// One copy of an app at a time. The first copy holds a named lock and listens for a "show yourself" signal; a second copy
/// sends the signal and gets no lock, so it can exit. If another account made the lock's name first, the app runs without the
/// lock (a second copy then simply runs) instead of failing. Names are session-local. The first copy may also listen for its
/// setup's request to close (<see cref="Sgc.Core.AppCloseSignal"/>), which it answers as Close in its tray menu does.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex? _lock;
    private readonly EventWaitHandle? _show;
    private readonly RegisteredWaitHandle? _wait;
    private readonly EventWaitHandle? _close;
    private readonly RegisteredWaitHandle? _closeWait;

    private readonly string? _name;
    private int _disposed;

    private SingleInstance(Mutex? held, EventWaitHandle? show, RegisteredWaitHandle? wait, EventWaitHandle? close, RegisteredWaitHandle? closeWait, string? name)
    {
        (_lock, _show, _wait, _close, _closeWait, _name) = (held, show, wait, close, closeWait, name);
    }

    /// <summary>
    /// Takes the lock for <paramref name="name"/> (letters and digits), or asks the copy holding it to show itself and returns null.
    /// <paramref name="onShowRequested"/> runs on a pool thread; marshal to the UI thread.
    /// </summary>
    public static SingleInstance? TryAcquire(string name, Action onShowRequested) => TryAcquire(name, onShowRequested, onCloseRequested: null, locked: null);

    /// <summary>
    /// The same, and the copy that takes the lock also listens for its setup's request to close (<see cref="Sgc.Core.AppCloseSignal"/>):
    /// <paramref name="onCloseRequested"/> runs on a pool thread; marshal to the UI thread and close as Close in the tray menu does.
    /// </summary>
    public static SingleInstance? TryAcquire(string name, Action onShowRequested, Action onCloseRequested)
    {
        ArgumentNullException.ThrowIfNull(onCloseRequested);
        return TryAcquire(name, onShowRequested, onCloseRequested, locked: null);
    }

    /// <summary>The same, with a test's look at the moment the lock is taken and the copy is not yet listening.</summary>
    internal static SingleInstance? TryAcquire(string name, Action onShowRequested, Action? onCloseRequested, Action? locked)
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
            if (show is not null) { LetTheFirstComeForward(); }
            _ = show?.Set();
            show?.Dispose();
            return null;
        }
        locked?.Invoke();
        RegisteredWaitHandle? wait = show is null ? null : ThreadPool.RegisterWaitForSingleObject(show, (_, _) => onShowRequested(), null, Timeout.Infinite, executeOnlyOnce: false);
        (EventWaitHandle? close, RegisteredWaitHandle? closeWait) = onCloseRequested is null || held is null ? (null, null) : ListenForClose(name, onCloseRequested);   // only the copy holding the lock
        if (held is not null) { lock (s_heldHere) { _ = s_heldHere.Add(lockName); } }
        return new SingleInstance(held, show, wait, close, closeWait, held is null ? null : lockName);
    }

    /// <summary>
    /// Passes on this copy's right to bring a window to the front. The person started this copy, so Windows gave the right to it and not to the copy already open, whose
    /// window would only flash in the taskbar (Microsoft Learn, AllowSetForegroundWindow). Any program, since the first copy's process is not known here; Windows takes
    /// the right back at the person's next key or click. Without the right itself this does nothing.
    /// </summary>
    private static void LetTheFirstComeForward() => _ = (AllowForTest ?? NativeMethods.AllowSetForegroundWindow)(AnyProcess);

    private const uint AnyProcess = 0xFFFFFFFF;   // ASFW_ANY

    /// <summary>A test's stand-in for Windows' call, given the process the right is passed to.</summary>
    [field: ThreadStatic]
    internal static Func<uint, bool>? AllowForTest { get; set; }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AllowSetForegroundWindow(uint process);
    }

    /// <summary>
    /// Makes (or opens) the close signal and listens on it. Made only by the copy that holds the lock, after it took it, so a second copy never answers it.
    /// A request left from before this copy listened is cleared first: only one sent while it runs closes it. If the signal cannot be made or opened
    /// (another account made the name first), the app runs without it and its setup ends it instead.
    /// </summary>
    private static (EventWaitHandle?, RegisteredWaitHandle?) ListenForClose(string name, Action onCloseRequested)
    {
        EventWaitHandle? close = null;
        try
        {
            close = new EventWaitHandle(false, EventResetMode.AutoReset, Sgc.Core.AppCloseSignal.EventName(name));
            _ = close.Reset();
            return (close, ThreadPool.RegisterWaitForSingleObject(close, (_, _) => onCloseRequested(), null, Timeout.Infinite, executeOnlyOnce: false));
        }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            close?.Dispose();
            return (null, null);
        }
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
    /// Stops listening and releases the lock before closing its handle: closing alone does not release an owned mutex, so while a
    /// second copy still has it open the next copy would find it held and exit. Call on the thread that took the lock; elsewhere only
    /// the handle is closed and Windows releases the lock when that thread ends. It waits for a callback that is running, so never call it from
    /// one, and let a callback post to the calling thread (<c>BeginInvoke</c>), not wait for it.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }   // once: the lock cannot be released after its handle is closed
        End(_wait);
        _show?.Dispose();
        End(_closeWait);
        _close?.Dispose();
        if (_lock is not null)
        {
            try { _lock.ReleaseMutex(); }
            catch (ApplicationException) { /* not the thread that took it, or already released: closing the handle is all that is left */ }
            _lock.Dispose();
            lock (s_heldHere) { _ = s_heldHere.Remove(_name!); }
        }
    }

    /// <summary>
    /// Ends a wait, and waits until it has ended and a callback in progress is done, so its event can be closed: closing a handle that is still waited on is undefined
    /// (Microsoft Learn, WaitForMultipleObjects; RegisteredWaitHandle.Unregister).
    /// </summary>
    private static void End(RegisteredWaitHandle? wait)
    {
        if (wait is null) { return; }
        using ManualResetEvent ended = new(false);
        if (wait.Unregister(ended)) { _ = ended.WaitOne(); }
    }
}