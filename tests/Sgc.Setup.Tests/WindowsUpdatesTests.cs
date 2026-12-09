// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Setup;

namespace Sgc.Setup.Tests;

/// <summary>
/// Windows 10 versions 2004 to 22H2 (builds 19041 to 19045) need the updates from update 5007 on; a setup refuses one without them, by number, not as text
/// (the bundle's own condition cannot read the update number).
/// </summary>
public sealed class WindowsUpdatesTests
{
    [Theory]
    [InlineData(19041, 5006, true)]
    [InlineData(19045, 0, true)]
    [InlineData(19045, 999, true)]     // as text "999" sorts after "5007": the reason this is a number
    [InlineData(19045, 5007, false)]
    [InlineData(19045, 6456, false)]
    [InlineData(19040, 1, false)]      // older Windows 10 is refused by the bundle's condition, not here
    [InlineData(19046, 1, false)]
    [InlineData(22631, 1, false)]      // Windows 11
    [InlineData(19045, null, false)]   // the update cannot be read: not refused for it
    [InlineData(null, 1, false)]
    public void OnlyWindows10WithAnUpdateBelowTheFirstFixedOneIsMissingThem(int? build, int? update, bool missing) =>
        Assert.Equal(missing, WindowsUpdates.Missing(build, update));

    [Fact]
    public void ThisPcCanBeRead() => _ = WindowsUpdates.MissingOnThisPc();   // never throws, whatever the registry holds
}
