// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.TestSupport;
using Xunit;

namespace Sgc.Shell.Tests;

/// <summary>Window tests are never seen (issue sgc-labs/Chappaai#280): the thread a test body runs on is on a desktop of its own unless the windows were asked for.</summary>
public class HiddenDesktopTests
{
    [Fact]
    public void ATestBodyRunsOnTheHiddenDesktopAndItsCallerDoesNot()
    {
        bool here = false;
        Sta.Run(() => here = HiddenDesktop.IsHere);
        Assert.Equal(HiddenDesktop.Wanted, here);
        Assert.False(HiddenDesktop.IsHere);
    }
}
