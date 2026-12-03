// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Shell.Tests;

/// <summary>
/// Issue #175, the shared library's part: the library holds no app's mark, and the scan the apps' checks (<see cref="AssetOwnershipRules"/>) use finds an
/// asset path as it is written and stops at a wildcard or a placeholder.
/// </summary>
public sealed class AssetOwnershipRulesTests
{
    [Fact]
    public void TheSharedLibraryHoldsNoAppsMark() => AssetOwnershipRules.AssertTheLibraryNamesNoAppsAssets("src/Sgc.Core", "src/Sgc.Shell", "tests/Sgc.Core.Tests", "tests/Sgc.Shell.Tests", "tests/Sgc.TestSupport");

    [Theory]
    [InlineData(@"<Resource Include=""..\..\assets\logo-midway\Midway.ico"" />", "midway", "assets/logo-midway/Midway.ico")]
    [InlineData("'assets/logo-midway/lockup*.svg'", "midway", "assets/logo-midway")]
    [InlineData(@"in assets\logo-pj\png\icon-32.png.", "pj", "assets/logo-pj/png/icon-32.png")]
    [InlineData(@"assets\logo-<name>\png", "", "")]
    public void AssetPathsAreFoundAsWrittenAndWildcardsStopThem(string text, string app, string path)
    {
        var found = AssetOwnershipRules.References(text, "x").ToList();
        if (app.Length == 0)
        {
            Assert.Empty(found);
        }
        else
        {
            Assert.Equal((app, path, 1), Assert.Single(found));
        }
    }
}
