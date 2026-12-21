// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using Sgc.Core;

namespace Sgc.Core.Tests;

/// <summary>
/// The start an app's windows are given in place of <see cref="Process.Start(ProcessStartInfo)"/>: it hands the file name and the arguments to the
/// family's one unelevated start and nothing else, gives no process back, says a no as an exception the windows already catch, and refuses a
/// start it could not make as asked. Every test gives it a stand-in shell: none opens anything.
/// </summary>
public sealed class AsThePersonTests
{
    private const string Notepad = @"C:\Windows\System32\notepad.exe";

    /// <summary>A stand-in for <see cref="UnelevatedShell.Open"/> that writes down what it was asked and answers as told.</summary>
    private sealed class FakeShell(ShellStartOutcome outcome = ShellStartOutcome.Started)
    {
        public List<(string Target, string Arguments)> Asked { get; } = [];

        public ShellStartResult Open(string target, string arguments)
        {
            Asked.Add((target, arguments));
            return new ShellStartResult(outcome, "detail for the log: " + outcome);
        }
    }

    [Theory]
    [InlineData("https://www.example.org/page")]
    [InlineData("ms-settings:appsfeatures")]
    public void AnAddressGoesToTheShellAsItIsWithNoArgumentsAndNoProcessComesBack(string address)
    {
        FakeShell shell = new();
        Process? process = AsThePerson.Start(new ProcessStartInfo(address) { UseShellExecute = true }, shell.Open);
        Assert.Null(process);
        Assert.Equal([(address, "")], shell.Asked);
    }

    [Fact]
    public void AProgramsArgumentListIsQuotedIntoOneCommandLine()
    {
        FakeShell shell = new();
        ProcessStartInfo info = new(Notepad) { UseShellExecute = false };
        info.ArgumentList.Add(@"C:\Program Files\Sample App\current\LICENSE");
        info.ArgumentList.Add("plain");
        info.ArgumentList.Add("say \"hi\"");
        Assert.Null(AsThePerson.Start(info, shell.Open));
        Assert.Equal([(Notepad, "\"C:\\Program Files\\Sample App\\current\\LICENSE\" plain \"say \\\"hi\\\"\"")], shell.Asked);
    }

    [Fact]
    public void ArgumentsAlreadyWrittenAsOneLineArePassedAsTheyAre()
    {
        FakeShell shell = new();
        Assert.Null(AsThePerson.Start(new ProcessStartInfo(Notepad, "\"C:\\a b\\c.txt\" /p") { UseShellExecute = true }, shell.Open));
        Assert.Equal([(Notepad, "\"C:\\a b\\c.txt\" /p")], shell.Asked);
    }

    [Fact]
    public void AStartHandedOverAndNotAnsweredInTimeCountsAsOpened()
    {
        FakeShell shell = new(ShellStartOutcome.TimedOut);
        Assert.Null(AsThePerson.Start(new ProcessStartInfo("https://www.example.org/") { UseShellExecute = true }, shell.Open));
        Assert.Single(shell.Asked);
    }

    [Theory]
    [InlineData(ShellStartOutcome.NoDesktopShell)]
    [InlineData(ShellStartOutcome.Refused)]
    [InlineData(ShellStartOutcome.NoAnswer)]
    public void ANoFromTheShellIsTheExceptionAWindowCatchesAndItIsAskedOnlyOnce(ShellStartOutcome outcome)
    {
        FakeShell shell = new(outcome);
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(
            () => AsThePerson.Start(new ProcessStartInfo("https://www.example.org/") { UseShellExecute = true }, shell.Open));
        Assert.Equal("detail for the log: " + outcome, e.Message);
        Assert.Single(shell.Asked);   // no second try, and no other way of starting it
    }

    [Fact]
    public void EveryOutcomeIsEitherOpenedOrANo()
    {
        // a new outcome must be put on one side or the other here before it ships
        foreach (ShellStartOutcome outcome in Enum.GetValues<ShellStartOutcome>())
        {
            FakeShell shell = new(outcome);
            ProcessStartInfo info = new("https://www.example.org/") { UseShellExecute = true };
            if (outcome is ShellStartOutcome.Started or ShellStartOutcome.TimedOut) { Assert.Null(AsThePerson.Start(info, shell.Open)); }
            else { Assert.Throws<InvalidOperationException>(() => AsThePerson.Start(info, shell.Open)); }
        }
    }

    public static TheoryData<string, ProcessStartInfo> NotAsAsked() => new()
    {
        { "names nothing", new ProcessStartInfo() { UseShellExecute = true } },
        { "names nothing", new ProcessStartInfo("   ") { UseShellExecute = true } },
        { "Arguments and ArgumentList", new ProcessStartInfo(Notepad, "one") { ArgumentList = { "two" } } },
        // by name alone the shell and Windows' own program start look in different places
        { "full path", new ProcessStartInfo("notepad.exe") { UseShellExecute = false } },
        { "full path", new ProcessStartInfo(@"System32\notepad.exe") { UseShellExecute = false } },
        { "full path", new ProcessStartInfo("https://www.example.org/") { UseShellExecute = false } },
        // without the shell Windows runs a program or fails; the shell would open a document or run a script by its file type instead
        { "ending in .exe", new ProcessStartInfo(@"C:\Sample\readme.txt") { UseShellExecute = false } },
        { "ending in .exe", new ProcessStartInfo(@"C:\Sample\script.cmd") { UseShellExecute = false } },
        { "ending in .exe", new ProcessStartInfo(@"C:\Sample\tool.exe.lnk") { UseShellExecute = false } },
        // by less than its full path the shell looks from the starting program's folder: this app's, or the desktop shell's
        { "named in full", new ProcessStartInfo("notepad.exe") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo("notepad") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo(@"docs\readme.txt") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo(@"..\readme.txt") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo(@"\Sample\readme.txt") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo("C:readme.txt") { UseShellExecute = true } },           // a drive's current folder, not a scheme
        { "named in full", new ProcessStartInfo(" https://www.example.org/") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo("www.example.org/page") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo("1http://www.example.org/") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo("ht tp://www.example.org/") { UseShellExecute = true } },
        { "named in full", new ProcessStartInfo("www.example.org:8080/page") { UseShellExecute = true } },   // a host and its port, not a scheme
        { "named in full", new ProcessStartInfo("notes.txt:stream") { UseShellExecute = true } },
        // cmd.exe reads a batch file's line by its own rules, so no quoting carries arguments to one safely; and the shell may run one for a name
        // that does not say so (no ending, a shortcut), so only a program by its full path is given any
        { "given arguments", new ProcessStartInfo(@"C:\Sample\script.cmd") { UseShellExecute = true, ArgumentList = { "a&b" } } },
        { "given arguments", new ProcessStartInfo(@"C:\Sample\script.bat", "a") { UseShellExecute = true } },
        { "given arguments", new ProcessStartInfo(@"C:\Sample\tool", "a") { UseShellExecute = true } },
        { "given arguments", new ProcessStartInfo(@"C:\Sample\tool.lnk", "a") { UseShellExecute = true } },
        { "given arguments", new ProcessStartInfo(@"C:\Sample\notes.txt") { UseShellExecute = true, ArgumentList = { "a" } } },
        { "given arguments", new ProcessStartInfo("https://www.example.org/", "a") { UseShellExecute = true } },
        // Windows would cut the name or the line at the null character
        { "null character", new ProcessStartInfo("https://www.example.org/\0.example.net/") { UseShellExecute = true } },
        { "null character", new ProcessStartInfo(Notepad, "a\0b") { UseShellExecute = true } },
        // "edit" would open a script in an editor; "open", which is all this start does, would run it
        { "Verb", new ProcessStartInfo(@"C:\Sample\script.cmd") { UseShellExecute = true, Verb = "edit" } },
        { "Verb", new ProcessStartInfo(Notepad) { UseShellExecute = true, Verb = "runas" } },
        { "UserName", new ProcessStartInfo(Notepad) { UseShellExecute = false, UserName = "someone" } },
        { "Domain", new ProcessStartInfo(Notepad) { UseShellExecute = false, Domain = "SAMPLE" } },
        { "Password", new ProcessStartInfo(Notepad) { UseShellExecute = false, Password = new System.Security.SecureString() } },
        { "PasswordInClearText", new ProcessStartInfo(Notepad) { UseShellExecute = false, PasswordInClearText = "" } },
        { "LoadUserProfile", new ProcessStartInfo(Notepad) { UseShellExecute = false, LoadUserProfile = true } },
        { "WorkingDirectory", new ProcessStartInfo(Notepad) { UseShellExecute = true, WorkingDirectory = @"C:\Sample" } },
        { "RedirectStandardInput", new ProcessStartInfo(Notepad) { UseShellExecute = false, RedirectStandardInput = true } },
        { "RedirectStandardOutput", new ProcessStartInfo(Notepad) { UseShellExecute = false, RedirectStandardOutput = true } },
        { "RedirectStandardError", new ProcessStartInfo(Notepad) { UseShellExecute = false, RedirectStandardError = true } },
        { "StandardInputEncoding", new ProcessStartInfo(Notepad) { UseShellExecute = false, StandardInputEncoding = System.Text.Encoding.UTF8 } },
        { "StandardOutputEncoding", new ProcessStartInfo(Notepad) { UseShellExecute = false, StandardOutputEncoding = System.Text.Encoding.UTF8 } },
        { "StandardErrorEncoding", new ProcessStartInfo(Notepad) { UseShellExecute = false, StandardErrorEncoding = System.Text.Encoding.UTF8 } },
        { "CreateNoWindow", new ProcessStartInfo(Notepad) { UseShellExecute = false, CreateNoWindow = true } },
        { "CreateNewProcessGroup", new ProcessStartInfo(Notepad) { UseShellExecute = false, CreateNewProcessGroup = true } },
        { "WindowStyle", new ProcessStartInfo(Notepad) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden } },
        { "ErrorDialog", new ProcessStartInfo(Notepad) { UseShellExecute = true, ErrorDialog = true } },
    };

    [Theory]
    [MemberData(nameof(NotAsAsked))]
    public void AStartItCouldNotMakeAsAskedIsRefusedAndTheShellIsNeverAsked(string names, ProcessStartInfo info)
    {
        FakeShell shell = new();
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => AsThePerson.Start(info, shell.Open));
        Assert.StartsWith("Nothing was opened: ", e.Message, StringComparison.Ordinal);
        Assert.Contains(names, e.Message, StringComparison.Ordinal);
        Assert.Empty(shell.Asked);
    }

    [Fact]
    public void AnArgumentNoCommandLineCanCarryIsRefusedAndTheShellIsNeverAsked()
    {
        FakeShell shell = new();
        ProcessStartInfo info = new(Notepad) { UseShellExecute = false };
        info.ArgumentList.Add("before\0after");   // Windows would end the command line at the null character
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => AsThePerson.Start(info, shell.Open));
        Assert.IsType<ArgumentException>(e.InnerException);
        Assert.Empty(shell.Asked);

        info = new(Notepad) { UseShellExecute = false };
        info.ArgumentList.Add(null!);   // the list takes it; no command line can say it
        e = Assert.Throws<InvalidOperationException>(() => AsThePerson.Start(info, shell.Open));
        Assert.StartsWith("Nothing was opened: ", e.Message, StringComparison.Ordinal);
        Assert.IsType<ArgumentException>(e.InnerException);
        Assert.Empty(shell.Asked);
    }

    [Fact]
    public void EnvironmentVariablesSetOnTheStartAreNotReadOrCarried()
    {
        // what is opened has the signed-in person's own; and the start is not changed by being looked at, so the caller can still give it to Process.Start
        FakeShell shell = new();
        ProcessStartInfo info = new(Notepad) { UseShellExecute = false };
        info.Environment["SAMPLE_ONLY_HERE"] = "1";
        Assert.Null(AsThePerson.Start(info, shell.Open));
        Assert.Equal([(Notepad, "")], shell.Asked);
        Assert.Equal("1", info.Environment["SAMPLE_ONLY_HERE"]);
    }

    [Fact]
    public void WhatTheAppsWindowsAskForIsTaken()
    {
        // the forms the apps' About windows and link buttons use: an address through the shell, and Notepad by its full path with the file as its one argument
        Assert.Null(AsThePerson.NotAsAsked(new ProcessStartInfo("https://www.example.org/") { UseShellExecute = true }));
        Assert.Null(AsThePerson.NotAsAsked(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true }));
        ProcessStartInfo notepad = new(Notepad) { UseShellExecute = false };
        notepad.ArgumentList.Add(@"C:\Program Files\Sample App\current\LICENSE");
        Assert.Null(AsThePerson.NotAsAsked(notepad));
        // and the other full names: a document by its full path, a share, a path written with forward slashes, other schemes, a program with one line of arguments
        foreach (string full in new[] { @"C:\Program Files\Sample App\LICENSE", @"\\server\share\notes.txt", "C:/Sample/notes.txt", "//server/share/notes.txt", "ms-windows-store://home", "x-sample+a-1:page", "HTTPS://www.example.org/" })
        {
            Assert.Null(AsThePerson.NotAsAsked(new ProcessStartInfo(full) { UseShellExecute = true }));
        }
        Assert.Null(AsThePerson.NotAsAsked(new ProcessStartInfo(Notepad, "/p \"C:\\a b\\c.txt\"") { UseShellExecute = true }));
        Assert.Null(AsThePerson.NotAsAsked(new ProcessStartInfo(@"C:\Sample\Tool.EXE. ") { UseShellExecute = false }));   // Windows drops the full stop and the space
        Assert.Null(AsThePerson.NotAsAsked(new ProcessStartInfo(@"C:\Sample\script.cmd") { UseShellExecute = true }));    // a batch file with no arguments
        Assert.Null(AsThePerson.NotAsAsked(new ProcessStartInfo(@"C:\Sample\Tool.EXE. ", "a") { UseShellExecute = true }));   // a program, with arguments, through the shell
    }

    [Fact]
    public void TheStartTheAppsUseGoesToTheFamilysOneUnelevatedStart()
    {
        // the public start is the tested one with UnelevatedShell.Open: read from the code, since calling it would open something for real
        string code = File.ReadAllText(Path.Combine(RepoRoot.Library, "src", "Sgc.Core", "AsThePerson.cs"));
        Assert.Contains("public static Process? Start(ProcessStartInfo info) => Start(info, UnelevatedShell.Open);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void NullsAreTheCallersMistake()
    {
        Assert.Throws<ArgumentNullException>(() => AsThePerson.Start(null!));
        Assert.Throws<ArgumentNullException>(() => AsThePerson.NotAsAsked(null!));
        Assert.Throws<ArgumentNullException>(() => AsThePerson.Start(new ProcessStartInfo(Notepad), null!));
    }
}
