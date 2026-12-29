// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Shell.Tests;

/// <summary>
/// The shared library's part: the library holds no app's mark, and the scan the apps' checks (<see cref="AssetOwnershipRules"/>) use finds
/// an asset path as it is written and stops at a wildcard or a placeholder.
/// </summary>
public sealed class AssetOwnershipRulesTests
{
    [Fact]
    public void TheSharedLibraryHoldsNoAppsMark() =>
        AssetOwnershipRules.AssertTheLibraryNamesNoAppsAssets("src/Sgc.Core", "src/Sgc.Shell", "src/Sgc.Tray", "tests/Sgc.Core.Tests",
            "tests/Sgc.Shell.Tests", "tests/Sgc.TestSupport");

    [Theory]
    [InlineData(@"<Resource Include=""..\..\assets\logo-chappaai\Chappaai.ico"" />", "chappaai", "assets/logo-chappaai/Chappaai.ico")]
    [InlineData("'assets/logo-chappaai/lockup*.svg'", "chappaai", "assets/logo-chappaai")]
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
