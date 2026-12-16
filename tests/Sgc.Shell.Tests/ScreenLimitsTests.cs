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

    /// <summary>
    /// The test files that show a window out of sight (<c>Looks.ShowOutOfSight</c>) and are not marked <c>[Trait("Screen", "Size")]</c>: each was passed on the emulated small screen
    /// (<c>check.ps1 -EmulateAll</c>) and asserts nothing that depends on how big a window can get. A new file that shows a window has to be marked or added here, so someone decides.
    /// </summary>
    private static readonly string[] NotSizeDependent =
    [
        "Chappaai.App.Tests/XamlWarmUp.cs",
        "PuddleJumper.App.Tests/AccessibleNamesTests.cs",
        "PuddleJumper.App.Tests/AppLookHost.cs",
        "PuddleJumper.App.Tests/ConfirmWindowTests.cs",
        "PuddleJumper.App.Tests/Design/DialogWindowPictureTests.cs",
        "PuddleJumper.App.Tests/Design/RealAboutProgressTests.cs",
        "PuddleJumper.App.Tests/Design/RealMainPicturesTests.cs",
        "PuddleJumper.App.Tests/Design/WordBudgetTests.cs",
        "PuddleJumper.App.Tests/DisclosureOneNameTests.cs",
        "PuddleJumper.App.Tests/DisclosureRevealTests.cs",
        "PuddleJumper.App.Tests/PjBrandStartTests.cs",
        "PuddleJumper.App.Tests/PjSetupNoticeTests.cs",
        "PuddleJumper.App.Tests/RefusalFixesTests.cs",
        "PuddleJumper.App.Tests/ScreenReaderTreeTests.cs",
        "PuddleJumper.App.Tests/SettingsWindowMeteredTests.cs",
        "PuddleJumper.App.Tests/SettingsWindowQuestionTests.cs",
        "PuddleJumper.App.Tests/SettingsWindowReviewTests.cs",
        "PuddleJumper.App.Tests/SettingsWindowTests.cs",
        "PuddleJumper.App.Tests/SettingsWindowWave2Tests.cs",
        "PuddleJumper.App.Tests/WindowLookTests.cs",
        "PuddleJumper.App.Tests/XamlWarmUp.cs",
        "Sgc.Shell.Tests/BrandWindowTests.cs",
        "Sgc.Shell.Tests/ConfirmWindowTests.cs",
        "Sgc.Shell.Tests/ModalOwnerTests.cs",
        "Sgc.Shell.Tests/Design/BrandControlTests.cs",
        "Sgc.Shell.Tests/Design/BrandLiveTests.cs",
        "Sgc.Shell.Tests/Design/BrandPolishTests.cs",
        "Sgc.Shell.Tests/Design/DisclosureRevealTests.cs",
        "Sgc.Shell.Tests/Design/DisclosureTests.cs",
        "Sgc.Shell.Tests/Design/ElevationTests.cs",
        "Sgc.Shell.Tests/Design/HeroPictureTests.cs",
        "Sgc.Shell.Tests/Design/NoticePictureTests.cs",
        "Sgc.Shell.Tests/Design/TextBoxPaddingTests.cs",
        "Sgc.Shell.Tests/HistoryViewsTests.cs",
        "Sgc.Shell.Tests/LooksPictureTests.cs",
        "Sgc.Shell.Tests/XamlWarmUp.cs",
    ];

    [Fact]
    public void EveryTestFileThatMakesUpAScreenOrShowsAWindowIsRunAgainOnTheRunnersEmulatedSmallOneOrSaysItNeedNotBe()
    {
        // tests\check.ps1 runs the classes marked Screen=Size a second time with SGC_EMULATE_SMALL_SCREEN=1; a file that makes up a screen or shows a window and is neither marked nor listed
        // as passed unmarked would never be (a size-dependent test written next year would fail on the runner only)
        const string Mark = "[Trait(\"Screen\", \"Size\")]";
        string tests = Path.Combine(Repo.Root, "tests");
        List<string> unmarked = [];
        List<string> stale = [];
        HashSet<string> seen = [];
        foreach (string file in Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) || file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)) { continue; }
            if (Path.GetFileName(file) is "ScreenLimits.cs" or "ScreenLimitsTests.cs" or "Looks.cs") { continue; }
            string text = System.IO.File.ReadAllText(file);
            if (!text.Contains("UseWorkArea(", StringComparison.Ordinal) && !text.Contains("ShowOutOfSight(", StringComparison.Ordinal)) { continue; }
            string name = Path.GetRelativePath(tests, file).Replace('\\', '/');
            bool marked = text.Contains(Mark, StringComparison.Ordinal);
            if (NotSizeDependent.Contains(name))
            {
                seen.Add(name);
                if (marked) { stale.Add(name + " (marked now)"); }
            }
            else if (!marked) { unmarked.Add(name); }
        }
        // an entry for a test project that is not in this repository (an app's, in the library's own repository after the split) is not stale
        stale.AddRange(NotSizeDependent.Where(n => Directory.Exists(Path.Combine(tests, n.Split('/')[0])) && !seen.Contains(n) &&!stale.Any(s => s.StartsWith(n, StringComparison.Ordinal))).Select(n => n + " (no longer there, or no longer shows a window)"));
        Assert.True(unmarked.Count == 0, "these make up a screen or show a window and are neither marked " + Mark + " nor in NotSizeDependent: " + string.Join(", ", unmarked));
        Assert.True(stale.Count == 0, "NotSizeDependent lists files that are marked now, gone, or show no window: " + string.Join(", ", stale));
    }
}
