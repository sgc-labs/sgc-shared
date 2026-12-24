// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Shell.Tests;

/// <summary>A clock the test moves by hand, so a wait is tested without waiting. Its timers fire once, when <see cref="Advance"/> passes
/// their time.</summary>
internal sealed class ManualClock : TimeProvider
{
    private readonly List<OneShot> _timers = [];
    private TimeSpan _wall;
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _now + _wall;

    /// <inheritdoc />
    public override long GetTimestamp() => _now.UtcTicks;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>Sets the time of day forward or back, which moves no timer.</summary>
    public void SetWall(TimeSpan by) => _wall += by;

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        OneShot timer = new(callback, state) { Due = dueTime == Timeout.InfiniteTimeSpan ? null : _now + dueTime };
        _timers.Add(timer);
        return timer;
    }

    /// <summary>How many timers are still set to fire.</summary>
    public int Set => _timers.Count(t => t.Due is not null);

    /// <summary>Moves the clock on, firing each timer whose time has come.</summary>
    public void Advance(TimeSpan by)
    {
        _now += by;
        foreach (OneShot timer in _timers.ToArray())
        {
            if (timer.Due is { } due && due <= _now)
            {
                timer.Due = null;
                timer.Callback(timer.State);
            }
        }
    }

    private sealed class OneShot(TimerCallback callback, object? state) : ITimer
    {
        public TimerCallback Callback { get; } = callback;
        public object? State { get; } = state;
        public DateTimeOffset? Due { get; set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) =>
            throw new NotSupportedException("The window's hint timer is never changed.");

        public void Dispose() => Due = null;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
