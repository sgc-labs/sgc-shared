// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// The size a test window can really reach (Sgc.TestSupport's ScreenLimits): on a screen smaller than the one a test makes up, as on GitHub's runner (run 47275847789), windows stopped
/// at 788 and 20 window tests failed that passed on the big monitors of the PC they were written on.
/// </summary>
[Trait("Screen", "Size")]
public sealed class ScreenLimitsTests
{
    [Theory]
    [InlineData(96, 1044, 788)]
    [InlineData(144, 1566, 1182)]
    public void TheRunnersScreenIsItsSizeAndTheFrameAtTheWindowsDpi(double dpi, int width, int height)
    {
        Assert.Equal((width, height), ScreenLimits.Limit((8762, 2186), dpi, madeUp: false, emulating: true));
    }

    [Fact]
    public void WindowsOwnLimitIsLeftAloneWhenNothingIsMadeUpAndNothingEmulated()
    {
        Assert.Equal((5844, 1460), ScreenLimits.Limit((5844, 1460), 96, madeUp: false, emulating: false));
        Assert.Equal((1044, 788), ScreenLimits.Limit((1044, 788), 96, madeUp: false, emulating: false));   // and it is never raised for a window on the real screen
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWindowOnAMadeUpScreenMayBeAsBigAsAnyScreenWhateverTheRealOneIs(bool emulating)
    {
        (int w, int h) = ScreenLimits.Limit((1044, 788), 96, madeUp: true, emulating);
        Assert.True(w >= 7680 && h >= 4320, $"{w} x {h}");
    }

    [Fact]
    public void AWindowOnAMadeUpScreenReallyGetsTheSizeTheScreenAllowsWhateverThePcs()
    {
        // 1400 tall is more than the runner's 788: the made-up screen decides, not the real one
        Rect area = new(-10000, -10000, 2000, 1500);
        Sta.Run(() =>
        {
            using IDisposable inThread = ScrollAccess.UseWorkArea(_ => area);
            Window w = new() { Width = 800, Height = 1400, WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left + 10, Top = area.Top + 10, ShowActivated = false };
            w.Show();
            w.UpdateLayout();
            Assert.Equal(1400, w.ActualHeight, 0.5);
            w.Height = 1450;
            w.UpdateLayout();
            Assert.Equal(1450, w.ActualHeight, 0.5);
            w.Close();
        });
    }

    [EmulatedScreenFact]
    public void WhileTheRunnersScreenIsEmulatedAWindowOnTheRealScreenStopsWhereItDid()
    {
        Sta.Run(() =>
        {
            Window w = new() { Width = 800, Height = 600, WindowStartupLocation = WindowStartupLocation.Manual, Left = 50, Top = 50, ShowActivated = false };
            w.Show();
            w.UpdateLayout();
            w.Height = 1400;
            w.UpdateLayout();
            Assert.Equal(788, w.ActualHeight, 0.5);   // the 788 of the runner (run 47275847789)
            w.Close();
        });
    }

    [Fact]
    public void EveryTestFileThatMakesUpAScreenIsRunAgainOnTheRunnersEmulatedSmallOne()
    {
        // tests\check.ps1 runs the classes marked Screen=Size a second time with SGC_EMULATE_SMALL_SCREEN=1; one that makes up a screen and is not marked would never be
        List<string> unmarked = [];
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Repo.Root, "tests"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) || file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)) { continue; }
            if (Path.GetFileName(file) is "ScreenLimits.cs" or "ScreenLimitsTests.cs") { continue; }
            string text = System.IO.File.ReadAllText(file);
            if (text.Contains("UseWorkArea(", StringComparison.Ordinal) && !text.Contains("[Trait(\"Screen\", \"Size\")]", StringComparison.Ordinal)) { unmarked.Add(Path.GetRelativePath(Repo.Root, file)); }
        }
        Assert.True(unmarked.Count == 0, "these make up a screen and are not marked [Trait(\"Screen\", \"Size\")]: " + string.Join(", ", unmarked));
    }
}
