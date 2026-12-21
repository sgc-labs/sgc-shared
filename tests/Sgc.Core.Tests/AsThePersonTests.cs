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
        // "edit" would open a script in an editor; "open", which is all this start does, would run it
        { "Verb", new ProcessStartInfo(@"C:\Sample\script.cmd") { UseShellExecute = true, Verb = "edit" } },
        { "Verb", new ProcessStartInfo(Notepad) { UseShellExecute = true, Verb = "runas" } },
        { "UserName", new ProcessStartInfo(Notepad) { UseShellExecute = false, UserName = "someone" } },
        { "WorkingDirectory", new ProcessStartInfo(Notepad) { UseShellExecute = true, WorkingDirectory = @"C:\Sample" } },
        { "RedirectStandardInput", new ProcessStartInfo(Notepad) { UseShellExecute = false, RedirectStandardInput = true } },
        { "RedirectStandardOutput", new ProcessStartInfo(Notepad) { UseShellExecute = false, RedirectStandardOutput = true } },
        { "RedirectStandardError", new ProcessStartInfo(Notepad) { UseShellExecute = false, RedirectStandardError = true } },
        { "CreateNoWindow", new ProcessStartInfo(Notepad) { UseShellExecute = false, CreateNoWindow = true } },
        { "WindowStyle", new ProcessStartInfo(Notepad) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden } },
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
        Assert.Throws<ArgumentNullException>(() => AsThePerson.Start(new ProcessStartInfo(Notepad), null!));
    }
}
