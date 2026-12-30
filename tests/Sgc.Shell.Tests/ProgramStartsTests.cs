// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace Sgc.Shell.Tests;

/// <summary>
/// The check of every program started (<see cref="ProgramStarts"/>), which each app runs over its own code: that it sees the forms a start
/// is written in, the code inside an interpolated string's braces, and nothing in a comment or in a string's words; that it fails on a
/// start that is not listed, on a listed one that has gone and on another name for <c>Process</c>; and the library's own list.
/// </summary>
public sealed class ProgramStartsTests
{
    /// <summary>The library's own starts, by file and kind, with how many of each.</summary>
    private static readonly Dictionary<string, int> Intended = new(StringComparer.Ordinal)
    {
        // The family's one start as the signed-in person: an ordinary shell start when this process is not elevated, else the desktop
        // shell's own ShellExecute (the call, and its declaration on IShellDispatch2).
        ["src/Sgc.Core/UnelevatedShell.cs: Process.Start"] = 1,
        ["src/Sgc.Core/UnelevatedShell.cs: new ProcessStartInfo"] = 1,
        ["src/Sgc.Core/UnelevatedShell.cs: native start"] = 2,
        // The start a window is given: handed to UnelevatedShell.Open, with its arguments joined by UnelevatedShell.CommandLine.
        ["src/Sgc.Core/AsThePerson.cs: UnelevatedShell"] = 2,
        // An app's elevated helper, by its full path with "runas":
        // the one start that asks Windows for administrator rights (docs/elevated-helper.md).
        ["src/Sgc.Core/ElevatedLauncher.cs: Process.Start"] = 1,
        ["src/Sgc.Core/ElevatedLauncher.cs: new ProcessStartInfo"] = 1,
        // A refusal's button: the app's download page or Windows' firewall settings, as the signed-in person.
        ["src/Sgc.Core/ElevatedFix.cs: UnelevatedShell"] = 1,
        // The setup of an app's own newer version, as the signed-in person:
        // only a downloaded file that was vouched for, checked and is held open.
        ["src/Sgc.Core/Updates/AppUpdate.cs: Process.Start"] = 1,
        ["src/Sgc.Core/Updates/AppUpdate.cs: new ProcessStartInfo"] = 1,
        // sc.exe from System32 with no window, and any program an app's elevated helper gives ScExe.StartWithoutPrivileges: without the
        // backup, restore and take-ownership privileges.
        ["src/Sgc.Core/ScExe.cs: Process.Start"] = 1,
        ["src/Sgc.Core/ScExe.cs: new ProcessStartInfo"] = 1,
        // The setup window's Open buttons and links: the app, a Settings page or a web page, as the signed-in person.
        ["src/Sgc.Setup/SetupApplication.cs: UnelevatedShell"] = 1,
        // After a removal with an administrator's rights: the setup file Windows keeps, as the signed-in person, for their own files.
        ["src/Sgc.Setup/SetupApplication.AfterRemoval.cs: UnelevatedShell"] = 1,
        // The installed app, started unseen as the signed-in person to save a choice the setup may not save itself.
        ["src/Sgc.Setup/SetupChoice.cs: UnelevatedShell"] = 1,
        // The check for weakened tests (tools/Test-WeakenedTests.ps1), on a developer's PC and GitHub only:
        // git, by its full path, to read files.
        ["tools/SgcTestSource.cs: Process.Start"] = 1,
        ["tools/SgcTestSource.cs: new ProcessStartInfo"] = 1,
    };

    /// <summary>
    /// The C# the library ships to the apps (<c>src</c>) and its tools. The launcher (<c>src/Sgc.Launcher</c>) is Go, which this check does
    /// not read: it starts the app it sits beside, and nothing else.
    /// </summary>
    [Fact]
    public void EveryProgramTheLibraryStartsIsOneItMeansToStart() =>
        ProgramStarts.AssertOnlyTheIntended(Repo.Library, ["src", "tools"], Intended);

    [Fact]
    public void TheCheckSeesEveryForm()
    {
        IReadOnlyList<ProgramStart> found = ProgramStarts.FindIn("Sample.cs", """
            using P = System.Diagnostics.Process;
            using static System.Diagnostics.Process;
            using Info = global::System.Diagnostics.ProcessStartInfo;
            using Process? a = Process
                .Start(new ProcessStartInfo("x") { UseShellExecute = true });
            Func<ProcessStartInfo, Process?> b = Process.Start;
            Process c = new() { StartInfo = info };
            Process? c2 = new();
            var d = new System.Diagnostics.Process { };
            var d2 = new global::System.Diagnostics.Process();
            ProcessStartInfo e = new("y");
            ProcessStartInfo? e2 = new() { FileName = "y" };
            var e3 = new System.Diagnostics.ProcessStartInfo("y");
            Func<ProcessStartInfo, Process?> f = AsThePerson.Start;
            _ = Sgc.Core.AsThePerson
                .Start(new("z"));
            _ = UnelevatedShell.Open("https://www.example.org/");
            using Process? g = ScExe.StartWithoutPrivileges(info);
            _ = ShellExecuteEx(ref execute);
            _ = CreateProcessAsUser(token, null, line);
            _ = WinExec("x", 1);
            Process Field { get; } = new();
            Process? Made(int a) => new() { EnableRaisingEvents = true };
            ProcessStartInfo Info { get; init; } = new("y");
            ProcessStartInfo Build(string y) => new(y);
            ProcessStartInfo Build2 => new(Path);
            _held = new() { StartInfo = info };
            return new() { CreateNoWindow = true, UseShellExecute = false };
            Use(new("y") { ArgumentList = { "a" } });
            later = new() { FileName = "y" };
            _ = Windows.System.Launcher.LaunchUriAsync(address);
            _ = Microsoft.VisualBasic.Interaction.Shell("x");
            Process? maybe = wanted ? new() : null;
            ProcessStartInfo either = online ? new(address) : new(path);
            ProcessStartInfo chosen = kind switch { 1 => new(address), _ => new(path) };
            Process Child => _child ??= new() { StartInfo = info };
            [DllImport("shell32.dll", EntryPoint = "ShellExecuteW")] static extern nint Open(nint window);
            [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW")] static partial int Run(nint a);
            """);
        Assert.Equal(
        [
            "native start:37", "native start:38",   // imported under another name: read from the text as written, before the rest
            "Process.Start:4", "Process.Start:6",
            "new Process:7", "new Process:8", "new Process:9", "new Process:10", "new Process:22", "new Process:23", "new Process:27",
            "new Process:33", "new Process:36",
            "new ProcessStartInfo:5", "new ProcessStartInfo:11", "new ProcessStartInfo:12", "new ProcessStartInfo:13",
            "new ProcessStartInfo:24", "new ProcessStartInfo:25", "new ProcessStartInfo:26", "new ProcessStartInfo:28",
            "new ProcessStartInfo:29", "new ProcessStartInfo:30",
            "new ProcessStartInfo:34", "new ProcessStartInfo:35",
            "another name for a start:1", "another name for a start:2", "another name for a start:3",
            "AsThePerson:14", "AsThePerson:15",
            "UnelevatedShell:17",
            "ScExe.StartWithoutPrivileges:18",
            "native start:19", "native start:20", "native start:21",
            "other start:31", "other start:32",
        ], found.Select(s => s.Kind + ":" + s.Line));
        Assert.All(found, s => Assert.Equal("Sample.cs", s.File));
    }

    [Theory]
    [InlineData("using D = System.Diagnostics;")]
    [InlineData("global using D = global::System.Diagnostics;")]
    [InlineData("using P = System.Diagnostics.Process;")]
    [InlineData("using Info = System . Diagnostics . ProcessStartInfo ;")]
    [InlineData("using static System.Diagnostics.Process;")]
    [InlineData("using static System.Diagnostics.ProcessStartInfo;")]
    [InlineData("using static Sgc.Core.UnelevatedShell;")]
    [InlineData("using static global::Sgc.Core.AsThePerson;")]
    [InlineData("using Open = Sgc.Core.AsThePerson;")]
    [InlineData("using static Sgc.Core.ScExe;")]
    [InlineData("using L = Windows.System.Launcher;")]
    [InlineData("using static Microsoft.VisualBasic.Interaction;")]
    public void AnotherNameForAStartIsFound(string line) =>
        Assert.Equal(ProgramStarts.AnotherName, Assert.Single(ProgramStarts.FindIn("Sample.cs", line)).Kind);

    [Fact]
    public void WhatIsNotAStartIsNotTakenForOne()
    {
        Assert.Empty(ProgramStarts.FindIn("Sample.cs", """
            using System.Diagnostics;
            using static System.Diagnostics.Debug;
            using Watch = System.Diagnostics.Stopwatch;
            using Style = System.Diagnostics.ProcessWindowStyle;
            using static System.Math;
            using Sgc.Core;
            Process? none = null; Thing made = new();
            ProcessStartInfo given = Build(path); Thing other = new("x");
            [DllImport("user32.dll", EntryPoint = "FindWindowW")] static extern nint Find(string a);
            Process? Start(ProcessStartInfo info) => Start(info, open);
            Process[] all = Process.GetProcessesByName("x");
            foreach (Process p in all) { p.Dispose(); }
            Processor chip = new();
            ProcessStartInfoBuilder builder = new();
            Thing t = new() { Name = "x" };
            Thing u = new("x") { File = name };
            var w = new Window { Title = "x" };
            var dialog = new OpenFileDialog { FileName = "x" };
            timer.Start(); Launcher launcher = other; launcher.Open();
            """));
    }

    [Fact]
    public void TheCodeInsideAnInterpolatedStringsBracesIsRead()
    {
        // the words of the string are blanked; what is between its braces is code, and a start there is a start
        foreach (string line in new[]
        {
            "Log($\"opened {Process.Start(info)?.Id}\");",
            "Log($\"opened {{not this}} {Process.Start(info)?.Id} Process.Start(\");",
            "Log($@\"opened \"\"{Process.Start(info)?.Id}\"\" \");",
            "Log(@$\"opened {Process.Start(info)?.Id}\");",
            "Log($\"\"\"opened \"{Process.Start(info)?.Id}\" \"\"\");",
            "Log($$\"\"\"opened {Process.Start(} {{Process.Start(info)?.Id}} \"\"\");",
            "Log($\"{(ok ? \"Process.Start(\" : $\"{Process.Start(info)?.Id}\")}\");",
            "Log($\"{new { A = 1 }.A} {Process.Start(info)?.Id}\");",
            "Log($\"{t.Trim('\"')} {u.Trim('}')}\"); _ = Process.Start(info);",
            "Log($\"{value:N2} {name,-10}\"); _ = Process.Start(info);",
            "Log($\"{{\"); _ = Process.Start(info);",
            // after the colon is how the value is written, not code: a comment's marks or an apostrophe there hide nothing that follows
            "Log($\"{DateTime.Now:HH//mm}\"); _ = Process.Start(info);",
            "Log($\"{value:0/*}\"); _ = Process.Start(info);",
            "Log($\"{n:0'x}\"); _ = Process.Start(info);",
            "Log($\"{count:0 \\\"files\\\"}\"); _ = Process.Start(info);",
            "Log($$\"\"\"{{value:N2}} {value:Process.Start(}\"\"\"); _ = Process.Start(info);",
            // the first colon is that one whatever follows it, so a format may begin with a colon of its own
            "Log($\"{now::HH//mm}\"); _ = Process.Start(info);",
            "Log($\"{now::'x}\"); _ = Process.Start(info);",
            // and a colon inside the code's own brackets is not that one
            "Log($\"{(ok ? a : b)} {(global::System.IO.Path.GetTempPath())} {Process.Start(info)?.Id}\");",
            "Log($\"{list[ok ? 1 : 2]:N0} {Process.Start(info)?.Id:X}\");",
            "Log($\"{Make(name: 1)} {Process.Start(info)?.Id}\");",
        })
        {
            ProgramStart found = Assert.Single(ProgramStarts.FindIn("Sample.cs", line));
            Assert.Equal("Process.Start", found.Kind);
            Assert.Equal(line.Length, ProgramStarts.CodeOnly(line).Length);
        }
    }

    [Fact]
    public void NothingInACommentOrAStringIsAStart()
    {
        Assert.Empty(ProgramStarts.FindIn("Sample.cs", """"
            // Process.Start("in a comment")
            /* new Process()
               over two lines: Process.Start */
            /// <see cref="Process.Start(ProcessStartInfo)"/> and <c>AsThePerson.Start</c>
            string a = "Process.Start(";
            string b = @"new ProcessStartInfo(""z"")";
            string c = @"""UnelevatedShell.Open"" in a verbatim string that begins with a quotation mark";
            string d = $"{name}: Process.Start";
            string e = """
                new Process()
                """;
            char f = '"'; string g = "ShellExecute"; char h = '\''; string i = "WinExec";
            string j = "a \" quotation mark, then Process.Start";
            ProcessStarted += OnStarted; Processes.Start(); int newProcess = 1;
            """"));
    }

    [Fact]
    public void CodeAfterAStringOrACommentIsStillRead()
    {
        // each kind of string and comment ends where C# ends it: a start after it on the same line is found
        foreach (string before in new[]
        {
            "string a = \"x\";", "string a = @\"x\"\"y\";", "string a = @\"\"\"x\";", "string a = \"\"\"x\"\"\";",
            "char a = '\"';", "char a = '\\'';",
            "/* x */", "string a = \"\\\\\";", "string a = $@\"{b}\"\"\";", "string a = \"\";",
        })
        {
            ProgramStart found = Assert.Single(ProgramStarts.FindIn("Sample.cs", before + " _ = Process.Start(info);"));
            Assert.Equal("Process.Start", found.Kind);
        }
    }

    [Fact]
    public void ALineForTheCompilerIsNotCodeAndHidesNothingAfterIt()
    {
        // #region, #error and #pragma lines are words: an apostrophe or a backslash in one does not reach the next line,
        // and a start named in one is none
        foreach (string before in new[] { "#region Don't", "#error it's under C:\\", "    #pragma warning disable CA1416 // 'x",
            "#if DEBUG", "#region Process.Start(info)" })
        {
            ProgramStart found = Assert.Single(ProgramStarts.FindIn("Sample.cs", before + "\n_ = Process.Start(info);\n#endregion"));
            Assert.Equal(2, found.Line);
        }
        // and outside one, a character that is not closed on its line ends with the line
        Assert.Equal(2, Assert.Single(ProgramStarts.FindIn("Sample.cs", "char c = '\\\n_ = Process.Start(info);")).Line);
        // a # that is not first on its line is code
        Assert.Single(ProgramStarts.FindIn("Sample.cs", "int a = 1; # _ = Process.Start(info);"));
    }

    [Fact]
    public void TheCompilerTakesTheFirstColonAsTheFormatsStart()
    {
        // what the scanner holds of a double colon, held by the compiler: this compiles, and "::HH//mm" is the format ":HH//mm"
        var now = new DateTime(2026, 12, 22, 9, 5, 0);
        Assert.Equal(":09//05", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{now::HH//mm}"));
    }

    [Theory]
    [InlineData("class C { void M(Process? p = null) { List<int> a = new(); } }")]
    [InlineData("class C(ProcessStartInfo? seed = null) { private readonly Lock _gate = new(); }")]
    [InlineData("C(ProcessStartInfo? i = null, Process? p = null) : base(i) { if (i is null) { Thing t = new(); } }")]
    [InlineData("void M(Process? p = default(Process)) { List<int> a = new(); }")]
    public void AParametersDefaultValueDoesNotReachIntoTheBody(string line) => Assert.Empty(ProgramStarts.FindIn("Sample.cs", line));

    [Theory]
    [InlineData("ProcessStartInfo i = (online ? new(address) : new(path));")]
    [InlineData("ProcessStartInfo i = Pick(a(b(c)), d) ?? new(path);")]
    [InlineData("ProcessStartInfo Make(int a) => Known(a) ?? (_last ??= new(path));")]
    public void ANewInOrAfterBracketsOfItsOwnStatementIsFound(string line) =>
        Assert.Equal("new ProcessStartInfo", Assert.Single(ProgramStarts.FindIn("Sample.cs", line)).Kind);

    [Fact]
    public void ADeclarationWithLongCommentsInItIsStillFound()
    {
        // comments are blanked but keep their length: a statement with a few lines of them between its name and its new is one statement
        string comment = string.Concat(Enumerable.Repeat("    // " + new string('x', 145) + "\n", 8));
        ProgramStart found = Assert.Single(ProgramStarts.FindIn("Sample.cs",
            "ProcessStartInfo info = online\n" + comment + "    ? new(address) : new(path);"));
        Assert.Equal("new ProcessStartInfo", found.Kind);
        Assert.Equal("new Process",
            Assert.Single(ProgramStarts.FindIn("Sample.cs", "private readonly Process _p =\n" + comment + "    new();")).Kind);
    }

    [Fact]
    public void ALongFileWithFewSemicolonsIsStillReadQuickly()
    {
        // the declaration pattern looks a bounded way ahead, so text with no end of statement costs no more per line
        string text = string.Concat(Enumerable.Range(0, 20000).Select(n => "ProcessStartInfo x" + n + " = Make(a, b, c)\n"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Empty(ProgramStarts.FindIn("Sample.cs", text));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(40), "reading took " + watch.Elapsed);
    }

    [Fact]
    public void TheTextKeepsItsLengthAndItsLines()
    {
        string text = "a /* b\r\nc */ d \"e\" // f\n'g' @\"h\"\"i\" \"\"\"j\nk\"\"\" l";
        string code = ProgramStarts.CodeOnly(text);
        Assert.Equal(text.Length, code.Length);
        Assert.Equal(text.Count(c => c == '\n'), code.Count(c => c == '\n'));
        Assert.DoesNotContain("b", code, StringComparison.Ordinal);
        Assert.DoesNotContain("e", code, StringComparison.Ordinal);
        Assert.DoesNotContain("j", code, StringComparison.Ordinal);
        Assert.Contains("l", code, StringComparison.Ordinal);
    }

    [Fact]
    public void AStartThatIsNotListedFailsAndSoDoesAListedOneThatHasGone()
    {
        string root = Path.Join(Path.GetTempPath(), "sgc-program-starts-" + Guid.NewGuid().ToString("N"));
        string app = Path.Join(root, "src", "SampleApp.App");
        try
        {
            Directory.CreateDirectory(Path.Join(app, "obj"));
            Directory.CreateDirectory(Path.Join(app, "Windows"));
            File.WriteAllText(Path.Join(app, "Windows", "About.xaml.cs"),
                "_ = AsThePerson.Start(new ProcessStartInfo(Address) { UseShellExecute = true });\n");
            // build output is not the app's own code
            File.WriteAllText(Path.Join(app, "obj", "Generated.cs"), "_ = Process.Start(info);\n");
            Dictionary<string, int> listed = new(StringComparer.Ordinal)
            {
                ["src/SampleApp.App/Windows/About.xaml.cs: AsThePerson"] = 1,
                ["src/SampleApp.App/Windows/About.xaml.cs: new ProcessStartInfo"] = 1,
            };
            ProgramStarts.AssertOnlyTheIntended(root, ["src/SampleApp.App"], listed);

            // one more start, in a new file
            File.WriteAllText(Path.Join(app, "Tool.cs"), "\n\n_ = Process.Start(info);\n");
            Exception added = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root,
                ["src/SampleApp.App"], listed));
            Assert.Contains("src/SampleApp.App/Tool.cs: Process.Start: 1 in the code, 0 on the list",
                added.Message, StringComparison.Ordinal);
            Assert.Contains("src/SampleApp.App/Tool.cs:3 Process.Start", added.Message, StringComparison.Ordinal);   // and where it is
            File.Delete(Path.Join(app, "Tool.cs"));

            // a second start of a listed kind in a listed file
            File.AppendAllText(Path.Join(app, "Windows", "About.xaml.cs"), "_ = AsThePerson.Start(other);\n");
            Exception more = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root,
                ["src/SampleApp.App"], listed));
            Assert.Contains("About.xaml.cs: AsThePerson: 2 in the code, 1 on the list", more.Message, StringComparison.Ordinal);

            // a listed start that is no longer there: the list says what the code does, so it fails too
            File.WriteAllText(Path.Join(app, "Windows", "About.xaml.cs"), "// nothing started\n");
            Exception gone = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root,
                ["src/SampleApp.App"], listed));
            Assert.Contains("About.xaml.cs: AsThePerson: 0 in the code, 1 on the list", gone.Message, StringComparison.Ordinal);

            // another name for Process fails even when it is listed: a start under that name would not be found
            File.WriteAllText(Path.Join(app, "Windows", "About.xaml.cs"), "using P = System.Diagnostics.Process;\n");
            Dictionary<string, int> named =
                new(StringComparer.Ordinal) { ["src/SampleApp.App/Windows/About.xaml.cs: " + ProgramStarts.AnotherName] = 1 };
            Exception alias = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root,
                ["src/SampleApp.App"], named));
            Assert.Contains("About.xaml.cs:1: " + ProgramStarts.AnotherName, alias.Message, StringComparison.Ordinal);

            // a folder that is not there is a mistake in the test, never a pass
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root, ["src/SampleApp.Core"],
                new Dictionary<string, int>()));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
