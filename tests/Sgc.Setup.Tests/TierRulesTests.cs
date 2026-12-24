// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Setup.Tests;

/// <summary>Issue sgc-labs/sgc-shared#192: every test file here that opens windows has the window mark (<see cref="TierRules"/>), so
/// tests\fast.ps1 leaves it to the full check.</summary>
public sealed class TierRulesTests
{
    [Fact]
    public void EveryTestFileThatOpensWindowsIsMarkedSo() => TierRules.AssertWindowTestsAreMarked("tests/Sgc.Setup.Tests");
}
