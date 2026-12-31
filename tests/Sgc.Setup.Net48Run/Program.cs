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
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sgc.Setup.Tests;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup.Net48Run;

/// <summary>
/// Shows every screen of every job of the setup window on .NET Framework 4.8, the setup programs' framework,
/// in the light, dark and high contrast sets, at 100% and 150%.
/// <c>Sgc.Setup.Net48Run [--app &lt;setup program&gt; &lt;words type&gt;] [--out &lt;folder&gt;]</c>. <c>--app</c> takes the words, name
/// and mark from that type's static <c>Facts</c> property in the setup program's .NET Framework 4.8 build; otherwise the sample app's are
/// used. <c>--out</c> writes each screen there as <c>setup-{step}-{job}-{set}.png</c> and <c>…-150.png</c>.
/// Exit code: 0 every screen drew, 1 one did not (reason on the error output), 2 a wrong command line.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string? folder = null;
        SetupFacts facts = SampleSetup.Facts;
        try
        {
            if (args.Length > 0 && args[0] == "--setup") { return RunSetup(args); }
            if (args.Length == 1 && args[0] == "--unlisted") { return SaysToAnUnlistedReader(); }
            if (args.Length == 1 && args[0] == "--sign-in") { return TakesASignInEntryAway(); }
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length) { folder = args[++i]; }
                else if (args[i] == "--app" && i + 2 < args.Length)
                {
                    facts = AppFacts(args[i + 1], args[i + 2]);
                    i += 2;
                }
                else
                {
                    Console.Error.WriteLine("Use: Sgc.Setup.Net48Run [--app <setup program> <words type>] [--out <folder>]");
                    return 2;
                }
            }
            return Draw(facts, folder);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    /// <summary>
    /// <c>--setup &lt;action&gt; &lt;display&gt; installed|new|older|newer [options]</c>: runs the setup itself
    /// (<see cref="SetupApplication"/>) with the sample app's words against a stand-in for Burn, on a thread of Burn's kind. <c>--fault</c>
    /// makes a failure at a point (application, window, run, detect), or ends the window's thread without its windows closing while a
    /// screen is on show (ready, done). <c>--end</c> ends the session at a point (ready, working) as WPF does when Windows ends it, by
    /// shutting the application down, which closes its windows; <c>--hold plan|apply</c> keeps Burn at that step until well after the
    /// window's thread has ended. <c>--plan-fails</c> has Burn refuse the plan. <c>--cancel-on-checking</c> presses Cancel on Checking and
    /// lets the window go before Burn reports what it found; <c>--press</c> says yes on the Ready screen; <c>--cancel-then-go</c> presses
    /// Cancel and then Go there. <c>--refuse-elevation</c> has the person say no to Windows' permission prompt as the job begins, and press
    /// Close on the last screen if one is shown; the line then ends <c>page</c> or <c>no-page</c>, whether that screen was shown. Writes
    /// one line, what Burn would have seen: <c>quit &lt;code&gt; plan &lt;action&gt; apply &lt;handle|refused|none&gt; notices
    /// &lt;n&gt;</c> (refused: under no window, or one that was gone, which Burn refuses), and <c>under-job</c> after it if the setup quit
    /// while a job Burn had accepted was still running. Exit code 0 when the setup quit, 3 when it did not within a minute. <c>--release
    /// &lt;n|absent&gt;</c> plays the PC's .NET Framework <c>Release</c> value; with it the line also says <c>window</c> or
    /// <c>no-window</c>, whether the window's thread was begun at all (its first point, application, was reached); <c>--yes</c> answers yes
    /// to a question, and <c>opened &lt;page&gt;</c> ends the line when a page was opened. <c>--job-ends cancelled|failed</c> has the job's
    /// package begin to run, so Windows has begun changing the PC, and then end that way and roll back; <c>--program-there</c> has the
    /// app's program there to open. With either, Close is pressed on the last screen, and the line ends <c>last &lt;step&gt; &lt;primary
    /// button&gt; "&lt;statement&gt;"</c>. <c>--closes</c> ends the line <c>closes &lt;n&gt;</c>, how often the setup ended the app's open
    /// copies before a package ran (the family's ender over a stand-in list: no process is touched), with <c>elsewhere</c> after it if once
    /// not at the app's program, or not exactly its one copy there; <c>--cancel-before-package</c> presses Cancel while the files are made
    /// ready, just before the package would run; the line then ends <c>cancelling-said</c> or <c>cancelling-unsaid</c>. <c>--package-works
    /// never|working|closing|committed|done|unsaid</c> has the job play a package that does its work and the removal of the earlier setup's
    /// entry, with Cancel pressed never, while the package works, just before its closing step, once it is committed, once it has done its
    /// work, or (unsaid) then too but with no word of its closing step; Close is pressed on the last screen, and the line ends
    /// <c>cancelled-at &lt;question&gt;</c>, the one answered with a cancel, or <c>none</c>, then <c>button &lt;on|off&gt;
    /// &lt;on|off|none&gt;</c>: whether Cancel could be pressed while the package worked, and once its closing step had begun;
    /// <c>--line</c> adds <c>cancelling-said</c> or <c>cancelling-unsaid</c> for each of the two the job came to, and between them, with
    /// <c>closing</c>, for the moment after the press: whether the window then said that it was cancelling. <c>--then-fails</c> has the job
    /// run again by <c>--try-again</c> fail by itself. <c>--open started|refused|no-desktop|no-answer|timed-out|throws</c> has a stand-in
    /// start (nothing is started) give that outcome, or fail, and presses Open, not Close, on the last screen; the line then ends <c>stayed
    /// &lt;step&gt; &lt;primary&gt; &lt;secondary&gt; "&lt;line&gt;"</c>, the screen the window stayed on before Close was pressed there,
    /// or <c>stayed none</c> when it closed. <c>--choice on|off|unknown</c> gives the sample app <see cref="SetupOptions"/>: its first
    /// choice was last left on or off, or Windows will not tell (nothing of this PC's is read or written), and <c>--tick &lt;n&gt;</c>, as
    /// often as wanted, turns over the n-th tick box on the Ready screen; Close is pressed on the last screen if one is shown, and the line
    /// then ends <c>choice shown|hidden read &lt;n&gt; saved none|&lt;value&gt;=on|off,…</c>, then <c>set &lt;variable&gt;=1</c> for what
    /// was added to the bundle before the plan. <c>--save-fails</c> has every save fail, and <c>told &lt;n&gt;</c> then says how many lines
    /// the last screen says. <c>--while-saving cancel|window-ends</c> presses Cancel, or ends the window's thread, while the first choice
    /// is being saved; the line then ends <c>waited</c>, or <c>quit-early</c> when the setup quit under the save, with <c>buttons-on</c>
    /// after it when Cancel could still be pressed, and <c>cancelling-said</c> when the window then said it was cancelling. <c>--privacy
    /// started|refused</c> presses the privacy link on the Ready screen; the line then ends <c>privacy &lt;address&gt;
    /// address-shown|address-hidden</c>. <c>--places</c> gives the sample app a name to remember its windows under, and the line then ends
    /// <c>places none|&lt;name&gt;</c>, whose remembered places were deleted (only noted: nothing is), and Close is pressed on the last
    /// screen if one is shown; <c>--shown</c> ends the line <c>shown</c> or <c>never-shown</c>, whether the window was ever on show, then
    /// <c>told "&lt;title&gt;: &lt;text&gt;"</c> when the setup told the person something that is no fault (each line break written as |);
    /// <c>--shutdown after|soon|never</c> has Burn shut down after its answer to <c>Quit</c>, or while it still owes it, which then comes
    /// soon or never; the line then ends <c>shut-down after-answer|before-answer freed|held</c>, when the setup let the shutdown go on, and
    /// whether it did so at once; <c>--upgrade</c> has Burn run this setup as the earlier version a newer one takes off. The window is made
    /// off every screen and takes no keyboard: nothing shows on the PC the tests run on. <c>--by-app</c> has the app start the setup
    /// (<c>/startedbyapp</c> among what Burn passes on): the setup opens the app itself, so nobody presses a button on the page it opens it
    /// from; <c>--open</c> is then what becomes of that start, and a page that stays is read and closed. The line ends <c>last</c> as
    /// above. <c>--front</c> ends the line <c>forward &lt;n&gt;</c>, how often the window was brought to the front after Windows'
    /// permission prompt. That disables the window, on a desktop of its own: the setup has to enable the window again, and Cancel and the
    /// close box, pressed then, must do nothing. <c>--resume</c> has Burn say that something is left of an earlier run (a
    /// <c>ResumeType</c>). <c>--restart</c> has Windows need a restart to finish the job. <c>--words new|stays|bad|no-earlier|throws</c>
    /// gives the app words that change while setup is open: the last page's end in "now" (with stays it is one a person has to
    /// have seen), or they break the rules, or the look fails;
    /// the line then ends <c>words-asked &lt;n&gt;</c>, how often they were asked for. <c>--removal there|gone|fails</c> gives the app
    /// something its removal may take too (<see cref="SetupFacts.Removal"/>): it is on the PC, it is not, or the look fails.
    /// <c>--unticked</c> has its box start unticked with no variable, and <c>--after works|fails</c> gives the app work of its own after a
    /// removal; the line then ends <c>after goes|stays|none</c>. <c>--keep</c> turns the box over on the Ready screen, and <c>--left</c>
    /// has something still run after a removal; the line then ends <c>removal hidden|goes|stays</c>, what the page said when yes was
    /// pressed, and <c>set &lt;value&gt;|unset</c>, what the bundle was given, and <c>looked &lt;n&gt;</c>, how often it was looked for
    /// what was left, and with <c>--try-again</c> <c>asked</c> and how the box stood each time it was shown. Questions count among the
    /// notices. The program ends only once the setup's window thread has ended too,
    /// so a run that leaves it going never ends: the test waits on that.
    /// <para><c>--second asks|nothing-to-ask|ends|never-shows|refused|other-file</c> has the run be raised, and plays the second setup it
    /// starts; the line then ends <c>second</c> and what became of that one. <c>--answer keep|close-box|escape|enter|session-ends|delete|
    /// delete-again|delete-and-sign-out</c> has the run be that second setup and answers its question; <c>--removed</c> says that the removal ended well,
    /// <c>--entry-stays</c> that Windows still lists the app, <c>--as-administrator</c> that it is raised. The line then ends
    /// <c>second-setup</c>, what was asked, the pages after it, and what Burn is told of its cleanup.</para>
    /// </summary>
    private static int RunSetup(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("Use: Sgc.Setup.Net48Run --setup <action> <display> installed|new|older|newer [--fault <point>] [--end "
                + "<point>] [--hold plan|apply] [--release <n|absent>] [--yes] [--plan-fails] [--notice-fails] [--press] "
                + "[--cancel-then-go] [--cancel-on-checking] [--refuse-elevation] [--job-ends cancelled|failed] [--cancel-before-rollback] "
                + "[--cancel-before-package] [--package-works never|working|closing|committed|done|unsaid] [--line] [--program-there] "
                + "[--try-again] [--detect-fails] [--then-detect-fails] [--then-fails] [--closes] [--open "
                + "started|refused|no-desktop|no-answer|timed-out|throws] [--choice on|off|unknown] [--tick <n>] [--save-fails] "
                + "[--while-saving cancel|window-ends] [--privacy started|refused] [--places] [--upgrade] [--shown] [--by-app] "
                + "[--resume <type>] [--restart]");
            return 2;
        }
        LaunchAction action = (LaunchAction)Enum.Parse(typeof(LaunchAction), args[1]);
        Display display = (Display)Enum.Parse(typeof(Display), args[2]);
        bool installed = args[3] == "installed";
        string? fault = null, end = null, held = null, release = null, jobEnds = null, last = null, open = null, stayed = null,
            choice = null, whileSaving = null, during = null, privacy = null, works = null, shutdown = null;
        bool choiceShown = false, saveFails = false, places = false, upgrade = false, shownAsked = false, everShown = false, byApp = false,
            restart = false, saysLines = false;
        string? toldText = null, wordsNow = null, removal = null, after = null, afterSaid = null;
        bool unticked = false;
        string removalSaid = "hidden", removalAsked = string.Empty;
        bool keep = false, left = false, restartWaits = false, filesLost = false;
        int looked = 0;
        bool front = false;
        int wordsAsked = 0;
        ResumeType resume = ResumeType.None;
        int choiceReads = 0, told = 0;
        List<int> ticks = [];
        List<string> saved = [];
        string? privacyOpened = null;
        bool addressShown = false, tryAgain = false, askRemove = false, retried = false, detectFails = false, thenDetectFails = false,
            thenFails = false, checkFailed = false, reads = false;
        string? firstPage = null;
        using ManualResetEventSlim privacyAsked = new(false);
        bool yes = false, noticeFails = false, press = false, cancelThenGo = false, cancelOnChecking = false, planFails = false,
            refuseElevation = false, page = false, programThere = false, cancelBeforeRollback = false,
            closes = false, cancelBeforePackage = false;
        string? second = null, answer = null;
        bool removed = false, asPerson = true, entryStays = false, deleted = false;
        for (int i = 4; i < args.Length; i++)
        {
            if (args[i] == "--second" && i + 1 < args.Length)
            {
                second = args[++i];
                continue;
            }
            if (args[i] == "--answer" && i + 1 < args.Length)
            {
                answer = args[++i];
                continue;
            }
            if (args[i] == "--entry-stays")
            {
                entryStays = true;
                continue;
            }
            if (args[i] == "--removed")
            {
                removed = true;
                continue;
            }
            if (args[i] == "--as-administrator")
            {
                asPerson = false;
                continue;
            }
            if (args[i] == "--fault" && i + 1 < args.Length) { fault = args[++i]; }
            else if (args[i] == "--end" && i + 1 < args.Length) { end = args[++i]; }
            else if (args[i] == "--hold" && i + 1 < args.Length) { held = args[++i]; }
            else if (args[i] == "--release" && i + 1 < args.Length) { release = args[++i]; }
            else if (args[i] == "--yes") { yes = true; }
            else if (args[i] == "--plan-fails") { planFails = true; }
            else if (args[i] == "--notice-fails") { noticeFails = true; }
            else if (args[i] == "--press") { press = true; }
            else if (args[i] == "--cancel-then-go") { cancelThenGo = true; }
            else if (args[i] == "--cancel-on-checking") { cancelOnChecking = true; }
            else if (args[i] == "--refuse-elevation") { refuseElevation = true; }
            else if (args[i] == "--front") { front = reads = true; }
            else if (args[i] == "--job-ends" && i + 1 < args.Length) { jobEnds = args[++i]; }
            else if (args[i] == "--cancel-before-rollback") { cancelBeforeRollback = true; }
            else if (args[i] == "--program-there") { programThere = true; }
            else if (args[i] == "--try-again") { tryAgain = true; }
            else if (args[i] == "--ask-remove") { askRemove = true; }
            else if (args[i] == "--detect-fails")
            {
                detectFails = true;
                reads = true;
            }
            else if (args[i] == "--then-detect-fails") { thenDetectFails = true; }
            else if (args[i] == "--then-fails") { thenFails = true; }
            else if (args[i] == "--closes") { closes = true; }
            else if (args[i] == "--cancel-before-package") { cancelBeforePackage = true; }
            else if (args[i] == "--package-works" && i + 1 < args.Length) { works = args[++i]; }
            else if (args[i] == "--line") { saysLines = true; }
            else if (args[i] == "--shutdown" && i + 1 < args.Length) { shutdown = args[++i]; }
            else if (args[i] == "--open" && i + 1 < args.Length) { open = args[++i]; }
            else if (args[i] == "--choice" && i + 1 < args.Length) { choice = args[++i]; }
            else if (args[i] == "--tick" && i + 1 < args.Length) { ticks.Add(int.Parse(args[++i], CultureInfo.InvariantCulture)); }
            else if (args[i] == "--privacy" && i + 1 < args.Length) { privacy = args[++i]; }
            else if (args[i] == "--save-fails") { saveFails = true; }
            else if (args[i] == "--places") { places = true; }
            else if (args[i] == "--upgrade") { upgrade = true; }
            else if (args[i] == "--shown") { shownAsked = true; }
            else if (args[i] == "--restart") { restart = true; }
            else if (args[i] == "--restart-waits")
            {
                restartWaits = true;
                reads = true;
            }
            else if (args[i] == "--files-lost")
            {
                filesLost = true;
                reads = true;
            }
            else if (args[i] == "--words" && i + 1 < args.Length) { wordsNow = args[++i]; }
            else if (args[i] == "--removal" && i + 1 < args.Length) { removal = args[++i]; }
            else if (args[i] == "--after" && i + 1 < args.Length) { after = args[++i]; }
            else if (args[i] == "--unticked") { unticked = true; }
            else if (args[i] == "--keep") { keep = true; }
            else if (args[i] == "--left") { left = true; }
            else if (args[i] == "--by-app")
            {
                byApp = true;
                reads = true;
            }
            else if (args[i] == "--resume" && i + 1 < args.Length) { resume = (ResumeType)Enum.Parse(typeof(ResumeType), args[++i]); }
            else if (args[i] == "--while-saving" && i + 1 < args.Length) { whileSaving = args[++i]; }
            else
            {
                Console.Error.WriteLine("Unknown: " + args[i]);
                return 2;
            }
        }
        // the last screen is read: its step and its primary button
        reads |= jobEnds is not null || works is not null || programThere || open is not null || tryAgain;
        using StandInEngine engine = new(installed,
            args[3] switch { "older" => "0.9.0", "newer" => "2.0.0", _ => null })
            {
                NeedsRestart = restart,
                PlanFails = planFails,
                RefuseElevation = refuseElevation,
                JobEnds = jobEnds,
                DetectFails = detectFails,
                PackageWorks = works is not null || (filesLost && jobEnds is null),
                ClosingUnsaid = works == "unsaid",
                Answer = shutdown switch { null =>
                    null, "after" =>
                        TimeSpan.Zero, "soon" =>
                            TimeSpan.FromMilliseconds(500), "never" =>
                                TimeSpan.FromSeconds(30), _ => throw new ArgumentException("--shutdown " + shutdown) }
            };
        using ManualResetEventSlim hold = new(false);
        // Burn goes on once the session has ended
        if (held == "plan") { engine.PlanHold = hold; } else if (held == "apply") { engine.ApplyHold = hold; }
        SetupFacts facts = choice is null ? SampleSetup.Facts : SampleSetup.OptionsFacts;
        if (places) { facts = facts with { WindowPlacesApp = "Sample App" }; }
        if (removal is not null)
        {
            facts = facts with
            {
                Removal = SampleSetup.Removal with { KeptLine =
                    () => removal switch { "there" =>
                        SampleSetup.Kept, "gone" => null,
                        "goes-at-first" => afterSaid?.EndsWith("goes", StringComparison.Ordinal) == true ? null : SampleSetup.Kept,
                        "goes-at-second" => afterSaid?.EndsWith("goesgoes", StringComparison.Ordinal) == true ? null : SampleSetup.Kept,
                        "look-fails-after" when afterSaid?.EndsWith("goes", StringComparison.Ordinal) != true => SampleSetup.Kept,
                        _ => throw new InvalidOperationException("the look was made to fail") } },
                LeftByRemoval = () =>
                {
                    looked++;
                    return left ? new SetupLeft(1061, "the sample thing still runs") : null;
                },
            };
        }
        if (second is not null || answer is not null)
        {
            facts = facts with { Removal = (facts.Removal ?? SampleSetup.Removal) with { Afterwards = SampleSetup.Afterwards } };
        }
        if (unticked) { facts = facts with { Removal = facts.Removal! with { Ticked = false, Variable = string.Empty } }; }
        if (after is not null)
        {
            facts = facts with
            {
                AfterRemoval = (goes, _) =>
                {
                    afterSaid += goes ? "goes" : "stays";
                    if (after == "fails" || after == "fails-to-delete" && goes)
                    {
                        throw new InvalidOperationException("the app's own work was made to fail");
                    }
                    if (after == "slow" && goes) { Thread.Sleep(1000); }
                    deleted |= goes;
                },
            };
        }
        if (wordsNow is not null)
        {
            facts = facts with
            {
                EarlierUpgradeCodes = ["{7B0C1B7E-3C52-4E5B-9C55-0D6E2C7A9F31}"],   // no installer has this code, so Windows finds nothing
                WordsNow = () =>
                {
                    wordsAsked++;
                    SetupWords now = facts.Words with { Done = facts.Words.Done.ToDictionary(p => p.Key,
                        p => p.Value with { Headline = p.Value.Headline + " now" }) };
                    SetupWords stays = now with { Done = now.Done.ToDictionary(p => p.Key, p => p.Value with { Stays = true }) };
                    return wordsNow switch { "new" =>
                        now, "stays" =>
                            stays, "bad" =>
                                now with { SettingsName =
                                    " " }, "no-earlier" =>
                                        now with { RemoveEarlier =
                                            null }, _ => throw new InvalidOperationException("the look was made to fail") };
                },
            };
        }
        SetupApplication setup = new(facts, engine,
            new StandInCommand(action, display, upgrade ? RelationType.Upgrade : RelationType.None,
                answer is not null ? SecondSetup.Switch : byApp ? "/other /StartedByApp" : "/other", resume));
        // two setups are never started here: the other one is played, under a name no real setup has
        const string KeptFolder = @"\{0F1}\setup.exe";
        string provider = "test-" + Guid.NewGuid().ToString("N"), kept = SecondSetup.PackageCache + KeptFolder;
        SetupSigns signs = new(provider);
        IDisposable? secondUp = null, secondShown = null, secondNothing = null;
        string secondSaid = "not-started";
        Thread? calledOff = null;
        setup.MoreThanThePerson = () => second is not null || !asPerson;
        setup.RegisteredFile = _ => second is null && !entryStays ? null : kept;
        setup.WaitForTheRemoval = TimeSpan.FromSeconds(3);
        setup.StartSecond = file =>
        {
            secondSaid = file == kept ? "started" : "started-elsewhere";
            if (second == "refused") { return new Sgc.Core.ShellStartResult(Sgc.Core.ShellStartOutcome.Refused, "stand-in"); }
            secondUp = signs.Give(SetupSign.Up);
            Thread other = new(() =>
            {
                while (!signs.Sees(SetupSign.Removed)) { Thread.Sleep(20); }
                secondSaid += " told";
                if (second == "never-shows")
                {
                    while (signs.Sees(SetupSign.Removed)) { Thread.Sleep(20); }
                    secondSaid += engine.QuitWith is null ? " called-off" : " window-gone";
                    return;
                }
                Thread.Sleep(500);
                if (second == "nothing-to-ask") { secondNothing = signs.Give(SetupSign.NothingToAsk); }
                else if (second == "ends") { secondUp?.Dispose(); }
                else
                {
                    secondSaid += engine.QuitWith is null ? " window-waits" : " window-gone";
                    secondShown = signs.Give(SetupSign.OnScreen);
                }
            }) { IsBackground = true };
            other.Start();
            if (second == "never-shows") { calledOff = other; }
            return new Sgc.Core.ShellStartResult(Sgc.Core.ShellStartOutcome.Started, "stand-in");
        };
        if (second is not null || answer is not null)
        {
            engine.ProviderKey = provider;
            engine.StartedFrom = second == "other-file" ? @"C:\Sample\setup.exe" : kept;
        }
        using IDisposable? endedWell = removed ? signs.Give(SetupSign.Removed) : null;
        string asked = "not-asked";
        if (answer is not null) { engine.Answer ??= TimeSpan.Zero; }

        string? placesOf = null;
        setup.RemovePlaces = (app, _) => placesOf += app;   // noted only: this PC's own profile is never touched
        // the person's choice is played, and what would be saved only noted: nothing of this PC's is read or written
        setup.ReadChoice = asked =>
        {
            _ = Interlocked.Increment(ref choiceReads);
            if (asked.Value != SampleSetup.Choice.Value) { return true; }   // nothing saved yet
            return choice switch { "on" => true, "off" => false, "unknown" => null, _ => throw new ArgumentException("Unknown --choice: "
                + choice) };
        };
        Dispatcher? window = null;
        setup.SaveChoice = (asked, on, program, _) =>
        {
            bool first = saved.Count == 0;   // what goes on meanwhile is looked at once
            saved.Add(asked.Value + "="
                + (program.EndsWith("\\" + SampleSetup.Facts.ProgramPath, StringComparison.Ordinal)
                    ? on ? "on" : "off"
                    : "for another program: " + program));
            if (first && window is { } during48)
            {
                // the line under the full bar says what is going on meanwhile: anything else found there fails the test
                string? line = null;
                during48.Invoke(() => line = (Application.Current.Windows.OfType<SetupWindow>()
                    .FirstOrDefault()?.FindName("AStep") as TextBlock)?.Text,
                    DispatcherPriority.Background);
                if (line != Sgc.Core.ProgressLine.Ongoing(SampleSetup.Options.Saving)) { saved.Add("step-was:" + line); }
            }
            if (first && whileSaving is not null && window is { } ui)
            {
                // a save can take seconds: meanwhile the person presses Cancel,
                // or the window's thread ends, and the setup must see the save out
                bool buttonsOn = false;
                if (whileSaving == "window-ends")
                {
                    ui.InvokeShutdown();
                    _ = ui.Thread.Join(TimeSpan.FromSeconds(30));
                }
                else
                {
                    // behind what the setup has already asked of the window's thread
                    ui.Invoke(() =>
                    {
                        SetupWindow? shown = Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault();
                        buttonsOn = shown is not null && ((Button)shown.FindName("ASecondary")).IsEnabled;
                        setup.Press(SetupButton.Cancel);
                    }, DispatcherPriority.Background);
                }
                Thread.Sleep(1000);   // the setup looks for its end four times a second
                during = (engine.QuitWith is null ? " waited" : " quit-early") + (buttonsOn ? " buttons-on" : string.Empty)
                    + (whileSaving == "cancel" && SaysCancelling(ui) ? " cancelling-said" : string.Empty);
            }
            return new ChoiceSave(!saveFails, "stand-in");
        };
        setup.BeforeShow = w =>
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            (w.Left, w.Top) = (-32000, -32000);
            (w.ShowActivated, w.ShowInTaskbar) = (false, false);
            w.IsVisibleChanged += (_, e) => everShown |= (bool)e.NewValue;
            if (!front) { return; }
            TimeSpan clock = TimeSpan.Zero;
            w.Clock = () => clock += TimeSpan.FromSeconds(1);
            setup.DesktopOnShow = () => false;
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            engine.BeforeWindowsAsks = () => EnableWindow(handle, false);   // as Windows does
            engine.WhileWindowsAsks = () => w.Dispatcher.Invoke(() =>
            {
                if (!IsWindowEnabled(handle)) { throw new InvalidOperationException("The window is not enabled behind the question."); }
                w.ASecondary.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                w.Close();
            }, DispatcherPriority.Input);
        };
        int notices = 0;
        bool begun = false, deletedAgain = false;
        setup.Fault = point =>
        {
            if (point is "asked" or "answered" && Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } question)
            {
                if (point == "asked")
                {
                    asked = "asked" + (signs.Sees(SetupSign.OnScreen) ? " on-screen" : string.Empty)
                        + (((Button)question.FindName("APrimary")) is { IsCancel: true, IsFocused: true } ? " keep-first" : string.Empty);
                }
                else if (answer != "delete-and-sign-out") { asked += " \"" + question.Screen.Page.Headline + "\""; }
                bool again = point == "answered" && answer == "delete-again" && !deletedAgain
                    && question.Screen.Secondary == SetupButton.TryAgain;
                deletedAgain |= again;
                switch (again ? "try-again" : point == "answered" ? "close-box" : answer)
                {
                    case "try-again": setup.Press(SetupButton.TryAgain); break;
                    case "escape": PressKey(question, Key.Escape); break;
                    case "enter": PressKey(question, Key.Enter); break;
                    case "keep": setup.Press(SetupButton.Keep); break;
                    case "delete" or "delete-again": setup.Press(SetupButton.Delete); break;
                    case "session-ends": Application.Current.Shutdown(); break;
                    case "delete-and-sign-out":
                        setup.Press(SetupButton.Delete);
                        SignOut();
                        asked += deleted ? " waited" : " cut-short";
                        Application.Current.Shutdown();
                        break;
                    default: question.Close(); break;
                }
            }
            if (point == "application") { begun = true; }   // the first thing the window's thread does, before anything of WPF is made
            if (point == "window") { window = Dispatcher.CurrentDispatcher; }
            if (cancelOnChecking && point == "detect" && window is { } ui)
            {
                // the person cancels on Checking, and the window has gone, before Burn reports what it found
                ui.Invoke(() => setup.Press(SetupButton.Cancel));
                _ = ui.Thread.Join(TimeSpan.FromSeconds(30));
            }
            if (point == fault)
            {
                // on a screen on show, the window's thread ends there without its windows closing; anywhere else, that point fails
                if (point is "ready" or "done")
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                    return;
                }
                throw new InvalidOperationException("made to fail at " + point);
            }
            // on the repair page, the person asks for the removal instead
            if (askRemove && !retried && point == "ready" && point != end) { setup.Press(SetupButton.AskRemove); }
            if (removal is not null && point == "ready" && Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } asks)
            {
                StackPanel panel = (StackPanel)asks.FindName("ARemoval");
                CheckBox box = (CheckBox)panel.Children[0];
                if (panel.Visibility == Visibility.Visible) { removalAsked += box.IsChecked == true ? "+" : "-"; }
                if (keep) { box.IsChecked = false; }
                string said = System.Windows.Automation.AutomationProperties.GetHelpText(box);
                removalSaid = panel.Visibility != Visibility.Visible ? "hidden"
                    : said == SampleSetup.Removal.Line ? "goes"
                    : said == SampleSetup.Kept ? "stays"
                    : "says:" + said;
            }
            // the tick boxes are looked at, and turned over, before anything else happens on the Ready screen,
            // so an end of the session there comes after it
            if (choice is not null && point == "ready" && Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } ready)
            {
                StackPanel boxes = (StackPanel)ready.FindName("ATicks");
                choiceShown = ((FrameworkElement)ready.FindName("AOptions")).Visibility == Visibility.Visible;
                foreach (int n in ticks)   // the person turns it over before saying yes
                {
                    CheckBox box = (CheckBox)boxes.Children[n - 1];
                    box.IsChecked = box.IsChecked != true;
                }
                if (privacy is not null)
                {
                    setup.PressLink(SetupLink.Privacy);
                    _ = privacyAsked.Wait(TimeSpan.FromSeconds(30));
                    // the answer comes to this thread. A page that was opened shows nothing,
                    // so for that one a short while is given in which it could
                    FrameworkElement address = (FrameworkElement)ready.FindName("AAddressRow");
                    DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(privacy == "refused" ? 30 : 1);
                    while (address.Visibility != Visibility.Visible && DateTime.UtcNow < until)
                    {
                        ready.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                        Thread.Sleep(20);
                    }
                    addressShown = address.Visibility == Visibility.Visible;
                }
            }
            if (point == end)
            {
                // Windows ends the session: WPF answers it by shutting the application down, which closes every window over its Closing no.
                // Burn goes on only well after the window's thread has ended,
                // so a setup that quit when its window closed would quit under the job, and be caught
                Thread ended = Thread.CurrentThread;
                Thread release = new(() =>
                {
                    _ = ended.Join(TimeSpan.FromSeconds(30));
                    Thread.Sleep(500);
                    hold.Set();
                }) { IsBackground = true };
                release.Start();
                // with the job held, the session ends while it runs: once Burn has accepted it (its plan needs nothing of this thread)
                if (held == "apply") { _ = engine.Accepted.Wait(TimeSpan.FromSeconds(30)); }
                Application.Current.Shutdown();
                return;
            }
            if (cancelThenGo && point == "ready")
            {
                setup.Press(SetupButton.Cancel);   // the person cancels, and Go is pressed after it (a second click as the window closes)
                setup.Press(SetupButton.Go);
            }
            if (press && !checkFailed && point == "ready") { setup.Press(SetupButton.Go); }   // the person says yes
            else if (retried && point == "ready" && Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } offered)
            {
                // the job is offered, and the person says no
                last = offered.Screen.Step + " " + offered.Screen.Primary + " \"" + offered.Screen.Page.Headline + "\"";
                setup.Press(SetupButton.Cancel);
            }
            if (choice is not null && point == "done" && Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } finished
                && ((FrameworkElement)finished.FindName("ANotSaved")).Visibility == Visibility.Visible)
            {
                told = ((TextBlock)finished.FindName("ANotSavedLine")).Text.Split('\n').Length;
            }
            if ((refuseElevation || reads || places || choice is not null || removal is not null || after is not null) && point == "done")
            {
                if (tryAgain && !retried && Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } stopped)
                {
                    // the job ended badly and its page offers Try again:
                    // the person presses it, and the job (which now goes well) is run again from the start
                    retried = true;
                    firstPage = stopped.Screen.Step + " " + stopped.Screen.Primary + " " + stopped.Screen.Secondary
                        + (stopped.Screen.Danger == SetupButton.None ? string.Empty : " " + stopped.Screen.Danger);
                    engine.JobEnds = thenFails ? "failed" : null;   // or fails by itself, with nobody pressing Cancel
                    engine.PackageWorks &= !thenFails;
                    engine.DetectFails = thenDetectFails;   // the look at the PC that follows fails, and Try again is pressed once more
                    setup.Press(SetupButton.TryAgain);
                    return;
                }
                if (retried && thenDetectFails && !checkFailed)
                {
                    checkFailed = true;
                    engine.DetectFails = false;
                    setup.Press(SetupButton.TryAgain);
                    return;
                }
                // the last screen is on show: the person reads it and closes it, or with --open presses Open (a stand-in start: no program
                // runs)
                page = true;
                _ = calledOff?.Join(TimeSpan.FromSeconds(30));   // it is called off before this page, and must see so before the setup quits
                bool opensItself = false;   // a run the app started opens the app from this page by itself
                if (Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } shown)
                {
                    opensItself = byApp && programThere && shown.Screen.Job == SetupJob.Update && shown.Screen.Primary == SetupButton.Open;
                    last = shown.Screen.Step + " " + shown.Screen.Primary + " \"" + shown.Screen.Page.Headline + "\"";
                }
                if (!opensItself) { setup.Press(open is null ? SetupButton.Close : SetupButton.Open); }
            }
            if (point == "refused" && Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } refused)
            {
                last = refused.Screen.Step + " " + refused.Screen.Primary + " \"" + refused.Screen.Page.Headline + "\"";
                setup.Press(SetupButton.Close);
            }
            // the person reads why the update failed, and whether the app is open again, and closes the page
            if (point == "opened-again")
            {
                SetupScreen? why = Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault()?.Screen;
                if (why is not null && why.Page.Line.EndsWith(" did not open again.", StringComparison.Ordinal))
                {
                    stayed = why.Step + " " + why.Primary + " " + why.Secondary + " \"" + why.Page.Line + "\"";
                }
                setup.Press(SetupButton.Close);
            }
            if (point == "not-opened")
            {
                // the window stayed, saying what could not be opened: the person reads it and closes it
                if (Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { } shown)
                {
                    stayed = shown.Screen.Step + " " + shown.Screen.Primary + " " + shown.Screen.Secondary + " \""
                        + shown.Screen.Page.Line + "\"";
                }
                setup.Press(SetupButton.Close);
            }
        };
        setup.Notice = (_, _) =>
        {
            _ = Interlocked.Increment(ref notices);
            if (noticeFails) { throw new InvalidOperationException("the notice was made to fail"); }
        };
        setup.Tell = (text, title) =>
        {
            _ = Interlocked.Increment(ref notices);
            toldText = title + ": " + text;
        };
        string? opened = null;
        if (release is not null)
        {
            // the PC's .NET Framework played: "absent" for no Release value, else the value (461814 is Windows 10 LTSC 1809's 4.7.2)
            int? value = release == "absent" ? null : int.Parse(release, CultureInfo.InvariantCulture);
            setup.FrameworkRelease = () => value;
        }
        setup.Ask = (_, _) =>
        {
            _ = Interlocked.Increment(ref notices);
            if (noticeFails) { throw new InvalidOperationException("the question was made to fail"); }
            return yes;
        };
        // what was opened, and what became of it: started unless --open says otherwise (nothing is started either way)
        Sgc.Core.ShellStartOutcome? outcome = open switch
        {
            null or "started" => Sgc.Core.ShellStartOutcome.Started,
            "refused" => Sgc.Core.ShellStartOutcome.Refused,
            "no-desktop" => Sgc.Core.ShellStartOutcome.NoDesktopShell,
            "no-answer" => Sgc.Core.ShellStartOutcome.NoAnswer,
            "timed-out" => Sgc.Core.ShellStartOutcome.TimedOut,
            "throws" => null,
            _ => throw new ArgumentException("Unknown --open: " + open),
        };
        setup.OpenAsThePerson = target =>
        {
            if (target == SampleSetup.Facts.PrivacyPage)
            {
                privacyOpened = target;
                privacyAsked.Set();
                return new Sgc.Core.ShellStartResult(privacy == "refused"
                    ? Sgc.Core.ShellStartOutcome.Refused
                    : Sgc.Core.ShellStartOutcome.Started, "stand-in");
            }
            opened = target;
            return new Sgc.Core.ShellStartResult(outcome ?? throw new InvalidOperationException("the start was made to fail"),
                "stand-in for " + target);
        };
        // the app's program is there to open, or not: never this PC's own files (the stand-in's folders are not Windows')
        setup.ProgramThere = path => programThere && path.EndsWith(SampleSetup.Facts.ProgramPath, StringComparison.Ordinal);
        setup.RestartWaits = folder => restartWaits && folder == @"C:\Program Files\Sample App";
        setup.RestartTakesFiles = folder => filesLost && folder == @"C:\Program Files\Sample App";
        // the person's Cancel lands during the job, before Burn rolls back
        if (cancelBeforeRollback) { engine.BeforeRollback = () => setup.Press(SetupButton.Cancel); }
        bool saidCancelling = false;
        if (cancelBeforePackage)   // or while the files are made ready, before the package runs
        {
            engine.BeforePackage = () =>
            {
                setup.Press(SetupButton.Cancel);
                saidCancelling = window is { } ui && SaysCancelling(ui);
            };
        }
        string working = "none", closing = "none", lines = string.Empty;
        engine.WhilePackageWorks = () =>
        {
            working = CancelIs(window);
            if (works == "working") { setup.Press(SetupButton.Cancel); }
            lines = window is { } ui && SaysCancelling(ui) ? " cancelling-said" : " cancelling-unsaid";
        };
        engine.OncePackageCommitted = () =>
        {
            closing = CancelIs(window);
            if (works == "committed") { setup.Press(SetupButton.Cancel); }
            lines += window is { } ui && SaysCancelling(ui) ? " cancelling-said" : " cancelling-unsaid";
        };
        if (works == "closing")
        {
            engine.AsPackageCloses = () =>
            {
                setup.Press(SetupButton.Cancel);
                // without --line the closing step follows at once
                if (saysLines) { lines += window is { } ui && SaysCancelling(ui) ? " cancelling-said" : " cancelling-unsaid"; }
            };
        }
        // in the last moments, while the window still shows progress
        if (works is "done" or "unsaid") { engine.AsPackageEnds = () => setup.Press(SetupButton.Cancel); }
        // the app's open copies are ended before its package runs: never this PC's own processes, only which program, and how often
        int endCalls = 0, forward = 0;
        setup.ComeForward = _ => ++forward > 0;   // counted only: a test never takes the keyboard
        bool endedTheProgram = true;
        setup.EndApp = path =>
        {
            _ = Interlocked.Increment(ref endCalls);
            // the family's ender itself, as built for 4.8 and as the setup makes it, over a stand-in list of processes: one copy at the
            // program (in other capitals), one elsewhere; its close signal is the real one, under a name no app listens on, so the copy is
            // asked first, none answers, and it is ended at once
            SetupFacts asking = SampleSetup.Facts with { OneCopyName = "SgcNet48RunNoListener" + Guid.NewGuid().ToString("N") };
            int ended = SetupApplication.EnderFor(asking, new StandInProcesses(path)).EndRunning(path, TimeSpan.FromSeconds(10));
            endedTheProgram &= path.EndsWith("\\" + SampleSetup.Facts.ProgramPath, StringComparison.Ordinal) && ended == 1;
            return ended;
        };
        engine.Serve(setup);
        Thread burn = new(setup.RunHere) { IsBackground = true, Name = "Stand-in for Burn's thread" };
        burn.SetApartmentState(ApartmentState.MTA);   // Burn's thread is not an STA one (SetupApplication)
        burn.Start();
        bool quit = engine.WaitForQuit(TimeSpan.FromMinutes(1));
        string apply = engine.Refused ? "refused" : engine.AppliedWith is null ? "none" : "handle";
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "quit {0} plan {1} apply {2} notices {3}{4}{5}{6}{7}{8}{9}{10}{11}{12}{13}{14}{15}{16}{17}{18}{19}{20}",
            engine.QuitWith?.ToString(CultureInfo.InvariantCulture) ?? "none", engine.Planned?.ToString() ?? "none", apply, notices,
            engine.QuitUnderJob ? " under-job" : string.Empty,
            release is null ? string.Empty : begun ? " window" : " no-window",
            opened is null ? string.Empty : " opened " + opened,
            (!refuseElevation ? string.Empty : page ? " page" : " no-page")
                + (front ? " forward " + forward.ToString(CultureInfo.InvariantCulture) : string.Empty),
            !reads ? string.Empty : " last " + (last ?? "none"),
            !cancelBeforeRollback ? string.Empty : " rollback-cancel " + (engine.RollbackCancelled?.ToString() ?? "none"),
            works is null
                ? string.Empty
                : " cancelled-at " + (engine.CancelledAt ?? "none") + " button " + working + " " + closing
                    + (saysLines ? lines : string.Empty),
            !closes
                ? string.Empty
                : " closes " + endCalls.ToString(CultureInfo.InvariantCulture)
                    + (endCalls > 0 && !endedTheProgram ? " elsewhere" : string.Empty),
            open is null ? string.Empty : " stayed " + (stayed ?? "none"),
            choice is null
                ? string.Empty
                : " choice " + (choiceShown ? "shown" : "hidden") + " read " + choiceReads.ToString(CultureInfo.InvariantCulture)
                + " saved " + (saved.Count == 0 ? "none" : string.Join(",", saved))
                + string.Concat(engine.Variables.Select(v => " set " + v.Key + "=" + v.Value))
                + (told > 0 ? " told " + told.ToString(CultureInfo.InvariantCulture) : string.Empty) + during
                + (privacy is null
                    ? string.Empty
                    : " privacy " + (privacyOpened ?? "none") + (addressShown ? " address-shown" : " address-hidden")),
            !places ? string.Empty : " places " + (placesOf ?? "none"),
            !tryAgain ? string.Empty : " first " + (firstPage ?? "none"),
            !shownAsked
                ? string.Empty
                : (everShown ? " shown" : " never-shown")
                    + (toldText is null ? string.Empty : " told \"" + toldText.Replace("\n", "|") + "\""),
            !cancelBeforePackage ? string.Empty : saidCancelling ? " cancelling-said" : " cancelling-unsaid",
            (shutdown is null ? string.Empty : " shut-down " + (engine.ShutDown ?? "none"))
                + (wordsNow is null ? string.Empty : " words-asked " + wordsAsked.ToString(CultureInfo.InvariantCulture)),
            removal is null
                ? string.Empty
                : " removal " + removalSaid
                    + (engine.Variables.TryGetValue(SampleSetup.Removal.Variable, out string? given) ? " set " + given : " unset")
                    + " looked " + looked.ToString(CultureInfo.InvariantCulture) + (tryAgain ? " asked " + removalAsked : string.Empty),
            (after is null ? string.Empty : " after " + (afterSaid ?? "none"))
                + (second is null ? string.Empty : " second " + secondSaid)
                + (answer is null
                    ? string.Empty
                    : " second-setup " + asked + (engine.Detected ? " looked-at-the-pc" : string.Empty) + " " + engine.ShutDownAction)));
        secondUp?.Dispose();
        secondShown?.Dispose();
        secondNothing?.Dispose();
        lock (engine.Log) { foreach (string line in engine.Log) { Console.Error.WriteLine(line); } }
        return quit ? 0 : 3;
    }

    // as WPF does when Windows says that the person signs out
    private static void SignOut()
    {
        const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic;
        object args = Activator.CreateInstance(typeof(SessionEndingCancelEventArgs), Inner, null,
            [ReasonSessionEnding.Logoff], CultureInfo.InvariantCulture);
        _ = typeof(Application).GetMethod("OnSessionEnding", Inner).Invoke(Application.Current, [args]);
    }

    // the window takes no keyboard here, so the key goes to the button that would have it, and then to the button that answers it
    private static void PressKey(Window window, Key key)
    {
        DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(700) };   // no press counts just after the buttons changed
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            PressNow(window, key);
        };
        wait.Start();
    }

    private static void PressNow(Window window, Key key)
    {
        PresentationSource source = PresentationSource.FromVisual(window);
        KeyEventArgs args = new(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
        ((UIElement)FocusManager.GetFocusedElement(window)).RaiseEvent(args);
        if (!args.Handled) { _ = AccessKeyManager.ProcessKey(source, key == Key.Escape ? "\u001B" : "\r", false); }
    }

    /// <summary><c>--sign-in</c>: an entry like the one that opens an app at sign-in is taken away through the whole of HKEY_USERS, as
    /// setup does, from a key of the test's own. Writes what the log says and what is left.</summary>
    private static int TakesASignInEntryAway()
    {
        const string App = "Sample", Program = @"C:\Program Files\Sample\Sample.exe";
        string key = @"Software\SGC Labs Tests\" + Guid.NewGuid().ToString("N");
        using System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent();
        try
        {
            using Microsoft.Win32.RegistryKey run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key);
            run.SetValue(App, Sgc.Core.StartWithWindows.CommandFor(Program));
            run.SetValue("Other", Sgc.Core.StartWithWindows.CommandFor(Program));
            Sgc.Core.StartWithWindows.RemoveFromAccount(App, Program, Console.WriteLine,
                Microsoft.Win32.Registry.Users, me.User!.Value, key);
            Console.WriteLine("left " + string.Join(",", run.GetValueNames()));
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false); }
        return 0;
    }

    // whether the window says that it is cancelling, once it has done what the setup has already asked of its thread
    private static bool SaysCancelling(Dispatcher ui) => ui.Invoke(
        () => (Application.Current.Windows.OfType<SetupWindow>()
            .FirstOrDefault()?.FindName("AStep") as TextBlock)?.Text == Sgc.Core.ProgressLine.Ongoing(SampleSetup.Facts.Words.Cancelling),
        DispatcherPriority.Background);

    // whether the window's Cancel can be pressed, looked at behind what the setup has already asked of the window's thread
    private static string CancelIs(Dispatcher? ui)
    {
        string answer = "none";
        ui?.Invoke(() =>
        {
            if (Application.Current.Windows.OfType<SetupWindow>().FirstOrDefault() is { Screen.Secondary: SetupButton.Cancel } shown)
            {
                answer = ((Button)shown.FindName("ASecondary")).IsEnabled ? "on" : "off";
            }
        }, DispatcherPriority.Background);
        return answer;
    }

    /// <summary>Two processes named as the app's program: one running it (its path in capitals),
    /// one running a program of that name in another folder.</summary>
    private sealed class StandInProcesses(string program) : Sgc.Core.IProcessTable
    {
        public System.Collections.Generic.IReadOnlyList<int> IdsNamed(string imageName) => [1, 2];

        public Sgc.Core.IOpenedProcess? Open(int id) =>
            new Opened(id == 1 ? program.ToUpperInvariant() : Path.Combine(Path.GetTempPath(), Path.GetFileName(program)));

        private sealed class Opened(string path) : Sgc.Core.IOpenedProcess
        {
            public string? ImagePath => path;
            public bool InThisSession => true;
            public bool Terminate() => true;
            public bool WaitForExit(TimeSpan span) => true;
            public void Dispose() { }
        }
    }

    private static SetupFacts AppFacts(string program, string type)
    {
        Type words = Assembly.LoadFrom(program).GetType(type, throwOnError: true)!;
        PropertyInfo property = words.GetProperty("Facts", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException($"{type} in {program} has no static Facts property.");
        return (SetupFacts)property.GetValue(null)!;
    }

    private static int Draw(SetupFacts facts, string? folder)
    {
        string framework = RuntimeInformation.FrameworkDescription;
        Console.WriteLine(framework);
        if (!framework.StartsWith(".NET Framework 4.8", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("This runs on .NET Framework 4.8 only, the framework the setup programs ship on.");
            return 1;
        }
        Application app = new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source =
            new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml") });
        int drawn = 0, more = 0, notOpened = 0;
        // every change lands at once, so what is drawn is the screen at rest
        using IDisposable still = MotionPreference.Force(still: true);
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast })
        {
            // high contrast is drawn with a stand-in for Windows' "High contrast black" (a real one
            // cannot be switched on from a program), as if Windows were in it
            bool high = mode == BrandMode.HighContrast;
            ContrastStandIn.Set(app.Resources, high);
            using IDisposable contrast = Contrast.Force(high);
            _ = BrandTheme.Swap(app.Resources, mode);
            foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
            {
                // only an app with an earlier installer has this screen
                if (refusal == SetupRefusal.RemoveEarlier && facts.Words.RemoveEarlier is null) { continue; }
                // a newer version, there to open
                Shoot(facts, mode, step, job, refusal, folder, "", [1, 1.5], null, programThere: refusal == SetupRefusal.NewerInstalled);
                drawn++;
            }
            // an update or a repair stopped once Windows began changing the PC
            // and a stopped or failed removal with the app there to open
            foreach ((SetupStep step, SetupJob job, bool there) in SampleSetup.BegunScreens.Concat(SampleSetup.RemovalScreens))
            {
                Shoot(facts, mode, step, job, SetupRefusal.None, folder, "", [1, 1.5], null, begun: true, programThere: there);
                drawn++;
            }
            // a job Windows refused its permission
            foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
            {
                Shoot(facts, mode, SetupStep.Failed, job, SetupRefusal.None, folder, "-blocked", [1, 1.5], null,
                    code: SetupFlow.PermissionBlocked);
                drawn++;
            }
            // a job Windows Installer refused as its package started, after the app was closed:
            // busy with another installation, or forbidden by policy
            foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
            {
                Shoot(facts, mode, SetupStep.Failed, job, SetupRefusal.None, folder, "-busy", [1, 1.5], null, begun: true,
                    code: SetupFlow.InstallerBusy);
                drawn++;
            }
            Shoot(facts, mode, SetupStep.Failed, SetupJob.Update, SetupRefusal.None, folder, "-busy", [1, 1.5], null, begun: true,
                programThere: true, code: SetupFlow.InstallerBusy);
            Shoot(facts, mode, SetupStep.Failed, SetupJob.Update, SetupRefusal.None, folder, "-policy", [1, 1.5], null, begun: true,
                programThere: true, code: SetupFlow.PolicyForbidden);
            Shoot(facts, mode, SetupStep.Failed, SetupJob.Update, SetupRefusal.None, folder, "-files-lost", [1, 1.5], null,
                begun: true, filesLost: true);
            drawn += 3;
            // a job that needs a restart to finish
            foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
            {
                Shoot(facts, mode, SetupStep.Done, job, SetupRefusal.None, folder, "-restart", [1, 1.5], null,
                    code: SetupFlow.RestartRequired, restartRequired: true);
                drawn++;
            }
            // the biggest text Windows offers, on the screens with the most words; and Learn more open, what it says on show
            foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Repair })
            {
                using IDisposable text = TextScale.Force(225);
                Shoot(facts, mode, SetupStep.Ready, job, SetupRefusal.None, folder, "-225", [1], null);
                more++;
            }
            using (TextScale.Force(225))
            {
                Shoot(facts, mode, SetupStep.Failed, SetupJob.Update, SetupRefusal.None, folder, "-files-lost-225", [1], null,
                    begun: true, filesLost: true);
                more++;
            }
            Shoot(facts, mode, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, folder, "-open", [1, 1.5],
                w => ((FoldLink)w.FindName("AMore")).IsOpen = true);
            more++;
            if (facts.Options is { } options)
            {
                Shoot(facts, mode, SetupStep.Ready, SetupJob.Install, SetupRefusal.None, folder, "-options", [1, 1.5],
                    w => ((FoldLink)w.FindName("AOptions")).IsOpen = true);
                Shoot(facts, mode, SetupStep.Done, SetupJob.Install, SetupRefusal.None, folder, "-not-saved", [1, 1.5],
                    w => w.SayNotSaved([.. options.Choices.Select(c => c.NotSaved)]));
                more += 2;
            }
            // what its button opens could not be opened, or had not opened when the setup stopped waiting: the window stays and says so
            Shoot(facts, mode, SetupStep.Done, SetupJob.Install, SetupRefusal.None, folder, "-not-opened", [1, 1.5],
                w => NotOpened(w, facts, facts.AppName, false));
            Shoot(facts, mode, SetupStep.Done, SetupJob.Install, SetupRefusal.None, folder, "-not-opened-yet", [1, 1.5],
                w => NotOpened(w, facts, facts.AppName, true));
            Shoot(facts, mode, SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsUpdates, folder, "-not-opened", [1, 1.5],
                w => NotOpened(w, facts, facts.Words.SettingsName, false));
            notOpened += 3;
        }
        Console.WriteLine("drew " + drawn.ToString(CultureInfo.InvariantCulture) + " screens");
        Console.WriteLine("drew " + more.ToString(CultureInfo.InvariantCulture) + " more at 225% text or with Learn more open");
        Console.WriteLine("drew " + notOpened.ToString(CultureInfo.InvariantCulture) + " where what a button opens was not opened");
        return 0;
    }

    /// <summary>
    /// <c>--unlisted</c>: the last page of a removal, announced to a UI Automation client that WPF has lost from its list of listeners.
    /// Writes <c>listed</c> or <c>unlisted</c>, whether WPF knew of the client at that moment, then what the client heard.
    /// </summary>
    private static int SaysToAnUnlistedReader()
    {
        SetupFacts facts = SampleSetup.Facts;
        SetupWindow w = new(facts)
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000
        };
        w.Present(SetupScreens.For(SetupStep.Working, SetupJob.Remove, SetupRefusal.None, facts.Words));
        w.Show();
        using UnlistedReader reader = new(w);
        w.Present(SetupScreens.For(SetupStep.Done, SetupJob.Remove, SetupRefusal.None, facts.Words));
        string[] heard = reader.Hear(TimeSpan.FromSeconds(8));
        Console.WriteLine((reader.Listed ? "listed" : "unlisted") + string.Concat(heard.Select(said => " \"" + said + "\"")));
        w.MayClose = true;
        w.Close();
        return 0;
    }

    // one screen in one set, checked, and drawn at each display scale
    private static void Shoot(SetupFacts facts, BrandMode mode, SetupStep step, SetupJob job, SetupRefusal refusal, string? folder,
        string kind, double[] scales, Action<SetupWindow>? change,
        bool begun = false, bool programThere = false, int code = 1603, bool restartRequired = false, bool filesLost = false)
    {
        SetupWindow w = new(facts)
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000
        };
        try
        {
            if (facts.Options is { } offered) { w.Offer([.. offered.Choices.Select(_ => true)]); }
            w.Present(SetupScreens.For(step, job, refusal, facts.Words, code, begun, programThere, restartRequired, filesLost));
            if (step == SetupStep.Working)
            {
                w.Progress(40);
                w.Step(facts.Words.Working[job].Line);
            }
            w.Show();
            change?.Invoke(w);
            w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);   // loaded, laid out and drawn once
            string name = (begun ? SampleSetup.BegunName(step, job, programThere) + "-" + Slug(mode)
                : ("setup-" + step + "-" + (refusal == SetupRefusal.None ? job.ToString() : refusal.ToString()) + "-"
                    + Slug(mode))).ToLowerInvariant() + kind;
            Check(w, name, mode);
            BitmapSource? first = null;
            foreach (double scale in scales)
            {
                BitmapSource picture = Picture(w, scale);
                if (first is null) { first = picture; }
                else if (picture.PixelWidth < first.PixelWidth * scale * 0.97)
                {
                    throw new InvalidOperationException($"{name}: the {scale * 100}% picture is not drawn larger.");
                }
                if (folder is not null)
                {
                    Save(picture,
                        Path.Combine(folder,
                            name + (scale is 1 ? "" : "-" + (scale * 100).ToString(CultureInfo.InvariantCulture)) + ".png"));
                }
            }
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    }

    // the screen the window stays on when what its button opens was not opened, as the setup shows it after the buttons waited
    private static void NotOpened(SetupWindow w, SetupFacts facts, string name, bool timedOut)
    {
        w.Waiting(true);
        w.Present(SetupScreens.NotOpened(w.Screen, name, timedOut, facts.Words));
        w.Waiting(false);
    }

    // the screen is on show as it should be: the title bar, the picture, the statement,
    // and its primary button with the page's words when it has one
    private static void Check(SetupWindow w, string name, BrandMode mode)
    {
        // high contrast drawn as high contrast: the page is the stand-in's black, not whatever this PC's own colours are
        if (mode == BrandMode.HighContrast
            && (w.TryFindResource("Brand.Window") is not SolidColorBrush { Color: var page } || page != Colors.Black))
        {
            throw new InvalidOperationException($"{name}: the high contrast set does not draw with the stand-in's colours.");
        }
        if (mode == BrandMode.HighContrast
            && (w.TryFindResource("Brand.HeaderRim") is not SolidColorBrush { Color: var rim } || rim != Colors.White))
        {
            throw new InvalidOperationException($"{name}: the window's edge is not the stand-in's white in the high contrast set.");
        }
        FrameworkElement hero = (FrameworkElement)w.FindName("AHero"), picture = (FrameworkElement)w.FindName("APicture");
        if (picture.Visibility != Visibility.Visible)   // the app gives its own, which stands over the words
        {
            picture = (FrameworkElement)((PictureRoom)((ScrollViewer)w.FindName("AScroll")).Parent).Children[0];
        }
        if (hero.ActualHeight <= 0 || picture.ActualHeight <= 0 || WindowBar.GetBar(w) is not { ActualHeight: > 0 })
        {
            throw new InvalidOperationException($"{name}: the title bar, the picture or the statement is not laid out.");
        }
        if (w.Screen.Primary != SetupButton.None)
        {
            Button primary = (Button)w.FindName("APrimary");
            if (primary.Visibility != Visibility.Visible || primary.ActualWidth <= 0 || primary.Content is not string { Length: > 0 })
            {
                throw new InvalidOperationException($"{name}: the primary button is not on show with its words.");
            }
        }
    }

    // the window as it is drawn, with its own title bar, at a display scale
    private static RenderTargetBitmap Picture(Window window, double scale)
    {
        UIElement root = (UIElement)VisualTreeHelper.GetChild(window, 0);
        Size size = root.RenderSize;
        RenderTargetBitmap bitmap = new((int)Math.Floor(size.Width * scale), (int)Math.Floor(size.Height * scale), 96 * scale,
            96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(window);
        bitmap.Freeze();
        return bitmap;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnableWindow(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool bEnable);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr hWnd);

    private static string Slug(BrandMode mode) =>
        mode switch { BrandMode.Light => "light", BrandMode.Dark => "dark", _ => "high-contrast" };

    private static void Save(BitmapSource picture, string path)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(path);
        png.Save(file);
    }
}
