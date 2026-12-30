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
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Sgc.Shell.Design;

namespace Sgc.Setup.Tests;

/// <summary>
/// A sample app's setup words and the list of every screen, shared by the setup window's tests (.NET 11) and the .NET Framework 4.8 run of
/// the same window (tests\Sgc.Setup.Net48Run, which compiles this file too: so it is written for both).
/// </summary>
internal static class SampleSetup
{
    public const string App = "Sample App";

    public static SetupPage Page(string headline, string line = "", string[]? facts = null, string[]? more = null, string primary = "") =>
        new(headline, line, facts ?? [], more ?? [], primary);

#pragma warning disable CA2263 // the generic overload is not in .NET Framework 4.8, which compiles this file too
    private static readonly SetupJob[] AllJobs = (SetupJob[])Enum.GetValues(typeof(SetupJob));
#pragma warning restore CA2263

    // sample words of the length an app's are, so the pictures show the window as a person sees it:
    // one statement, a short line, the facts, Learn more
    public static readonly SetupWords Words = new()
    {
        Checking = Page("Checking this PC…"),
        Install = Page("Install Sample App?", "It is for everyone who uses this PC.",
            ["Sample App does one useful thing on this PC.", "It reads nothing of yours.", "Nothing changes until you start it."],
            ["Sample App is free software under the GNU General Public License, version 3 or later.",
                "Removing it later removes everything it put on this PC."], "Install"),
        Update = Page("Update Sample App?", "Sample App closes while it updates.", more: ["Your settings are kept."], primary: "Update"),
        Repair = Page("Repair Sample App?", "Already installed. Repair puts back missing files.",
            more: ["Your settings are kept."], primary: "Repair"),
        Remove = Page("Remove Sample App?", "Everything it put on this PC goes too.", primary: "Remove"),
        Working = Jobs(j => Page($"{Verb(j)} Sample App", $"{Verb(j)} files")),
        Done = Jobs(j => j == SetupJob.Remove
            ? Page("Sample App is removed", "Nothing it put on this PC is left.")
            : Page($"Sample App is {Past(j)}", "Open it to start.", primary: "Open Sample App")),
        // a job Windows finishes only with a restart: nothing to open yet, only Close
        RestartNeeded = Jobs(j => Page($"Restart this PC to finish the {Noun(j)}", j == SetupJob.Remove ? "" : "Then open Sample App.")),
        Failed = Jobs(j => j == SetupJob.Remove
            ? Page("Sample App was not removed", "Open it to check what it still does.",
                more: ["Windows stopped it (error {code})."], primary: "Open Sample App")
            : Page($"Sample App was not {Past(j)}", j == SetupJob.Repair ? "It is still installed." : "Nothing on this PC was changed.",
                more: ["Windows stopped it (error {code})."])),
        Cancelled = Page("Nothing was changed"),
        // once Windows began changing the PC, Sample App's installer may have closed it:
        // these never say nothing was changed, and offer to open it again
        CancelledMidJob = Jobs(j => Page($"The {Noun(j)} was stopped", "Sample App may have been closed.",
            more: ["The version you had is still installed."], primary: "Open Sample App")),
        FailedMidJob = Jobs(j => Page($"Sample App was not {Past(j)}", "Sample App may have been closed.",
            more: ["Windows stopped it (error {code})."], primary: "Open Sample App")),
        RemoveCancelled = Page("Sample App was not removed", "Open it to check what it still does.", primary: "Open Sample App"),
        RemoveStoppedWithoutApp = "It may have stopped working.",
        Blocked = Jobs(j => Page($"Sample App was not {Past(j)}", "Nothing on this PC was changed.",
            more: ["This PC's settings refused it (error {code}). Ask an administrator of this PC."])),
        // Windows Installer was busy with another installation: no removal, which keeps its failed page
        Busy = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Sample App was not installed", "Windows is busy with another installation.",
                more: ["Let it finish, then try again (error {code})."]),
            [SetupJob.Update] = Page("Sample App was not updated", "Windows is busy with another installation.",
                more: ["Let it finish, then try again (error {code})."]),
            [SetupJob.Repair] = Page("Sample App was not repaired", "Windows is busy with another installation.",
                more: ["Let it finish, then try again (error {code})."]),
        },
        WindowFailed = Page("Sample App's setup could not open its window", "Nothing was changed."),
        FrameworkNeeded = Page("Sample App needs .NET Framework 4.8", "Open Microsoft's page to get it?"),
        NewerInstalled = Page("A newer Sample App is installed", "Nothing was changed.", primary: "Open Sample App"),
        WindowsUpdates = Page("Windows needs its updates first", "Install them, then try again.", primary: "Open Windows Update"),
        WindowsTooOld = Page("Sample App needs a newer Windows", "Nothing was changed."),
        RestartFirst = Page("Restart this PC first", "Then try again."),
        FilesLost = Jobs(j => Page($"The {Noun(j)} did not finish", "Restart this PC, then install Sample App again.")),
        RemoveEarlier = Page("Remove the earlier Sample App first", "Then run this again.", primary: "Open installed apps"),
        Preparing = "Getting ready",
        CancelButton = "Cancel",
        CloseButton = "Close",
        RemoveButtonSpoken = "Remove Sample App…",
        LearnMoreButton = "Learn more",
        GoHelp = "Windows asks for your permission next.",
        CheckingStatus = "Checking…",
        NotOpened = "{name} could not be opened.",
        NotOpenedYet = "{name} has not opened yet.",
        SettingsName = "Settings",
    };

    // a stand-in mark and a stand-in craft: the library holds no app's
    public static readonly SetupFacts Facts = new(App, Mark, Words, @"Sample App\SampleApp.exe")
    {
        // a dart, about 100 long
        Craft = look => new GeometryDrawing(look.Mode == BrandMode.HighContrast ? look.Ink : Brushes.SteelBlue, null,
            Geometry.Parse("M 50,0 L -50,-36 L -30,0 L -50,36 Z")),
        LicencePage = "https://example.com/licence",
        PrivacyPage = "https://example.com/privacy",
    };

    private static DrawingImage Mark()
    {
        DrawingImage mark = new(new GeometryDrawing(null, new Pen(Brushes.LightSkyBlue, 3),
            new EllipseGeometry(new Point(14, 14), 12, 12)));
        mark.Freeze();
        return mark;
    }

    // what the person may turn off or add before a first install (SetupOptions); no test reads or writes it under this PC's own names
    public static readonly SetupChoice Choice = new()
    {
        Label = "Check for news",
        Line = "Asks the sample site once a day.",
        Key = @"Software\SGC Labs Tests\Sample App",
        Value = "CheckForNews",
        OnArguments = "--news=on",
        OffArguments = "--news=off",
        NotSaved = "Set Check for news in Settings.",
    };

    // a choice only the app's program can carry out, with words that say it all
    public static readonly SetupChoice StartChoice = new()
    {
        Label = "Open Sample App at sign-in",
        Key = @"Software\SGC Labs Tests\Sample App",
        Value = "StartAtSignIn",
        OnArguments = "--start=on",
        OffArguments = "--start=off",
        DoneByProgram = true,
        NotSaved = "Set Open at sign-in in Settings.",
    };

    public static readonly SetupAddition Shortcut = new() { Label = "Add a desktop shortcut", Variable = "DesktopShortcut" };

    public static readonly SetupOptions Options = new()
    {
        Button = "Options",
        Saving = "Saving your choices",
        Choices = [Choice, StartChoice],
        Additions = [Shortcut],
    };

    // the same app, offering those
    public static readonly SetupFacts OptionsFacts = Facts with { Options = Options };

    /// <summary>An app with one thing to choose, which needs no link.</summary>
    public static readonly SetupFacts OneChoiceFacts = Facts with { Options = Options with { Choices = [] } };

    public const string Kept = "Your sample stays.";

    // something the app made on this PC that its removal may take too (SetupRemoval); no test looks for it on this one
    public static readonly SetupRemoval Removal = new()
    {
        Label = "Remove my sample too",
        Line = "It cannot be brought back.",
        KeptLine = () => Kept,
        More = "Your sample does not come back with it.",
        Working = "Removing your sample",
        Variable = "RemoveSample",
    };

    public static readonly SetupAfterwards Afterwards = new()
    {
        Question = SetupPage.Plain("Delete your history and settings too?",
            App + " is removed." + Environment.NewLine + "Its history and settings are still on this\u00A0PC.")
            with { Facts = ["Deleting them cannot be undone."] },
        Deleted = SetupPage.Plain("Your history and settings are deleted"),
        SomeLeft = SetupPage.Plain("Some files could not be deleted", "They are still on this PC."),
        NotAsked = "Any history and settings stay on this PC.",
    };

    /// <summary>Every screen the window can show: each step of each job, and every refusal.</summary>
    public static IReadOnlyList<(SetupStep Step, SetupJob Job, SetupRefusal Refusal)> Screens { get; } = AllScreens();

    private static List<(SetupStep, SetupJob, SetupRefusal)> AllScreens()
    {
        List<(SetupStep, SetupJob, SetupRefusal)> all = [(SetupStep.Checking, SetupJob.Install, SetupRefusal.None)];
        foreach (SetupJob job in AllJobs)
        {
            foreach (SetupStep step in new[] { SetupStep.Ready, SetupStep.Working, SetupStep.Done, SetupStep.Failed })
            {
                all.Add((step, job, SetupRefusal.None));
            }
        }
        all.Add((SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None));
        all.Add((SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None));
        all.Add((SetupStep.Refused, SetupJob.Install, SetupRefusal.NewerInstalled));
        all.Add((SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsUpdates));
        all.Add((SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier));
        all.Add((SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsTooOld));
        all.Add((SetupStep.Refused, SetupJob.Install, SetupRefusal.RestartFirst));
        return all;
    }

    /// <summary>
    /// The screens of an update or a repair cancelled or failed once Windows began changing the PC: with the app's program there to
    /// open, and without it.
    /// </summary>
    public static IReadOnlyList<(SetupStep Step, SetupJob Job, bool ProgramThere)> BegunScreens { get; } =
    [
        (SetupStep.Cancelled, SetupJob.Update, true),
        (SetupStep.Cancelled, SetupJob.Repair, true),
        (SetupStep.Failed, SetupJob.Update, true),
        (SetupStep.Failed, SetupJob.Repair, true),
        (SetupStep.Cancelled, SetupJob.Update, false),
        (SetupStep.Failed, SetupJob.Repair, false),
    ];

    /// <summary>
    /// A removal stopped or failed once Windows began changing the PC, with the app's program there to open, and a stopped one without it.
    /// The plain ones of <see cref="Screens"/> are those before that, without the program.
    /// </summary>
    public static IReadOnlyList<(SetupStep Step, SetupJob Job, bool ProgramThere)> RemovalScreens { get; } =
    [
        (SetupStep.Cancelled, SetupJob.Remove, true),
        (SetupStep.Failed, SetupJob.Remove, true),
        (SetupStep.Cancelled, SetupJob.Remove, false),
    ];

    /// <summary>A begun screen's name in the pictures: <c>setup-{step}-{job}-begun</c>,
    /// and <c>-open</c> after it when it offers to open the app.</summary>
    public static string BegunName(SetupStep step, SetupJob job, bool programThere) =>
        ("setup-" + step + "-" + job + "-begun" + (programThere ? "-open" : "")).ToLowerInvariant();

    private static Dictionary<SetupJob, SetupPage> Jobs(Func<SetupJob, SetupPage> page) => AllJobs.ToDictionary(j => j, page);

    private static string Verb(SetupJob job) =>
        job switch { SetupJob.Install => "Installing", SetupJob.Update => "Updating", SetupJob.Repair => "Repairing", _ => "Removing" };

    private static string Noun(SetupJob job) =>
        job switch { SetupJob.Install => "install", SetupJob.Update => "update", SetupJob.Repair => "repair", _ => "removal" };

    private static string Past(SetupJob job) =>
        job switch { SetupJob.Install => "installed", SetupJob.Update => "updated", SetupJob.Repair => "repaired", _ => "removed" };
}
