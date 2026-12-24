// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>On Windows 11 the tip is Windows' own but for the time the pointer is on the icon, so the icon's name has the state.</summary>
public sealed class TrayTipTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(20);

    [Fact]
    public void TheCardTakesWindowsTipOnlyWhileThePointerIsThere() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool there = true;
        int looks = 0;
        List<bool> told = [];
        TrayTip? tip = null;
        using TrayTip made = tip = new(() => { looks++; return there; }, () => told.Add(tip!.IsWindowsOwn), windows11: true, Soon);
        Assert.True(made.IsWindowsOwn);
        made.PointerMoved();
        made.PointerMoved();
        Assert.True(Sta.Until(() => looks > 2));
        Assert.Equal([false], told);

        there = false;
        Assert.True(Sta.Until(() => made.IsWindowsOwn));
        Assert.Equal([false, true], told);

        there = true;
        made.PointerMoved();
        Assert.Equal([false, true, false], told);
    });

    [Fact]
    public void OnWindows10TheTipIsNeverWindowsOwn() => Sta.Run(() =>
    {
        int told = 0;
        using TrayTip tip = new(() => true, () => told++, windows11: false, Soon);
        tip.PointerMoved();
        Assert.False(tip.IsWindowsOwn);
        Assert.Equal(0, told);
    });

    [Fact]
    public void TheAppsNameIsSaidOnce() => Sta.Run(() =>
    {
        using TrayTip ten = new(() => false, () => { }, windows11: false, Soon);
        using TrayTip eleven = new(() => false, () => { }, windows11: true, Soon);
        Assert.Equal("Sample App - Stopped", ten.WordsOf("Sample App - Stopped", "Sample App"));
        Assert.Equal("Stopped", eleven.WordsOf("Sample App - Stopped", "Sample App"));
    });
}
