// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Diagnostics;
using System.IO;

namespace Sgc.Setup.Tests;

/// <summary>
/// The setup window runs on .NET Framework 4.8, the framework the setup programs ship on: Sgc.Setup.Net48Run, built from the same
/// sources for 4.8, loads the family's look, shows every screen of every job in every set and draws each at 100% and 150%. The rest of this
/// project's tests run the .NET 11 build; this is the one that runs the build that ships.
/// </summary>
[Trait("Tier", "Slow")]
public sealed class Net48RunTests
{
#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif

    // Use the runner built in this test's configuration, not the other one or a publish folder: tests/check.ps1 builds both
    // in turn, so the newest runner under bin may not be the one these tests were built with.
    private static string Runner()
    {
        string runner = Path.Join(Repo.File("tests/Sgc.Setup.Net48Run/bin"), Configuration, "net48", "Sgc.Setup.Net48Run.exe");
        Assert.True(File.Exists(runner),
            $"Sgc.Setup.Net48Run is not built in {Configuration} ({runner}): build the solution (tests/check.ps1 does)");
        return runner;
    }

    /// <summary>
    /// The runner is built with the shared props, as every app's setup program is (src/Sgc.SetupProgram.props), and the .NET SDK keeps the
    /// shared file as written: the configuration beside every built runner names .NET Framework 4 (v4.0) and no sku. That is all this
    /// proves: that such a program then starts on 4.6.2 or 4.7.2, where its own check speaks and .NET's message never shows, is proven only
    /// on the Windows 10 LTSC 1809 test machine. That the build refuses one with a sku is SetupProgramTests.
    /// </summary>
    [Fact]
    public void TheBuiltSetupProgramsConfigNamesNoSku()
    {
        string[] built = [.. Directory.EnumerateFiles(Repo.File("tests/Sgc.Setup.Net48Run/bin"), "Sgc.Setup.Net48Run.exe",
            SearchOption.AllDirectories)];
        Assert.Contains(Runner(), built);
        Assert.All(built, SetupProgramConfig.AssertBuiltProgramNamesDotNetFramework4AndNoSku);
    }

    /// <summary>
    /// The runner carries the manifest every app's setup program ships with (src/app.manifest), so its pictures are drawn as the shipped
    /// program draws: per-monitor DPI aware, version 2, where Windows hands it each screen's own scale and stretches nothing.
    /// </summary>
    [Fact]
    public void TheRunnerSaysItIsPerMonitorDpiAwareAsTheShippedSetupProgramDoes() =>
        ProgramManifest.AssertProgramDeclaresPerMonitorDpiAwarenessVersionTwo(Runner());

    // runs the runner with these arguments, within a time limit, and gives its exit code, what it wrote, and what it wrote as errors
    private static async Task<(int Code, string Output, string Errors)> Run(TimeSpan limit, params string[] args)
    {
        ProcessStartInfo start = new(Runner())
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string a in args) { start.ArgumentList.Add(a); }
        using Process run = Process.Start(start)!;
        Task<string> output = run.StandardOutput.ReadToEndAsync(), errors = run.StandardError.ReadToEndAsync();
        using CancellationTokenSource stop = new(limit);
        try { await run.WaitForExitAsync(stop.Token); }
        catch (OperationCanceledException)
        {
            run.Kill(entireProcessTree: true);
            Assert.Fail($"the 4.8 run ({string.Join(' ', args)}) did not end in {limit.TotalSeconds} seconds: it was left running");
        }
        return (run.ExitCode, await output, await errors);
    }

    [Fact]
    public async Task TheSetupWindowRunsOnDotNetFramework48AndShowsEveryScreenInEverySet()
    {
        string folder = Path.Join(Path.GetTempPath(), "sgc-net48-run-" + Guid.NewGuid().ToString("N"));
        try
        {
            (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(4), "--out", folder);
            Assert.True(code == 0, $"the 4.8 run ended with {code}: {output}{errors}");
            Assert.StartsWith(".NET Framework 4.8", output, StringComparison.Ordinal);
            // and each job Windows refused its permission, each needing a restart, five Windows Installer refused, and one whose files the
            // restart takes, in each set
            int screens = (SampleSetup.Screens.Count + SampleSetup.BegunScreens.Count
                + SampleSetup.RemovalScreens.Count + 4 + 4 + 5 + 1) * 3;
            Assert.Contains($"drew {screens} screens", output, StringComparison.Ordinal);
            // in each set: Ready to install, Ready to repair and files lost at 225% text, and Learn more open
            Assert.Contains("drew 12 more at 225% text or with Learn more open", output, StringComparison.Ordinal);
            // in each set: the app not opened, not opened yet, Settings not opened
            Assert.Contains("drew 9 where what a button opens was not opened", output, StringComparison.Ordinal);
            // each screen at 100% and 150%; the 225% ones at 100%; Learn more open at both; the three not opened at both
            Assert.Equal((screens * 2) + (3 * (3 + 2)) + (3 * 3 * 2), Directory.GetFiles(folder, "*.png").Length);
            foreach (string set in new[] { "light", "dark", "high-contrast" })
            {
                Assert.True(File.Exists(Path.Join(folder, $"setup-done-install-{set}-not-opened.png")));
                Assert.True(File.Exists(Path.Join(folder, $"setup-done-install-{set}-not-opened-yet-150.png")));
                Assert.True(File.Exists(Path.Join(folder, $"setup-refused-windowsupdates-{set}-not-opened-150.png")));
                Assert.True(File.Exists(Path.Join(folder, $"setup-ready-install-{set}-225.png")));
                Assert.True(File.Exists(Path.Join(folder, $"setup-ready-repair-{set}-225.png")));
                Assert.True(File.Exists(Path.Join(folder, $"setup-ready-install-{set}-open-150.png")));
                foreach (string job in new[] { "install", "update", "repair", "remove" })
                {
                    Assert.True(File.Exists(Path.Join(folder, $"setup-failed-{job}-{set}-blocked-150.png")));
                    Assert.True(File.Exists(Path.Join(folder, $"setup-done-{job}-{set}-restart-150.png")));
                }
                Assert.True(File.Exists(Path.Join(folder, $"setup-failed-install-begun-{set}-busy-150.png")));
                Assert.True(File.Exists(Path.Join(folder, $"setup-failed-update-begun-open-{set}-busy-150.png")));
                Assert.True(File.Exists(Path.Join(folder, $"setup-failed-update-begun-open-{set}-policy-150.png")));
            }
        }
        finally
        {
            if (Directory.Exists(folder)) { Directory.Delete(folder, recursive: true); }
        }
    }

    /// <summary>The end of a removal reaches a screen reader that WPF on .NET Framework 4.8 has lost from its list of listeners,
    /// as it did NVDA while setup opened.</summary>
    [Fact]
    public async Task AScreenReaderThatWpfLostHearsThatTheAppIsRemoved()
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), "--unlisted");
        Assert.True(code == 0, $"the 4.8 run ended with {code}: {output}{errors}");
        Assert.StartsWith("unlisted \""
            + SetupScreens.For(SetupStep.Done, SetupJob.Remove, SetupRefusal.None, SampleSetup.Facts.Words).Page.Headline,
            output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The setup fails closed: wherever the window or the setup fails, Burn is told a failure, never success, and the program ends. Burn
    /// takes a setup that ends without quitting as a success (exit code 0), so a crash must never get that far. Run with a stand-in for
    /// Burn on .NET Framework 4.8, as it ships, which calls back one call at a time on one thread, hears a cancel when the job begins and
    /// at its progress report, refuses to apply under no window or one that is gone, and marks a quit that comes while a job it accepted is
    /// still running ("under-job", which no case may show). A removal goes on without its window, under a hidden one of Windows' own: the
    /// person asked for it, and nothing about it needs the window. A quiet or passive run goes on as asked, window or not. When the
    /// window's thread ends without its windows closing while a screen is on show (ready, done), the run still ends, with the code of what
    /// happened. When Windows ends the session (WPF closes the windows), the run is cancelled: before the plan is done nothing is applied,
    /// and a job that has started is rolled back by Burn and ends through it, never under it. A cancel stays a cancel: on Checking however
    /// late Burn reports what it found, and with Go pressed after it. Burn refusing the plan ends the run as a failure.
    /// Copying the setup's files (layout) shows no screens about installing.
    /// </summary>
    [Theory]
    [InlineData("Install Full new --fault application", "quit 1621 plan none apply none notices 1")]
    [InlineData("Install Full new --fault window", "quit 1621 plan none apply none notices 1")]
    [InlineData("Install Full new --fault run", "quit 1621 plan none apply none notices 1")]
    [InlineData("Install Full new --fault window --notice-fails", "quit 1621 plan none apply none notices 1")]
    [InlineData("Install Full new --fault ready", "quit 1621 plan none apply none notices 1")]
    [InlineData("Install Full new --press --fault done", "quit 0 plan Install apply handle notices 0")]
    [InlineData("Install Full new --end ready", "quit 1602 plan none apply none notices 0")]
    [InlineData("Install Full new --press --end working --hold plan", "quit 1602 plan Install apply none notices 0")]
    [InlineData("Install Full new --press --end working --hold apply", "quit 1602 plan Install apply handle notices 0")]
    [InlineData("Install Full new --cancel-on-checking", "quit 1602 plan none apply none notices 0")]
    [InlineData("Install Passive new --cancel-on-checking", "quit 1602 plan none apply none notices 0")]
    [InlineData("Install Full new --cancel-then-go", "quit 1602 plan none apply none notices 0")]
    [InlineData("Install Full new --press --plan-fails", "quit 1603 plan none apply none notices 0")]
    [InlineData("Uninstall Full installed --fault application", "quit 0 plan Uninstall apply handle notices 0")]
    [InlineData("Uninstall Full installed --fault window", "quit 0 plan Uninstall apply handle notices 0")]
    [InlineData("Uninstall Full installed --fault run", "quit 0 plan Uninstall apply handle notices 0")]
    [InlineData("Uninstall Full installed --fault ready", "quit 0 plan Uninstall apply handle notices 0")]
    [InlineData("Uninstall Full installed --end ready", "quit 1602 plan none apply none notices 0")]
    [InlineData("Uninstall Full installed --press --end working --hold apply", "quit 1602 plan Uninstall apply handle notices 0")]
    [InlineData("Uninstall Full installed --cancel-on-checking", "quit 1602 plan none apply none notices 0")]
    [InlineData("Install None new --fault detect", "quit 1603 plan none apply none notices 0")]
    [InlineData("Install None new --plan-fails", "quit 1603 plan none apply none notices 0")]
    [InlineData("Install None new --fault application", "quit 0 plan Install apply handle notices 0")]
    [InlineData("Uninstall None installed --fault application", "quit 0 plan Uninstall apply handle notices 0")]
    [InlineData("Repair Passive installed --fault run", "quit 0 plan Repair apply handle notices 0")]
    [InlineData("Layout Full new", "quit 0 plan Layout apply handle notices 0")]
    [InlineData("Install None new", "quit 0 plan Install apply handle notices 0")]

    public async Task TheSetupFailsClosedWhereverItFails(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    // what /? shows, as the runner writes it: the title, then the text with each line break as |
    private const string Told =
        "Sample App: You can start this setup with these options:||/repair: repairs the app|/uninstall: removes the app|/passive: shows "
        + "progress, with no questions|/quiet: shows nothing|/log file: writes what the setup does to that file|/layout folder: copies the "
        + "setup's files into that folder||With none, the setup installs or updates the app, or repairs it if this version is installed.\"";

    /// <summary>
    /// <c>/?</c> (Burn's Help) shows the options the setup takes in Windows' own message box, titled with the app's name, and ends with 0:
    /// nothing is looked at, planned or changed, and the window is never begun. A quiet run shows nothing. Copying the setup's files
    /// (<c>/layout</c>) never shows the window, not even while Burn looks at the PC: its screens are about installing.
    /// The window is still made, since Burn applies only with one.
    /// </summary>
    [Theory]
    [InlineData("Help Full new --shown", "quit 0 plan none apply none notices 1 never-shown told \"" + Told)]
    [InlineData("Help Passive installed --shown", "quit 0 plan none apply none notices 1 never-shown told \"" + Told)]
    [InlineData("Help None new --shown", "quit 0 plan none apply none notices 0 never-shown")]
    [InlineData("Help Full new --shown --release absent", "quit 0 plan none apply none notices 1 no-window never-shown told \"" + Told)]
    [InlineData("Layout Full new --shown", "quit 0 plan Layout apply handle notices 0 never-shown")]
    [InlineData("Layout Passive new --shown", "quit 0 plan Layout apply handle notices 0 never-shown")]
    [InlineData("Install Full new --press --fault done --shown", "quit 0 plan Install apply handle notices 0 shown")]
    public async Task HelpShowsTheOptionsAndALayoutNeverShowsTheWindow(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>
    /// The person says no to Windows' permission prompt (Burn ends the job with ERROR_INSTALL_USEREXIT, exit code 1602). Someone is there
    /// to read the outcome, so even a passive run, which closes itself only when its job is done, shows its cancelled screen and waits for
    /// Close: an app that starts its own removal passive (sgc-labs/PuddleJumper's "Remove Puddle Jumper") would otherwise end with no word
    /// that the app is still installed. A failed job is shown the same way. A quiet run shows nothing, as asked.
    /// </summary>
    [Theory]
    [InlineData("Uninstall Passive installed --refuse-elevation", "quit 1602 plan Uninstall apply handle notices 0 page")]
    [InlineData("Uninstall Passive installed --job-ends failed",
        "quit 1603 plan Uninstall apply handle notices 0 last Failed Close \"Sample App was not removed\"")]
    [InlineData("Install Passive new --job-ends failed",
        "quit 1603 plan Install apply handle notices 0 last Failed TryAgain \"Sample App was not installed\"")]
    [InlineData("Uninstall Full installed --press --refuse-elevation", "quit 1602 plan Uninstall apply handle notices 0 page")]
    [InlineData("Install Passive new --refuse-elevation", "quit 1602 plan Install apply handle notices 0 page")]
    [InlineData("Uninstall None installed --refuse-elevation", "quit 1602 plan Uninstall apply handle notices 0 no-page")]
    public async Task ANoToWindowsPermissionPromptOrAFailureIsShownEvenInAPassiveRun(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>
    /// On a Cancel during the job, Burn rolls back and asks at the rollback whether to cancel.
    /// The answer must be no, or the PC is left half-changed.
    /// </summary>
    [Theory]
    [InlineData("Repair Full installed --press --job-ends cancelled --cancel-before-rollback --program-there")]
    [InlineData("Repair Full installed --press --job-ends failed --cancel-before-rollback")]
    public async Task ACancelDuringTheJobNeverCancelsTheRollback(string how)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.EndsWith(" rollback-cancel False", output.Trim());
    }

    /// <summary>
    /// An update or a repair stopped once Windows began changing the PC: the app's installer may have closed the app, so the last
    /// page has its own words and, when the app's program is there, "Open" as its primary button (the run presses Close: Open would start a
    /// program). A no to Windows' permission prompt comes before anything changed, so its page stands; an install keeps its page, and a
    /// removal's offers Open only when the program is there. A failed or stopped install, update or repair offers Try again,
    /// and pressing it runs the job again from the start.
    /// </summary>
    [Theory]
    [InlineData("Repair Full installed --press --job-ends cancelled --program-there",
        "quit 1602 plan Repair apply handle notices 0 last Cancelled Open \"The repair was stopped\"")]
    [InlineData("Repair Full installed --press --job-ends failed --program-there",
        "quit 1603 plan Repair apply handle notices 0 last Failed Open \"Sample App was not repaired\"")]
    [InlineData("Repair Full installed --press --job-ends failed --cancel-before-rollback --program-there",
        "quit 1603 plan Repair apply handle notices 0 last Failed Open \"Sample App was not repaired\" rollback-cancel False")]
    [InlineData("Repair Full installed --press --job-ends cancelled",
        "quit 1602 plan Repair apply handle notices 0 last Cancelled TryAgain \"The repair was stopped\"")]
    [InlineData("Repair Full installed --press --refuse-elevation --program-there",
        "quit 1602 plan Repair apply handle notices 0 page last Cancelled TryAgain \"Nothing was changed\"")]
    [InlineData("Install Full new --press --job-ends cancelled --program-there",
        "quit 1602 plan Install apply handle notices 0 last Cancelled TryAgain \"Nothing was changed\"")]
    [InlineData("Uninstall Full installed --press --refuse-elevation --program-there",
        "quit 1602 plan Uninstall apply handle notices 0 page last Cancelled Open \"Nothing was changed\"")]
    [InlineData("Uninstall Full installed --press --job-ends cancelled --program-there",
        "quit 1602 plan Uninstall apply handle notices 0 last Cancelled Open \"Sample App was not removed\"")]
    [InlineData("Uninstall Full installed --press --job-ends failed --program-there",
        "quit 1603 plan Uninstall apply handle notices 0 last Failed Open \"Sample App was not removed\"")]
    [InlineData("Uninstall Full installed --press --job-ends failed",
        "quit 1603 plan Uninstall apply handle notices 0 last Failed Close \"Sample App was not removed\"")]
    [InlineData("Install Full new --press --job-ends failed --try-again",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is installed\" first Failed TryAgain Close")]
    [InlineData("Install Full new --press --job-ends cancelled --try-again",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is installed\" first Cancelled TryAgain Close")]
    [InlineData("Uninstall Full installed --press --job-ends failed --try-again",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" first Failed Close None TryAgain")]
    [InlineData("Uninstall Full installed --press --job-ends failed --program-there --try-again",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" first Failed Open Close TryAgain")]
    // asked for on the repair page, a removal is tried again as a removal, though the setup was started as an install
    [InlineData("Install Full installed --ask-remove --press --job-ends failed --try-again",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" first Failed Close None TryAgain")]
    [InlineData("Install Full new --detect-fails --try-again",
        "quit 1602 plan none apply none notices 0 last Ready Go \"Install Sample App?\" first Failed TryAgain Close")]
    [InlineData("Install Full new --detect-fails --try-again --press",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is installed\" first Failed TryAgain Close")]
    // the app's words are asked for again as the removal is asked, as a job is tried again and as the last page opens; words that break the
    // rules, or a look that fails, leave the ones on show
    [InlineData("Install Full installed --ask-remove --press --program-there --words new",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed now\" words-asked 2")]
    [InlineData("Install Full installed --ask-remove --press --program-there --words bad",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" words-asked 2")]
    [InlineData("Install Full installed --ask-remove --press --program-there --words no-earlier",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" words-asked 2")]
    [InlineData("Install Full installed --ask-remove --press --program-there --words throws",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" words-asked 2")]
    [InlineData("Install Full new --press --job-ends failed --try-again --words new",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is installed now\" first "
            + "Failed TryAgain Close words-asked 3")]
    [InlineData("Install Full new --press --program-there --words new",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is installed now\" words-asked 1")]
    // a passive run closes by itself, but one that the app started not on a last page that a person has to have seen
    [InlineData("Uninstall Passive installed --program-there --words new",
        "quit 0 plan Uninstall apply handle notices 0 last none words-asked 1")]
    [InlineData("Uninstall Passive installed --program-there --words stays",
        "quit 0 plan Uninstall apply handle notices 0 last none words-asked 1")]
    [InlineData("Uninstall Passive installed --by-app --program-there --words stays",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed now\" words-asked 1")]
    [InlineData("Uninstall Passive installed --by-app --program-there --words new",
        "quit 0 plan Uninstall apply handle notices 0 last none words-asked 1")]
    [InlineData("Uninstall Passive installed --by-app --program-there --words stays --upgrade",
        "quit 0 plan Uninstall apply handle notices 0 last none words-asked 1")]
    [InlineData("Uninstall None installed --program-there --words stays",
        "quit 0 plan Uninstall apply handle notices 0 last none words-asked 1")]
    [InlineData("Install Full new --press --job-ends failed --try-again --then-detect-fails",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is installed\" first Failed TryAgain Close")]
    [InlineData("Uninstall Full installed --detect-fails",
        "quit -2147467259 plan none apply none notices 0 last Failed Close \"Sample App was not removed\"")]
    [InlineData("Repair Full installed --detect-fails",
        "quit -2147467259 plan none apply none notices 0 last Failed TryAgain \"Sample App was not repaired\"")]
    public async Task AnUpdateOrRepairStoppedOnceWindowsBeganChangingThePcOffersToOpenTheApp(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>
    /// A Cancel while the package works stops it, also after Try again. One not picked up before the package's closing step begins, or
    /// pressed after that, comes too late: the job ends as done, with the app installed, and the button is off. Passed on then, Burn would
    /// uninstall what it had just installed, and an update has already taken the earlier release off.
    /// </summary>
    [Theory]
    [InlineData("Install Full older --press --package-works never",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" cancelled-at none button on off")]
    [InlineData("Install Full older --press --package-works committed",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" cancelled-at none button on off")]
    [InlineData("Install Full new --press --package-works committed",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is installed\" cancelled-at none button on off")]
    [InlineData("Repair Full installed --press --package-works committed",
        "quit 0 plan Repair apply handle notices 0 last Done Open \"Sample App is repaired\" cancelled-at none button on off")]
    [InlineData("Uninstall Full installed --press --package-works committed",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" cancelled-at none button off off")]
    [InlineData("Install Full older --press --package-works closing",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" cancelled-at none button on off")]
    [InlineData("Install Full older --press --package-works done",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" cancelled-at none button on off")]
    [InlineData("Install Full older --press --package-works unsaid",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" cancelled-at none button on on")]
    [InlineData("Install Full new --press --package-works done",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is installed\" cancelled-at none button on off")]
    [InlineData("Repair Full installed --press --package-works done",
        "quit 0 plan Repair apply handle notices 0 last Done Open \"Sample App is repaired\" cancelled-at none button on off")]
    [InlineData("Uninstall Full installed --press --package-works done",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" cancelled-at none button off off")]
    // what a removal deletes is not put back, so it can be stopped only before its package begins
    [InlineData("Uninstall Full installed --press --package-works working",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" cancelled-at none button off off")]
    [InlineData("Uninstall Passive installed --package-works working",
        "quit 0 plan Uninstall apply handle notices 0 last none cancelled-at none button off off")]
    [InlineData("Uninstall Full installed --press --package-works working --line",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\" cancelled-at none button off off "
            + "cancelling-unsaid cancelling-unsaid")]
    [InlineData("Install Full older --press --package-works working",
        "quit 1602 plan Install apply handle notices 0 last Cancelled TryAgain \"The update was stopped\" "
            + "cancelled-at package-works button on none")]
    [InlineData("Install Full older --press --package-works working --try-again",
        "quit 1602 plan Install apply handle notices 0 last Cancelled TryAgain \"The update was stopped\" cancelled-at package-works "
            + "button on none first Cancelled TryAgain Close")]
    [InlineData("Install Full older --press --package-works working --try-again --then-fails",
        "quit 1603 plan Install apply handle notices 0 last Failed TryAgain \"Sample App was not updated\" cancelled-at package-works "
            + "button on none first Cancelled TryAgain Close")]
    public async Task ACancelOnceThePackageClosesUndoesNothing(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>The window says that it is cancelling only for a press that can stop the job: one just before the closing step that was not
    /// passed on is taken back, and a later one is never said.</summary>
    [Theory]
    [InlineData("Install Full older --press --package-works never --line",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" cancelled-at none button on off "
            + "cancelling-unsaid cancelling-unsaid")]
    [InlineData("Install Full older --press --package-works closing --line",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" cancelled-at none button on off "
            + "cancelling-unsaid cancelling-said cancelling-unsaid")]
    [InlineData("Install Full older --press --package-works committed --line",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" cancelled-at none button on off "
            + "cancelling-unsaid cancelling-unsaid")]
    [InlineData("Install Full older --press --package-works working --line",
        "quit 1602 plan Install apply handle notices 0 last Cancelled TryAgain \"The update was stopped\" cancelled-at package-works "
            + "button on none cancelling-said")]
    public async Task OnlyACancelThatCanStopTheJobIsSaid(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>
    /// Burn's shutdown goes on only once its answer to the setup's <c>Quit</c> has come, as it closes the pipe the answer goes through, and
    /// at once when it is there already. An answer that never comes holds it for 5 seconds, not for good,
    /// and the setup still ends in order with its exit code given.
    /// </summary>
    [Theory]
    [InlineData("Install None new --shutdown after", "quit 0 plan Install apply handle notices 0 shut-down after-answer freed")]
    [InlineData("Install None new --shutdown soon", "quit 0 plan Install apply handle notices 0 shut-down after-answer freed")]
    [InlineData("Install None new --shutdown never", "quit 0 plan Install apply handle notices 0 shut-down before-answer held")]
    public async Task BurnShutsDownOnlyOnceItsAnswerToQuitHasCome(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>Windows' permission prompt can leave the window without the keyboard,
    /// and then a screen reader hears nothing of how the job ends.</summary>
    [Theory]
    [InlineData("Uninstall Full installed --press --front",
        "quit 0 plan Uninstall apply handle notices 0 forward 1 last Done Close \"Sample App is removed\"")]
    [InlineData("Install Passive new --front", "quit 0 plan Install apply handle notices 0 forward 1 last none")]
    [InlineData("Repair Full installed --press --refuse-elevation --front",
        "quit 1602 plan Repair apply handle notices 0 page forward 1 last Cancelled TryAgain \"Nothing was changed\"")]
    [InlineData("Uninstall None installed --front", "quit 0 plan Uninstall apply handle notices 0 forward 0 last none")]
    public async Task TheWindowComesBackToTheFrontAfterWindowsPrompt(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>
    /// The setup ends the app's open copies, at the app's program, once and just before the package runs: an update from a release
    /// whose installer has no closing step removes that release's program before any step of the new MSI. Never at a rollback, nor when
    /// nothing is to change: a no to Windows' permission prompt, or a cancel before the package runs,
    /// leaves the app open, as "Nothing was changed" says.
    /// </summary>
    [Theory]
    [InlineData("Repair Full installed --press --job-ends cancelled --program-there --closes",
        "quit 1602 plan Repair apply handle notices 0 last Cancelled Open \"The repair was stopped\" closes 1")]
    [InlineData("Uninstall None installed --job-ends failed --closes",
        "quit 1603 plan Uninstall apply handle notices 0 last none closes 1")]
    [InlineData("Repair Full installed --press --refuse-elevation --closes", "quit 1602 plan Repair apply handle notices 0 page closes 0")]
    [InlineData("Repair Full installed --press --job-ends cancelled --cancel-before-package --closes",
        "quit 1602 plan Repair apply handle notices 0 last Cancelled TryAgain \"Nothing was changed\" closes 0 cancelling-said")]
    [InlineData("Uninstall Full installed --press --program-there --job-ends cancelled --cancel-before-package --closes",
        "quit 1602 plan Uninstall apply handle notices 0 last Cancelled Open \"Nothing was changed\" closes 0 cancelling-said")]
    public async Task TheAppIsClosedJustBeforeItsPackageRuns(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>
    /// A run the app started to update itself (<c>/startedbyapp</c>): the update starts without asking again, whatever stops it is still
    /// said, and the app its update closed is opened again, done or not. A page that says something stays until it is closed. Nothing is
    /// opened when the app was never closed, or a restart is owed. This version there already: nothing is changed and the app opens.
    /// Anything the person did not choose in the app asks first, a run that was cut off and that Burn takes up by itself too.
    /// </summary>
    [Theory]
    [InlineData("Install Full older --by-app --program-there --open started",
        "quit 0 plan Install apply handle notices 0 opened C:\\Program Files\\{0} last Done Open \"Sample App is updated\" stayed none")]
    // Cancel pressed once the update can only be finished: it ends as done
    [InlineData("Install Full older --by-app --program-there --package-works committed --open started",
        "quit 0 plan Install apply handle notices 0 opened C:\\Program Files\\{0} last Done Open \"Sample App is updated\" cancelled-at "
            + "none button on off stayed none")]
    [InlineData("Install Full older --by-app --program-there --open refused",
        "quit 0 plan Install apply handle notices 0 opened C:\\Program Files\\{0} last Done Open \"Sample App is updated\" stayed Done "
            + "Close None \"Sample App could not be opened.\"")]
    [InlineData("Install Full older --by-app --program-there --restart",
        "quit 3010 plan Install apply handle notices 0 last Done Close \"Restart this PC to finish the update\"")]
    [InlineData("Install Full older --by-app --program-there --job-ends failed --closes",
        "quit 1603 plan Install apply handle notices 0 opened C:\\Program Files\\{0} last Failed Open \"Sample "
            + "App was not updated\" closes 1")]
    [InlineData("Install Full older --by-app --program-there --job-ends cancelled",
        "quit 1602 plan Install apply handle notices 0 opened C:\\Program Files\\{0} last Cancelled Open \"The update was stopped\"")]
    [InlineData("Install Full older --by-app --program-there --package-works closing --open started",
        "quit 0 plan Install apply handle notices 0 opened C:\\Program Files\\{0} last Done Open \"Sample App is updated\" cancelled-at "
            + "none button on off stayed none")]
    [InlineData("Install Full older --by-app --program-there --job-ends failed --open refused",
        "quit 1603 plan Install apply handle notices 0 opened C:\\Program Files\\{0} last Failed Open \"Sample App "
            + "was not updated\" stayed Failed Open Close \"Sample App did not open again.\"")]
    [InlineData("Install Full older --by-app --program-there --job-ends failed --open timed-out",
        "quit 1603 plan Install apply handle notices 0 opened C:\\Program Files\\{0} last Failed Open \"Sample App "
            + "was not updated\" stayed none")]
    [InlineData("Install Full older --by-app --job-ends failed",
        "quit 1603 plan Install apply handle notices 0 last Failed TryAgain \"Sample App was not updated\"")]
    [InlineData("Install Full older --by-app --program-there --refuse-elevation",
        "quit 1602 plan Install apply handle notices 0 page last Cancelled TryAgain \"Nothing was changed\"")]
    [InlineData("Install Full older --by-app --job-ends failed --try-again",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\" first Failed TryAgain Close")]
    [InlineData("Install Full installed --by-app --program-there --open started",
        "quit 0 plan none apply none notices 0 opened C:\\Program Files\\{0} last Done Open \"Sample App is updated\" stayed none")]
    [InlineData("Install Full installed --by-app --program-there --open timed-out",
        "quit 0 plan none apply none notices 0 opened C:\\Program Files\\{0} last Done Open \"Sample App is updated\" stayed Done Close "
            + "None \"Sample App has not opened yet.\"")]
    [InlineData("Install Full installed --by-app --cancel-then-go", "quit 1602 plan none apply none notices 0 last none")]
    [InlineData("Install Full new --by-app --program-there --cancel-then-go", "quit 1602 plan none apply none notices 0 last none")]
    [InlineData("Install Full older --by-app --program-there --resume Interrupted --cancel-then-go",
        "quit 1602 plan none apply none notices 0 last none")]
    [InlineData("Install Full older --by-app --program-there --resume Suspend --cancel-then-go",
        "quit 1602 plan none apply none notices 0 last none")]
    [InlineData("Install Full older --by-app --program-there --resume Invalid --cancel-then-go",
        "quit 1602 plan none apply none notices 0 last none")]
    [InlineData("Install Full older --by-app --program-there --resume Reboot --cancel-then-go",
        "quit 1602 plan none apply none notices 0 last none")]
    [InlineData("Install Full installed --by-app --program-there --resume Arp --open started",
        "quit 0 plan none apply none notices 0 opened C:\\Program Files\\{0} last Done Open \"Sample App is updated\" stayed none")]
    [InlineData("Uninstall Full installed --by-app --program-there --cancel-then-go", "quit 1602 plan none apply none notices 0 last none")]
    [InlineData("Install Full newer --by-app --program-there",
        "quit 1638 plan none apply none notices 0 last Refused Open \"A newer Sample App is installed\"")]
    [InlineData("Install Full older --by-app --program-there --release absent",
        "quit 1654 plan none apply none notices 1 no-window last none")]
    [InlineData("Install Full older --by-app --program-there --fault window", "quit 1621 plan none apply none notices 1 last none")]
    [InlineData("Install None older --by-app --program-there", "quit 0 plan Install apply handle notices 0 last none")]
    [InlineData("Install Passive older --by-app --program-there", "quit 0 plan Install apply handle notices 0 last none")]
    [InlineData("Install Full older --program-there --press",
        "quit 0 plan Install apply handle notices 0 last Done Open \"Sample App is updated\"")]
    [InlineData("Install Full older --program-there --cancel-then-go", "quit 1602 plan none apply none notices 0 last none")]
    public async Task ARunTheAppStartedUpdatesAtOnceSaysWhatStopsItAndOpensTheAppAgain(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw.Replace("{0}", SampleSetup.Facts.ProgramPath, StringComparison.Ordinal), output.Trim());
    }

    /// <summary>
    /// Files of the app that wait for a restart: before a job nothing is started, but a removal goes on. After a job, files the restart
    /// would take away are never a job that is done, and the page stays, also in a passive run.
    /// </summary>
    [Theory]
    [InlineData("Install Full new --restart-waits", "quit 350 plan none apply none notices 0 last Refused Close \"Restart this PC first\"")]
    [InlineData("Install Full older --by-app --program-there --restart-waits",
        "quit 350 plan none apply none notices 0 last Refused Close \"Restart this PC first\"")]
    [InlineData("Install None older --restart-waits", "quit 350 plan none apply none notices 0 last none")]
    [InlineData("Uninstall Full installed --press --restart-waits",
        "quit 0 plan Uninstall apply handle notices 0 last Done Close \"Sample App is removed\"")]
    [InlineData("Install Full older --by-app --program-there --restart --files-lost",
        "quit 3017 plan Install apply handle notices 0 last Failed Close \"The update did not finish\"")]
    [InlineData("Install Passive older --program-there --files-lost",
        "quit 3017 plan Install apply handle notices 0 last Failed Close \"The update did not finish\"")]
    [InlineData("Install None older --restart --files-lost", "quit 3017 plan Install apply handle notices 0 last none")]
    [InlineData("Repair Full installed --press --job-ends cancelled --program-there --files-lost",
        "quit 3017 plan Repair apply handle notices 0 last Failed Close \"The repair did not finish\"")]
    [InlineData("Repair Full installed --press --refuse-elevation --files-lost",
        "quit 1602 plan Repair apply handle notices 0 page last Cancelled TryAgain \"Nothing was changed\"")]
    [InlineData("Uninstall Full installed --press --restart --files-lost",
        "quit 3010 plan Uninstall apply handle notices 0 last Done Close \"Restart this PC to finish the removal\"")]
    public async Task ARestartThatWindowsOwesIsNeverPassedOver(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }

    /// <summary>
    /// The setup's log has the words of the last page, asked for as the run ends, also of a run that shows none: whoever removes the app
    /// quietly reads there what a person reads on the page. Not when a newer version's setup runs this one to take the old version off: the
    /// app stays, and the removal's words would say it is gone.
    /// </summary>
    [Theory]
    [InlineData("Uninstall None installed --words new", "Sample App is removed now")]
    [InlineData("Uninstall Passive installed --words new", "Sample App is removed now")]
    [InlineData("Uninstall Passive installed --program-there --words stays", "Sample App is removed now")]
    [InlineData("Uninstall Passive installed --by-app --program-there --words stays", "Sample App is removed now")]
    [InlineData("Uninstall Full installed --press --program-there --words new", "Sample App is removed now")]
    [InlineData("Uninstall None installed --words throws", "Sample App is removed")]
    [InlineData("Uninstall None installed --job-ends failed", "Sample App was not removed")]
    [InlineData("Install None new --words new", "Sample App is installed now")]
    [InlineData("Uninstall None installed --words new --upgrade", null)]
    [InlineData("Layout None new --words new", null)]
    public async Task TheLogHasTheLastPagesWordsAlsoWhereNoneIsShown(string how, string? headline)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        const string log = "last page: ";
        string[] said = [.. errors.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Contains(log, StringComparison.Ordinal))];
        if (headline is null)
        {
            Assert.Empty(said);
            return;
        }
        string words = Assert.Single(said);
        string page = words[(words.IndexOf(log, StringComparison.Ordinal) + log.Length)..];
        Assert.Equal(headline, page.Split(" | ")[0]);
    }

    /// <summary>
    /// Open, on the last page, starts the app as the person signed in (here a stand-in start, so nothing runs). The window closes
    /// only once it has started. When it could not be, or Windows had not answered when the setup stopped waiting, the window stays on the
    /// same page and says so, in words that stay true if the app opens afterwards, with only Close; the run ends as the job did, whatever
    /// became of the start. The setup's log has one line on it: what became of it, what was tried and why,
    /// also when the start itself fails (sgc-labs/sgc-shared#267).
    /// </summary>
    [Theory]
    [InlineData("started", "stayed none", "Started: stand-in for {0}")]
    [InlineData("refused", "stayed Done Close None \"Sample App could not be opened.\"", "Refused: stand-in for {0}")]
    [InlineData("no-desktop", "stayed Done Close None \"Sample App could not be opened.\"", "NoDesktopShell: stand-in for {0}")]
    [InlineData("no-answer", "stayed Done Close None \"Sample App could not be opened.\"", "NoAnswer: stand-in for {0}")]
    [InlineData("timed-out", "stayed Done Close None \"Sample App has not opened yet.\"", "TimedOut: stand-in for {0}")]
    [InlineData("throws", "stayed Done Close None \"Sample App could not be opened.\"",
        "Refused: did not start {0}: InvalidOperationException: the start was made to fail")]
    public async Task TheWindowClosesOnlyOnceTheAppHasStartedAndOtherwiseStaysAndSaysSo(string outcome, string stayed, string logged)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), "--setup", "Install", "Full", "new",
            "--press", "--open", outcome);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        string line = output.Trim();
        Assert.StartsWith("quit 0 plan Install apply handle notices 0 opened ", line, StringComparison.Ordinal);
        // the app's program, from the page that offered Open
        Assert.Contains(@"\" + SampleSetup.Facts.ProgramPath + " last Done Open ", line, StringComparison.Ordinal);
        Assert.EndsWith(" " + stayed, line, StringComparison.Ordinal);
        const string opened = " opened ";
        int from = line.IndexOf(opened, StringComparison.Ordinal) + opened.Length;
        string target = line[from..line.IndexOf(" last Done Open ", StringComparison.Ordinal)];
        const string log = "open as the person signed in: ";
        string said = Assert.Single(errors.Split('\n', StringSplitOptions.TrimEntries), l => l.Contains(log, StringComparison.Ordinal));
        Assert.EndsWith(log + logged.Replace("{0}", target, StringComparison.Ordinal), said, StringComparison.Ordinal);
    }

    /// <summary>
    /// What the person may turn off or add before a first install (<see cref="SetupOptions"/>): its Ready page shows their choices as they
    /// are; an update, a repair and a removal neither read nor show them. A choice is saved when they changed it, or the program carries it
    /// out and it stands ticked, and the job ended well. An addition is a bundle variable, set before the plan only when ticked. A quiet or
    /// passive run has no page, so it reads, saves and adds nothing: a silent install changes nothing. When Windows will not say what they
    /// chose, nothing is offered. Run with a stand-in for the choices.
    /// </summary>
    [Theory]
    [InlineData("Install Full new --choice on --press", "shown read 2 saved StartAtSignIn=on")]
    [InlineData("Install Full new --choice on --tick 1 --press", "shown read 2 saved CheckForNews=off,StartAtSignIn=on")]
    [InlineData("Install Full new --choice off --tick 1 --press", "shown read 2 saved CheckForNews=on,StartAtSignIn=on")]
    [InlineData("Install Full new --choice off --press", "shown read 2 saved StartAtSignIn=on")]
    [InlineData("Install Full new --choice on --tick 2 --press", "shown read 2 saved StartAtSignIn=off")]
    [InlineData("Install Full new --choice on --tick 3 --press", "shown read 2 saved StartAtSignIn=on set DesktopShortcut=1")]
    [InlineData("Install Full older --choice off --tick 3 --press", "hidden read 0 saved none")]
    [InlineData("Install Full installed --choice off --tick 3 --press", "hidden read 0 saved none")]
    [InlineData("Repair Full installed --choice off --tick 3 --press", "hidden read 0 saved none")]
    [InlineData("Install Full new --choice unknown --tick 3 --press", "hidden read 1 saved none")]
    [InlineData("Uninstall Full installed --choice off --tick 1 --press", "hidden read 0 saved none")]
    [InlineData("Install Full new --choice on --tick 1 --press --job-ends failed", "shown read 2 saved none")]
    [InlineData("Install Full new --choice on --tick 1 --press --job-ends cancelled", "shown read 2 saved none")]
    [InlineData("Install Full new --choice on --tick 1 --press --refuse-elevation", "shown read 2 saved none")]
    [InlineData("Install Full new --choice on --tick 1 --end ready", "shown read 2 saved none")]
    [InlineData("Install None new --choice off", "hidden read 0 saved none")]
    [InlineData("Install Passive new --choice off", "hidden read 0 saved none")]
    [InlineData("Repair Passive installed --choice on", "hidden read 0 saved none")]
    [InlineData("Uninstall None installed --choice off", "hidden read 0 saved none")]
    [InlineData("Install Full new --choice on --tick 1 --press --save-fails",
        "shown read 2 saved CheckForNews=off,StartAtSignIn=on told 2")]
    [InlineData("Install Full new --choice on --press --save-fails", "shown read 2 saved StartAtSignIn=on told 1")]
    [InlineData("Install Full new --choice on --tick 1 --press --while-saving cancel",
        "shown read 2 saved CheckForNews=off,StartAtSignIn=on waited")]
    [InlineData("Install Full new --choice on --tick 1 --press --while-saving window-ends",
        "shown read 2 saved CheckForNews=off,StartAtSignIn=on waited")]
    [InlineData("Install Full new --choice on --privacy started --press",
        "shown read 2 saved StartAtSignIn=on privacy https://example.com/privacy address-hidden")]
    [InlineData("Install Full new --choice on --privacy refused --press",
        "shown read 2 saved StartAtSignIn=on privacy https://example.com/privacy address-shown")]
    public async Task WhatThePersonMayTurnOffOrAddIsShownAsItStandsAndActedOnOnlyOnAFirstInstall(string how, string choice)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.EndsWith(" choice " + choice, output.Trim(), StringComparison.Ordinal);
    }

    /// <summary>
    /// What the app made and its removal may take too (<see cref="SetupRemoval"/>): asked on the Remove page only while it is there,
    /// ticked, however the person came to that page; what they decided reaches the bundle before the plan, a no as well. With nobody to ask
    /// nothing is set, so the MSI can tell. A look that fails asks nothing and leaves it. What a removal nobody was asked about left
    /// running is looked for once, after a removal that went well, and changes the code the setup ends with,
    /// but never for a newer version's setup that takes the old one away.
    /// </summary>
    [Theory]
    [InlineData("Uninstall Full installed --removal there --press", 0, "goes set 1 looked 0")]
    [InlineData("Uninstall Full installed --removal there --keep --press", 0, "stays set 0 looked 0")]
    [InlineData("Uninstall Full installed --removal gone --press", 0, "hidden set 0 looked 0")]
    [InlineData("Uninstall Full installed --removal fails --press", 0, "hidden set 0 looked 0")]
    [InlineData("Repair Full installed --ask-remove --removal there --press", 0, "goes set 1 looked 0")]
    // asked again, as what they chose may be what failed
    [InlineData("Uninstall Full installed --removal there --press --job-ends failed --try-again", 0, "goes set 1 looked 0 asked ++")]
    [InlineData("Uninstall Full installed --removal there --keep --press --job-ends failed --try-again", 0,
        "stays set 0 looked 0 asked +-")]
    [InlineData("Uninstall None installed --removal there", 0, "hidden unset looked 1")]
    [InlineData("Uninstall Passive installed --removal there", 0, "hidden unset looked 1")]
    [InlineData("Uninstall None installed --removal there --left", 1061, "hidden unset looked 1")]
    [InlineData("Uninstall Passive installed --removal there --left", 1061, "hidden unset looked 1")]
    [InlineData("Uninstall None installed --removal there --left --upgrade", 0, "hidden unset looked 0")]
    [InlineData("Install Full older --removal there --left --press", 0, "hidden unset looked 0")]
    [InlineData("Install None older --removal there --left", 0, "hidden unset looked 0")]
    [InlineData("Repair Full installed --removal there --left --press", 0, "hidden unset looked 0")]
    [InlineData("Repair None installed --removal there --left", 0, "hidden unset looked 0")]
    public async Task WhatTheAppMadeIsAskedAboutOnTheRemovePageAloneAndTheMsiIsTold(string how, int ends, string removal)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.StartsWith("quit " + ends.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ",
            output.Trim(), StringComparison.Ordinal);
        Assert.EndsWith(" removal " + removal, output.Trim(), StringComparison.Ordinal);
        Assert.Equal(ends != 0, errors.Contains("left by the removal: the sample thing still runs", StringComparison.Ordinal));
    }

    /// <summary>
    /// The app's own work after a removal (<see cref="SetupFacts.AfterRemoval"/>) is done once, after a removal that went well, and hears
    /// of a tick only when the person made or left one. When it fails, the removal is still done.
    /// </summary>
    [Theory]
    [InlineData("Uninstall Full installed --removal there --press", "goes")]
    [InlineData("Uninstall Full installed --removal there --keep --press", "stays")]
    [InlineData("Uninstall Full installed --removal there --unticked --press", "stays")]
    [InlineData("Uninstall Full installed --removal gone --press", "stays")]
    [InlineData("Uninstall Full installed --press", "stays")]
    [InlineData("Uninstall Full installed --removal there --press --restart", "goes")]
    [InlineData("Uninstall Full installed --removal there --press --job-ends failed --try-again", "goes")]
    [InlineData("Uninstall Full installed --removal there --keep --press --job-ends failed --try-again", "stays")]
    [InlineData("Uninstall Full older --removal there --press", "none")]
    [InlineData("Uninstall Full newer --removal there --press", "none")]
    [InlineData("Uninstall Full installed --removal there --press", "goes", "fails")]
    [InlineData("Uninstall Full installed --removal there --press --job-ends failed", "none")]
    [InlineData("Uninstall Full installed --removal there --press --job-ends cancelled", "none")]
    [InlineData("Uninstall Full installed --removal there --press --refuse-elevation", "none")]
    [InlineData("Uninstall None installed --removal there", "stays")]
    [InlineData("Uninstall Passive installed --removal there", "stays")]
    [InlineData("Uninstall None installed --removal there --upgrade", "none")]
    [InlineData("Install None older --removal there", "none")]
    [InlineData("Repair None installed --removal there", "none")]
    [InlineData("Install Full older --removal there --press", "none")]
    [InlineData("Repair Full installed --removal there --press", "none")]
    public async Task TheAppsOwnWorkFollowsOnlyARemovalThatWentWell(string how, string told, string work = "works")
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' '), "--after", work]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.EndsWith(" after " + told, output.Trim(), StringComparison.Ordinal);
        if (work == "fails") { Assert.StartsWith("quit 0 ", output.Trim(), StringComparison.Ordinal); }
        Assert.Equal(work == "fails",
            errors.Contains("could not finish what follows the removal: System.InvalidOperationException", StringComparison.Ordinal));
        if (how.Contains("--unticked", StringComparison.Ordinal))
        {
            Assert.Contains(" removal stays unset ", output, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Uninstall Full installed --press --second asks", "started told window-waits", false)]
    [InlineData("Uninstall Full installed --fault run --second asks", "started told window-waits", false)]
    [InlineData("Uninstall Full installed --press --second nothing-to-ask", "started told", true)]
    [InlineData("Uninstall Full installed --press --second refused", "started", true, true)]
    [InlineData("Uninstall Full installed --press --second other-file", "not-started", true, true)]
    [InlineData("Uninstall Full installed --press --second ends", "started told", true, true)]
    [InlineData("Uninstall Full installed --press --second never-shows", "started told called-off", true, true)]
    [InlineData("Uninstall Full installed --press --job-ends failed --second asks", "not-started", true)]
    [InlineData("Uninstall Full installed --press --job-ends cancelled --second asks", "not-started", true)]
    [InlineData("Uninstall Full installed --press --refuse-elevation --second asks", "not-started", true)]
    [InlineData("Uninstall Full installed --press --restart --second asks", "started", true, true)]
    [InlineData("Uninstall None installed --second asks", "not-started", false)]
    [InlineData("Uninstall Passive installed --second asks", "not-started", false)]
    [InlineData("Uninstall Full installed --press --upgrade --second asks", "not-started", true)]
    [InlineData("Repair Full installed --press --second asks", "not-started", true)]
    public async Task ARemovalGivesItsPlaceToTheQuestionOnlyOnceThatIsOnTheScreen(string how, string second, bool lastPage,
        bool saysTheyStay = false)
    {
        (int code, string output, string errors) =
            await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' '), "--removal", "there", "--program-there"]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.EndsWith(" second " + second, output.Trim(), StringComparison.Ordinal);
        Assert.Equal(lastPage, !output.Contains(" last none ", StringComparison.Ordinal));
        Assert.Equal(saysTheyStay, errors.Contains(SampleSetup.Afterwards.NotAsked, StringComparison.Ordinal));
        Assert.Contains(" removal hidden ", output, StringComparison.Ordinal);   // asked once, and never by the raised one
    }

    [Theory]
    [InlineData("Uninstall Full absent --removed --answer keep", "stays", "asked on-screen keep-first")]
    [InlineData("Uninstall Full absent --removed --answer close-box", "stays", "asked on-screen keep-first")]
    [InlineData("Uninstall Full absent --removed --answer escape", "stays", "asked on-screen keep-first")]
    [InlineData("Uninstall Full absent --removed --answer enter", "stays", "asked on-screen keep-first")]
    [InlineData("Uninstall Full absent --removed --answer session-ends", "stays", "asked on-screen keep-first")]
    [InlineData("Uninstall Full absent --removed --answer delete --removal goes-at-first", "staysgoes",
        "asked on-screen keep-first \"Your history and settings are deleted\"")]
    [InlineData("Uninstall Full absent --removed --answer delete --removal look-fails-after", "staysgoes",
        "asked on-screen keep-first \"Some files could not be deleted\"")]
    [InlineData("Uninstall Full absent --removed --answer delete-again --removal goes-at-second", "staysgoesgoes",
        "asked on-screen keep-first \"Some files could not be deleted\" \"Your history and settings are deleted\"")]
    [InlineData("Uninstall Full absent --removed --answer delete --removal goes-at-first --after fails-to-delete", "staysgoes",
        "asked on-screen keep-first \"Some files could not be deleted\"")]
    [InlineData("Uninstall Full absent --removed --answer delete-and-sign-out --after slow", "staysgoes",
        "asked on-screen keep-first waited")]
    [InlineData("Uninstall Full absent --removed --answer delete-again", "staysgoesgoes",
        "asked on-screen keep-first \"Some files could not be deleted\" \"Some files could not be deleted\"")]
    [InlineData("Uninstall Full absent --removed --answer delete", "staysgoes",
        "asked on-screen keep-first \"Some files could not be deleted\"")]
    [InlineData("Uninstall Full absent --removed --answer delete --removal gone", "stays", "not-asked")]
    [InlineData("Uninstall Full absent --removed --answer delete --removal fails", "stays", "not-asked")]
    [InlineData("Uninstall Full absent --answer delete", "none", "not-asked")]
    [InlineData("Uninstall Full absent --removed --entry-stays --answer delete", "none", "not-asked")]
    [InlineData("Uninstall Full absent --removed --as-administrator --answer delete", "none", "not-asked")]
    [InlineData("Uninstall None absent --removed --answer delete", "none", "not-asked")]
    [InlineData("Uninstall Passive absent --removed --answer delete", "none", "not-asked")]
    public async Task TheSecondSetupDeletesOnlyOnItsOwnButtonAndChangesNothingElse(string how, string done, string asked)
    {
        string[] work = how.Contains("--after", StringComparison.Ordinal) ? [] : ["--after", "works"];
        string[] there = how.Contains("--removal", StringComparison.Ordinal) ? [] : ["--removal", "there"];
        (int code, string output, string errors) =
            await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' '), .. there, .. work]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.StartsWith("quit 0 plan none apply none ", output, StringComparison.Ordinal);
        Assert.EndsWith($" after {done} second-setup {asked} SkipCleanup", output.Trim(), StringComparison.Ordinal);
    }

    /// <summary>The person's own sign-in entry is reached through HKEY_USERS on .NET Framework 4.8, the build setup ships.</summary>
    [Fact]
    public async Task ASignInEntryIsTakenAwayOnDotNetFramework48()
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(1), ["--sign-in"]);
        Assert.True(code == 0, output + errors);
        Assert.Equal(["start at sign-in: removed Sample", "left Other"],
            output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Where the person left the app's windows (<c>Sgc.Shell.Placement</c>) is deleted once a removal has ended well, whatever is shown
    /// meanwhile, and only then: an update, which has Burn take the earlier version off with that version's own setup,
    /// keeps it, and so does every removal that did not end in one.
    /// </summary>
    [Theory]
    [InlineData("Uninstall Full installed --press", "Sample App")]
    [InlineData("Uninstall Passive installed", "Sample App")]
    [InlineData("Uninstall None installed", "Sample App")]
    [InlineData("Uninstall None installed --upgrade", "none")]
    [InlineData("Uninstall Full installed --press --refuse-elevation", "none")]
    [InlineData("Uninstall Full installed --press --job-ends failed", "none")]
    [InlineData("Uninstall Full installed --press --job-ends cancelled", "none")]
    [InlineData("Install Full new --press", "none")]
    [InlineData("Install Full older --press", "none")]
    [InlineData("Repair Full installed --press", "none")]
    public async Task WhereTheWindowsWereLeftGoesWithTheAppAndNeverBefore(string how, string places)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' '), "--places"]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.EndsWith(" places " + places, output.Trim(), StringComparison.Ordinal);
    }

    /// <summary>
    /// On a PC without .NET Framework 4.8, played with its <c>Release</c> value (461814 is Windows 10 LTSC 1809's 4.7.2; none at all, as
    /// before any 4.5), the window's thread is never begun (no-window: its first point is never reached). An install, update or repair
    /// stops, changes nothing and quits with 1654: a quiet or passive run asks nothing, so nothing can hold it open; a run with the window
    /// asks once, in Windows' own message (No first), and a yes opens Microsoft's page. A question that fails still ends
    /// the run the same way. A removal goes on without the window, as when its window fails, so the app can always be taken off. From
    /// 528040 (4.8) on, the setup goes on as it always does. The value is played here, on 4.8;
    /// a real PC with 4.6.2 or 4.7.2 is proven only on the Windows 10 LTSC 1809 test machine.
    /// </summary>
    [Theory]
    [InlineData("Install None new --release 461814", "quit 1654 plan none apply none notices 0 no-window")]
    [InlineData("Install Passive new --release 461814", "quit 1654 plan none apply none notices 0 no-window")]
    [InlineData("Uninstall None installed --release absent", "quit 0 plan Uninstall apply handle notices 0 no-window")]
    [InlineData("Uninstall Full installed --release 461814", "quit 0 plan Uninstall apply handle notices 0 no-window")]
    [InlineData("Repair Full installed --release 461814", "quit 1654 plan none apply none notices 1 no-window")]
    [InlineData("Install None new --release 528039", "quit 1654 plan none apply none notices 0 no-window")]
    [InlineData("Install Full new --release 461814", "quit 1654 plan none apply none notices 1 no-window")]
    [InlineData("Install Full new --release absent --yes",
        "quit 1654 plan none apply none notices 1 no-window opened " + FrameworkCheck.DownloadPage)]
    [InlineData("Install Full new --release 461814 --yes --notice-fails", "quit 1654 plan none apply none notices 1 no-window")]
    [InlineData("Install None new --release 528040", "quit 0 plan Install apply handle notices 0 window")]
    [InlineData("Install None new --release 533320", "quit 0 plan Install apply handle notices 0 window")]
    public async Task WithoutDotNetFramework48TheSetupStopsBeforeItsWindowAndNeverWaits(string how, string burnSaw)
    {
        (int code, string output, string errors) = await Run(TimeSpan.FromMinutes(2), ["--setup", .. how.Split(' ')]);
        Assert.True(code == 0, $"the setup did not quit ({code}): {output}{errors}");
        Assert.Equal(burnSaw, output.Trim());
    }
}
