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
/// One copy of an app in a session. The first holds a named lock and listens; a second asks it to show itself and gets no lock. If another
/// account made the lock's name first, the app runs without the lock instead of failing.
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

    private SingleInstance(Mutex? held, EventWaitHandle? show, RegisteredWaitHandle? wait, EventWaitHandle? close,
        RegisteredWaitHandle? closeWait, string? name)
    {
        (_lock, _show, _wait, _close, _closeWait, _name) = (held, show, wait, close, closeWait, name);
    }

    /// <summary>Null when another copy holds the lock, which is then asked to show itself.</summary>
    /// <param name="name">Letters and digits.</param>
    /// <param name="onShowRequested">Runs on a pool thread.</param>
    public static SingleInstance? TryAcquire(string name, Action onShowRequested) =>
        TryAcquire(name, onShowRequested, onCloseRequested: null, locked: null);

    /// <summary>The same, and listens for its setup's request to close (<see cref="Sgc.Core.AppCloseSignal"/>).</summary>
    /// <param name="name">Letters and digits.</param>
    /// <param name="onShowRequested">Runs on a pool thread.</param>
    /// <param name="onCloseRequested">Runs on a pool thread; close as Close in the tray menu does.</param>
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
        // made before the lock is tried, so that a second copy always has something to signal; a signal sent early waits
        EventWaitHandle? show = null;
        try { show = new EventWaitHandle(false, EventResetMode.AutoReset, showName); }
        catch (Exception e) when (e is UnauthorizedAccessException
            or WaitHandleCannotBeOpenedException) { /* a second copy then just exits without waking the first */ }
        Mutex? held = null;
        bool first = true;
        try { held = new Mutex(initiallyOwned: true, lockName, out first); }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            held = null;
            first = true;
        }
        // it exists but nobody holds it: it is ours. Not when this program does: a mutex lets the thread that owns it take it again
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
        RegisteredWaitHandle? wait = show is null
            ? null
            : ThreadPool.RegisterWaitForSingleObject(show, (_, _) => onShowRequested(), null, Timeout.Infinite, executeOnlyOnce: false);
        // only the copy holding the lock
        (EventWaitHandle? close, RegisteredWaitHandle? closeWait) = onCloseRequested is null || held is null
            ? (null, null)
            : ListenForClose(name, onCloseRequested);
        if (held is not null) { lock (s_heldHere) { _ = s_heldHere.Add(lockName); } }
        return new SingleInstance(held, show, wait, close, closeWait, held is null ? null : lockName);
    }

    /// <summary>
    /// Passes on the right to come to the front, which Windows gave to the copy the person started: the first one's window would only flash
    /// in the taskbar. To any program, as the first copy's process is not known here; the person's next key or click ends it.
    /// </summary>
    private static void LetTheFirstComeForward() => _ = (AllowForTest ?? NativeMethods.AllowSetForegroundWindow)(AnyProcess);

    private const uint AnyProcess = 0xFFFFFFFF;   // ASFW_ANY

    /// <summary>A test's stand-in for Windows' call.</summary>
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
    /// Clears a request left from before this copy listened. If another account made the signal's name first, the app runs without it and
    /// its setup ends it instead.
    /// </summary>
    private static (EventWaitHandle?, RegisteredWaitHandle?) ListenForClose(string name, Action onCloseRequested)
    {
        EventWaitHandle? close = null;
        try
        {
            close = new EventWaitHandle(false, EventResetMode.AutoReset, Sgc.Core.AppCloseSignal.EventName(name));
            _ = close.Reset();
            return (close,
                ThreadPool.RegisterWaitForSingleObject(close, (_, _) => onCloseRequested(), null,
                    Timeout.Infinite, executeOnlyOnce: false));
        }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            close?.Dispose();
            return (null, null);
        }
    }

    // the locks this program holds (Windows' names are not case sensitive)
    private static readonly HashSet<string> s_heldHere = new(StringComparer.OrdinalIgnoreCase);

    private static bool HeldHere(string lockName)
    {
        lock (s_heldHere) { return s_heldHere.Contains(lockName); }
    }

    /// <summary>Takes a lock nobody holds now, also one an ended copy never let go.</summary>
    private static bool Take(Mutex existing)
    {
        try { return existing.WaitOne(0); }
        catch (AbandonedMutexException) { return true; }
    }

    /// <summary>
    /// Releases the lock before closing its handle, or the next copy could find it held. Call on the thread that took it: elsewhere only
    /// the handle is closed. It waits for a running callback, so never call it from one, and let a callback post to this thread, not wait.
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

    /// <summary>Waits until a callback in progress is done: closing a handle that is still waited on is undefined.</summary>
    private static void End(RegisteredWaitHandle? wait)
    {
        if (wait is null) { return; }
        using ManualResetEvent ended = new(false);
        if (wait.Unregister(ended)) { _ = ended.WaitOne(); }
    }
}