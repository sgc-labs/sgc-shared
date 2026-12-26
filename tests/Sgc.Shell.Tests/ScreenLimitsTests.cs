// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// Tests ScreenLimits (Sgc.TestSupport), the size a test window can really reach. On a screen smaller
/// than the one a test makes up, such as GitHub's runner, windows stop at 788.
/// </summary>
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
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
        // and it is never raised for a window on the real screen
        Assert.Equal((1044, 788), ScreenLimits.Limit((1044, 788), 96, madeUp: false, emulating: false));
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
            Window w = new()
            {
                Width = 800,
                Height = 1400,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = area.Left + 10,
                Top = area.Top + 10,
                ShowActivated = false
            };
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
            Window w = new()
            {
                Width = 800,
                Height = 600,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = 50,
                Top = 50,
                ShowActivated = false
            };
            w.Show();
            w.UpdateLayout();
            w.Height = 1400;
            w.UpdateLayout();
            Assert.Equal(788, w.ActualHeight, 0.5);   // the 788 of the runner (run 47275847789)
            w.Close();
        });
    }

    /// <summary>The step that emulates the runner's screen draws at its scaling too,
    /// or it would pass what fails there (three commits did, in December 2026).</summary>
    [EmulatedScreenFact]
    public void WhileTheRunnersScreenIsEmulatedWindowsAreDrawnAtItsScaling()
    {
        Sta.Run(() =>
        {
            Window w = new() { Width = 800, Height = 600 };
            Looks.ShowOutOfSight(w);
            double scale = System.Windows.Media.VisualTreeHelper.GetDpi(w).DpiScaleX;
            w.Close();
            Assert.True(scale is 1,
                $"windows are drawn at {scale:P0}: start this run with the environment variable __COMPAT_LAYER set to "
                    + "DPIUNAWARE, as tests\\check.ps1 does");
        });
    }

    /// <summary>
    /// Test files that call <c>Looks.ShowOutOfSight</c> but are not marked <c>[Trait("Screen", "Size")]</c>.
    /// Each passed on the emulated small screen (<c>check.ps1 -EmulateAll</c>) and asserts nothing size-dependent.
    /// A new file that shows a window must be marked or added here.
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
        "Sgc.Shell.Tests/AppLookTests.cs",   // colours, and which window is in front
        "Sgc.Shell.Tests/BrandWindowTests.cs",
        "Sgc.Shell.Tests/CodeInWordsTests.cs",   // what a screen reader hears
        "Sgc.Shell.Tests/ConfirmWindowTests.cs",
        "Sgc.Shell.Tests/ModalOwnerTests.cs",
        "Sgc.Shell.Tests/OpeningAnnouncementTests.cs",
        "Sgc.Shell.Tests/Design/AppPictureTests.cs",
        "Sgc.Shell.Tests/Design/BannerPictureTests.cs",
        "Sgc.Shell.Tests/Design/BrandControlTests.cs",
        "Sgc.Shell.Tests/Design/BrandLiveTests.cs",
        "Sgc.Shell.Tests/Design/BrandPolishTests.cs",
        "Sgc.Shell.Tests/Design/DisclosureRevealTests.cs",
        "Sgc.Shell.Tests/Design/DisclosureTests.cs",
        "Sgc.Shell.Tests/Design/ElevationTests.cs",
        "Sgc.Shell.Tests/Design/GlyphAndBarPictureTests.cs",
        "Sgc.Shell.Tests/Design/HeroPictureTests.cs",
        "Sgc.Shell.Tests/Design/NoticePictureTests.cs",
        "Sgc.Shell.Tests/Design/PartSheet.cs",
        "Sgc.Shell.Tests/Design/StatTileTests.cs",
        "Sgc.Shell.Tests/Design/TextBoxPaddingTests.cs",
        "Sgc.Shell.Tests/Design/TextBoxSelectionTests.cs",   // a picture of its own size and scale
        "Sgc.Shell.Tests/HistoryViewsTests.cs",
        "Sgc.Shell.Tests/LooksPictureTests.cs",
        "Sgc.Shell.Tests/UnlistedReaderTests.cs",   // what a screen reader hears
        "Sgc.Shell.Tests/WindowCornerWindowTests.cs",   // a made-up screen of its own
        "Sgc.Shell.Tests/XamlWarmUp.cs",
    ];

    /// <summary>
    /// Shared by several test classes to open their windows. A file that names one is looked at as if it showed the window itself.
    /// </summary>
    private static readonly string[] WindowOpeners = ["SetupWindows", "PlacementTestBase", "BarWindows", "ChoiceButtons"];

    private static bool ShowsAWindow(string text) =>
        text.Contains("UseWorkArea(", StringComparison.Ordinal)
        || text.Contains("ShowOutOfSight(", StringComparison.Ordinal)
        || WindowOpeners.Any(name => Regex.IsMatch(text, $@"\b{name}\b"));

    [Fact]
    public void EveryTestFileThatMakesUpAScreenOrShowsAWindowIsRunAgainOnTheRunnersEmulatedSmallOneOrSaysItNeedNotBe()
    {
        // tests\check.ps1 reruns classes marked Screen=Size with SGC_EMULATE_SMALL_SCREEN=1. A file that makes up
        // a screen or shows a window must be marked or listed, or a size-dependent test would fail only on the runner.
        const string Mark = "[Trait(\"Screen\", \"Size\")]";
        string tests = Path.Join(Repo.Root, "tests");
        List<string> unmarked = [];
        List<string> stale = [];
        HashSet<string> seen = [];
        foreach (string file in Repo.SourceFiles(tests, ".cs"))
        {
            if (Path.GetFileName(file) is "ScreenLimits.cs" or "ScreenLimitsTests.cs" or "Looks.cs"
                || WindowOpeners.Contains(Path.GetFileNameWithoutExtension(file)))
            {
                continue;
            }
            string text = System.IO.File.ReadAllText(file);
            if (!ShowsAWindow(text)) { continue; }
            string name = Path.GetRelativePath(tests, file).Replace('\\', '/');
            bool marked = text.Contains(Mark, StringComparison.Ordinal);
            if (NotSizeDependent.Contains(name))
            {
                seen.Add(name);
                if (marked) { stale.Add(name + " (marked now)"); }
            }
            else if (!marked) { unmarked.Add(name); }
        }
        // an entry for a test project that is not in this repository (an app's,
        // in the library's own repository after the split) is not stale
        stale.AddRange(NotSizeDependent.Where(n => Directory.Exists(Path.Join(tests, n.Split('/')[0]))
            && !seen.Contains(n)
            && !stale.Any(s => s.StartsWith(n, StringComparison.Ordinal)))
            .Select(n => n + " (no longer there, or no longer shows a window)"));
        Assert.True(unmarked.Count == 0,
            "these make up a screen or show a window and are neither marked " + Mark + " nor in NotSizeDependent: "
                + string.Join(", ", unmarked));
        Assert.True(stale.Count == 0,
            "NotSizeDependent lists files that are marked now, gone, or show no window: " + string.Join(", ", stale));
    }
}
