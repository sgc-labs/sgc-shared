// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Reflection;
using System.Windows;

namespace Sgc.Shell.Tests;

/// <summary>What <see cref="LookWatcher"/> does when Windows' look may have changed.</summary>
[Trait("Tier", "Window")]
public sealed class LookWatcherTests
{
    private static Delegate[] ParameterListeners()
    {
        FieldInfo? f = typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged),
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(f);
        return (f.GetValue(null) as Delegate)?.GetInvocationList() ?? [];
    }

    [Fact]
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out
    public void TheLookWatcherCallsBackAtOnceAndOnceMoreAfterTheColoursSettle() => Sta.Run(() =>
    {
        int calls = 0;
        using LookWatcher watcher = new(System.Windows.Threading.Dispatcher.CurrentDispatcher, () => calls++);
        Delegate[] mine = [.. ParameterListeners().Where(d => ReferenceEquals(d.Target, watcher))];
        Assert.Single(mine);
        _ = mine[0].DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation)));   // not one it follows
        Assert.False(Sta.Until(() => calls > 0, TimeSpan.FromSeconds(2)));
        _ = mine[0].DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
        Assert.True(Sta.Until(() => calls == 1));
        Assert.True(Sta.Until(() => calls == 2));   // a second later: the system's colours settle after the message
        Assert.False(Sta.Until(() => calls > 2, TimeSpan.FromSeconds(2)));
    });

    [Fact]
    public void TheLookWatcherStopsListeningAndNeverCallsBackAfterDispose() => Sta.Run(() =>
    {
        int calls = 0;
        LookWatcher watcher = new(System.Windows.Threading.Dispatcher.CurrentDispatcher, () => calls++);
        Delegate[] before = [.. ParameterListeners().Where(d => ReferenceEquals(d.Target, watcher))];
        Assert.Single(before);
        _ = before[0].DynamicInvoke(null, new PropertyChangedEventArgs(nameof(SystemParameters.HighContrast)));
        watcher.Dispose();                           // with its call-backs still waiting
        Assert.DoesNotContain(ParameterListeners(), d => ReferenceEquals(d.Target, watcher));
        Assert.False(Sta.Until(() => calls > 0, TimeSpan.FromSeconds(2)));
        watcher.Dispose();                           // twice is harmless
    });
}
