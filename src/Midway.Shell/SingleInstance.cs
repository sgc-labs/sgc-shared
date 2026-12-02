// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Midway.Shell;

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

    private SingleInstance(Mutex? held, EventWaitHandle? show, RegisteredWaitHandle? wait)
    {
        (_lock, _show, _wait) = (held, show, wait);
    }

    /// <summary>
    /// Takes the lock for <paramref name="name"/>, or, when another copy has it, asks that copy to show itself and returns null.
    /// </summary>
    /// <param name="name">The app's name, letters and digits.</param>
    /// <param name="onShowRequested">Called (on a pool thread) when a second copy asks this one to show itself; marshal to the UI thread.</param>
    public static SingleInstance? TryAcquire(string name, Action onShowRequested)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(onShowRequested);
        string lockName = @"Local\" + name;
        string showName = lockName + ".Show";
        Mutex? held = null;
        bool first = true;
        try { held = new Mutex(initiallyOwned: true, lockName, out first); }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { held = null; first = true; }
        if (!first)
        {
            held?.Dispose();
            try { using EventWaitHandle other = EventWaitHandle.OpenExisting(showName); _ = other.Set(); }
            catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException) { /* the first copy is not listening yet */ }
            return null;
        }
        EventWaitHandle? show = null;
        RegisteredWaitHandle? wait = null;
        try
        {
            show = new EventWaitHandle(false, EventResetMode.AutoReset, showName);
            wait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => onShowRequested(), null, Timeout.Infinite, executeOnlyOnce: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException) { /* a second copy then just exits without waking this one */ }
        return new SingleInstance(held, show, wait);
    }

    /// <summary>Lets go of the lock and stops listening.</summary>
    public void Dispose()
    {
        _ = _wait?.Unregister(null);
        _show?.Dispose();
        _lock?.Dispose();
    }
}